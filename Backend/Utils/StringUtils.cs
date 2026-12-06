namespace Backend.Utils;

/// <summary>
/// Provides utility methods for handling optional string values.
/// </summary>
public static class StringUtils
{
    /// <summary>
    /// Treats an empty or whitespace-only value as "not set", so it doesn't block a fallback.
    /// </summary>
    public static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>
    /// Normalises every line break (CRLF or a lone CR) to a single LF.
    /// Browsers send multipart/form-data with every line break as CRLF, while a textarea's maxLength
    /// counts a line break as one character. Normalising on binding keeps the length the server
    /// validates in line with the length the user saw in the form, and stores text consistently.
    /// </summary>
    public static string? NormalizeLineEndings(string? value) => value?.Replace("\r\n", "\n").Replace('\r', '\n');
}
