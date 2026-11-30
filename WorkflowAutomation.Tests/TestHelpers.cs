using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Domain.Mappings;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Tests
{
    public class FakeEventPublisher : IEventPublisher
    {
        public List<IDomainEvent> Published { get; } = new();
        public Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
            where TEvent : IDomainEvent
        {
            Published.Add(domainEvent);
            return Task.CompletedTask;
        }
    }

    public static class TestHelpers
    {
        public static ApplicationDbContext NewContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            var ctx = new ApplicationDbContext(options);
            ctx.Departments.Add(new Department { Id = 1, Name = "IT" });
            ctx.Roles.AddRange(new Role { Id = 1, Name = "Admin" }, new Role { Id = 2, Name = "Manager" }, new Role { Id = 3, Name = "Employee" });
            ctx.SaveChanges();
            return ctx;
        }

        public static IMapper NewMapper() =>
            new MapperConfiguration(c => c.AddProfile<Mapping>(), NullLoggerFactory.Instance).CreateMapper();

        public static User AddUser(ApplicationDbContext ctx, int id, int roleId, int managerId = 0)
        {
            var u = new User { Id = id, FirstName = "U" + id, LastName = "Test", Email = $"u{id}@t.com", DeptId = 1, RoleId = roleId, ManagerId = managerId };
            ctx.Users.Add(u);
            ctx.SaveChanges();
            return u;
        }
    }
}
