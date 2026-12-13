using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Jellyfin.Plugin.Top10;

[ApiController]
[Route("Top10/Discover")]
public sealed class DiscoverController(IUserManager users, ILibraryManager library, IDtoService dto, DiscoverHistory history) : ControllerBase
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
        var now=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(Math.Clamp(offsetMinutes,-840,840)));
        var day=DiscoverCore.Day(now);
        var selection=history.GetOrCreate(id,day,previous=>{
            var allowed=root.GetItems(Query()).Items.Where(x=>x.IsVisible(user)).DistinctBy(x=>x.Id).ToDictionary(x=>x.Id);
            var playedQuery=Query();playedQuery.IsPlayed=true;
            var played=root.GetItems(playedQuery).Items.Select(x=>x.Id).ToHashSet();
            // Batch queries to avoid a per-movie database round trip and large SQL parameter sets.
            var people=allowed.Keys.Chunk(200).SelectMany(batch=>library.GetPeopleByItems(batch)).ToDictionary(x=>x.Key,x=>x.Value);
            var movies=allowed.Values.Select(x=>{
                var cast=people.TryGetValue(x.Id,out var list)?list:Array.Empty<PersonInfo>();
                return new DiscoverMovie(x.Id,x.Genres?.ToArray()??Array.Empty<string>(),
                    x.ProductionYear??0,(x.RunTimeTicks??0)/TimeSpan.TicksPerMinute,x.CommunityRating??0,played.Contains(x.Id),
                    cast.Where(p=>p.Type.ToString()=="Actor").Select(p=>p.Name).ToArray(),
                    cast.Where(p=>p.Type.ToString()=="Director").Select(p=>p.Name).ToArray(),
                    x.ProductionLocations?.ToArray(),x.Tags?.ToArray(),x.PremiereDate);
            }).ToArray();
            return DiscoverCore.SelectRows(movies,id,now,history:previous);
        });
        // Stored IDs never bypass current Jellyfin permissions.
        if(selection.Length==0)return Ok(new {Date=day,Rows=Array.Empty<object>(),Title="À découvrir aujourd'hui",Items=Array.Empty<object>()});
        var selectedQuery=Query();selectedQuery.ItemIds=selection.SelectMany(r=>r.Ids).Distinct().ToArray();
        var visible=root.GetItems(selectedQuery).Items.Where(x=>x.IsVisible(user)).DistinctBy(x=>x.Id).ToDictionary(x=>x.Id);
        var rows=selection.Select(r=>new {r.Title,Items=dto.GetBaseItemDtos(r.Ids.Where(visible.ContainsKey).Select(i=>visible[i]).ToArray(),options,user)}).ToArray();
        return Ok(new {Date=day,Rows=rows,rows[0].Title,rows[0].Items});
    }
}
