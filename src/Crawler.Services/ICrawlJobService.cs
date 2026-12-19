using Crawler.Dtos;

namespace Crawler.Services;

public interface ICrawlJobService
{
    Task<CreateCrawlJobResponse> CreateAsync(CreateCrawlJobRequest request, CancellationToken cancellationToken);

    Task<CrawlJobResponse?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken);
}
