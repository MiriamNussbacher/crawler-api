namespace Crawler.Dtos;

public record CrawlJobTreeResponse(Guid JobId, string Status, CrawlTreeNodeResponse? Root);
