using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Organizing;
using TicketFlow.Application.Reporting;
using TicketFlow.Application.Security;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Caching;
using TicketFlow.Infrastructure.Catalog;
using TicketFlow.Infrastructure.Diagnostics;
using TicketFlow.Infrastructure.Payments;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Realtime;
using TicketFlow.Infrastructure.Reporting;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.Api;

internal static class ServiceSetup
{
    public static async Task<bool> AddConfiguredServicesAsync(this WebApplicationBuilder builder)
    {
        var sql = builder.Configuration.GetConnectionString("Sql");
        if (string.IsNullOrEmpty(sql)) return false; // The early walking skeleton exposes only time/liveness until configured.
        var settings = JwtSettings.Create(builder.Configuration["Jwt:SigningKey"] ?? throw new InvalidOperationException("Jwt:SigningKey is required."));
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<JwtTokens>();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = settings.Validation();
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    if (context.HttpContext.Request.Path.StartsWithSegments("/hubs/seats") && context.Request.Query.TryGetValue("access_token", out var token))
                        context.Token = token;
                    return Task.CompletedTask;
                },
                OnTokenValidated = context =>
                {
                    if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var subject) || subject == Guid.Empty)
                        context.Fail("Invalid token subject.");
                    return Task.CompletedTask;
                },
            };
        });
        builder.Services.AddAuthorization(options => options.AddPolicy("Organizer", policy => policy.RequireAuthenticatedUser().AddRequirements(new CurrentOrganizerRequirement())));
        builder.Services.AddSingleton<IAuthorizationHandler, OrganizerAuthorization>();
        builder.Services.AddPooledDbContextFactory<TicketFlowDbContext>(options => options.UseSqlServer(sql));
        builder.Services.AddHealthChecks().AddCheck<SqlReadiness>("sql", tags: ["ready"]);
        builder.Services.AddScoped<SqlEventCatalog>();
        builder.Services.AddScoped<IEventDiscovery, SqlEventDiscovery>();
        builder.Services.AddScoped<IOrganizerStore, SqlOrganizerStore>();
        builder.Services.AddScoped<TicketFlow.Application.Admission.IAdmissionStore, TicketFlow.Infrastructure.Admission.SqlAdmissionStore>();
        builder.Services.AddScoped<TicketFlow.Application.Venues.IVenueManagement, TicketFlow.Infrastructure.Venues.SqlVenueManagement>();
        builder.Services.AddScoped<IReportStore, SqlReportStore>();
        builder.Services.AddScoped<TicketFlow.Application.Experience.IExperienceStore, TicketFlow.Infrastructure.Experience.SqlExperienceStore>();
        builder.Services.AddSingleton<TicketPdfRenderer>();
        builder.Services.AddSingleton<IAuthorizationHandler, OwnEventAuthorization>();
        builder.Services.AddSingleton(new PasswordHasher<UserRecord>(Options.Create(new PasswordHasherOptions { IterationCount = 220_000 })));
        builder.Services.AddSingleton<IIdentityStore, SqlIdentityStore>();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                await Results.Problem(statusCode: 429, title: "Too many attempts. Wait a minute before trying again.").ExecuteAsync(context.HttpContext);
            };
            options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy("booking", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        var signalR = builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 4096);
        var redisString = builder.Configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisString))
        {
            var options = ConfigurationOptions.Parse(redisString);
            options.AbortOnConnectFail = false;
            options.AsyncTimeout = 1000;
            var redis = await ConnectionMultiplexer.ConnectAsync(options);
            builder.Services.AddSingleton<IConnectionMultiplexer>(_ => redis);
            builder.Services.AddSingleton<RedisReadCache>();
            builder.Services.AddSingleton<RedisSeatLeases>();
            builder.Services.AddScoped<IEventCatalog>(services => new CachedEventCatalog(services.GetRequiredService<SqlEventCatalog>(), services.GetRequiredService<RedisReadCache>()));
            signalR.AddStackExchangeRedis(redisString, options => options.Configuration.ChannelPrefix = RedisChannel.Literal("ticketflow:signalr"));
        }
        else builder.Services.AddScoped<IEventCatalog>(services => services.GetRequiredService<SqlEventCatalog>());
        var mode = Enum.TryParse<ReservationMode>(builder.Configuration["Booking:Strategy"] ?? "Pessimistic", true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed : throw new InvalidOperationException("Unknown Booking:Strategy.");
        builder.Services.AddScoped<IBookingStore>(services => new SqlBookingStore(services.GetRequiredService<IDbContextFactory<TicketFlowDbContext>>(),
            services.GetRequiredService<TimeProvider>(), mode, services.GetService<RedisSeatLeases>()));
        var failureProbability = builder.Configuration.GetValue("Payments:FailureProbability", 0.15);
        builder.Services.AddSingleton<IPaymentGateway>(_ => new ResilientPaymentGateway(new UnstablePaymentSimulator(failureProbability)));
        builder.Services.AddScoped<BookingService>();
        builder.Services.AddScoped<TicketFlow.Application.Cancellations.ICancellationStore, TicketFlow.Infrastructure.Cancellations.SqlCancellationStore>();
        builder.Services.AddScoped<TicketFlow.Application.Cancellations.IEventCancellationStore, TicketFlow.Infrastructure.Cancellations.SqlEventCancellationStore>();
        builder.Services.AddScoped<TicketFlow.Infrastructure.Cancellations.RefundProcessor>();
        builder.Services.AddSingleton<SeatRealtimePublisher>();
        return true;
    }
}
