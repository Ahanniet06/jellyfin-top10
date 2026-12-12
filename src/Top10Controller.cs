using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Jellyfin.Plugin.Top10;
[ApiController]
[Route("Top10")]
public sealed class Top10Controller(RankingStore store, IUserManager users, ILibraryManager library, IDtoService dto) : ControllerBase
{
    [Authorize]
    [HttpGet("Items")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Items()
    {
        if (!Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var id) || id == Guid.Empty) return Forbid();
        var user = users.GetUserById(id);
        if (user is null) return Forbid();
        var ordered = store.GetRanked();
        if (ordered.Length == 0) return Ok(new { Items = Array.Empty<object>() });
        var options = new DtoOptions();
        // Use the same user-root query as the normal Items endpoint. Never accept a caller-supplied user id.
        var allowed = library.GetUserRootFolder().GetItems(new InternalItemsQuery(user)
        {
            Recursive = true, ItemIds = ordered, IncludeItemTypes = new[] { BaseItemKind.Movie },
            CollapseBoxSetItems = false, GroupByPresentationUniqueKey = false, DtoOptions = options
        }).Items.Where(i => i.IsVisible(user)).ToDictionary(i => i.Id);
        var selected = ordered.Where(allowed.ContainsKey).Take(10).Select(i => allowed[i]).ToArray();
        return Ok(new { Items = dto.GetBaseItemDtos(selected, options, user) });
    }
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
