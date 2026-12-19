using Crawler.Domain;
using Crawler.Dtos;
using Crawler.Repositories;
using Microsoft.Extensions.Logging;

namespace Crawler.Services;

public class CrawlJobService(
    ICrawlJobRepository repository,
    TimeProvider timeProvider,
    ILogger<CrawlJobService> logger) : ICrawlJobService
{
    public async Task<CreateCrawlJobResponse> CreateAsync(CreateCrawlJobRequest request, CancellationToken cancellationToken)
    {
        var uri = new Uri(request.Url, UriKind.Absolute);

        var job = new CrawlJob
        {
            JobId = Guid.CreateVersion7(),
            Url = uri.GetLeftPart(UriPartial.Query),
            StartingDomain = uri.Host,
            MaxDepth = request.MaxDepth ?? CreateCrawlJobRequest.DefaultMaxDepth,
            Status = JobStatus.Pending,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };

        await repository.AddAsync(job, cancellationToken);

        logger.LogInformation("Crawl job {JobId} created for {Url} with max depth {MaxDepth}",
            job.JobId, job.Url, job.MaxDepth);

        return new CreateCrawlJobResponse(job.JobId);
    }

    public async Task<CrawlJobResponse?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await repository.GetByJobIdAsync(jobId, cancellationToken);

        return job is null ? null : ToResponse(job);
    }

    private static CrawlJobResponse ToResponse(CrawlJob job) => new(
        job.JobId,
        job.Url,
        job.StartingDomain,
        job.MaxDepth,
        job.Status.ToString(),
        job.PagesCrawled,
        AsUtc(job.CreatedAt),
        AsUtc(job.StartedAt),
        AsUtc(job.CompletedAt),
        job.FailureReason);

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? AsUtc(DateTime? value) => value is null ? null : AsUtc(value.Value);
}
