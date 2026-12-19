namespace Crawler.Services.Messaging;

public class MessagePublishException(string message, Exception innerException)
    : Exception(message, innerException);
