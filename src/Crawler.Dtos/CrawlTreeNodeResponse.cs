namespace Crawler.Dtos;

public record CrawlTreeNodeResponse(
    string Url,
    int Depth,
    bool Crawled,
    int? TotalOutgoingLinks,
    int? InternalOutgoingLinks,
    decimal? DomainLinkRatio,
    IReadOnlyList<CrawlTreeNodeResponse> Children);
