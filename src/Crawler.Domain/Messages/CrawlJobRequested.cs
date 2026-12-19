namespace Crawler.Domain.Messages;

public record CrawlJobRequested(Guid JobId, string Url, int MaxDepth, DateTime RequestedAt);
