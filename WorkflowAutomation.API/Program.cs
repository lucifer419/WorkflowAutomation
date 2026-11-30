
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using System.Security.Claims;
using System.Text;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Events.Handlers;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.Mappings;
using WorkflowAutomation.Infrastructure.Data;
using WorkflowAutomation.Infrastructure.Rag;
using Npgsql;

namespace WorkflowAutomation.API
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Serilog: console + Seq (events/logs searchable at the Seq URL)
            builder.Host.UseSerilog((ctx, lc) => lc
                .ReadFrom.Configuration(ctx.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "WorkflowAutomation")
                .WriteTo.Console()
                .WriteTo.Seq(ctx.Configuration["Serilog:Seq:ServerUrl"] ?? "http://localhost:5341"));

            // Add services to the container.

            builder.Services.AddControllers();
            builder.Services.AddExceptionHandler<WorkflowAutomation.API.Middleware.GlobalExceptionHandler>();
            builder.Services.AddProblemDetails();
            // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();
            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
            builder.Services.AddScoped<IPurchaseRequestService, PurchaseRequestService>();
            builder.Services.AddScoped<IAuthService, AuthService>();
            builder.Services.AddScoped<IDepartmentService, DepartmentService>();
            builder.Services.AddScoped<IUserService, UserService>();
            builder.Services.AddScoped<IAttendanceService, AttendanceService>();
            builder.Services.AddSingleton(TimeProvider.System);

            // RAG (company policies): Ollama + PostgreSQL/pgvector.
            var rag = builder.Configuration.GetSection("Rag").Get<RagOptions>() ?? new RagOptions();
            rag.StoragePath = Path.Combine(builder.Environment.ContentRootPath, rag.StoragePath);
            builder.Services.AddSingleton(rag);
            builder.Services.AddHttpClient<IOllamaClient, OllamaClient>(c =>
            {
                c.BaseAddress = new Uri(rag.OllamaUrl.TrimEnd('/') + "/");
                c.Timeout = TimeSpan.FromMinutes(5);
            });
            builder.Services.AddSingleton(NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("VectorDb")!));
            builder.Services.AddSingleton<IPolicyVectorStore, PgPolicyVectorStore>();
            builder.Services.AddScoped<IPolicyService, PolicyService>();
            builder.Services.AddScoped<JwtService>();
            builder.Services.AddScoped<TokenBlacklistService>();
            builder.Services.AddScoped<IRoleService, RoleService>();
            builder.Services.AddScoped<IEventPublisher, InMemoryEventPublisher>();
            builder.Services.AddScoped<IAuditLogService, AuditLogService>();
            builder.Services.AddScoped(typeof(IEventHandler<>), typeof(DbAuditHandler<>));
            builder.Services.AddScoped<IEventHandler<PurchaseRequestCancelledEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<DepartmentCreatedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<DepartmentUpdatedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<DepartmentDeletedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<AuditLogHandler>();
            builder.Services.AddScoped<IEventHandler<PurchaseRequestCreatedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<PurchaseRequestUpdatedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<PurchaseRequestDeletedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<PurchaseRequestStatusChangedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<UserLoggedInEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddScoped<IEventHandler<UserLoginFailedEvent>>(sp => sp.GetRequiredService<AuditLogHandler>());
            builder.Services.AddAutoMapper(cfg => { }, typeof(Mapping));
            var jwt = builder.Configuration.GetSection("Jwt");
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = jwt["Issuer"],
                        ValidAudience = jwt["Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!)),
                        RoleClaimType = ClaimTypes.Role
                    };
                    options.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = async ctx =>
                        {
                            var blacklist = ctx.HttpContext.RequestServices.GetRequiredService<TokenBlacklistService>();
                            var jti = ctx.Principal?.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti)?.Value;
                            if (jti != null && await blacklist.IsRevokedAsync(jti))
                                ctx.Fail("Token has been revoked.");
                        }
                    };
                });
            builder.Services.AddAuthorization(options =>
                options.AddPolicy("NonAdmin", p => p.RequireAuthenticatedUser().RequireAssertion(c => !c.User.IsInRole("Admin"))));
            builder.Services.AddCors(options =>
            {
                options.AddPolicy("AngularUI", policy =>
                {
                    policy.WithOrigins("http://localhost:4200")
                          .AllowAnyHeader()
                          .AllowAnyMethod();
                });
            });

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseExceptionHandler();
            app.UseHttpsRedirection();
            app.UseStaticFiles();

            app.UseCors("AngularUI");
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            app.Run();
        }
    }
}
