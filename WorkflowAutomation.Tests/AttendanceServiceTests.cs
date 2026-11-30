using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Services;

namespace WorkflowAutomation.Tests
{
    public class AttendanceServiceTests
    {
        private class FixedTime : TimeProvider
        {
            public DateTimeOffset Now { get; set; }
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private static (AttendanceService svc, FakeEventPublisher events, FixedTime time) Create()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, 1, 3);
            var events = new FakeEventPublisher();
            var time = new FixedTime { Now = new DateTimeOffset(2026, 11, 28, 4, 0, 0, TimeSpan.Zero) };
            return (new AttendanceService(ctx, events, time), events, time);
        }

        [Fact]
        public async Task CheckIn_ThenCheckOut_SavesUtcTimes()
        {
            var (svc, events, time) = Create();

            var inDto = await svc.CheckInAsync(1);
            Assert.Equal(time.Now.UtcDateTime, inDto.CheckInTime);
            Assert.Equal(DateTimeKind.Utc, inDto.CheckInTime.Kind);
            Assert.Null(inDto.CheckOutTime);

            time.Now = time.Now.AddHours(8);
            var outDto = await svc.CheckOutAsync(1);
            Assert.Equal(time.Now.UtcDateTime, outDto.CheckOutTime);

            Assert.Contains(events.Published, e => e is AttendanceCheckedInEvent);
            Assert.Contains(events.Published, e => e is AttendanceCheckedOutEvent);
        }

        [Fact]
        public async Task CheckIn_WhileSessionOpen_Throws()
        {
            var (svc, _, _) = Create();
            await svc.CheckInAsync(1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CheckInAsync(1));
        }

        [Fact]
        public async Task CheckOut_WithoutOpenSession_Throws()
        {
            var (svc, _, _) = Create();
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CheckOutAsync(1));
            await svc.CheckInAsync(1);
            await svc.CheckOutAsync(1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CheckOutAsync(1));
        }

        [Fact]
        public async Task MultipleSessions_TotalExcludesBreak()
        {
            var (svc, _, time) = Create();
            var start = time.Now;

            await svc.CheckInAsync(1);                 // 0h
            time.Now = start.AddHours(4);
            await svc.CheckOutAsync(1);                // 4h worked
            time.Now = start.AddHours(5);              // 1h break
            await svc.CheckInAsync(1);
            time.Now = start.AddHours(7);              // open session: 2h so far

            var today = await svc.GetTodayAsync(1);
            Assert.Equal(2, today.Sessions.Count);
            Assert.True(today.IsCheckedIn);
            Assert.Equal(6 * 60, today.TotalMinutes);
            Assert.Equal(6 * 3600, today.TotalSeconds);

            await svc.CheckOutAsync(1);
            today = await svc.GetTodayAsync(1);
            Assert.False(today.IsCheckedIn);
            Assert.All(today.Sessions, s => Assert.NotNull(s.CheckOutTime));
        }

        [Fact]
        public async Task GetMy_FiltersByYearAndMonth()
        {
            var (svc, _, time) = Create();
            time.Now = new DateTimeOffset(2026, 10, 15, 4, 0, 0, TimeSpan.Zero);
            await svc.CheckInAsync(1);
            await svc.CheckOutAsync(1);
            time.Now = new DateTimeOffset(2026, 11, 2, 4, 0, 0, TimeSpan.Zero);
            await svc.CheckInAsync(1);

            var nov = await svc.GetMyAsync(1, new Domain.DTO.AttendanceFilter { Year = 2026, Month = 11, PageSize = 31 });
            Assert.Single(nov.Items);
            Assert.Equal(new DateTime(2026, 11, 2), nov.Items.First().WorkDate);

            var all = await svc.GetMyAsync(1, new Domain.DTO.AttendanceFilter { Year = 2026 });
            Assert.Equal(2, all.TotalCount);

            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.GetMyAsync(1, new Domain.DTO.AttendanceFilter { Month = 13 }));
        }

        [Fact]
        public async Task GetTeamToday_ReturnsAllReports_WithNullForNotCheckedIn()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, 10, 2);
            TestHelpers.AddUser(ctx, 11, 3, managerId: 10);
            TestHelpers.AddUser(ctx, 12, 3, managerId: 10);
            TestHelpers.AddUser(ctx, 13, 3, managerId: 99);
            var time = new FixedTime { Now = new DateTimeOffset(2026, 11, 28, 4, 0, 0, TimeSpan.Zero) };
            var svc = new AttendanceService(ctx, new FakeEventPublisher(), time);
            await svc.CheckInAsync(11);

            var team = await svc.GetTeamTodayAsync(10);

            Assert.Equal(new[] { 11, 12 }, team.Select(t => t.UserId).OrderBy(i => i));
            Assert.Equal(time.Now.UtcDateTime, team.Single(t => t.UserId == 11).CheckInTime);
            Assert.Null(team.Single(t => t.UserId == 12).CheckInTime);
        }

        [Fact]
        public async Task WorkDate_UsesIstDay()
        {
            var (svc, _, time) = Create();
            time.Now = new DateTimeOffset(2026, 11, 28, 19, 0, 0, TimeSpan.Zero); // 29 Nov 00:30 IST
            var dto = await svc.CheckInAsync(1);
            Assert.Equal(new DateTime(2026, 11, 29), dto.WorkDate);
        }
    }
}
