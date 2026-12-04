namespace Backend.Services.DirectoryServices;

/// <summary>
/// Exception indicating that a directory synchronization operation cannot succeed on retry
/// (e.g., invalid email address or non-existent target group) and should be discarded.
/// </summary>
public class NonRetriableDirectoryException : Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="NonRetriableDirectoryException"/>.
    /// </summary>
    public NonRetriableDirectoryException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
