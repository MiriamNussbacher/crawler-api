using Crawler.Domain;
using Crawler.Dtos;

namespace Crawler.Services;

/// <summary>
/// Builds the crawl tree breadth-first: each page appears once, under the parent that discovered it first.
/// </summary>
public static class CrawlTreeBuilder
{
    public static CrawlTreeNodeResponse? Build(IReadOnlyList<Page> pages, IReadOnlyList<Edge> edges)
    {
        var root = pages.OrderBy(page => page.Depth).ThenBy(page => page.Id).FirstOrDefault();
        if (root is null)
        {
            return null;
        }

        var pagesById = pages.ToDictionary(page => page.Id);
        var childIdsByParentId = edges
            .OrderBy(edge => edge.Id)
            .ToLookup(edge => edge.ParentPageId, edge => edge.ChildPageId);

        var childLists = new Dictionary<long, List<CrawlTreeNodeResponse>>();
        var rootNode = CreateNode(root, childLists);
        var visited = new HashSet<long> { root.Id };
        var queue = new Queue<long>([root.Id]);

        while (queue.TryDequeue(out var parentId))
        {
            foreach (var childId in childIdsByParentId[parentId])
            {
                if (!visited.Add(childId) || !pagesById.TryGetValue(childId, out var child))
                {
                    continue;
                }

                childLists[parentId].Add(CreateNode(child, childLists));
                queue.Enqueue(childId);
            }
        }

        return rootNode;
    }

    private static CrawlTreeNodeResponse CreateNode(Page page, Dictionary<long, List<CrawlTreeNodeResponse>> childLists)
    {
        var children = new List<CrawlTreeNodeResponse>();
        childLists[page.Id] = children;

        return new CrawlTreeNodeResponse(
            page.Url,
            page.Depth,
            page.CrawledAt is not null,
            page.TotalOutgoingLinks,
            page.InternalOutgoingLinks,
            page.DomainLinkRatio,
            children);
    }
}
