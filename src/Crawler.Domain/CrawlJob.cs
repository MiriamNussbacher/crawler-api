namespace Crawler.Domain;

public class CrawlJob
{
    public long Id { get; set; }

    public Guid JobId { get; set; }

    public required string Url { get; set; }

    public required string StartingDomain { get; set; }

    public int MaxDepth { get; set; }

    public JobStatus Status { get; set; }

    public int PagesCrawled { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? FailureReason { get; set; }
}
