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
