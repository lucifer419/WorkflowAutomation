using AutoMapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class UserService : IUserService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMapper _mapper;
        private readonly PasswordHasher<User> _passwordHasher = new();

        public UserService(ApplicationDbContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        // Admin -> all users; Manager -> direct reports (ManagerId == me).
        public async Task<IEnumerable<GetUserDTO>> GetAllAsync(int userId, string role)
        {
            var query = _context.Users
                .AsNoTracking()
                .Include(u => u.Department)
                .Include(u => u.Role)
                .AsQueryable();

            if (role != "Admin")
            {
                query = query.Where(u => u.ManagerId == userId);
            }

            return _mapper.Map<IEnumerable<GetUserDTO>>(await query.ToListAsync());
        }

        public async Task<PagedResult<GetUserDTO>> SearchAsync(UserFilter filter, int userId, string role)
        {
            var query = _context.Users.AsNoTracking().Include(u => u.Department).Include(u => u.Role).AsQueryable();

            if (role != "Admin") query = query.Where(u => u.ManagerId == userId);
            if (filter.DeptId != null) query = query.Where(u => u.DeptId == filter.DeptId);
            if (!string.IsNullOrWhiteSpace(filter.Search))
                query = query.Where(u => u.FirstName.Contains(filter.Search) || u.LastName.Contains(filter.Search) || u.Email.Contains(filter.Search));

            var total = await query.CountAsync();
            var users = await query.OrderBy(u => u.Id)
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToListAsync();

            return new PagedResult<GetUserDTO>
            {
                Items = _mapper.Map<List<GetUserDTO>>(users), Page = filter.Page, PageSize = filter.PageSize, TotalCount = total
            };
        }

        public async Task<CurrentUserDTO?> GetCurrentAsync(int userId)
        {
            return await _context.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new CurrentUserDTO
                {
                    Id = u.Id, FullName = u.FirstName + " " + u.LastName, Email = u.Email,
                    Role = u.Role.Name, Department = u.Department.Name,
                    ManagerName = _context.Users.Where(m => m.Id == u.ManagerId)
                        .Select(m => m.FirstName + " " + m.LastName).FirstOrDefault(),
                    ProfilePicture = u.ProfilePicture
                }).FirstOrDefaultAsync();
        }

        private static readonly string[] AllowedImageExtensions = { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
        private const long MaxImageBytes = 2 * 1024 * 1024;

        public async Task<string> UpdateProfilePictureAsync(int userId, Stream content, string fileName, string? contentType, long length, string webRootPath)
        {
            if (contentType == null || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only image files are allowed.");

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId)
                ?? throw new UnauthorizedAccessException("User not found.");

            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            if (length == 0)
                throw new InvalidOperationException("File is required.");
            if (!AllowedImageExtensions.Contains(ext))
                throw new InvalidOperationException("Only jpg, jpeg, png, gif and webp images are allowed.");
            if (length > MaxImageBytes)
                throw new InvalidOperationException("Image must be 2 MB or smaller.");

            var uploadDir = Path.Combine(webRootPath, "uploads");
            Directory.CreateDirectory(uploadDir);

            var newName = $"{Guid.NewGuid():N}{ext}";
            await using (var fs = File.Create(Path.Combine(uploadDir, newName)))
                await content.CopyToAsync(fs);

            if (!string.IsNullOrEmpty(user.ProfilePicture))
            {
                var oldPath = Path.Combine(webRootPath, user.ProfilePicture.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(oldPath)) File.Delete(oldPath);
            }

            user.ProfilePicture = $"/uploads/{newName}";
            await _context.SaveChangesAsync();
            return user.ProfilePicture;
        }

        public async Task<GetUserDTO?> GetByIdAsync(int id, int userId, string role)
        {
            var dto = await GetByIdAsync(id);
            if (dto == null || role == "Admin") return dto;

            return dto.ManagerId == userId ? dto : null;
        }

        public async Task<GetUserDTO?> GetByIdAsync(int id)
        {
            var user = await _context.Users
                .AsNoTracking()
                .Include(u => u.Department)
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Id == id);

            return user == null ? null : _mapper.Map<GetUserDTO>(user);
        }

        // If a manager is chosen, the user's department is always the manager's department.
        private async Task<int> ResolveDeptIdAsync(int managerId, int requestedDeptId)
        {
            if (managerId == 0) return requestedDeptId;

            var manager = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == managerId)
                .Select(u => new { u.DeptId })
                .FirstOrDefaultAsync();

            if (manager == null)
                throw new InvalidOperationException("Invalid Manager.");

            return manager.DeptId;
        }

        public async Task<GetUserDTO> CreateAsync(RegisterRequest request)
        {
            if (await _context.Users.AnyAsync(u => u.Email == request.Email))
                throw new InvalidOperationException("Email already registered.");
            var deptId = await ResolveDeptIdAsync(request.ManagerId, request.DeptId);
            if (!await _context.Departments.AnyAsync(d => d.Id == deptId))
                throw new InvalidOperationException("Invalid Department.");
            if (!await _context.Roles.AnyAsync(r => r.Id == request.RoleId))
                throw new InvalidOperationException("Invalid Role.");

            var user = new User
            {
                FirstName = request.FirstName,
                LastName = request.LastName,
                Email = request.Email,
                DeptId = deptId,
                RoleId = request.RoleId,
                ManagerId = request.ManagerId
            };
            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return (await GetByIdAsync(user.Id))!;
        }

        public async Task<GetUserDTO?> UpdateAsync(int id, UpdateUserRequest request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null) return null;

            if (await _context.Users.AnyAsync(u => u.Email == request.Email && u.Id != id))
                throw new InvalidOperationException("Email already registered.");
            var deptId = await ResolveDeptIdAsync(request.ManagerId, request.DeptId);
            if (!await _context.Departments.AnyAsync(d => d.Id == deptId))
                throw new InvalidOperationException("Invalid Department.");
            if (!await _context.Roles.AnyAsync(r => r.Id == request.RoleId))
                throw new InvalidOperationException("Invalid Role.");

            user.FirstName = request.FirstName;
            user.LastName = request.LastName;
            user.Email = request.Email;
            user.DeptId = deptId;
            user.RoleId = request.RoleId;
            user.ManagerId = request.ManagerId;

            if (!string.IsNullOrWhiteSpace(request.Password))
                user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

            await _context.SaveChangesAsync();
            return await GetByIdAsync(id);
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user == null) return false;

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();
            return true;
        }
    }
}
