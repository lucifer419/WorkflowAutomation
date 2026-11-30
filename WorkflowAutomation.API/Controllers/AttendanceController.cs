using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Policy = "NonAdmin")]
    public class AttendanceController : ControllerBase
    {
        private readonly IAttendanceService _attendanceService;

        private int CurrentUserId => int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

        public AttendanceController(IAttendanceService attendanceService)
        {
            _attendanceService = attendanceService;
        }

        [HttpPost("check-in")]
        public async Task<IActionResult> CheckIn()
            => Ok(await _attendanceService.CheckInAsync(CurrentUserId));

        [HttpPost("check-out")]
        public async Task<IActionResult> CheckOut()
            => Ok(await _attendanceService.CheckOutAsync(CurrentUserId));

        [HttpGet("today")]
        public async Task<IActionResult> Today()
            => Ok(await _attendanceService.GetTodayAsync(CurrentUserId));

        [HttpGet("my")]
        public async Task<IActionResult> My([FromQuery] AttendanceFilter filter)
            => Ok(await _attendanceService.GetMyAsync(CurrentUserId, filter));

        [Authorize(Roles = "Manager")]
        [HttpGet("team-today")]
        public async Task<IActionResult> TeamToday()
            => Ok(await _attendanceService.GetTeamTodayAsync(CurrentUserId));
    }
}
