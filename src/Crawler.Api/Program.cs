using System.Text.Json.Serialization;
using Confluent.Kafka;
using Crawler.Api;
using Crawler.Api.HealthChecks;
using Crawler.Repositories;
using Crawler.Services;
using Crawler.Services.Messaging;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services));

var connectionString = builder.Configuration.GetConnectionString("CrawlerDb")
    ?? throw new InvalidOperationException("Connection string 'CrawlerDb' is not configured.");

builder.Services.AddDbContext<CrawlerDbContext>(options => options.UseSqlServer(connectionString));

builder.Services.AddOptions<KafkaOptions>()
    .Bind(builder.Configuration.GetSection(KafkaOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton<IProducer<string, string>>(services =>
{
    var kafkaOptions = services.GetRequiredService<IOptions<KafkaOptions>>().Value;

    return new ProducerBuilder<string, string>(new ProducerConfig
    {
        BootstrapServers = kafkaOptions.BootstrapServers,
        Acks = Acks.All,
        EnableIdempotence = true,
        MessageTimeoutMs = kafkaOptions.MessageTimeoutMs
    }).Build();
});

builder.Services.AddSingleton<IAdminClient>(services =>
{
    var kafkaOptions = services.GetRequiredService<IOptions<KafkaOptions>>().Value;

    return new AdminClientBuilder(new AdminClientConfig { BootstrapServers = kafkaOptions.BootstrapServers }).Build();
});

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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Crawler API v1"));
}

app.UseHttpsRedirection();

app.MapControllers();
app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = HealthCheckResponseWriter.WriteAsync });

app.Run();
