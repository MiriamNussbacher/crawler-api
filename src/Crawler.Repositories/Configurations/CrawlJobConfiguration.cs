using Crawler.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Repositories.Configurations;

public class CrawlJobConfiguration : IEntityTypeConfiguration<CrawlJob>
{
    public void Configure(EntityTypeBuilder<CrawlJob> builder)
    {
        builder.ToTable("CrawlJobs");

        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id).UseIdentityColumn();

        builder.Property(job => job.JobId).IsRequired();
        builder.HasIndex(job => job.JobId).IsUnique();

        builder.Property(job => job.Url).IsRequired().HasMaxLength(2048);
        builder.Property(job => job.StartingDomain).IsRequired().HasMaxLength(255);
        builder.Property(job => job.MaxDepth).IsRequired();

        builder.Property(job => job.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(job => job.PagesCrawled).IsRequired().HasDefaultValue(0);

        builder.Property(job => job.CreatedAt).IsRequired();
        builder.HasIndex(job => job.CreatedAt).IsDescending();

        builder.Property(job => job.FailureReason).HasMaxLength(1000);
    }
}
