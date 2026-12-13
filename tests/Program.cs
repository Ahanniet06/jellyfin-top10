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

using(var mock=new HttpClient(new TrendingFixture())){
    var day=await TrendingCore.ReadAsync(mock,"TrendingDay","fixture-token",new HashSet<int>{42,84,99,123},CancellationToken.None);
    Check(day.Count==2&&day[42]>day[84]&&!day.ContainsKey(99)&&!day.ContainsKey(123),"Trending uses official page order, deduplicates, excludes adult and non-library films");
    var week=await TrendingCore.ReadAsync(mock,"TrendingWeek","fixture-token",new HashSet<int>{42,84},CancellationToken.None);
    Check(week[84]>week[42],"Weekly ranking uses the weekly endpoint, not daily scores");
}
using(var mock=new HttpClient(new TrendingFixture(true))){
    try{await TrendingCore.ReadAsync(mock,"TrendingDay","fixture-token",new HashSet<int>{42},CancellationToken.None);throw new Exception("HTTP failure ignored");}
    catch(HttpRequestException){Check(true,"Trending HTTP failure rejected");}
}

var discoverMovies=Enumerable.Range(1,30).Select(i=>new DiscoverMovie(new Guid(i,0,0,new byte[8]),new[]{"Action"},2005,85,8,i<=5)).ToArray();
var selected=DiscoverCore.Select(discoverMovies,u,now);
Check(selected.Ids.Length==16&&selected.Ids.Distinct().Count()==16,"Discover returns unique cards");
Check(selected.Ids.All(id=>discoverMovies.Any(m=>m.Id==id&&!m.Played)),"Discover excludes played films when unseen exist");
Check(selected.Ids.SequenceEqual(DiscoverCore.Select(discoverMovies,u,now.AddHours(6)).Ids),"Discover stable throughout the local day");
var past=new[]{new DiscoverDay(DiscoverCore.Day(now),selected)};
var tomorrow=DiscoverCore.Select(discoverMovies,u,now.AddDays(1),history:past);
Check(tomorrow.Title!=selected.Title,"Discover rotates away from yesterday's title");
Check(!selected.Ids.SequenceEqual(tomorrow.Ids),"Discover rotates film order by local day");
var actorMovies=Enumerable.Range(1,12).Select(i=>new DiscoverMovie(new Guid(i,0,0,new byte[8]),Array.Empty<string>(),0,0,0,false,new[]{"Example Actor"})).ToArray();
var genericHistory=new[]{new DiscoverDay(DiscoverCore.Day(now.AddDays(-1)),new DiscoverSelection("À découvrir aujourd'hui",Array.Empty<Guid>()))};
Check(DiscoverCore.Select(actorMovies,u,now,history:genericHistory).Title=="Une soirée avec Example Actor","Actor categories are generated from catalog metadata");
var seasonal=discoverMovies.Select(m=>m with {Tags=new[]{"Christmas"}}).ToArray();
Check(DiscoverCore.Select(seasonal,u,new DateTimeOffset(2026,12,25,12,0,0,TimeSpan.Zero)).Title=="La magie de Noël","Christmas special has priority on Christmas Day");
Check(DiscoverCore.Select(Array.Empty<DiscoverMovie>(),u,now).Ids.Length==0,"Discover handles empty libraries");
Check(DiscoverCore.Select(discoverMovies.Select(m=>m with {Played=true}).ToArray(),u,now).Ids.Length==16,"Discover can revisit fully watched libraries");

var multiMovies=Enumerable.Range(1,100).Select(i=>new DiscoverMovie(new Guid(i,0,0,new byte[8]),new[]{i%2==0?"Action":"Comedy"},1990+i%30,85,8,false)).ToArray();
var dailyRows=DiscoverCore.SelectRows(multiMovies,u,now);
Check(dailyRows.Length==3&&dailyRows.Select(r=>r.Title).Distinct().Count()==3,"Three distinct daily categories");
Check(dailyRows.SelectMany(r=>r.Ids).Distinct().Count()==dailyRows.Sum(r=>r.Ids.Length),"No movie duplicates across rows");
Check(dailyRows.Select(r=>r.Title).SequenceEqual(DiscoverCore.SelectRows(multiMovies,u,now.AddHours(6)).Select(r=>r.Title)),"Daily rows stable throughout day");
Check(DiscoverCore.SelectRows(Array.Empty<DiscoverMovie>(),u,now).Length==0,"No empty rows");
sealed class TrendingFixture(bool fail=false):HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        if(req.RequestUri!.Host!="api.themoviedb.org"||req.Headers.Authorization?.Scheme!="Bearer"||req.Headers.Authorization.Parameter!="fixture-token")throw new Exception("Incorrect request");
        bool second=req.RequestUri.Query.Contains("page=2");
        bool week=req.RequestUri.AbsolutePath.EndsWith("/week");
        string json=second?"""{"page":2,"total_pages":2,"results":[{"id":42},{"id":84},{"id":99,"adult":true}]}""":week?"""{"page":1,"total_pages":2,"results":[{"id":84,"popularity":1},{"id":42,"popularity":999}]}""":"""{"page":1,"total_pages":2,"results":[{"id":777},{"id":42,"popularity":1}]}""";
        return Task.FromResult(new HttpResponseMessage(fail?System.Net.HttpStatusCode.Unauthorized:System.Net.HttpStatusCode.OK){Content=new StringContent(json)});
    }
}
