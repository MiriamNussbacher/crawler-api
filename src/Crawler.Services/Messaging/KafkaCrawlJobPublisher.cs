using System.Text.Json;
using Confluent.Kafka;
using Crawler.Domain.Messages;
using Microsoft.Extensions.Options;

namespace Crawler.Services.Messaging;

public class KafkaCrawlJobPublisher(
    IProducer<string, string> producer,
    IOptions<KafkaOptions> options) : ICrawlJobPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync(CrawlJobRequested message, CancellationToken cancellationToken)
    {
        var kafkaMessage = new Message<string, string>
        {
            Key = message.JobId.ToString(),
            Value = JsonSerializer.Serialize(message, JsonOptions)
        };

        try
        {
            await producer.ProduceAsync(options.Value.CrawlJobsRequestedTopic, kafkaMessage, cancellationToken);
        }
        catch (KafkaException exception)
        {
            throw new MessagePublishException($"Could not publish crawl job {message.JobId} to Kafka.", exception);
        }
    }
}
