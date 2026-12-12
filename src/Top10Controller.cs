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
        var allowed = library.GetUserRootFolder().GetItems(new InternalItemsQuery(user)
        {
            Recursive = true, IncludeItemTypes = new[]{ BaseItemKind.Movie },
            CollapseBoxSetItems = false, GroupByPresentationUniqueKey = false, DtoOptions = options
        }).Items.Where(i=>i.IsVisible(user)).DistinctBy(i=>i.Id).ToDictionary(i=>i.Id);
        var snap=popularity.Snapshot;
        BaseItem[] selected;
        if(cfg.Source=="Local") selected=store.GetRanked().Where(allowed.ContainsKey).Take(cfg.Limit).Select(i=>allowed[i]).ToArray();
        else selected=snap==null?Array.Empty<BaseItem>():allowed.Values
            .Select(i=>(Item:i,Tmdb:PopularityService.TmdbId(i)))
            .Where(x=>x.Tmdb>0&&snap.Scores.ContainsKey(x.Tmdb))
            .OrderByDescending(x=>snap.Scores[x.Tmdb]).ThenBy(x=>x.Tmdb).ThenBy(x=>x.Item.Id)
            .DistinctBy(x=>x.Tmdb).Take(cfg.Limit).Select(x=>x.Item).ToArray();
        return Ok(new {Items=dto.GetBaseItemDtos(selected,options,user),Title=cfg.Heading,
            EmptyMessage=cfg.Source=="Local"?"Le classement se remplira après les premiers visionnages.":snap==null?"Le classement TMDB sera disponible après la première actualisation.":"Aucun film disponible avec un identifiant TMDB correspondant."});
    }
    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpGet("Settings")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Settings() => Ok(PluginConfiguration.Current);

    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpPost("Settings")]
    public IActionResult SaveSettings([FromBody] PluginConfiguration config)
    {
        if (config.MovieCount < 5 || config.MovieCount > 50 || config.RefreshHourUtc < 8 || config.RefreshHourUtc > 23 ||
            (config.Source != "TMDB" && config.Source != "Local") || (config.Title?.Length ?? 0) > 120)
            return BadRequest("Invalid Top10 settings");
        var plugin = Plugin.Instance;
        if (plugin is null) return StatusCode(503);
        config.Title = config.Title?.Trim() ?? "";
        plugin.UpdateConfiguration(config);
        return Ok(plugin.Configuration);
    }

    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpGet("Status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Status() => Ok(popularity.Status());
    [Authorize(Policy = Policies.RequiresElevation)]
    [HttpPost("Refresh")]
    public IActionResult Refresh() { popularity.QueueRefresh(); return Accepted(popularity.Status()); }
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
