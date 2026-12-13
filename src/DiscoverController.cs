using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Jellyfin.Plugin.Top10;

[ApiController]
[Route("Top10/Discover")]
public sealed class DiscoverController(IUserManager users, ILibraryManager library, IDtoService dto) : ControllerBase
{
    [Authorize]
    [HttpGet]
    [ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
    public IActionResult Items([FromQuery] int offsetMinutes=0)
    {
        if(!Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value,out var id)||id==Guid.Empty)return Forbid();
        var user=users.GetUserById(id);
        if(user is null)return Forbid();
        var options=new DtoOptions();
        InternalItemsQuery Query()=>new(user){
            Recursive=true,IncludeItemTypes=new[]{BaseItemKind.Movie},
            CollapseBoxSetItems=false,GroupByPresentationUniqueKey=false,DtoOptions=options
        };
        var root=library.GetUserRootFolder();
        var allowed=root.GetItems(Query()).Items.Where(x=>x.IsVisible(user)).DistinctBy(x=>x.Id).ToDictionary(x=>x.Id);
        var playedQuery=Query();playedQuery.IsPlayed=true;
        var played=root.GetItems(playedQuery).Items.Select(x=>x.Id).ToHashSet();
        var movies=allowed.Values.Select(x=>new DiscoverMovie(x.Id,x.Genres?.ToArray()??Array.Empty<string>(),
            x.ProductionYear??0,(x.RunTimeTicks??0)/TimeSpan.TicksPerMinute,x.CommunityRating??0,played.Contains(x.Id))).ToArray();
        var now=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(Math.Clamp(offsetMinutes,-840,840)));
        var selection=DiscoverCore.Select(movies,id,now);
        return Ok(new {selection.Title,Items=dto.GetBaseItemDtos(selection.Ids.Select(i=>allowed[i]).ToArray(),options,user)});
    }
}
