using System.ComponentModel.DataAnnotations;

namespace Crawler.Services.Messaging;

public class KafkaOptions
{
    public const string SectionName = "Kafka";

    [Required]
    public string BootstrapServers { get; init; } = string.Empty;

    [Required]
    public string CrawlJobsRequestedTopic { get; init; } = string.Empty;

    [Range(1000, 60000)]
    public int MessageTimeoutMs { get; init; } = 5000;
}
