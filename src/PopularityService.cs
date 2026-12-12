using System.Globalization;
using System.Net;
using System.Text.Json;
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
    private readonly string path;
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect=false }) { Timeout=TimeSpan.FromMinutes(10) };
    private PopularitySnapshot? snapshot;
    private int requested,running;
    private string? lastError;
    private DateTimeOffset retryAfter;
    public PopularityService(IServerApplicationPaths paths,ILibraryManager library,ILogger<PopularityService> log)
    {
        this.library=library;this.log=log;
        path=Path.Combine(paths.DataPath,"top10-popularity.json");
        try {
            if(File.Exists(path))snapshot=JsonSerializer.Deserialize<PopularitySnapshot>(File.ReadAllText(path));
            if(File.Exists(path+".tmp"))File.Delete(path+".tmp");
        }catch(Exception ex){log.LogWarning(ex,"Top10 could not load popularity snapshot");}
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Jellyfin-Top10/1.3");
    }
    public PopularitySnapshot? Snapshot=>Volatile.Read(ref snapshot);
    public bool QueueRefresh()=>Volatile.Read(ref running)==0 && Interlocked.Exchange(ref requested,1)==0;
    public object Status(){
        var s=Snapshot;
        return new {Running=Volatile.Read(ref running)!=0,Queued=Volatile.Read(ref requested)!=0,LastUpdated=s?.UpdatedAt,ExportDate=s?.ExportDate,LibraryIds=s?.LibraryIds??0,MatchedIds=s?.MatchedIds??0,LastError=lastError};
    }
    public static int TmdbId(BaseItem item)=>int.TryParse(item.GetProviderId(MetadataProvider.Tmdb),NumberStyles.None,CultureInfo.InvariantCulture,out int id)&&id>0?id:0;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(15),stoppingToken);
        while(!stoppingToken.IsCancellationRequested){
            var cfg=PluginConfiguration.Current;var now=DateTimeOffset.UtcNow;
            var date=now.Hour>=Math.Clamp(cfg.RefreshHourUtc,8,23)?now.Date:now.Date.AddDays(-1);
            bool manual=Interlocked.Exchange(ref requested,0)!=0;
            bool automatic=cfg.AutoRefresh && cfg.Source!="Local" && now>=retryAfter &&
                (Snapshot==null||string.CompareOrdinal(Snapshot.ExportDate,date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))<0);
            if(manual||automatic){
                Interlocked.Exchange(ref running,1);
                try {await RefreshAsync(date,stoppingToken);lastError=null;retryAfter=DateTimeOffset.UtcNow.AddMinutes(30);}
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
                catch(Exception ex){lastError="Actualisation impossible (voir les journaux Jellyfin).";retryAfter=DateTimeOffset.UtcNow.AddHours(1);log.LogWarning(ex,"Top10 refresh failed; retaining previous snapshot");}
                finally{Interlocked.Exchange(ref running,0);}
            }
            await Task.Delay(TimeSpan.FromSeconds(10),stoppingToken);
        }
    }
    private async Task RefreshAsync(DateTime date,CancellationToken ct){
        var ids=library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=new[]{BaseItemKind.Movie},CollapseBoxSetItems=false,GroupByPresentationUniqueKey=false}).Select(TmdbId).Where(i=>i>0).ToHashSet();
        if(ids.Count==0)throw new InvalidOperationException("No movies with TMDB IDs");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(15));var token=deadline.Token;
        for(int attempt=0;attempt<3;attempt++){
            var day=date.AddDays(-attempt);
            var url="https://files.tmdb.org/p/exports/movie_ids_"+day.ToString("MM_dd_yyyy",CultureInfo.InvariantCulture)+".json.gz";
            using var response=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token);
            if(response.StatusCode==HttpStatusCode.NotFound)continue;
            response.EnsureSuccessStatusCode();
            await using var stream=await response.Content.ReadAsStreamAsync(token);
            var scores=await PopularityCore.ReadAsync(stream,ids,token);
            if(scores.Count==0&&Snapshot?.MatchedIds>0)throw new InvalidDataException("No matching films in new export");
            var next=new PopularitySnapshot(DateTimeOffset.UtcNow,day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),ids.Count,scores.Count,scores);
            await PopularityCore.SaveAsync(path,next,token);
            Volatile.Write(ref snapshot,next);
            log.LogInformation("Top10 updated TMDB popularity: {Matched}/{Total} IDs, export {Date}",scores.Count,ids.Count,next.ExportDate);
            return;
        }
        throw new HttpRequestException("No recent TMDB daily export available");
    }
    public override void Dispose(){http.Dispose();base.Dispose();}
}
