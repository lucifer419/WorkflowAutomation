using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class AttendanceService : IAttendanceService
    {
        private static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);

        private readonly ApplicationDbContext _context;
        private readonly IEventPublisher _events;
        private readonly TimeProvider _time;

        public AttendanceService(ApplicationDbContext context, IEventPublisher events, TimeProvider time)
        {
            _context = context;
            _events = events;
            _time = time;
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;
        private DateTime TodayIst => UtcNow.Add(IstOffset).Date;

        public async Task<AttendanceDTO> CheckInAsync(int userId)
        {
            if (await _context.Attendances.AnyAsync(a => a.UserId == userId && a.CheckOutTime == null))
                throw new InvalidOperationException("You are already checked in. Please check out first.");

            var entity = new Attendance { UserId = userId, WorkDate = TodayIst, CheckInTime = UtcNow };
            _context.Attendances.Add(entity);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new AttendanceCheckedInEvent(entity.Id, userId));
            return ToDto(entity);
        }

        public async Task<AttendanceDTO> CheckOutAsync(int userId)
        {
            var entity = await _context.Attendances
                .Where(a => a.UserId == userId && a.CheckOutTime == null)
                .OrderByDescending(a => a.CheckInTime)
                .FirstOrDefaultAsync()
                ?? throw new InvalidOperationException("You are not checked in.");

            entity.CheckOutTime = UtcNow;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new AttendanceCheckedOutEvent(entity.Id, userId));
            return ToDto(entity);
        }

        public async Task<AttendanceTodayDTO> GetTodayAsync(int userId)
        {
            var today = TodayIst;
            var now = UtcNow;
            var sessions = await _context.Attendances.AsNoTracking()
                .Where(a => a.UserId == userId && a.WorkDate == today)
                .OrderBy(a => a.CheckInTime)
                .ToListAsync();

            var totalSeconds = (int)sessions.Sum(s => ((s.CheckOutTime ?? now) - s.CheckInTime).TotalSeconds);
            return new AttendanceTodayDTO
            {
                Sessions = sessions.Select(ToDto).ToList(),
                TotalMinutes = totalSeconds / 60,
                TotalSeconds = totalSeconds,
                IsCheckedIn = await _context.Attendances.AnyAsync(a => a.UserId == userId && a.CheckOutTime == null)
            };
        }

        public async Task<PagedResult<AttendanceDTO>> GetMyAsync(int userId, AttendanceFilter filter)
        {
            var q = _context.Attendances.AsNoTracking().Where(a => a.UserId == userId);

            if (filter.Month != null && (filter.Month < 1 || filter.Month > 12))
                throw new InvalidOperationException("Month must be between 1 and 12.");
            if (filter.Year != null && (filter.Year < 1 || filter.Year > 9998))
                throw new InvalidOperationException("Invalid year.");

            if (filter.Year != null || filter.Month != null)
            {
                var year = filter.Year ?? TodayIst.Year;
                var from = filter.Month == null ? new DateTime(year, 1, 1) : new DateTime(year, filter.Month.Value, 1);
                var to = filter.Month == null ? from.AddYears(1) : from.AddMonths(1);
                q = q.Where(a => a.WorkDate >= from && a.WorkDate < to);
            }

            var total = await q.CountAsync();
            var list = await q.OrderByDescending(a => a.WorkDate).ThenByDescending(a => a.CheckInTime)
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
                .ToListAsync();

            return new PagedResult<AttendanceDTO>
            {
                Items = list.Select(ToDto).ToList(), Page = filter.Page, PageSize = filter.PageSize, TotalCount = total
            };
        }

        public async Task<List<TeamAttendanceDTO>> GetTeamTodayAsync(int managerId)
        {
            var today = TodayIst;
            var list = await _context.Users.AsNoTracking()
                .Where(u => u.ManagerId == managerId && u.Id != managerId)
                .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
                .Select(u => new
                {
                    u.Id,
                    FullName = u.FirstName + " " + u.LastName,
                    // First check-in of the day; check-out of the latest session (null while checked in).
                    FirstIn = _context.Attendances.Where(a => a.UserId == u.Id && a.WorkDate == today)
                        .Min(a => (DateTime?)a.CheckInTime),
                    Latest = _context.Attendances.Where(a => a.UserId == u.Id && a.WorkDate == today)
                        .OrderByDescending(a => a.CheckInTime).FirstOrDefault()
                })
                .ToListAsync();

            return list.Select(x => new TeamAttendanceDTO
            {
                UserId = x.Id,
                FullName = x.FullName,
                CheckInTime = x.FirstIn == null ? null : DateTime.SpecifyKind(x.FirstIn.Value, DateTimeKind.Utc),
                CheckOutTime = x.Latest?.CheckOutTime == null ? null : DateTime.SpecifyKind(x.Latest.CheckOutTime.Value, DateTimeKind.Utc)
            }).ToList();
        }

        // Mark times as UTC so JSON carries a "Z" suffix.
        private static AttendanceDTO ToDto(Attendance a) => new()
        {
            Id = a.Id,
            WorkDate = a.WorkDate,
            CheckInTime = DateTime.SpecifyKind(a.CheckInTime, DateTimeKind.Utc),
            CheckOutTime = a.CheckOutTime == null ? null : DateTime.SpecifyKind(a.CheckOutTime.Value, DateTimeKind.Utc)
        };
    }
}
