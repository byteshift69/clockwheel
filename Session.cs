namespace ClockwheelGen;

public sealed record PlaylistRef(string Name, string Path);

// Everything needed to restore a working session. Stored as indented JSON (.cwsession).
public sealed class SessionFile
{
    public int Version { get; set; } = 1;
    public List<PlaylistRef> Playlists { get; set; } = new();
    public List<string> Template { get; set; } = new();
    public string Mode { get; set; } = "Minutes";
    public decimal Separation { get; set; } = 60;
    public int TotalSongs { get; set; } = 100;               // minimum songs
    public bool FinishOnTemplateBoundary { get; set; } = true;
    public string OutputEncoding { get; set; } = "UTF-8";
}
