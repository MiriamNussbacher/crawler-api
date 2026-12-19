using Crawler.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Repositories.Configurations;

public class PageConfiguration : IEntityTypeConfiguration<Page>
{
    public void Configure(EntityTypeBuilder<Page> builder)
    {
        builder.ToTable("Pages");

        builder.HasKey(page => page.Id);
        builder.Property(page => page.Id).UseIdentityColumn();

        builder.HasOne<CrawlJob>()
            .WithMany()
            .HasForeignKey(page => page.CrawlJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(page => page.Url).IsRequired().HasMaxLength(2048);

        builder.Property(page => page.UrlHash)
            .HasColumnType("binary(32)")
            .HasComputedColumnSql("CAST(HASHBYTES('SHA2_256', [Url]) AS binary(32))", stored: true);

        builder.HasIndex(page => new { page.CrawlJobId, page.UrlHash }).IsUnique();

        builder.Property(page => page.Depth).IsRequired();
        builder.Property(page => page.DomainLinkRatio).HasPrecision(5, 4);
    }
}
