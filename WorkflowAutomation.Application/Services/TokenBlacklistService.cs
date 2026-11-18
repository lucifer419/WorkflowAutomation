using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    // Revoked JWTs (by jti) stored in the RevokedTokens table until they expire.
    public class TokenBlacklistService
    {
        private readonly ApplicationDbContext _context;

        public TokenBlacklistService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task RevokeAsync(string jti, DateTime expiresUtc)
        {
            // Purge entries whose tokens have expired anyway.
            await _context.RevokedTokens
                .Where(t => t.ExpiresAt < DateTime.UtcNow)
                .ExecuteDeleteAsync();

            if (await _context.RevokedTokens.AnyAsync(t => t.Jti == jti)) return;

            _context.RevokedTokens.Add(new RevokedToken { Jti = jti, ExpiresAt = expiresUtc });
            await _context.SaveChangesAsync();
        }

        public Task<bool> IsRevokedAsync(string jti) =>
            _context.RevokedTokens.AsNoTracking().AnyAsync(t => t.Jti == jti);
    }
}
