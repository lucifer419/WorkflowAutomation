using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkflowAutomation.Application.Mcp;

namespace WorkflowAutomation.API.Controllers
{
    // MCP endpoint (JSON-RPC over HTTP). Any MCP client (e.g. MCP Inspector, Claude Desktop)
    // can connect to POST /mcp with header "Authorization: Bearer <jwt>".
    // The user only sees/calls the tools allowed for their role.
    [Route("mcp")]
    [ApiController]
    [Authorize]
    public class McpController : ControllerBase
    {
        private readonly IMcpServer _mcp;

        private int CurrentUserId => int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        private string CurrentRole => User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;

        public McpController(IMcpServer mcp)
        {
            _mcp = mcp;
        }

        [HttpPost]
        public async Task<IActionResult> Post([FromBody] JsonElement request)
        {
            var response = await _mcp.HandleAsync(request, new McpUser(CurrentUserId, CurrentRole));
            return response == null ? Accepted() : Ok(response);
        }
    }
}
