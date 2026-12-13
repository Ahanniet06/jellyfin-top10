using Jellyfin.Data.Enums;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Jellyfin.Plugin.Top10;
[ApiController]
[Route("Top10")]
public sealed class Top10Controller(RankingStore store, PopularityService popularity, IUserManager users, ILibraryManager library, IDtoService dto) : ControllerBase
{
    // Cache only global ranked IDs, never a user's authorization decision or DTOs.
    private static readonly object SettingsLock = new();
    private static readonly object CandidateLock = new();
    private static PopularitySnapshot? cachedSnapshot;
    private static string? cachedSource;
    private static DateTimeOffset cachedUntil;
    private static (Guid Id,int Tmdb)[] cachedCandidates = Array.Empty<(Guid,int)>();

    private (Guid Id,int Tmdb)[] Candidates(string source, PopularitySnapshot? snap)
    {
        if(snap is null)return Array.Empty<(Guid,int)>();
        lock(CandidateLock){
            if(ReferenceEquals(snap,cachedSnapshot)&&source==cachedSource&&DateTimeOffset.UtcNow<cachedUntil)return cachedCandidates;
            cachedCandidates=library.GetItemList(new InternalItemsQuery{
                Recursive=true,IncludeItemTypes=new[]{BaseItemKind.Movie},CollapseBoxSetItems=false,GroupByPresentationUniqueKey=false
            }).Select(i=>(Id:i.Id,Tmdb:PopularityService.TmdbId(i)))
              .Where(x=>x.Tmdb>0&&snap.Scores.ContainsKey(x.Tmdb))
              .OrderByDescending(x=>snap.Scores[x.Tmdb]).ThenBy(x=>x.Tmdb).ThenBy(x=>x.Id).ToArray();
            cachedSource=source;cachedSnapshot=snap;cachedUntil=DateTimeOffset.UtcNow.AddMinutes(2);
            return cachedCandidates;
        }
    }

    [Authorize]
    [HttpGet("Items")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Items()
    {
        if (!Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var id) || id == Guid.Empty) return Forbid();
        var user = users.GetUserById(id);
        if (user is null) return Forbid();
        var cfg = PluginConfiguration.Current;
        var options = new DtoOptions();
        var snap=popularity.GetSnapshot(cfg.Source);
        var candidates=cfg.Source=="Local"?store.GetRanked().Select(i=>(Id:i,Tmdb:0)).ToArray():Candidates(cfg.Source,snap);
        var selected=new List<BaseItem>();
        var seen=new HashSet<int>();
        // Limit each permission-aware query, preserving the global order and filling
        // past inaccessible movies/duplicate TMDB IDs without scanning the full library.
        foreach(var batch in candidates.Chunk(100)){
            var ids=batch.Select(x=>x.Id).Distinct().ToArray();
            var allowed=library.GetUserRootFolder().GetItems(new InternalItemsQuery(user){
                Recursive=true,IncludeItemTypes=new[]{BaseItemKind.Movie},ItemIds=ids,
                CollapseBoxSetItems=false,GroupByPresentationUniqueKey=false,DtoOptions=options
            }).Items.Where(i=>i.IsVisible(user)).DistinctBy(i=>i.Id).ToDictionary(i=>i.Id);
            foreach(var candidate in batch){
                if(!allowed.TryGetValue(candidate.Id,out var item))continue;
                if(cfg.Source!="Local"&&!seen.Add(candidate.Tmdb))continue;
                selected.Add(item);
                if(selected.Count>=cfg.Limit)break;
            }
            if(selected.Count>=cfg.Limit)break;
        }
        return Ok(new {Items=dto.GetBaseItemDtos(selected.ToArray(),options,user),Title=cfg.Heading,
            EmptyMessage=cfg.Source=="Local"?"Le classement se remplira après les premiers visionnages.":snap==null?(TrendingCore.IsTrending(cfg.Source)&&!popularity.HasToken?"Les tendances TMDB nécessitent une configuration administrateur.":"Le classement TMDB sera disponible après la première actualisation."):"Aucun film de votre médiathèque dans ce classement."});
    }
    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpGet("Settings")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Settings() => Ok(SettingsView());
    private object SettingsView(){var c=PluginConfiguration.Current;return new {c.Source,c.MovieCount,c.Title,c.AutoRefresh,c.RefreshHourUtc,HasTmdbToken=popularity.HasToken};}
    public sealed class SettingsInput {
        public string Source {get;set;}="TMDB";
        public int MovieCount {get;set;}=10;
        public string? Title {get;set;}
        public bool AutoRefresh {get;set;}=true;
        public int RefreshHourUtc {get;set;}=9;
        public string? TmdbToken {get;set;}
        public bool ClearTmdbToken {get;set;}
    }

    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpPost("Settings")]
    public IActionResult SaveSettings([FromBody] SettingsInput config)
    {
        if (config.MovieCount < 5 || config.MovieCount > 50 || config.RefreshHourUtc < 8 || config.RefreshHourUtc > 23 ||
            (config.Source != "TMDB" && config.Source != "Local" && !TrendingCore.IsTrending(config.Source)) || (config.Title?.Length ?? 0) > 120)
            return BadRequest("Invalid Top10 settings");
        var plugin = Plugin.Instance;
        if (plugin is null) return StatusCode(503);
        var newToken=config.TmdbToken?.Trim();
        if(newToken is {Length:>4096} || (newToken is {Length:>0} && newToken.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='.'||c=='_'||c=='-'||c=='='))))return BadRequest("Invalid TMDB read access token");
        bool changed=config.ClearTmdbToken||!string.IsNullOrEmpty(newToken);
        if(TrendingCore.IsTrending(config.Source)&&(config.ClearTmdbToken||(!popularity.HasToken&&string.IsNullOrEmpty(newToken))))return BadRequest("TMDB read access token required for trending");
        if(config.ClearTmdbToken)popularity.SetToken("");
        else if(!string.IsNullOrEmpty(newToken))popularity.SetToken(newToken);
        string previous;
        lock(SettingsLock){
            var existing=plugin.Configuration;previous=existing.Source;
            plugin.UpdateConfiguration(new PluginConfiguration {Source=config.Source,MovieCount=config.MovieCount,Title=config.Title?.Trim()??"",AutoRefresh=config.AutoRefresh,RefreshHourUtc=config.RefreshHourUtc,HomeOrder=existing.HomeOrder,HomeRevision=existing.HomeRevision});
        }
        if(config.Source!="Local"&&(changed||previous!=config.Source))popularity.QueueRefresh();
        return Ok(SettingsView());
    }

    public sealed class HomeLayoutInput { public string[]? Slots {get;set;} public bool ApplyToAll {get;set;} }
    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpGet("HomeLayout")]
    [ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
    public IActionResult HomeLayout(){var c=PluginConfiguration.Current;return Ok(new {Slots=HomeLayoutFilter.DefaultOrder(c),Revision=c.HomeRevision});}
    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpPost("HomeLayout")]
    public IActionResult SaveHomeLayout([FromBody] HomeLayoutInput input)
    {
        if(!HomeLayoutFilter.Valid(input.Slots))return BadRequest("Invalid home order");
        var plugin=Plugin.Instance;if(plugin==null)return StatusCode(503);
        lock(SettingsLock){
            var c=plugin.Configuration;
            plugin.UpdateConfiguration(new PluginConfiguration {Source=c.Source,MovieCount=c.MovieCount,Title=c.Title,AutoRefresh=c.AutoRefresh,RefreshHourUtc=c.RefreshHourUtc,HomeOrder=input.Slots!,HomeRevision=input.ApplyToAll?checked(c.HomeRevision+1):c.HomeRevision});
            return HomeLayout();
        }
    }

    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpGet("Status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Status() => Ok(popularity.Status());
    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpPost("Refresh")]
    public IActionResult Refresh() { var source=PluginConfiguration.Current.Source; if(source=="Local"||TrendingCore.IsTrending(source)&&!popularity.HasToken)return BadRequest("External ranking not configured"); popularity.QueueRefresh(); return Accepted(popularity.Status()); }
    [AllowAnonymous]
    [HttpGet("HomeScript")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult HomeScript()
    {
        using var stream = typeof(Top10Controller).Assembly.GetManifestResourceStream("Top10.home.js")!;
        using var reader = new StreamReader(stream);
        return Content(reader.ReadToEnd(), "application/javascript; charset=utf-8");
    }
}
