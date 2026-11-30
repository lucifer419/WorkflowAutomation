using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IAttendanceService
    {
        Task<AttendanceDTO> CheckInAsync(int userId);
        Task<AttendanceDTO> CheckOutAsync(int userId);
        Task<AttendanceTodayDTO> GetTodayAsync(int userId);
        Task<PagedResult<AttendanceDTO>> GetMyAsync(int userId, AttendanceFilter filter);
        Task<List<TeamAttendanceDTO>> GetTeamTodayAsync(int managerId);
    }
}
