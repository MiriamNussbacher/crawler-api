using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Crawler.Api.HealthChecks;

public class KafkaHealthCheck(IAdminClient adminClient) : IHealthCheck
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var cluster = await adminClient.DescribeClusterAsync(
                new DescribeClusterOptions { RequestTimeout = RequestTimeout });

            return cluster.Nodes.Count > 0
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("No Kafka brokers available.");
        }
        catch (KafkaException exception)
        {
            return HealthCheckResult.Unhealthy("Kafka is unreachable.", exception);
        }
    }
}
