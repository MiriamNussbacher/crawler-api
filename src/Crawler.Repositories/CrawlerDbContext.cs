using Crawler.Domain;
using Microsoft.EntityFrameworkCore;

namespace Crawler.Repositories;

public class CrawlerDbContext(DbContextOptions<CrawlerDbContext> options) : DbContext(options)
{
    public DbSet<CrawlJob> CrawlJobs => Set<CrawlJob>();

    public DbSet<Page> Pages => Set<Page>();

    public DbSet<Edge> Edges => Set<Edge>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CrawlerDbContext).Assembly);
    }
}
