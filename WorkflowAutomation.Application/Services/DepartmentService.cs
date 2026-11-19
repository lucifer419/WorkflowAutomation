using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class DepartmentService : IDepartmentService
    {
        private readonly ApplicationDbContext _context;
        private readonly IEventPublisher _events;

        public DepartmentService(ApplicationDbContext context, IEventPublisher events)
        {
            _context = context;
            _events = events;
        }

        public async Task<IEnumerable<Department>> GetAllAsync()
        {
            return await _context.Departments
                .AsNoTracking()
                .ToListAsync();
        }

        public async Task<PagedResult<DepartmentResponseDTO>> SearchAsync(DepartmentFilter filter)
        {
            var query = _context.Departments.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(filter.Search))
                query = query.Where(d => d.Name.Contains(filter.Search));

            var total = await query.CountAsync();
            var items = await query.OrderBy(d => d.Name)
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
                .Select(d => new DepartmentResponseDTO
                {
                    Id = d.Id,
                    Name = d.Name,
                    UserCount = _context.Users.Count(u => u.DeptId == d.Id)
                })
                .ToListAsync();

            return new PagedResult<DepartmentResponseDTO> { Items = items, Page = filter.Page, PageSize = filter.PageSize, TotalCount = total };
        }

        public async Task<DepartmentResponseDTO> CreateAsync(string name, int userId)
        {
            name = name.Trim();
            await EnsureUniqueAsync(name, null);

            var dept = new Department { Name = name };
            _context.Departments.Add(dept);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new DepartmentCreatedEvent(dept.Id, dept.Name, userId));
            return new DepartmentResponseDTO { Id = dept.Id, Name = dept.Name, UserCount = 0 };
        }

        public async Task<DepartmentResponseDTO?> UpdateAsync(int id, string name, int userId)
        {
            var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Id == id);
            if (dept == null) return null;

            name = name.Trim();
            await EnsureUniqueAsync(name, id);

            dept.Name = name;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new DepartmentUpdatedEvent(id, name, userId));
            return new DepartmentResponseDTO
            {
                Id = id,
                Name = name,
                UserCount = await _context.Users.CountAsync(u => u.DeptId == id)
            };
        }

        public async Task<bool> DeleteAsync(int id, int userId)
        {
            var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Id == id);
            if (dept == null) return false;

            if (await _context.Users.AnyAsync(u => u.DeptId == id))
                throw new InvalidOperationException("Cannot delete a department that has users.");

            _context.Departments.Remove(dept);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new DepartmentDeletedEvent(id, dept.Name, userId));
            return true;
        }

        private async Task EnsureUniqueAsync(string name, int? excludeId)
        {
            if (await _context.Departments.AnyAsync(d => d.Name == name && d.Id != excludeId))
                throw new InvalidOperationException("Department name already exists.");
        }
    }
}
