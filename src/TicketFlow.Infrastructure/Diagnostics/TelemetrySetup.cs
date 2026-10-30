using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Json;

namespace TicketFlow.Infrastructure.Diagnostics;

public static class TelemetrySetup
{
    public static IServiceCollection AddTicketFlowTelemetry(this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        services.AddSerilog((_, logger) => logger.MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext().Enrich.WithProperty("Service", serviceName)
            .WriteTo.Console(new JsonFormatter(renderMessage: true)));
        var export = !string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        services.AddOpenTelemetry().ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing.AddSource("TicketFlow.Messaging", "TicketFlow.Payments", "TicketFlow.Booking")
                    .AddAspNetCoreInstrumentation(options => options.Filter = context =>
                        !context.Request.Path.StartsWithSegments("/hubs") && !context.Request.Path.StartsWithSegments("/health"))
                    .AddHttpClientInstrumentation();
                if (export) tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics.AddMeter("TicketFlow").AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (export) metrics.AddOtlpExporter();
            });
        return services;
    }
}
