using System.Text.Json;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Mcp;
using WorkflowAutomation.Application.Mcp.Tools;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Tests
{
    public class LeaveRequestServiceTests
    {
        private const int Admin = 1, Manager = 2, Employee = 3, Other = 4;

        private static (LeaveRequestService svc, FakeEventPublisher events, ApplicationDbContext ctx) Create()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, Admin, 1);
            TestHelpers.AddUser(ctx, Manager, 2);
            TestHelpers.AddUser(ctx, Employee, 3, managerId: Manager);
            TestHelpers.AddUser(ctx, Other, 3);
            var events = new FakeEventPublisher();
            return (new LeaveRequestService(ctx, events, TimeProvider.System, new LeaveOptions()), events, ctx);
        }

        private static LeaveRequestDTO Leave(string from, string to, LeaveType type = LeaveType.Casual) => new()
        {
            LeaveType = type, FromDate = DateTime.Parse(from), ToDate = DateTime.Parse(to), Reason = "Family function"
        };

        [Fact]
        public async Task Create_CountsDays_AndPublishesEvent()
        {
            var (svc, events, _) = Create();
            var id = await svc.CreateAsync(Leave("2026-12-01", "2026-12-03"), Employee);

            var dto = await svc.GetByIdAsync(id, Employee, "Employee");
            Assert.Equal(3, dto!.Days);
            Assert.Equal(RequestStatus.Pending, dto.Status);
            Assert.Equal("U3 Test", dto.CreatedByName);
            Assert.Contains(events.Published, e => e is LeaveRequestCreatedEvent);
        }

        [Fact]
        public async Task Create_ToBeforeFrom_Throws()
        {
            var (svc, _, _) = Create();
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateAsync(Leave("2026-12-05", "2026-12-01"), Employee));
        }

        [Fact]
        public async Task Create_OverlappingPendingLeave_Throws_ButCancelledIsIgnored()
        {
            var (svc, _, _) = Create();
            var id = await svc.CreateAsync(Leave("2026-12-01", "2026-12-03"), Employee);

            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateAsync(Leave("2026-12-03", "2026-12-04"), Employee));

            await svc.CancelAsync(id, Employee, "Employee");
            Assert.True(await svc.CreateAsync(Leave("2026-12-03", "2026-12-04"), Employee) > 0);
        }

        [Fact]
        public async Task Visibility_EmployeeOwn_ManagerReports_AdminAll()
        {
            var (svc, _, _) = Create();
            await svc.CreateAsync(Leave("2026-12-01", "2026-12-01"), Employee);
            await svc.CreateAsync(Leave("2026-12-01", "2026-12-01"), Other);

            Assert.Equal(1, (await svc.SearchAsync(new LeaveFilter(), Employee, "Employee")).TotalCount);
            Assert.Equal(1, (await svc.SearchAsync(new LeaveFilter(), Manager, "Manager")).TotalCount);
            Assert.Equal(2, (await svc.SearchAsync(new LeaveFilter(), Admin, "Admin")).TotalCount);
        }

        [Fact]
        public async Task Approve_ByManager_SetsStatusAndActionName()
        {
            var (svc, events, _) = Create();
            var id = await svc.CreateAsync(Leave("2026-12-01", "2026-12-02"), Employee);

            Assert.True(await svc.ApproveAsync(id, Manager, "Manager"));

            var dto = await svc.GetByIdAsync(id, Manager, "Manager");
            Assert.Equal(RequestStatus.Approved, dto!.Status);
            Assert.Equal("U2 Test", dto.ActionByName);
            Assert.Contains(events.Published, e => e is LeaveRequestStatusChangedEvent);
        }

        [Fact]
        public async Task Manager_CannotApproveOwnLeave()
        {
            var (svc, _, _) = Create();
            var id = await svc.CreateAsync(Leave("2026-12-01", "2026-12-01"), Manager);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(id, Manager, "Manager"));
        }

        [Fact]
        public async Task Employee_CannotApprove()
        {
            var (svc, _, _) = Create();
            var id = await svc.CreateAsync(Leave("2026-12-01", "2026-12-01"), Other);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ApproveAsync(id, Employee, "Employee"));
        }

        [Fact]
        public async Task Cancel_OnlyCreator_OnlyWhilePending()
        {
            var (svc, _, _) = Create();
            var id = await svc.CreateAsync(Leave("2026-12-01", "2026-12-01"), Employee);

            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelAsync(id, Manager, "Manager"));

            await svc.RejectAsync(id, "Busy week", Manager, "Manager");
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelAsync(id, Employee, "Employee"));
        }

        [Fact]
        public async Task ApplyLeaveTool_CreatesLeave_AndRejectsBadDate()
        {
            var (svc, _, _) = Create();
            var tool = new ApplyLeaveTool(svc);
            var user = new McpUser(Employee, "Employee");

            await tool.RunAsync(JsonDocument.Parse(
                "{\"leaveType\":\"sick\",\"fromDate\":\"2026-12-10\",\"toDate\":\"2026-12-11\",\"reason\":\"Fever\"}").RootElement, user);
            var mine = await svc.SearchAsync(new LeaveFilter { Mine = true }, Employee, "Employee");
            Assert.Equal(LeaveType.Sick, mine.Items.Single().LeaveType);

            await Assert.ThrowsAsync<InvalidOperationException>(() => tool.RunAsync(JsonDocument.Parse(
                "{\"leaveType\":\"Sick\",\"fromDate\":\"10/12/2026\",\"toDate\":\"2026-12-11\",\"reason\":\"Fever\"}").RootElement, user));
        }

        [Fact]
        public void ApproveTools_OnlyForAdminAndManager()
        {
            var (svc, _, _) = Create();
            var tool = new ApproveLeaveRequestTool(svc);
            Assert.True(tool.IsAllowed("Manager"));
            Assert.True(tool.IsAllowed("Admin"));
            Assert.False(tool.IsAllowed("Employee"));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class LeaveBalanceTests
    {
        private static LeaveRequestService Create(ApplicationDbContext ctx) =>
            new(ctx, new FakeEventPublisher(), TimeProvider.System,
                new LeaveOptions { YearlyQuota = new() { ["Casual"] = 12 } });

        private static LeaveRequestDTO Leave(string from, string to, LeaveType type) => new()
        {
            LeaveType = type, FromDate = DateTime.Parse(from), ToDate = DateTime.Parse(to), Reason = "Personal work"
        };

        [Fact]
        public async Task Balance_CountsApprovedAndPending_IgnoresCancelledAndRejected()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, 2, 2);
            TestHelpers.AddUser(ctx, 3, 3, managerId: 2);
            var svc = Create(ctx);

            var approved = await svc.CreateAsync(Leave("2026-03-02", "2026-03-03"), 3);      // 2 days
            await svc.ApproveAsync(approved, 2, "Manager");
            await svc.CreateAsync(Leave("2026-04-06", "2026-04-06"), 3);                      // 1 day pending
            var cancelled = await svc.CreateAsync(Leave("2026-05-04", "2026-05-08"), 3);
            await svc.CancelAsync(cancelled, 3, "Employee");
            var rejected = await svc.CreateAsync(Leave("2026-06-01", "2026-06-01"), 3);
            await svc.RejectAsync(rejected, null, 2, "Manager");
            await svc.CreateAsync(Leave("2026-07-01", "2026-07-02", LeaveType.Sick), 3);       // sick, no quota

            var result = await svc.GetBalanceAsync(3, 2026);

            var casual = result.Balances.Single(b => b.LeaveType == LeaveType.Casual);
            Assert.Equal((12, 2, 1, 9), (casual.Quota!.Value, casual.Approved, casual.Pending, casual.Remaining!.Value));
            var sick = result.Balances.Single(b => b.LeaveType == LeaveType.Sick);
            Assert.Null(sick.Quota);
            Assert.Null(sick.Remaining);
            Assert.Equal(2, sick.Pending);
            Assert.Equal(4, result.Balances.Count);
        }

        [Fact]
        public async Task Balance_LeaveAcrossYears_CountsOnlyDaysInsideYear()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, 3, 3);
            var svc = Create(ctx);
            await svc.CreateAsync(Leave("2026-12-30", "2027-01-02"), 3);

            Assert.Equal(2, (await svc.GetBalanceAsync(3, 2026)).Balances.Single(b => b.LeaveType == LeaveType.Casual).Pending);
            Assert.Equal(2, (await svc.GetBalanceAsync(3, 2027)).Balances.Single(b => b.LeaveType == LeaveType.Casual).Pending);
        }

        [Fact]
        public async Task Balance_InvalidYear_Throws()
        {
            var svc = Create(TestHelpers.NewContext());
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.GetBalanceAsync(3, 1500));
        }

        private static LeaveRequestDTO Leave(string from, string to) => Leave(from, to, LeaveType.Casual);
    }
}
