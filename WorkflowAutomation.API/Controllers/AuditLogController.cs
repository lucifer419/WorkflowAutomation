using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin,Auditor")]
    public class AuditLogController : ControllerBase
    {
        private readonly IAuditLogService _auditLogs;
        public AuditLogController(IAuditLogService auditLogs) => _auditLogs = auditLogs;

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] PageQuery page, string? entityType, int? entityId, int? actorUserId)
            => Ok(await _auditLogs.GetAsync(page, entityType, entityId, actorUserId));
    }
}
