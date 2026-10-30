using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Caching;
using TicketFlow.Infrastructure.Catalog;
using TicketFlow.Infrastructure.Payments;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Realtime;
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
            };
        });
        builder.Services.AddAuthorization(options => options.AddPolicy("Organizer", policy => policy.RequireRole("Organizer")));
        builder.Services.AddPooledDbContextFactory<TicketFlowDbContext>(options => options.UseSqlServer(sql));
        builder.Services.AddScoped<SqlEventCatalog>();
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
        builder.Services.AddSingleton<IPaymentGateway, SimulatedPaymentGateway>();
        builder.Services.AddScoped<BookingService>();
        builder.Services.AddSingleton<SeatRealtimePublisher>();
        return true;
    }
}
