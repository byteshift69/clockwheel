using System.Text.RegularExpressions;

namespace ClockwheelGen;

public sealed record Track(string Path, string Artist, string Title, TimeSpan? Duration)
{
    // Normalized artist used for separation checks. Empty = unknown (never conflicts).
    public string ArtistKey => ArtistNormalizer.Key(Artist);

    public string Display =>
        string.IsNullOrWhiteSpace(Artist) ? Title : $"{Artist} - {Title}";
}

public static class ArtistNormalizer
{
    private static readonly Regex Feat =
        new(@"\s+(feat\.?|ft\.?|featuring)\s+.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    public static string Key(string artist)
    {
        if (string.IsNullOrWhiteSpace(artist)) return "";
        var s = Feat.Replace(artist.Trim(), "");
        return Spaces.Replace(s, " ").ToLowerInvariant();
    }
}
