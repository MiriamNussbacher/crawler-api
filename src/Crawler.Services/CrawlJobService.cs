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

    public async Task<CreateCrawlJobResponse> CreateAsync(CreateCrawlJobRequest request)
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

        // Save and publish are not cancelable: a client disconnect could otherwise leave a saved job Pending
        // without a message. The insert is short and Kafka's MessageTimeoutMs bounds the publish.
        await repository.AddAsync(job, CancellationToken.None);

        logger.LogInformation("Crawl job {JobId} created for {Url} with max depth {MaxDepth}",
            job.JobId, job.Url, job.MaxDepth);

        await PublishRequestedAsync(job);

        return new CreateCrawlJobResponse(job.JobId);
    }

    public async Task<CrawlJobResponse?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await repository.GetByJobIdAsync(jobId, cancellationToken);

        return job is null ? null : ToResponse(job);
    }

    public async Task<PagedResponse<CrawlJobResponse>> ListAsync(CrawlJobQuery query, CancellationToken cancellationToken)
    {
        var criteria = new CrawlJobListCriteria(
            Skip: (query.Page - 1) * query.PageSize,
            Take: query.PageSize,
            query.Status,
            UrlContains: query.Url?.Trim(),
            CreatedFrom: ToUtc(query.CreatedFrom),
            CreatedTo: ToUtc(query.CreatedTo),
            query.OrderBy,
            Descending: query.Desc);

        var result = await repository.ListAsync(criteria, cancellationToken);

        return new PagedResponse<CrawlJobResponse>(
            result.Items.Select(ToResponse).ToList(),
            query.Page,
            query.PageSize,
            result.TotalCount);
    }

    public async Task<CrawlJobTreeResponse?> GetTreeAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await repository.GetByJobIdAsync(jobId, cancellationToken);
        if (job is null)
        {
            return null;
        }

        var pages = await repository.GetPagesAsync(job.Id, cancellationToken);
        var edges = await repository.GetEdgesAsync(job.Id, cancellationToken);

        return new CrawlJobTreeResponse(job.JobId, job.Status.ToString(), CrawlTreeBuilder.Build(pages, edges));
    }

    public async Task<CancelCrawlJobResult> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var canceledAt = timeProvider.GetUtcNow().UtcDateTime;

        if (await repository.TryCancelAsync(jobId, canceledAt, cancellationToken))
        {
            logger.LogInformation("Crawl job {JobId} canceled", jobId);
            return CancelCrawlJobResult.Canceled;
        }

        var job = await repository.GetByJobIdAsync(jobId, cancellationToken);
        if (job is null)
        {
            return CancelCrawlJobResult.NotFound;
        }

        logger.LogWarning("Crawl job {JobId} not canceled because it is already {Status}", jobId, job.Status);
        return CancelCrawlJobResult.AlreadyFinished;
    }

    private async Task PublishRequestedAsync(CrawlJob job)
    {
        var message = new CrawlJobRequested(job.JobId, job.Url, job.MaxDepth, job.CreatedAt);

        try
        {
            await publisher.PublishAsync(message, CancellationToken.None);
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

        try
        {
            await repository.UpdateAsync(job, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Crawl job {JobId} could not be marked as {Status} after the publish failure",
                job.JobId, job.Status);
            return;
        }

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

    private static DateTime? ToUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => AsUtc(value.Value)
    };
}
