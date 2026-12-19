using Crawler.Domain;

namespace Crawler.Repositories;

public interface ICrawlJobRepository
{
    Task AddAsync(CrawlJob job, CancellationToken cancellationToken);

    Task UpdateAsync(CrawlJob job, CancellationToken cancellationToken);

    Task<CrawlJob?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken);

    Task<CrawlJobPage> ListAsync(CrawlJobListCriteria criteria, CancellationToken cancellationToken);

    Task<bool> TryCancelAsync(Guid jobId, DateTime canceledAt, CancellationToken cancellationToken);

    Task<IReadOnlyList<Page>> GetPagesAsync(long crawlJobId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Edge>> GetEdgesAsync(long crawlJobId, CancellationToken cancellationToken);
}
