namespace Backend.Services.ConnectorServices;

/// <summary>
/// Thrown when a connector operation fails due to a permanent, non-retriable error
/// (for example, an invalid group/user identifier or a missing remote group).
/// Outbox workers discard tasks that throw this exception rather than retrying them.
/// </summary>
public class NonRetriableConnectorException : Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="NonRetriableConnectorException"/> with a message and optional inner exception.
    /// </summary>
    public NonRetriableConnectorException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
