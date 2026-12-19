using Crawler.Domain;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Repositories;

public class CrawlJobRepository(CrawlerDbContext dbContext) : ICrawlJobRepository
{
    public async Task AddAsync(CrawlJob job, CancellationToken cancellationToken)
    {
        dbContext.CrawlJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(CrawlJob job, CancellationToken cancellationToken)
    {
        dbContext.CrawlJobs.Update(job);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<CrawlJob?> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken)
    {
        return await dbContext.CrawlJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(job => job.JobId == jobId, cancellationToken);
    }

    public async Task<CrawlJobPage> ListAsync(CrawlJobListCriteria criteria, CancellationToken cancellationToken)
    {
        var filtered = ApplyFilters(dbContext.CrawlJobs.AsNoTracking(), criteria);

        var totalCount = await filtered.CountAsync(cancellationToken);

        var items = await ApplyOrdering(filtered, criteria)
            .Skip(criteria.Skip)
            .Take(criteria.Take)
            .ToListAsync(cancellationToken);

        return new CrawlJobPage(items, totalCount);
    }

    public async Task<bool> TryCancelAsync(Guid jobId, DateTime canceledAt, CancellationToken cancellationToken)
    {
        var updatedRows = await dbContext.CrawlJobs
            .Where(job => job.JobId == jobId
                && (job.Status == JobStatus.Pending || job.Status == JobStatus.Running))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, JobStatus.Canceled)
                .SetProperty(job => job.CompletedAt, canceledAt),
                cancellationToken);

        return updatedRows == 1;
    }

    public async Task<IReadOnlyList<Page>> GetPagesAsync(long crawlJobId, CancellationToken cancellationToken)
    {
        return await dbContext.Pages
            .AsNoTracking()
            .Where(page => page.CrawlJobId == crawlJobId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Edge>> GetEdgesAsync(long crawlJobId, CancellationToken cancellationToken)
    {
        return await dbContext.Edges
            .AsNoTracking()
            .Where(edge => edge.CrawlJobId == crawlJobId)
            .OrderBy(edge => edge.Id)
            .ToListAsync(cancellationToken);
    }

    private static IQueryable<CrawlJob> ApplyFilters(IQueryable<CrawlJob> query, CrawlJobListCriteria criteria)
    {
        if (criteria.Status is not null)
        {
            query = query.Where(job => job.Status == criteria.Status);
        }

        if (!string.IsNullOrWhiteSpace(criteria.UrlContains))
        {
            query = query.Where(job => job.Url.Contains(criteria.UrlContains));
        }

        if (criteria.CreatedFrom is not null)
        {
            query = query.Where(job => job.CreatedAt >= criteria.CreatedFrom);
        }

        if (criteria.CreatedTo is not null)
        {
            query = query.Where(job => job.CreatedAt <= criteria.CreatedTo);
        }

        return query;
    }

    private static IOrderedQueryable<CrawlJob> ApplyOrdering(IQueryable<CrawlJob> query, CrawlJobListCriteria criteria)
    {
        var ordered = (criteria.OrderBy, criteria.Descending) switch
        {
            (CrawlJobSortField.CompletedAt, false) => query.OrderBy(job => job.CompletedAt),
            (CrawlJobSortField.CompletedAt, true) => query.OrderByDescending(job => job.CompletedAt),
            (CrawlJobSortField.Status, false) => query.OrderBy(job => job.Status),
            (CrawlJobSortField.Status, true) => query.OrderByDescending(job => job.Status),
            (CrawlJobSortField.Url, false) => query.OrderBy(job => job.Url),
            (CrawlJobSortField.Url, true) => query.OrderByDescending(job => job.Url),
            (_, false) => query.OrderBy(job => job.CreatedAt),
            (_, true) => query.OrderByDescending(job => job.CreatedAt)
        };

        return criteria.Descending
            ? ordered.ThenByDescending(job => job.Id)
            : ordered.ThenBy(job => job.Id);
    }
}
