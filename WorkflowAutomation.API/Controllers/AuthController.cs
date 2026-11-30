using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("register")]
        public async Task<IActionResult> Register(RegisterRequest request)
        {
            var user = new User
            {
                FirstName = request.FirstName,
                LastName = request.LastName,
                Email = request.Email,
                DeptId = request.DeptId,
                RoleId = request.RoleId
            };

            var userId = await _authService.RegisterAsync(user, request.Password);
            return Ok(new { Message = "User registered successfully", UserId = userId });
        }

        [Authorize]
        [HttpPost("logout")]
        public async Task<IActionResult> Logout([FromServices] TokenBlacklistService blacklist)
        {
            var jti = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti)?.Value;
            var exp = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Exp)?.Value;
            if (jti != null)
            {
                var expires = exp != null ? DateTimeOffset.FromUnixTimeSeconds(long.Parse(exp)).UtcDateTime : DateTime.UtcNow.AddHours(2);
                await blacklist.RevokeAsync(jti, expires);
            }
            return Ok(new { Message = "Logged out successfully" });
        }

        [Authorize]
        [HttpGet("me")]
        public async Task<IActionResult> Me([FromServices] IUserService users)
        {
            var id = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
            var me = await users.GetCurrentAsync(id);
            return me == null ? NotFound() : Ok(me);
        }

        [Authorize]
        [HttpPost("profile-picture")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UploadProfilePicture(IFormFile file, [FromServices] IUserService users, [FromServices] IWebHostEnvironment env)
        {
            var id = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
            await using var stream = file.OpenReadStream();
            var url = await users.UpdateProfilePictureAsync(id, stream, file.FileName, file.ContentType, file.Length, env.WebRootPath);
            return Ok(new { profilePicture = url });
        }

        [Authorize]
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
        {
            var id = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
            await _authService.ChangePasswordAsync(id, request.CurrentPassword, request.NewPassword);
            return Ok(new { message = "Password changed successfully." });
        }

        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginRequest request)
        {
            var token = await _authService.LoginAsync(request.Email, request.Password);
            return Ok(new { Token = token });
        }
    }
}
