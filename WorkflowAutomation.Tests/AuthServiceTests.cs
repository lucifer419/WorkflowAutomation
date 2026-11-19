using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Tests
{
    public class AuthServiceTests
    {
        private static (AuthService svc, FakeEventPublisher events, Infrastructure.Data.ApplicationDbContext ctx) Create()
        {
            var ctx = TestHelpers.NewContext();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "unit-test-key-unit-test-key-unit-test-key-123456",
                ["Jwt:Issuer"] = "test",
                ["Jwt:Audience"] = "test"
            }).Build();
            var events = new FakeEventPublisher();
            return (new AuthService(ctx, new JwtService(config), events, NullLogger<AuthService>.Instance), events, ctx);
        }

        private static User NewUser(string email = "a@t.com") =>
            new() { FirstName = "A", LastName = "B", Email = email, DeptId = 1, RoleId = 3 };

        [Fact]
        public async Task Register_DuplicateEmail_Throws()
        {
            var (svc, _, _) = Create();
            await svc.RegisterAsync(NewUser(), "Pass@123");
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RegisterAsync(NewUser(), "Pass@123"));
        }

        [Fact]
        public async Task Register_InvalidDepartment_Throws()
        {
            var (svc, _, _) = Create();
            var user = NewUser();
            user.DeptId = 99;
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RegisterAsync(user, "Pass@123"));
        }

        [Fact]
        public async Task Login_ValidCredentials_ReturnsTokenAndPublishesEvent()
        {
            var (svc, events, _) = Create();
            await svc.RegisterAsync(NewUser(), "Pass@123");

            var token = await svc.LoginAsync("a@t.com", "Pass@123");

            Assert.False(string.IsNullOrEmpty(token));
            Assert.Contains(events.Published, e => e is UserLoggedInEvent);
        }

        [Fact]
        public async Task Login_WrongPassword_ThrowsUnauthorizedAndPublishesFailedEvent()
        {
            var (svc, events, _) = Create();
            await svc.RegisterAsync(NewUser(), "Pass@123");

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => svc.LoginAsync("a@t.com", "wrong"));
            Assert.Contains(events.Published, e => e is UserLoginFailedEvent);
        }

        [Fact]
        public async Task Login_UnknownEmail_ThrowsUnauthorized()
        {
            var (svc, _, _) = Create();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => svc.LoginAsync("nobody@t.com", "x"));
        }
    }
}
