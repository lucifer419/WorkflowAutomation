using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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
        public AuthService(ApplicationDbContext context, JwtService jwtService)
        {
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

            return user.Id;
        }

        public async Task<string> LoginAsync(string email, string password)
        {
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == email);

            if (user == null)
                throw new InvalidOperationException("Invalid email or password.");

            var result = _passwordHasher.VerifyHashedPassword(
                user, user.PasswordHash, password);

            if (result == PasswordVerificationResult.Failed)
                throw new InvalidOperationException("Invalid email or password.");

            return _jwtService.GenerateToken(user);
        }
    }
}
