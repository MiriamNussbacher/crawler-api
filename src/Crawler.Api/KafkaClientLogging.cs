using Confluent.Kafka;

namespace Crawler.Api;

/// <summary>
/// Routes the Kafka client's own errors and logs (by default written to the console) to <see cref="ILogger"/>.
/// </summary>
public static class KafkaClientLogging
{
    /// <summary>The category for librdkafka's internal log lines; raise its level in configuration to see them.</summary>
    public const string ClientLogCategory = "Confluent.Kafka";

    public static void LogError(ILogger logger, Error error)
    {
        var level = error.IsFatal ? LogLevel.Error : LogLevel.Warning;

        logger.Log(level, "Kafka client error {KafkaErrorCode}: {KafkaErrorReason}", error.Code, error.Reason);
    }

    /// <summary>
    /// librdkafka logs every reconnect attempt, and its errors also reach <see cref="LogError"/>,
    /// so these lines are diagnostics only and are logged at Debug.
    /// </summary>
    public static void LogMessage(ILogger logger, LogMessage message)
    {
        logger.LogDebug("Kafka client {KafkaClientName} {KafkaFacility} ({KafkaLogLevel}): {KafkaMessage}",
            message.Name, message.Facility, message.Level, message.Message);
    }
}
