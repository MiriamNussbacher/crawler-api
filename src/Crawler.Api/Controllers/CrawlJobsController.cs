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

    [HttpGet]
    [ProducesResponseType<PagedResponse<CrawlJobResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<CrawlJobResponse>>> ListAsync(
        [FromQuery] CrawlJobQuery query,
        CancellationToken cancellationToken)
    {
        return Ok(await crawlJobService.ListAsync(query, cancellationToken));
    }

    [AcceptVerbs("QUERY")]
    [ProducesResponseType<PagedResponse<CrawlJobResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResponse<CrawlJobResponse>>> SearchAsync(
        [FromBody] CrawlJobQuery query,
        CancellationToken cancellationToken)
    {
        return Ok(await crawlJobService.ListAsync(query, cancellationToken));
    }

    [HttpGet("{jobId:guid}")]
    [ProducesResponseType<CrawlJobResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CrawlJobResponse>> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await crawlJobService.GetByJobIdAsync(jobId, cancellationToken);

        return job is null ? NotFound() : Ok(job);
    }

    [HttpGet("{jobId:guid}/tree")]
    [ProducesResponseType<CrawlJobTreeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CrawlJobTreeResponse>> GetTreeAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var tree = await crawlJobService.GetTreeAsync(jobId, cancellationToken);

        return tree is null ? NotFound() : Ok(tree);
    }

    [HttpPost("{jobId:guid}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var result = await crawlJobService.CancelAsync(jobId, cancellationToken);

        return result switch
        {
            CancelCrawlJobResult.Canceled => NoContent(),
            CancelCrawlJobResult.NotFound => NotFound(),
            _ => Problem(
                statusCode: StatusCodes.Status409Conflict,
                detail: "The crawl job has already finished and cannot be canceled.")
        };
    }
}
