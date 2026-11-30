using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Tests
{
    public class DepartmentServiceTests
    {
        private static (DepartmentService svc, FakeEventPublisher events, Infrastructure.Data.ApplicationDbContext ctx) Create()
        {
            var ctx = TestHelpers.NewContext(); // seeds department "IT" (id 1)
            var events = new FakeEventPublisher();
            return (new DepartmentService(ctx, events), events, ctx);
        }

        [Fact]
        public async Task Create_PublishesEvent_AndDuplicateNameThrows()
        {
            var (svc, events, _) = Create();
            await svc.CreateAsync("HR", 1);
            Assert.Contains(events.Published, e => e is DepartmentCreatedEvent);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateAsync("HR", 1));
        }

        [Fact]
        public async Task Update_DuplicateName_Throws_UnknownId_ReturnsNull()
        {
            var (svc, _, _) = Create();
            await svc.CreateAsync("HR", 1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.UpdateAsync(1, "HR", 1));
            Assert.Null(await svc.UpdateAsync(99, "X", 1));
        }

        [Fact]
        public async Task Delete_WithUsers_Throws_WithoutUsers_Succeeds()
        {
            var (svc, events, ctx) = Create();
            TestHelpers.AddUser(ctx, 1, 3);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DeleteAsync(1, 1));

            var hr = await svc.CreateAsync("HR", 1);
            Assert.True(await svc.DeleteAsync(hr.Id, 1));
            Assert.Contains(events.Published, e => e is DepartmentDeletedEvent);
        }

        [Fact]
        public async Task Search_ReturnsUserCount_AndFiltersByName()
        {
            var (svc, _, ctx) = Create();
            TestHelpers.AddUser(ctx, 1, 3);
            TestHelpers.AddUser(ctx, 2, 3);
            await svc.CreateAsync("HR", 1);

            var all = await svc.SearchAsync(new DepartmentFilter());
            Assert.Equal(2, all.TotalCount);
            Assert.Equal(2, all.Items.First(d => d.Name == "IT").UserCount);

            var filtered = await svc.SearchAsync(new DepartmentFilter { Search = "HR" });
            Assert.Single(filtered.Items);
        }
    }
}
