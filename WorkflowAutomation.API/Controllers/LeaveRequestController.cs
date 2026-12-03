using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class LeaveRequestController : ControllerBase
    {
        private readonly ILeaveRequestService _leaveService;

        private int CurrentUserId => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        private string CurrentRole => User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;

        public LeaveRequestController(ILeaveRequestService leaveService)
        {
            _leaveService = leaveService;
        }

        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery] LeaveFilter filter)
            => Ok(await _leaveService.SearchAsync(filter, CurrentUserId, CurrentRole));

        [HttpGet("balance")]
        public async Task<IActionResult> Balance([FromQuery] int? year)
            => Ok(await _leaveService.GetBalanceAsync(CurrentUserId, year));

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var leave = await _leaveService.GetByIdAsync(id, CurrentUserId, CurrentRole);
            return leave == null ? NotFound() : Ok(leave);
        }

        [HttpPost]
        public async Task<IActionResult> Create(LeaveRequestDTO request)
            => Ok(new { Id = await _leaveService.CreateAsync(request, CurrentUserId) });

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, LeaveRequestDTO request)
            => await _leaveService.UpdateAsync(id, request, CurrentUserId, CurrentRole) ? NoContent() : NotFound();

        [HttpPut("cancel/{id}")]
        public async Task<IActionResult> Cancel(int id)
            => await _leaveService.CancelAsync(id, CurrentUserId, CurrentRole) ? NoContent() : NotFound();

        [Authorize(Roles = "Admin,Manager")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve(int id)
        {
            var ok = await _leaveService.ApproveAsync(id, CurrentUserId, CurrentRole);
            return ok ? Ok(await _leaveService.GetByIdAsync(id, CurrentUserId, CurrentRole)) : NotFound();
        }

        [Authorize(Roles = "Admin,Manager")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject(int id, [FromBody] RejectRequest body)
        {
            var ok = await _leaveService.RejectAsync(id, body?.Remarks, CurrentUserId, CurrentRole);
            return ok ? Ok(await _leaveService.GetByIdAsync(id, CurrentUserId, CurrentRole)) : NotFound();
        }
    }
}
