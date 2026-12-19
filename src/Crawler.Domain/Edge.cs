namespace Crawler.Domain;

public class Edge
{
    public long Id { get; set; }

    public long CrawlJobId { get; set; }

    public long ParentPageId { get; set; }

    public long ChildPageId { get; set; }
}
