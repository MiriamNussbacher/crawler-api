using System.Text.Json.Serialization;
using Confluent.Kafka;
using Crawler.Api;
using Crawler.Api.HealthChecks;
using Crawler.Repositories;
using Crawler.Services;
using Crawler.Services.Messaging;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Logs startup failures (before the DI logger exists) to the configured sinks; replaced by AddSerilog once the host builds.
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .CreateBootstrapLogger();

try
{
    builder.Services.AddSerilog((services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services));

    var connectionString = builder.Configuration.GetConnectionString("CrawlerDb");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("Connection string 'CrawlerDb' is not configured.");
    }

    builder.Services.AddDbContext<CrawlerDbContext>(options => options.UseSqlServer(connectionString));

    builder.Services.AddOptions<KafkaOptions>()
        .Bind(builder.Configuration.GetSection(KafkaOptions.SectionName))
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services.AddSingleton<IProducer<string, string>>(services =>
    {
        var kafkaOptions = services.GetRequiredService<IOptions<KafkaOptions>>().Value;
        var logger = services.GetRequiredService<ILogger<KafkaCrawlJobPublisher>>();
        var clientLogger = services.GetRequiredService<ILoggerFactory>().CreateLogger(KafkaClientLogging.ClientLogCategory);

        return new ProducerBuilder<string, string>(new ProducerConfig
            {
                BootstrapServers = kafkaOptions.BootstrapServers,
                Acks = Acks.All,
                EnableIdempotence = true,
                MessageTimeoutMs = kafkaOptions.MessageTimeoutMs
            })
            .SetErrorHandler((_, error) => KafkaClientLogging.LogError(logger, error))
            .SetLogHandler((_, message) => KafkaClientLogging.LogMessage(clientLogger, message))
            .Build();
    });

    builder.Services.AddSingleton<IAdminClient>(services =>
    {
        var kafkaOptions = services.GetRequiredService<IOptions<KafkaOptions>>().Value;
        var logger = services.GetRequiredService<ILogger<KafkaHealthCheck>>();
        var clientLogger = services.GetRequiredService<ILoggerFactory>().CreateLogger(KafkaClientLogging.ClientLogCategory);

        return new AdminClientBuilder(new AdminClientConfig { BootstrapServers = kafkaOptions.BootstrapServers })
            .SetErrorHandler((_, error) => KafkaClientLogging.LogError(logger, error))
            .SetLogHandler((_, message) => KafkaClientLogging.LogMessage(clientLogger, message))
            .Build();
    });

    builder.Services.AddOptions<CorsSettings>()
        .Bind(builder.Configuration.GetSection(CorsSettings.SectionName));

    builder.Services.AddCors();
    builder.Services.AddOptions<CorsOptions>()
        .Configure<IOptions<CorsSettings>>((cors, settings) => cors.AddDefaultPolicy(policy => policy
            .WithOrigins(settings.Value.AllowedOrigins)
            .WithMethods(HttpMethods.Get, HttpMethods.Post, "QUERY")
            .WithHeaders(HeaderNames.ContentType)
            .WithExposedHeaders(HeaderNames.Location)));

    builder.Services.AddHealthChecks()
        .AddDbContextCheck<CrawlerDbContext>("database")
        .AddCheck<KafkaHealthCheck>("kafka");

    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<ICrawlJobPublisher, KafkaCrawlJobPublisher>();
    builder.Services.AddScoped<ICrawlJobRepository, CrawlJobRepository>();
    builder.Services.AddScoped<ICrawlJobService, CrawlJobService>();

    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    builder.Services.AddControllers(options => options.SuppressAsyncSuffixInActionNames = false)
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        });
    builder.Services.AddOpenApi();

    var app = builder.Build();

    app.UseSerilogRequestLogging();
    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseCors();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Crawler API v1"));
    }

    app.UseHttpsRedirection();

    app.MapControllers();
    app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthCheckResponseWriter.WriteAsync });

    app.Run();
    return 0;
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "Crawler API stopped because of a startup or host failure");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}
