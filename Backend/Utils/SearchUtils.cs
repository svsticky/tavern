using System.Text.RegularExpressions;

namespace Backend.Utils;

/// <summary>
/// Turns a free-text search query into the terms the search filters match on.
/// A query is split into words that may appear in any order and in any of the searched fields,
/// so "jansen jan" and "jan 0612" both find Jan Jansen. A query that only consists of a phone
/// number ("06 1234 5678", "+31 6-1234") is kept together as one normalized number instead.
/// </summary>
public static partial class SearchUtils
{
    /// <summary>
    /// The maximum number of terms used from a single query, to keep the generated SQL small.
    /// </summary>
    public const int MaxTerms = 8;

    /// <summary>
    /// Splits a search query into lowercase, distinct terms. Returns an empty list when there is nothing to search for.
    /// </summary>
    /// <param name="search">The search query as typed by the user.</param>
    /// <returns>The terms that all have to match for a result to be included.</returns>
    public static IReadOnlyList<string> Tokenize(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
            return [];

        var trimmed = search.Trim().ToLowerInvariant();

        if (PhoneLikeQuery().IsMatch(trimmed) && NormalizePhoneNumber(trimmed) is { } phone)
            return [phone];

        return Separators().Split(trimmed)
            .Where(term => term.Length > 0)
            .Distinct()
            .Take(MaxTerms)
            .ToList();
    }

    /// <summary>
    /// Normalizes a (partial) phone number so it can be compared with stored numbers regardless of formatting:
    /// spaces, dashes, dots and parentheses are removed and a Dutch country code (+31 or 0031) becomes a leading 0.
    /// </summary>
    /// <param name="value">The term to normalize.</param>
    /// <returns>The normalized digits, or null when the term is not a phone number of at least three digits.</returns>
    public static string? NormalizePhoneNumber(string value)
    {
        var compact = PhoneFormatting().Replace(value, string.Empty);

        if (compact.StartsWith("+31"))
            compact = "0" + compact[3..];
        else if (compact.StartsWith("0031"))
            compact = "0" + compact[4..];
        else if (compact.StartsWith('+'))
            compact = compact[1..];

        return compact.Length >= 3 && compact.All(char.IsAsciiDigit) ? compact : null;
    }

    [GeneratedRegex(@"^[\d\s+().\-]+$")]
    private static partial Regex PhoneLikeQuery();

    [GeneratedRegex(@"[\s().\-]")]
    private static partial Regex PhoneFormatting();

    [GeneratedRegex(@"[\s,;]+")]
    private static partial Regex Separators();
}
