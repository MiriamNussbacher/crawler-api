using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Crawler.Dtos.Validation;

namespace Crawler.Dtos;

public record CreateCrawlJobRequest(
    [Required]
    [StringLength(CrawlableUrlAttribute.MaxNormalizedLength)]
    [CrawlableUrl]
    string Url,

    [Range(0, 10)]
    [DefaultValue(CreateCrawlJobRequest.DefaultMaxDepth)]
    int? MaxDepth = null)
{
    public const int DefaultMaxDepth = 2;
}
