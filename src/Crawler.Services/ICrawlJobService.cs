using Crawler.Dtos;

namespace Crawler.Services;

public interface ICrawlJobService
{
    Task<CreateCrawlJobResponse> CreateAsync(CreateCrawlJobRequest request, CancellationToken cancellationToken);

    Task<CrawlJobResponse?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken);

    Task<PagedResponse<CrawlJobResponse>> ListAsync(CrawlJobQuery query, CancellationToken cancellationToken);

    Task<CrawlJobTreeResponse?> GetTreeAsync(Guid jobId, CancellationToken cancellationToken);

    Task<CancelCrawlJobResult> CancelAsync(Guid jobId, CancellationToken cancellationToken);
}
