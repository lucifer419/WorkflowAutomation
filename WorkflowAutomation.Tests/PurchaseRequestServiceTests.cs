using Microsoft.Extensions.Logging.Abstractions;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Tests
{
    public class PurchaseRequestServiceTests
    {
        private const int Admin = 1, Manager = 2, Employee = 3, Other = 4;

        private static (PurchaseRequestService svc, FakeEventPublisher events, Infrastructure.Data.ApplicationDbContext ctx) Create()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, Admin, 1);
            TestHelpers.AddUser(ctx, Manager, 2);
            TestHelpers.AddUser(ctx, Employee, 3, managerId: Manager);
            TestHelpers.AddUser(ctx, Other, 3);
            var events = new FakeEventPublisher();
            return (new PurchaseRequestService(ctx, TestHelpers.NewMapper(), events, NullLogger<PurchaseRequestService>.Instance), events, ctx);
        }

        private static Task<int> NewRequest(PurchaseRequestService svc, int userId, string name = "Laptop") =>
            svc.CreateAsync(new PurchaseRequestDTO { Name = name, Description = "d" }, userId);

        [Fact]
        public async Task Create_PublishesCreatedEvent()
        {
            var (svc, events, _) = Create();
            await NewRequest(svc, Employee);
            Assert.Contains(events.Published, e => e is PurchaseRequestCreatedEvent);
        }

        [Fact]
        public async Task Visibility_EmployeeSeesOnlyOwn_ManagerSeesReports_AdminSeesAll()
        {
            var (svc, _, _) = Create();
            await NewRequest(svc, Employee);
            await NewRequest(svc, Other);

            Assert.Single(await svc.GetAllAsync(Employee, "Employee"));
            Assert.Single(await svc.GetAllAsync(Manager, "Manager"));
            Assert.Equal(2, (await svc.GetAllAsync(Admin, "Admin")).Count());
        }

        [Fact]
        public async Task Approve_ByManager_SetsStatusAndPublishesEvent()
        {
            var (svc, events, _) = Create();
            var id = await NewRequest(svc, Employee);

            Assert.True(await svc.ApproveAsync(id, Manager, "Manager"));

            var dto = await svc.GetByIdAsync(id, Manager, "Manager");
            Assert.Equal(RequestStatus.Approved, dto!.Status);
            Assert.Equal("U2 Test", dto.ActionByName);
            Assert.Contains(events.Published, e => e is PurchaseRequestStatusChangedEvent);
        }

        [Fact]
        public async Task Approve_ByEmployee_Throws()
        {
            var (svc, _, _) = Create();
            var id = await NewRequest(svc, Employee);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(id, Employee, "Employee"));
        }

        [Fact]
        public async Task Approve_OwnRequestAsManager_Throws()
        {
            var (svc, _, _) = Create();
            var id = await NewRequest(svc, Manager);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(id, Manager, "Manager"));
        }

        [Fact]
        public async Task Approve_AlreadyActed_Throws()
        {
            var (svc, _, _) = Create();
            var id = await NewRequest(svc, Employee);
            await svc.RejectAsync(id, "no", Manager, "Manager");
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(id, Manager, "Manager"));
        }

        [Fact]
        public async Task Cancel_ByCreator_SetsCancelled()
        {
            var (svc, events, _) = Create();
            var id = await NewRequest(svc, Employee);

            Assert.True(await svc.CancelAsync(id, Employee, "Employee"));

            Assert.Equal(RequestStatus.Cancelled, (await svc.GetByIdAsync(id, Employee, "Employee"))!.Status);
            Assert.Contains(events.Published, e => e is PurchaseRequestCancelledEvent);
        }

        [Fact]
        public async Task Cancel_ByNonCreator_Throws()
        {
            var (svc, _, _) = Create();
            var id = await NewRequest(svc, Employee);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelAsync(id, Admin, "Admin"));
        }

        [Fact]
        public async Task Update_AfterApproval_Throws()
        {
            var (svc, _, _) = Create();
            var id = await NewRequest(svc, Employee);
            await svc.ApproveAsync(id, Manager, "Manager");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.UpdateAsync(id, new PurchaseRequest { Name = "x", Description = "y" }, Employee, "Employee"));
        }

        [Fact]
        public async Task Update_PendingByCreator_Succeeds()
        {
            var (svc, _, _) = Create();
            var id = await NewRequest(svc, Employee);
            Assert.True(await svc.UpdateAsync(id, new PurchaseRequest { Name = "New", Description = "y" }, Employee, "Employee"));
            Assert.Equal("New", (await svc.GetByIdAsync(id, Employee, "Employee"))!.Name);
        }

        [Fact]
        public async Task Search_FiltersByStatusAndName_AndPaginates()
        {
            var (svc, _, _) = Create();
            for (var i = 0; i < 5; i++) await NewRequest(svc, Employee, $"Laptop {i}");
            var other = await NewRequest(svc, Employee, "Chair");
            await svc.ApproveAsync(other, Manager, "Manager");

            var pending = await svc.SearchAsync(new RequestFilter { Status = RequestStatus.Pending, PageSize = 2 }, Admin, "Admin");
            Assert.Equal(5, pending.TotalCount);
            Assert.Equal(2, pending.Items.Count);
            Assert.Equal(3, pending.TotalPages);

            var byName = await svc.SearchAsync(new RequestFilter { Name = "Chair" }, Admin, "Admin");
            Assert.Single(byName.Items);
        }
    }
}
