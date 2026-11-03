using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Context;
using TicketFlow.Api;
using TicketFlow.Application;
using TicketFlow.Infrastructure.Diagnostics;
using TicketFlow.Infrastructure.Realtime;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["bootstrap-admin"] is { } bootstrapEmail)
{
    await DatabaseSetup.BootstrapAdministratorAsync(builder.Configuration, bootstrapEmail);
    return;
}
if (args.Contains("--install-pdf-browser", StringComparer.Ordinal))
{
    Environment.ExitCode = Microsoft.Playwright.Program.Main(["install", "--with-deps", "chromium", "--only-shell"]);
    return;
}
if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try { Environment.ExitCode = (await client.GetAsync("http://127.0.0.1:8080/health/ready")).IsSuccessStatusCode ? 0 : 1; }
    catch (HttpRequestException) { Environment.ExitCode = 1; }
    catch (TaskCanceledException) { Environment.ExitCode = 1; }
    return;
}
if (args.Contains("--migrate", StringComparer.Ordinal))
{
    await DatabaseSetup.RunAsync(builder.Configuration);
    return;
}
builder.Services.AddTicketFlowTelemetry(builder.Configuration, "ticketflow-api");
builder.Services.AddProblemDetails();
builder.Services.AddTicketFlowOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);
var configured = await builder.AddConfiguredServicesAsync();
var app = builder.Build();
if (builder.Configuration["Proxy:Address"] is { } proxyAddress)
{
    var forwarding = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1,
    };
    forwarding.KnownProxies.Add(System.Net.IPAddress.Parse(proxyAddress));
    app.UseForwardedHeaders(forwarding);
}
app.Use(async (context, next) =>
{
    var proposed = context.Request.Headers["X-Correlation-ID"].ToString();
    var correlation = proposed.Length is > 0 and <= 64 && proposed.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
        ? proposed : Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
    context.Response.Headers["X-Correlation-ID"] = correlation;
    using (LogContext.PushProperty("CorrelationId", correlation)) await next(context);
});
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (configured)
{
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();
    app.MapHub<SeatHub>("/hubs/seats", options => options.CloseOnAuthenticationExpiration = true);
    app.MapTicketFlow();
}
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.WithTitle("TicketFlow API v1")
        .AddPreferredSecuritySchemes("Bearer").DisableDefaultFonts());
}
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
if (configured)
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
        {
            Status = report.Status.ToString(),
            Dependencies = report.Entries.Select(entry => new { Name = entry.Key, Status = entry.Value.Status.ToString() }),
        }, context.RequestAborted),
    });
else app.MapGet("/health/ready", () => Results.Problem(statusCode: 503, title: "Configure SQL and JWT settings before serving booking traffic."));
app.MapGet("/api/v1/system/time", (TimeProvider clock) =>
    TypedResults.Ok(new ServerTime(clock.GetUtcNow())))
    .WithName("GetServerTime")
    .WithSummary("Returns authoritative UTC time for booking countdown synchronization.");
app.Run();

public partial class Program;
