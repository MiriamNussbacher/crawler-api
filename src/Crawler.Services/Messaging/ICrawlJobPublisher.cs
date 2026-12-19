using Crawler.Domain.Messages;

namespace Crawler.Services.Messaging;

public interface ICrawlJobPublisher
{
    Task PublishAsync(CrawlJobRequested message, CancellationToken cancellationToken);
}
