namespace Crawler.Domain;

public class Page
{
    public long Id { get; set; }

    public long CrawlJobId { get; set; }

    public required string Url { get; set; }

    public byte[] UrlHash { get; set; } = [];

    public int Depth { get; set; }

    public int? TotalOutgoingLinks { get; set; }

    public int? InternalOutgoingLinks { get; set; }

    public decimal? DomainLinkRatio { get; set; }

    public DateTime? CrawledAt { get; set; }
}
