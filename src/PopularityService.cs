using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Collections.Concurrent;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
namespace Jellyfin.Plugin.Top10;
public sealed class PopularityService : BackgroundService
{
    private readonly ILibraryManager library;
    private readonly ILogger<PopularityService> log;
    private readonly string directory,tokenPath;
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect=false }) { Timeout=TimeSpan.FromMinutes(10) };
    private readonly ConcurrentDictionary<string,PopularitySnapshot> snapshots=new();
    private readonly object tokenLock=new();
    private string token="";
    private int requested,running;
    private string? lastError;
    private string? lastErrorSource;
    private DateTimeOffset retryAfter;
    public PopularityService(IServerApplicationPaths paths,ILibraryManager library,ILogger<PopularityService> log)
    {
        this.library=library;this.log=log;
        directory=paths.DataPath;tokenPath=Path.Combine(directory,"top10-tmdb-token.txt");
        foreach(var source in new[]{"TMDB","TrendingDay","TrendingWeek"}){
            var path=SnapshotPath(source);
            try {
                if(File.Exists(path)&&JsonSerializer.Deserialize<PopularitySnapshot>(File.ReadAllText(path)) is { } saved)snapshots[source]=saved;
                if(File.Exists(path+".tmp"))File.Delete(path+".tmp");
            }catch(Exception ex){log.LogWarning(ex,"Top10 could not load {Source} snapshot",source);}
        }
        try{if(File.Exists(tokenPath))token=File.ReadAllText(tokenPath).Trim();if(File.Exists(tokenPath+".tmp"))File.Delete(tokenPath+".tmp");}
        catch{log.LogWarning("Top10 could not load TMDB token");}
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Jellyfin-Top10/1.4");
    }
    private string SnapshotPath(string source)=>Path.Combine(directory,source switch {"TrendingDay"=>"top10-trending-day.json","TrendingWeek"=>"top10-trending-week.json",_=>"top10-popularity.json"});
    public PopularitySnapshot? GetSnapshot(string source)=>snapshots.TryGetValue(source,out var s)?s:null;
    public bool HasToken=>!string.IsNullOrWhiteSpace(Volatile.Read(ref token));
    public void SetToken(string value)
    {
        lock(tokenLock){
            Directory.CreateDirectory(directory);
            var tmp=tokenPath+".tmp";
            try{
                if(value.Length==0){File.Delete(tokenPath);Volatile.Write(ref token,"");return;}
                File.WriteAllText(tmp,value);
                if(!OperatingSystem.IsWindows())File.SetUnixFileMode(tmp,UnixFileMode.UserRead|UnixFileMode.UserWrite);
                File.Move(tmp,tokenPath,true);
                Volatile.Write(ref token,value);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    public bool QueueRefresh()=>Interlocked.Exchange(ref requested,1)==0;
    public object Status(){
        var source=PluginConfiguration.Current.Source;
        var s=GetSnapshot(source);
        return new {Source=source,HasTmdbToken=HasToken,Running=Volatile.Read(ref running)!=0,Queued=Volatile.Read(ref requested)!=0,LastUpdated=s?.UpdatedAt,ExportDate=s?.ExportDate,LibraryIds=s?.LibraryIds??0,MatchedIds=s?.MatchedIds??0,LastError=TrendingCore.IsTrending(source)&&!HasToken?"Jeton API TMDB requis.":lastErrorSource==source?lastError:null};
    }
    public static int TmdbId(BaseItem item)=>int.TryParse(item.GetProviderId(MetadataProvider.Tmdb),NumberStyles.None,CultureInfo.InvariantCulture,out int id)&&id>0?id:0;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15),stoppingToken);
        string previousSource="";
        while(!stoppingToken.IsCancellationRequested){
            var cfg=PluginConfiguration.Current;var source=cfg.Source;var now=DateTimeOffset.UtcNow;
            if(previousSource!=source){retryAfter=DateTimeOffset.MinValue;previousSource=source;}
            var date=now.Hour>=Math.Clamp(cfg.RefreshHourUtc,8,23)?now.Date:now.Date.AddDays(-1);
            bool manual=Interlocked.Exchange(ref requested,0)!=0;
            var saved=GetSnapshot(source);
            bool trending=TrendingCore.IsTrending(source);
            bool due=trending?(saved==null||now-saved.UpdatedAt>=TimeSpan.FromHours(6)):
                (saved==null||string.CompareOrdinal(saved.ExportDate,date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))<0);
            bool automatic=cfg.AutoRefresh && now>=retryAfter && due;
            if((source=="TMDB"||trending&&HasToken)&&(manual||automatic)){
                Interlocked.Exchange(ref running,1);
                try {await RefreshAsync(source,date,stoppingToken);lastError=null;lastErrorSource=null;retryAfter=DateTimeOffset.UtcNow.AddMinutes(30);}
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
                catch(Exception ex){lastError=trending&&ex is HttpRequestException?ex.Message:"Actualisation impossible (voir les journaux Jellyfin).";lastErrorSource=source;retryAfter=DateTimeOffset.UtcNow.AddHours(1);log.LogWarning("Top10 {Source} refresh failed ({ErrorType}); retaining previous snapshot",source,ex.GetType().Name);}
                finally{Interlocked.Exchange(ref running,0);}
            }
            await Task.Delay(TimeSpan.FromSeconds(10),stoppingToken);
        }
    }
    private async Task RefreshAsync(string source,DateTime date,CancellationToken ct){
        var ids=library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=new[]{BaseItemKind.Movie},CollapseBoxSetItems=false,GroupByPresentationUniqueKey=false}).Select(TmdbId).Where(i=>i>0).ToHashSet();
        if(ids.Count==0)throw new InvalidOperationException("No movies with TMDB IDs");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(15));var cancellation=deadline.Token;
        if(TrendingCore.IsTrending(source)){
            var scores=await TrendingCore.ReadAsync(http,source,Volatile.Read(ref token),ids,cancellation);
            var next=new PopularitySnapshot(DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),ids.Count,scores.Count,scores);
            await SaveAsync(source,next,cancellation);
            return;
        }
        for(int attempt=0;attempt<3;attempt++){
            var day=date.AddDays(-attempt);
            var url="https://files.tmdb.org/p/exports/movie_ids_"+day.ToString("MM_dd_yyyy",CultureInfo.InvariantCulture)+".json.gz";
            using var response=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,cancellation);
            if(response.StatusCode==HttpStatusCode.NotFound)continue;
            response.EnsureSuccessStatusCode();
            await using var stream=await response.Content.ReadAsStreamAsync(cancellation);
            var scores=await PopularityCore.ReadAsync(stream,ids,cancellation);
            if(scores.Count==0&&GetSnapshot(source)?.MatchedIds>0)throw new InvalidDataException("No matching films in new export");
            await SaveAsync(source,new PopularitySnapshot(DateTimeOffset.UtcNow,day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),ids.Count,scores.Count,scores),cancellation);
            return;
        }
        throw new HttpRequestException("No recent TMDB daily export available");
    }
    private async Task SaveAsync(string source,PopularitySnapshot next,CancellationToken ct){
        await PopularityCore.SaveAsync(SnapshotPath(source),next,ct);
        snapshots[source]=next;
        log.LogInformation("Top10 updated {Source}: {Matched}/{Total} IDs",source,next.MatchedIds,next.LibraryIds);
    }
    public override void Dispose(){http.Dispose();base.Dispose();}
}
