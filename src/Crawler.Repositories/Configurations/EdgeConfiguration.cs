using Crawler.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Crawler.Repositories.Configurations;

public class EdgeConfiguration : IEntityTypeConfiguration<Edge>
{
    public void Configure(EntityTypeBuilder<Edge> builder)
    {
        builder.ToTable("Edges");

        builder.HasKey(edge => edge.Id);
        builder.Property(edge => edge.Id).UseIdentityColumn();

        builder.HasOne<CrawlJob>()
            .WithMany()
            .HasForeignKey(edge => edge.CrawlJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Page>()
            .WithMany()
            .HasForeignKey(edge => edge.ParentPageId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Page>()
            .WithMany()
            .HasForeignKey(edge => edge.ChildPageId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(edge => new { edge.CrawlJobId, edge.ParentPageId, edge.ChildPageId }).IsUnique();
    }
}
