using Crawler.Domain;
using Crawler.Services;

namespace Crawler.Tests.Services;

public class CrawlTreeBuilderTests
{
    [Fact]
    public void Build_NoPages_ReturnsNull()
    {
        var root = CrawlTreeBuilder.Build([], []);

        Assert.Null(root);
    }

    [Fact]
    public void Build_PagesAndEdges_NestsChildrenInEdgeOrder()
    {
        Page[] pages = [CreatePage(1, "https://a.com/", 0), CreatePage(2, "https://a.com/x", 1), CreatePage(3, "https://a.com/y", 1)];
        Edge[] edges = [CreateEdge(11, 1, 3), CreateEdge(10, 1, 2)];

        var root = CrawlTreeBuilder.Build(pages, edges);

        Assert.NotNull(root);
        Assert.Equal("https://a.com/", root.Url);
        Assert.Equal(["https://a.com/x", "https://a.com/y"], root.Children.Select(child => child.Url));
    }

    [Fact]
    public void Build_PageLinkedFromTwoParents_AppearsOnceUnderFirstParent()
    {
        Page[] pages = [CreatePage(1, "https://a.com/", 0), CreatePage(2, "https://a.com/x", 1), CreatePage(3, "https://a.com/y", 1), CreatePage(4, "https://a.com/z", 2)];
        Edge[] edges = [CreateEdge(1, 1, 2), CreateEdge(2, 1, 3), CreateEdge(3, 2, 4), CreateEdge(4, 3, 4)];

        var root = CrawlTreeBuilder.Build(pages, edges);

        Assert.NotNull(root);
        Assert.Equal("https://a.com/z", Assert.Single(root.Children[0].Children).Url);
        Assert.Empty(root.Children[1].Children);
    }

    [Fact]
    public void Build_LinkBackToRoot_DoesNotLoop()
    {
        Page[] pages = [CreatePage(1, "https://a.com/", 0), CreatePage(2, "https://a.com/x", 1)];
        Edge[] edges = [CreateEdge(1, 1, 2), CreateEdge(2, 2, 1)];

        var root = CrawlTreeBuilder.Build(pages, edges);

        Assert.NotNull(root);
        Assert.Empty(Assert.Single(root.Children).Children);
    }

    [Fact]
    public void Build_UncrawledPage_IsLeafMarkedNotCrawled()
    {
        Page[] pages = [CreatePage(1, "https://a.com/", 0), CreatePage(2, "https://a.com/x", 1, crawled: false)];
        Edge[] edges = [CreateEdge(1, 1, 2)];

        var root = CrawlTreeBuilder.Build(pages, edges);

        Assert.NotNull(root);
        Assert.True(root.Crawled);
        Assert.False(Assert.Single(root.Children).Crawled);
    }

    private static Page CreatePage(long id, string url, int depth, bool crawled = true) => new()
    {
        Id = id,
        Url = url,
        Depth = depth,
        CrawledAt = crawled ? new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc) : null
    };

    private static Edge CreateEdge(long id, long parentPageId, long childPageId) => new()
    {
        Id = id,
        ParentPageId = parentPageId,
        ChildPageId = childPageId
    };
}
