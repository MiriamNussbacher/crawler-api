using Crawler.Domain;

namespace Crawler.Repositories;

public record CrawlJobListCriteria(
    int Skip,
    int Take,
    JobStatus? Status,
    string? UrlContains,
    DateTime? CreatedFrom,
    DateTime? CreatedTo,
    CrawlJobSortField OrderBy,
    bool Descending);
