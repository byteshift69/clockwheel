using System.Globalization;
using System.Text;

namespace ClockwheelGen;

public static class M3uParser
{
    public static List<Track> Load(string file)
    {
        var bytes = File.ReadAllBytes(file);
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { text = Encoding.GetEncoding(1252).GetString(bytes); } // legacy ANSI .m3u
        text = text.TrimStart('\uFEFF');

        var baseDir = Path.GetDirectoryName(Path.GetFullPath(file)) ?? "";
        var tracks = new List<Track>();
        string? infoArtist = null, infoTitle = null;
        TimeSpan? infoDur = null;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
            {
                var rest = line[8..];
                var comma = rest.IndexOf(',');
                var durPart = (comma >= 0 ? rest[..comma] : rest).Trim().Split(' ')[0];
                infoDur = double.TryParse(durPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var sec) && sec > 0
                    ? TimeSpan.FromSeconds(sec) : null;
                var display = comma >= 0 ? rest[(comma + 1)..].Trim() : "";
                (infoArtist, infoTitle) = SplitDisplay(display);
                continue;
            }
            if (line.StartsWith('#')) continue;

            // A path / URL line
            var path = line.Contains("://") || Path.IsPathRooted(line)
                ? line
                : Path.GetFullPath(Path.Combine(baseDir, line));

            if (infoTitle == null)
                (infoArtist, infoTitle) = SplitDisplay(Path.GetFileNameWithoutExtension(line));

            tracks.Add(new Track(path, infoArtist ?? "", infoTitle ?? "", infoDur));
            infoArtist = infoTitle = null;
            infoDur = null;
        }
        return tracks;
    }

    private static (string artist, string title) SplitDisplay(string s)
    {
        var i = s.IndexOf(" - ", StringComparison.Ordinal);
        return i > 0 ? (s[..i].Trim(), s[(i + 3)..].Trim()) : ("", s);
    }
}

public static class M3uWriter
{
    public static void Save(string file, IEnumerable<Track> tracks, Encoding? encoding = null)
    {
        using var w = new StreamWriter(file, false, encoding ?? new UTF8Encoding(false));
        w.WriteLine("#EXTM3U");
        foreach (var t in tracks)
        {
            var secs = t.Duration.HasValue ? (int)Math.Round(t.Duration.Value.TotalSeconds) : -1;
            w.WriteLine($"#EXTINF:{secs},{t.Display}");
            w.WriteLine(t.Path);
        }
    }
}
