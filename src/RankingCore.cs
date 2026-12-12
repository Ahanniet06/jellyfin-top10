namespace Jellyfin.Plugin.Top10;
public record Watch(Guid Movie, Guid Viewer, DateTimeOffset At);
public static class Ranking
{
    public static Guid[] Order(IEnumerable<Watch> watches, DateTimeOffset now) => watches
        .Where(w => w.At > now.AddDays(-7) && w.At <= now)
        .GroupBy(w => w.Movie)
        .OrderByDescending(g => g.Select(w => w.Viewer).Distinct().Count())
        .ThenByDescending(g => g.Max(w => w.At)).ThenBy(g => g.Key)
        .Select(g => g.Key).ToArray();
}
// Count real progress, not the position reached by seeking or opening a resumed movie.
public sealed class WatchClock
{
    private long position;
    private DateTimeOffset at;
    private bool paused;
    private double seconds;
    public bool Counted { get; private set; }
    public DateTimeOffset Last => at;
    public WatchClock(long position, DateTimeOffset at, bool paused)
    { this.position = position; this.at = at; this.paused = paused; }
    public bool Advance(long next, DateTimeOffset now, bool isPaused)
    {
        var elapsed = (now - at).TotalSeconds;
        var delta = TimeSpan.FromTicks(next - position).TotalSeconds;
        if (!paused && elapsed > 0 && elapsed <= 120 && delta > 0 && delta <= elapsed * 2 + 3)
            seconds += Math.Min(elapsed, delta);
        position = next; at = now; paused = isPaused;
        if (Counted || seconds < 600) return false;
        Counted = true; return true;
    }
}
