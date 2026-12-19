namespace Crawler.Dtos;

public record CrawlJobResponse(
    Guid JobId,
    string Url,
    string StartingDomain,
    int MaxDepth,
    string Status,
    int PagesCrawled,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    string? FailureReason);
