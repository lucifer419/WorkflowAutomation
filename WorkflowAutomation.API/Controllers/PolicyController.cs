using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PolicyController : ControllerBase
    {
        private readonly IPolicyService _policyService;

        private int CurrentUserId => int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        private string CurrentRole => User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? string.Empty;

        public PolicyController(IPolicyService policyService)
        {
            _policyService = policyService;
        }

        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery] PolicyFilter filter)
            => Ok(await _policyService.SearchAsync(filter));

        [HttpGet("{id}/file")]
        public async Task<IActionResult> Download(int id)
        {
            var file = await _policyService.GetFileAsync(id);
            return PhysicalFile(file.Path, "application/pdf", file.FileName);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(50 * 1024 * 1024)]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            await using var stream = file.OpenReadStream();
            return Ok(await _policyService.UploadAsync(CurrentUserId, stream, file.FileName, file.Length));
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{id}")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(50 * 1024 * 1024)]
        public async Task<IActionResult> Replace(int id, IFormFile file)
        {
            await using var stream = file.OpenReadStream();
            return Ok(await _policyService.ReplaceAsync(id, CurrentUserId, stream, file.FileName, file.Length));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("{id}/reindex")]
        public async Task<IActionResult> Reindex(int id)
            => Ok(await _policyService.ReindexAsync(id, CurrentUserId));

        [Authorize(Roles = "Admin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            await _policyService.DeleteAsync(id, CurrentUserId);
            return Ok(new { message = "Policy deleted successfully." });
        }

        [HttpPost("ask")]
        public async Task<IActionResult> Ask(AskPolicyRequest request)
            => Ok(await _policyService.AskAsync(CurrentUserId, CurrentRole, request));

        [HttpGet("chats")]
        public async Task<IActionResult> Chats([FromQuery] PageQuery query)
            => Ok(await _policyService.GetChatsAsync(CurrentUserId, query));

        [HttpGet("chats/{chatId}")]
        public async Task<IActionResult> ChatMessages(int chatId)
            => Ok(await _policyService.GetChatMessagesAsync(CurrentUserId, chatId));

        [HttpDelete("chats/{chatId}")]
        public async Task<IActionResult> DeleteChat(int chatId)
        {
            await _policyService.DeleteChatAsync(CurrentUserId, chatId);
            return Ok(new { message = "Chat deleted successfully." });
        }
    }
}
