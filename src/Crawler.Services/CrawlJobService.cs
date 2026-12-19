using Crawler.Domain;
using Crawler.Domain.Messages;
using Crawler.Dtos;
using Crawler.Repositories;
using Crawler.Services.Messaging;
using Microsoft.Extensions.Logging;

namespace Crawler.Services;

public class CrawlJobService(
    ICrawlJobRepository repository,
    ICrawlJobPublisher publisher,
    TimeProvider timeProvider,
    ILogger<CrawlJobService> logger) : ICrawlJobService
{
    public const string EnqueueFailedReason = "Failed to enqueue the crawl job.";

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

        await PublishRequestedAsync(job, cancellationToken);

        return new CreateCrawlJobResponse(job.JobId);
    }

    public async Task<CrawlJobResponse?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await repository.GetByJobIdAsync(jobId, cancellationToken);

        return job is null ? null : ToResponse(job);
    }

    private async Task PublishRequestedAsync(CrawlJob job, CancellationToken cancellationToken)
    {
        var message = new CrawlJobRequested(job.JobId, job.Url, job.MaxDepth, job.CreatedAt);

        try
        {
            await publisher.PublishAsync(message, cancellationToken);
        }
        catch (MessagePublishException)
        {
            await MarkEnqueueFailedAsync(job);
            throw;
        }

        logger.LogInformation("Crawl job {JobId} published for processing", job.JobId);
    }

    private async Task MarkEnqueueFailedAsync(CrawlJob job)
    {
        job.Status = JobStatus.Failed;
        job.FailureReason = EnqueueFailedReason;
        job.CompletedAt = timeProvider.GetUtcNow().UtcDateTime;

        await repository.UpdateAsync(job, CancellationToken.None);

        logger.LogWarning("Crawl job {JobId} marked as {Status}: {FailureReason}",
            job.JobId, job.Status, job.FailureReason);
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
