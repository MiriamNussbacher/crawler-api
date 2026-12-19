using System.ComponentModel.DataAnnotations;
using Crawler.Domain;

namespace Crawler.Dtos;

public record CrawlJobQuery(
    [Range(1, CrawlJobQuery.MaxPage)]
    int Page = 1,

    [Range(1, CrawlJobQuery.MaxPageSize)]
    int PageSize = CrawlJobQuery.DefaultPageSize,

    JobStatus? Status = null,

    [StringLength(2048)]
    string? Url = null,

    DateTime? CreatedFrom = null,

    DateTime? CreatedTo = null,

    CrawlJobSortField OrderBy = CrawlJobSortField.CreatedAt,

    bool Desc = true) : IValidatableObject
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxPage = 100_000;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CreatedFrom > CreatedTo)
        {
            yield return new ValidationResult(
                "createdFrom must be earlier than or equal to createdTo.",
                [nameof(CreatedFrom), nameof(CreatedTo)]);
        }
    }
}
