using Crawler.Domain;

namespace Crawler.Repositories;

public record CrawlJobPage(IReadOnlyList<CrawlJob> Items, int TotalCount);
