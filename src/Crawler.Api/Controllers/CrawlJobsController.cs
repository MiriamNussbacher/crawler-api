using Crawler.Dtos;
using Crawler.Services;
using Microsoft.AspNetCore.Mvc;

namespace Crawler.Api.Controllers;

[ApiController]
[Route("api/crawl-jobs")]
public class CrawlJobsController(ICrawlJobService crawlJobService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<CreateCrawlJobResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CreateCrawlJobResponse>> CreateAsync(
        CreateCrawlJobRequest request,
        CancellationToken cancellationToken)
    {
        var response = await crawlJobService.CreateAsync(request, cancellationToken);

        return CreatedAtAction(nameof(GetByJobIdAsync), new { jobId = response.JobId }, response);
    }

    [HttpGet("{jobId:guid}")]
    [ProducesResponseType<CrawlJobResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CrawlJobResponse>> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await crawlJobService.GetByJobIdAsync(jobId, cancellationToken);

        return job is null ? NotFound() : Ok(job);
    }
}
