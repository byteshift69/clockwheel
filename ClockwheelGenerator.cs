namespace ClockwheelGen;

public enum SeparationMode { Minutes, Songs }

public sealed class GeneratorOptions
{
    public SeparationMode Mode { get; set; } = SeparationMode.Minutes;
    public double Separation { get; set; } = 60;          // minutes, or number of songs in between
    public int TotalSongs { get; set; } = 100;            // minimum number of songs
    public bool FinishTemplate { get; set; } = true;      // keep going past TotalSongs until the template ends, so the output loops cleanly
    public TimeSpan DefaultDuration { get; set; } = TimeSpan.FromMinutes(3.5); // when #EXTINF has none
    public int? Seed { get; set; }
}

public sealed class GenerationResult
{
    public List<Track> Tracks { get; } = new();
    public List<string> Warnings { get; } = new();
    public TimeSpan Duration { get; set; }                // total running time of the generated playlist
    public int EstimatedDurations { get; set; }           // tracks with no #EXTINF duration (default length used)
}

public static class ClockwheelGenerator
{
    // One shuffled queue per input playlist; reshuffles when exhausted.
    private sealed class Pool
    {
        private readonly List<Track> _all;
        private readonly Random _rng;
        private List<Track> _remaining = new();

        public Pool(IEnumerable<Track> tracks, Random rng)
        {
            _all = tracks.ToList();
            _rng = rng;
            Refill();
        }

        private void Refill() => _remaining = _all.OrderBy(_ => _rng.Next()).ToList();

        public bool IsEmpty => _all.Count == 0;

        // Takes the first track that passes 'ok'; refills once if nothing fits.
        public Track? Take(Func<Track, bool> ok)
        {
            if (IsEmpty) return null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (attempt == 1) Refill();
                var i = _remaining.FindIndex(t => ok(t));
                if (i >= 0)
                {
                    var t = _remaining[i];
                    _remaining.RemoveAt(i);
                    return t;
                }
            }
            return null;
        }
    }

    public static GenerationResult Generate(
        IReadOnlyDictionary<string, List<Track>> playlists,
        IReadOnlyList<string> template,
        GeneratorOptions opt)
    {
        var result = new GenerationResult();
        if (template.Count == 0) { result.Warnings.Add("Template is empty."); return result; }

        var rng = opt.Seed.HasValue ? new Random(opt.Seed.Value) : new Random();
        var pools = playlists.ToDictionary(
            kv => kv.Key, kv => new Pool(kv.Value, rng), StringComparer.OrdinalIgnoreCase);

        var clock = TimeSpan.Zero;
        var lastPlay = new Dictionary<string, (TimeSpan Start, int Index)>();
        var emptySlotsInRow = 0;

        for (var slotNo = 0;
             result.Tracks.Count < opt.TotalSongs || (opt.FinishTemplate && slotNo % template.Count != 0);
             slotNo++)
        {
            var slotName = template[slotNo % template.Count];
            var index = result.Tracks.Count;

            if (!pools.TryGetValue(slotName, out var pool) || pool.IsEmpty)
            {
                result.Warnings.Add($"Slot {slotNo + 1}: playlist '{slotName}' is missing or empty; skipped.");
                if (++emptySlotsInRow >= template.Count) { result.Warnings.Add("No usable slots; stopping."); break; }
                continue;
            }
            emptySlotsInRow = 0;

            bool Ok(Track t)
            {
                var key = t.ArtistKey;
                if (key.Length == 0 || !lastPlay.TryGetValue(key, out var last)) return true;
                return opt.Mode == SeparationMode.Minutes
                    ? (clock - last.Start).TotalMinutes >= opt.Separation
                    : index - last.Index - 1 >= opt.Separation;   // songs in between
            }

            var pick = pool.Take(Ok);
            if (pick == null)
            {
                pick = pool.Take(_ => true);   // fallback: relax the rule for this slot
                result.Warnings.Add(
                    $"Slot {slotNo + 1} ({slotName}): no artist-safe track available; used '{pick?.Display}'.");
            }
            if (pick == null) continue;

            result.Tracks.Add(pick);
            if (pick.ArtistKey.Length > 0) lastPlay[pick.ArtistKey] = (clock, index);
            if (pick.Duration == null) result.EstimatedDurations++;
            clock += pick.Duration ?? opt.DefaultDuration;
        }
        result.Duration = clock;
        return result;
    }
}
