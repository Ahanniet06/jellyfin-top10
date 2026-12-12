using Jellyfin.Plugin.Top10;
var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid(); var u = Guid.NewGuid(); var v = Guid.NewGuid();
void Check(bool ok, string description) { if (!ok) throw new Exception(description); Console.WriteLine("PASS: " + description); }
var input = new Watch[] {new(a,u,now.AddDays(-1)),new(a,u,now.AddDays(-2)),new(a,v,now.AddDays(-3)),new(b,u,now),new(c,v,now.AddDays(-8)),new(c,u,now.AddSeconds(1))};
Check(Ranking.Order(input,now).SequenceEqual(new[]{a,b}),"unique viewers, seven-day window, no future records");
Check(Ranking.Order(new[]{new Watch(a,u,now.AddDays(-2)),new Watch(b,u,now.AddDays(-1))},now).SequenceEqual(new[]{b,a}),"recent watch breaks ties");
Check(Ranking.Order(Array.Empty<Watch>(),now).Length==0,"empty ranking");
var clock = new WatchClock(0,now,false);
for (var i=1;i<=9;i++) Check(!clock.Advance(TimeSpan.FromMinutes(i).Ticks,now.AddMinutes(i),false),"not counted before ten minutes");
Check(clock.Advance(TimeSpan.FromMinutes(10).Ticks,now.AddMinutes(10),false),"counted after ten minutes");
Check(!clock.Advance(TimeSpan.FromMinutes(11).Ticks,now.AddMinutes(11),false),"never counted twice in a session");
var seek = new WatchClock(0,now,false);
Check(!seek.Advance(TimeSpan.FromHours(2).Ticks,now.AddSeconds(5),false),"seeking is not watch time");
var paused = new WatchClock(0,now,true);
for(var i=1;i<=12;i++) Check(!paused.Advance(TimeSpan.FromMinutes(i).Ticks,now.AddMinutes(i),true),"paused playback not counted");

using var gzStream = new MemoryStream();
using (var gzip = new System.IO.Compression.GZipStream(gzStream,System.IO.Compression.CompressionMode.Compress,true))
using (var writer = new StreamWriter(gzip)) {
    writer.WriteLine("""{"id":157336,"popularity":98.4,"adult":false,"video":false}""");
    writer.WriteLine("""{"id":550,"popularity":40,"adult":false,"video":false}""");
    writer.WriteLine("""{"id":999,"popularity":100}""");
    writer.WriteLine("""{"id":123,"popularity":101,"adult":true}""");
}
gzStream.Position=0;
var filtered = await PopularityCore.ReadAsync(gzStream,new HashSet<int>{157336,550,123},CancellationToken.None);
Check(filtered.Count==2 && filtered[157336]==98.4 && !filtered.ContainsKey(999) && !filtered.ContainsKey(123),"TMDB ID filtering and adult exclusion");
var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
try{
    var snapshotPath=Path.Combine(dir,"top10-popularity.json");
    await PopularityCore.SaveAsync(snapshotPath,new PopularitySnapshot(now,"2026-12-11",2,2,filtered),CancellationToken.None);
    await PopularityCore.SaveAsync(snapshotPath,new PopularitySnapshot(now,"2026-12-12",1,1,new Dictionary<int,double>{{550,5}}),CancellationToken.None);
    var saved=System.Text.Json.JsonSerializer.Deserialize<PopularitySnapshot>(File.ReadAllText(snapshotPath))!;
    Check(saved.Scores.Count==1 && saved.Scores.ContainsKey(550) && Directory.GetFiles(dir).Length==1,"old snapshot replaced with no temporary file");
    using var cancelled=new CancellationTokenSource();cancelled.Cancel();
    try { await PopularityCore.SaveAsync(snapshotPath,new PopularitySnapshot(now,"2026-12-13",0,0,new()),cancelled.Token); throw new Exception("Cancellation not honored"); } catch(OperationCanceledException){}
    Check(File.ReadAllText(snapshotPath).Contains("2026-12-12") && Directory.GetFiles(dir).Length==1,"cancelled update preserves previous snapshot");
}finally{Directory.Delete(dir,true);}
