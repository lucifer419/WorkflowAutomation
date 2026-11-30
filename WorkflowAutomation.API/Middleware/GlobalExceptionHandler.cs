using Microsoft.AspNetCore.Diagnostics;

namespace WorkflowAutomation.API.Middleware
{
    // Only job: log unexpected errors and turn exceptions into responses.
    //  InvalidOperationException   -> 400 (business rule, not logged)
    //  UnauthorizedAccessException -> 401 (not logged; failed logins are covered by UserLoginFailedEvent)
    //  anything else               -> 500, logged as Error with stack trace
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

        public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
        {
            var (status, message) = exception switch
            {
                InvalidOperationException => (StatusCodes.Status400BadRequest, exception.Message),
                UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, exception.Message),
                _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
            };

            if (status == StatusCodes.Status500InternalServerError)
                _logger.LogError(exception, "Unhandled exception on {Method} {Path}",
                    context.Request.Method, context.Request.Path);

            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new { message }, ct);
            return true;
        }
    }
}
