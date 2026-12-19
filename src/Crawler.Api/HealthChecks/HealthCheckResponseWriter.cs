using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Crawler.Api.HealthChecks;

public static class HealthCheckResponseWriter
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        var response = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new { status = entry.Value.Status.ToString(), description = entry.Value.Description })
        };

        return context.Response.WriteAsJsonAsync(response);
    }
}
