using System.Text.Json;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
namespace Jellyfin.Plugin.Top10;
public sealed class RankingStore
{
    private readonly object gate = new();
    private readonly string path;
    private readonly ILogger<RankingStore> log;
    private List<Watch> rows = new();
    public RankingStore(IServerApplicationPaths paths, ILogger<RankingStore> logger)
    {
        path = Path.Combine(paths.DataPath, "top10-watches.json"); log = logger;
        try { if (File.Exists(path)) rows = JsonSerializer.Deserialize<List<Watch>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex) { log.LogWarning(ex, "Top10 could not load its history"); }
    }
    public void Record(Guid movie, Guid viewer, DateTimeOffset now)
    {
        lock (gate)
        {
            rows.RemoveAll(w => w.At <= now.AddDays(-7) || (w.Movie == movie && w.Viewer == viewer));
            rows.Add(new(movie, viewer, now));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(rows));
                File.Move(path + ".tmp", path, true);
            }
            catch (Exception ex) { log.LogWarning(ex, "Top10 could not persist its history"); }
        }
    }
    public Guid[] GetRanked() { lock (gate) return Ranking.Order(rows, DateTimeOffset.UtcNow); }
}
public sealed class PlaybackTracker(ISessionManager sessions, RankingStore store, ILogger<PlaybackTracker> log) : IHostedService
{
    private readonly object gate = new();
    private readonly Dictionary<(string Session, Guid Movie, Guid Viewer), WatchClock> active = new();
    public Task StartAsync(CancellationToken cancellationToken)
    {
        sessions.PlaybackStart += Started; sessions.PlaybackProgress += Progress; sessions.PlaybackStopped += Stopped;
        log.LogInformation("Top10 playback tracker started"); return Task.CompletedTask;
    }
    public Task StopAsync(CancellationToken cancellationToken)
    {
        sessions.PlaybackStart -= Started; sessions.PlaybackProgress -= Progress; sessions.PlaybackStopped -= Stopped;
        return Task.CompletedTask;
    }
    private void Started(object? sender, PlaybackProgressEventArgs e) => Handle(e, true, false);
    private void Progress(object? sender, PlaybackProgressEventArgs e) => Handle(e, false, false);
    private void Stopped(object? sender, PlaybackStopEventArgs e) => Handle(e, false, true);
    private void Handle(PlaybackProgressEventArgs e, bool start, bool stop)
    {
        try
        {
            if (e.Item is not Movie movie || e.Session is null || e.Session.UserId == Guid.Empty || e.PlaybackPositionTicks is not long position) return;
            var now = DateTimeOffset.UtcNow;
            var key = (e.Session.Id, movie.Id, e.Session.UserId);
            lock (gate)
            {
                foreach (var old in active.Where(x => now - x.Value.Last > TimeSpan.FromHours(6)).Select(x => x.Key).ToArray()) active.Remove(old);
                if (start || !active.TryGetValue(key, out var clock))
                    active[key] = new WatchClock(position, now, e.IsPaused);
                else if (clock.Advance(position, now, e.IsPaused)) store.Record(movie.Id, e.Session.UserId, now);
                if (stop) active.Remove(key);
            }
        }
        catch (Exception ex) { log.LogWarning(ex, "Top10 ignored a playback event"); }
    }
}
