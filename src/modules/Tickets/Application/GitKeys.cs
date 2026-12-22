using System.Text.RegularExpressions;

namespace Tickets.Application;

/// <summary>
/// Finds ticket keys (PRJ-12) in branch names, commit messages and PR titles/bodies (FR-15.2).
/// Case-insensitive ("prj-12" counts), word-bounded ("XPRJ-12" does not), and only keys of the given projects count:
/// the caller passes the keys of this org's projects linked to the repo, so another org's key never matches.
/// </summary>
public static partial class GitKeys
{
    /// <summary>Distinct (KEY, number) pairs whose key is in <paramref name="projectKeys"/>, in order of first appearance.</summary>
    /// <param name="projectKeys">Upper-case project keys allowed to match.</param>
    /// <param name="texts">Texts to search (nulls skipped).</param>
    public static IReadOnlyList<(string Key, int Number)> Find(IReadOnlySet<string> projectKeys, params string?[] texts) =>
        [.. texts.OfType<string>()
            .SelectMany(t => KeyPattern().Matches(t))
            .Select(m => (Key: m.Groups[1].Value.ToUpperInvariant(), Number: int.TryParse(m.Groups[2].Value, out var n) ? n : 0))
            .Where(k => k.Number > 0 && projectKeys.Contains(k.Key))
            .Distinct()];

    /// <summary>A key: letter + 1–9 letters/digits, dash, number; not glued to letters or digits on either side.</summary>
    [GeneratedRegex(@"(?<![A-Za-z0-9])([A-Za-z][A-Za-z0-9]{1,9})-(\d{1,9})(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
