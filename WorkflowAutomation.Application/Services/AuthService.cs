using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WorkflowAutomation.Application.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class AuthService : IAuthService
    {
        private readonly ApplicationDbContext _context;
        private readonly PasswordHasher<User> _passwordHasher;
        private readonly JwtService _jwtService;
        private readonly IEventPublisher _events;
        private readonly ILogger<AuthService> _logger;
        public AuthService(ApplicationDbContext context, JwtService jwtService,
            IEventPublisher events, ILogger<AuthService> logger)
        {
            _events = events;
            _logger = logger;
            _context = context;
            _passwordHasher = new PasswordHasher<User>();
            _jwtService = jwtService;
        }

        public async Task<int> RegisterAsync(User user, string password)
        {
            var existingUser = await _context.Users.AnyAsync(u => u.Email == user.Email);

            if (existingUser)
            {
                throw new InvalidOperationException("Email already registered.");
            }

            user.PasswordHash = _passwordHasher.HashPassword(user, password);

            _context.Users.Add(user);
            if (!await _context.Departments.AnyAsync(d => d.Id == user.DeptId))
                throw new InvalidOperationException("Invalid Department.");

            if (!await _context.Roles.AnyAsync(r => r.Id == user.RoleId))
                throw new InvalidOperationException("Invalid Role.");
            await _context.SaveChangesAsync();
            _logger.LogInformation("User {UserId} registered", user.Id);

            return user.Id;
        }

        public async Task<string> LoginAsync(string email, string password)
        {
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == email);

            if (user == null)
            {
                await _events.PublishAsync(new UserLoginFailedEvent(email));
                throw new UnauthorizedAccessException("Invalid email or password.");
            }

            var result = _passwordHasher.VerifyHashedPassword(
                user, user.PasswordHash, password);

            if (result == PasswordVerificationResult.Failed)
            {
                await _events.PublishAsync(new UserLoginFailedEvent(email));
                throw new UnauthorizedAccessException("Invalid email or password.");
            }

            await _events.PublishAsync(new UserLoggedInEvent(user.Id, user.Email));
            return _jwtService.GenerateToken(user);
        }

        public async Task ChangePasswordAsync(int userId, string currentPassword, string newPassword)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId)
                ?? throw new UnauthorizedAccessException("User not found.");

            if (string.IsNullOrWhiteSpace(newPassword))
                throw new InvalidOperationException("New password is required.");

            if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
                throw new InvalidOperationException("Current password is incorrect.");

            user.PasswordHash = _passwordHasher.HashPassword(user, newPassword);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new UserPasswordChangedEvent(user.Id));
        }
    }
}
