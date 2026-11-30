using Griffin.HealthCheck;
using Griffin.OpenTelemetryCollector;
using Griffin.Wolverine;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Wolverine;

namespace ServiceDefaults;

public static class Extensions
{
    public static IHostApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder)
    {
        builder.Services.AddCustomHealthCheck();
        builder.AddCustomObservability();
        builder.AddAspireOtlpExporter();
        builder.KeepInternalCommandsLocal();
        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler(options =>
            {
                var timeSpan = TimeSpan.FromMinutes(1);
                options.CircuitBreaker.SamplingDuration = timeSpan * 2;
                options.TotalRequestTimeout.Timeout = timeSpan * 3;
                options.Retry.MaxRetryAttempts = 3;
            });

            // Turn on service discovery by default
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static WebApplication UseServiceDefaults(this WebApplication app)
    {
        app.UseCustomHealthCheck();
        app.UseCustomObservability();

        // Flush the last spans and logs before the process exits.
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            app.Services.GetService<TracerProvider>()?.Dispose();
            app.Services.GetService<LoggerProvider>()?.Dispose();
        });

        return app;
    }

    // Each service sends its internal commands (the steps that copy its writes into its Mongo read model) as Griffin's one
    // DurableInternalCommand type. Wolverine's conventional RabbitMQ routing also sent every one of them to a queue that all
    // four services consume: another service picked it up and failed on it, or the owner ran it a second time (Passenger
    // then stored a passenger twice and could no longer read it). An explicit route takes the type out of the
    // conventions: each service's own durable local queue, under the name the conventions gave it.
    private static void KeepInternalCommandsLocal(this WebApplicationBuilder builder)
    {
        builder.Services.ConfigureWolverine(options =>
            options.PublishMessage<DurableInternalCommand>().ToLocalQueue("griffin.wolverine.durableinternalcommand"));
    }

    // Aspire and the functional tests say where telemetry goes through OTEL_* (endpoint, protocol, service name). Griffin's
    // own exporters set a fixed endpoint and gRPC in code, which neither reaches: the tests' receiver takes only
    // http/protobuf. Named exporters read OTEL_*, and leave Griffin's alone.
    private static void AddAspireOtlpExporter(this WebApplicationBuilder builder)
    {
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing
            .AddSource("Wolverine") // messages sent, received and handled
            .AddSource("eventstoredb")); // EventStore.Client's own ActivitySource

        if (string.IsNullOrEmpty(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            return;
        }

        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddOtlpExporter("aspire", _ => { }));
        builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddOtlpExporter("aspire", _ => { }));
        // Its own HttpClient: one from IHttpClientFactory needs ILoggerFactory, which waits for this logger provider.
        builder.Services.ConfigureOpenTelemetryLoggerProvider(logging =>
            logging.AddOtlpExporter("aspire", options => options.HttpClientFactory = () => new HttpClient()));
    }
}
