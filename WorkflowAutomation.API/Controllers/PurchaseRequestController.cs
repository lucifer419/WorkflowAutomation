using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PurchaseRequestController : ControllerBase
    {
        private readonly IPurchaseRequestService _requestService;

        private int CurrentUserId => int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        private string CurrentRole => User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? string.Empty;

        public PurchaseRequestController(IPurchaseRequestService requestService)
        {
            _requestService = requestService;
        }

        [HttpGet("get-all-request")]
        public async Task<IActionResult> GetAll()
        {
            var requests = await _requestService.GetAllAsync(CurrentUserId, CurrentRole);
            return Ok(requests);
        }

        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery] RequestFilter filter)
            => Ok(await _requestService.SearchAsync(filter, CurrentUserId, CurrentRole));

        [HttpPost("create-request")]
        public async Task<IActionResult> Create(PurchaseRequestDTO request)
        {
            var id = await _requestService.CreateAsync(request, CurrentUserId);

            return Ok(new { Id = id });
        }

        [HttpGet("get-by-id/{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var request = await _requestService.GetByIdAsync(id, CurrentUserId, CurrentRole);

            if (request == null)
                return NotFound();

            return Ok(request);
        }

        [HttpPut("update/{id}")]
        public async Task<IActionResult> Update(int id, PurchaseRequest request)
        {
            var updated = await _requestService.UpdateAsync(id, request, CurrentUserId, CurrentRole);

            if (!updated)
                return NotFound();

            return NoContent();
        }

        [Authorize(Roles = "Admin,Manager")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve(int id)
        {
            var ok = await _requestService.ApproveAsync(id, CurrentUserId, CurrentRole);
            return ok ? Ok(await _requestService.GetByIdAsync(id, CurrentUserId, CurrentRole)) : NotFound();
        }

        [Authorize(Roles = "Admin,Manager")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject(int id, [FromBody] RejectRequest body)
        {
            var ok = await _requestService.RejectAsync(id, body?.Remarks, CurrentUserId, CurrentRole);
            return ok ? Ok(await _requestService.GetByIdAsync(id, CurrentUserId, CurrentRole)) : NotFound();
        }

        [HttpPut("cancel/{id}")]
        public async Task<IActionResult> Cancel(int id)
            => await _requestService.CancelAsync(id, CurrentUserId, CurrentRole) ? NoContent() : NotFound();

        [HttpDelete("delete/{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var deleted = await _requestService.DeleteAsync(id, CurrentUserId, CurrentRole);

            if (!deleted)
                return NotFound();

            return NoContent();
        }
    }
}
