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
}
