using Crawler.Domain;
using Crawler.Domain.Messages;
using Crawler.Dtos;
using Crawler.Repositories;
using Crawler.Services;
using Crawler.Services.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Crawler.Tests.Services;

public class CrawlJobServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 30, 0, TimeSpan.Zero);

    private readonly Mock<ICrawlJobRepository> _repository = new();
    private readonly Mock<ICrawlJobPublisher> _publisher = new();
    private readonly CrawlJobService _service;
    private CrawlJob? _savedJob;

    public CrawlJobServiceTests()
    {
        var timeProvider = new Mock<TimeProvider>();
        timeProvider.Setup(provider => provider.GetUtcNow()).Returns(Now);

        _repository
            .Setup(repository => repository.AddAsync(It.IsAny<CrawlJob>(), It.IsAny<CancellationToken>()))
            .Callback<CrawlJob, CancellationToken>((job, _) => _savedJob = job)
            .Returns(Task.CompletedTask);

        _service = new CrawlJobService(
            _repository.Object,
            _publisher.Object,
            timeProvider.Object,
            NullLogger<CrawlJobService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_PublishesCrawlJobRequested()
    {
        var request = new CreateCrawlJobRequest("https://example.com/docs#intro", 4);

        var response = await _service.CreateAsync(request, TestContext.Current.CancellationToken);

        _publisher.Verify(publisher => publisher.PublishAsync(
            new CrawlJobRequested(response.JobId, "https://example.com/docs", 4, Now.UtcDateTime),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_PublishFails_MarksJobFailedAndRethrows()
    {
        _publisher
            .Setup(publisher => publisher.PublishAsync(It.IsAny<CrawlJobRequested>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MessagePublishException("Kafka is down.", new InvalidOperationException()));
        var request = new CreateCrawlJobRequest("https://example.com");

        await Assert.ThrowsAsync<MessagePublishException>(
            () => _service.CreateAsync(request, TestContext.Current.CancellationToken));

        Assert.NotNull(_savedJob);
        Assert.Equal(JobStatus.Failed, _savedJob.Status);
        Assert.Equal(CrawlJobService.EnqueueFailedReason, _savedJob.FailureReason);
        Assert.Equal(Now.UtcDateTime, _savedJob.CompletedAt);
        _repository.Verify(repository => repository.UpdateAsync(_savedJob, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_SavesPendingJob()
    {
        var request = new CreateCrawlJobRequest("https://example.com", 3);

        var response = await _service.CreateAsync(request, TestContext.Current.CancellationToken);

        Assert.NotNull(_savedJob);
        Assert.Equal(JobStatus.Pending, _savedJob.Status);
        Assert.Equal(3, _savedJob.MaxDepth);
        Assert.Equal(Now.UtcDateTime, _savedJob.CreatedAt);
        Assert.NotEqual(Guid.Empty, _savedJob.JobId);
        Assert.Equal(_savedJob.JobId, response.JobId);
    }

    [Fact]
    public async Task CreateAsync_UrlWithFragmentAndUpperCaseHost_SavesNormalizedUrlAndStartingDomain()
    {
        var request = new CreateCrawlJobRequest("https://Example.com/docs?x=1#intro");

        await _service.CreateAsync(request, TestContext.Current.CancellationToken);

        Assert.NotNull(_savedJob);
        Assert.Equal("https://example.com/docs?x=1", _savedJob.Url);
        Assert.Equal("example.com", _savedJob.StartingDomain);
    }

    [Fact]
    public async Task CreateAsync_MaxDepthNotSet_UsesDefaultMaxDepth()
    {
        var request = new CreateCrawlJobRequest("https://example.com");

        await _service.CreateAsync(request, TestContext.Current.CancellationToken);

        Assert.NotNull(_savedJob);
        Assert.Equal(CreateCrawlJobRequest.DefaultMaxDepth, _savedJob.MaxDepth);
    }

    [Fact]
    public async Task GetByJobIdAsync_UnknownJob_ReturnsNull()
    {
        _repository
            .Setup(repository => repository.GetByJobIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CrawlJob?)null);

        var response = await _service.GetByJobIdAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Null(response);
    }

    [Fact]
    public async Task GetByJobIdAsync_ExistingJob_MapsFieldsWithUtcTimes()
    {
        var job = new CrawlJob
        {
            JobId = Guid.NewGuid(),
            Url = "https://example.com/",
            StartingDomain = "example.com",
            MaxDepth = 2,
            Status = JobStatus.Running,
            PagesCrawled = 5,
            CreatedAt = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Unspecified),
            StartedAt = new DateTime(2026, 12, 19, 10, 1, 0, DateTimeKind.Unspecified)
        };
        _repository
            .Setup(repository => repository.GetByJobIdAsync(job.JobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var response = await _service.GetByJobIdAsync(job.JobId, TestContext.Current.CancellationToken);

        Assert.NotNull(response);
        Assert.Equal(job.JobId, response.JobId);
        Assert.Equal("Running", response.Status);
        Assert.Equal(5, response.PagesCrawled);
        Assert.Equal(DateTimeKind.Utc, response.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, response.StartedAt?.Kind);
        Assert.Null(response.CompletedAt);
    }
}
