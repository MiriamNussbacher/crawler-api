using Crawler.Domain;

namespace Crawler.Repositories;

public interface ICrawlJobRepository
{
    Task AddAsync(CrawlJob job, CancellationToken cancellationToken);

    Task UpdateAsync(CrawlJob job, CancellationToken cancellationToken);

    Task<CrawlJob?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken);
}
