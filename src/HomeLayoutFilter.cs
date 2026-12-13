using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
namespace Jellyfin.Plugin.Top10;
public sealed class HomeLayoutFilter : IActionFilter
{
    private static readonly HashSet<string> Choices=new(StringComparer.Ordinal)
        {"uniflix-top10","uniflix-discover1","uniflix-discover2","uniflix-discover3"};
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if(!string.Equals(context.RouteData.Values["controller"]?.ToString(),"DisplayPreferences",StringComparison.OrdinalIgnoreCase)
            ||!HttpMethods.IsPost(context.HttpContext.Request.Method)
            ||!string.Equals(context.RouteData.Values["displayPreferencesId"]?.ToString(),"usersettings",StringComparison.OrdinalIgnoreCase)
            ||!string.Equals(context.HttpContext.Request.Query["client"].ToString(),"emby",StringComparison.OrdinalIgnoreCase))return;
        if(context.ActionArguments.Values.OfType<DisplayPreferencesDto>().FirstOrDefault() is not { } dto)return;
        var prefs=dto.CustomPrefs;
        for(int i=0;i<10;i++){
            string native="homesection"+i, custom="uniflix-section-"+i;
            if(!prefs.TryGetValue(native,out var value))continue;
            if(value!=null&&Choices.Contains(value)){
                prefs[native]="none";prefs[custom]=value;prefs["uniflix-layout"]="1";
            }else if(value=="uniflix-clear"){
                prefs[native]="none";prefs.Remove(custom);prefs["uniflix-layout"]="1";
            }else if(value!="none"&&!(string.IsNullOrEmpty(value)&&i>=7)){
                prefs.Remove(custom);
            }else if(prefs.TryGetValue(custom,out var old)&&!Choices.Contains(old)){
                prefs.Remove(custom);
            }
        }
    }
    public void OnActionExecuted(ActionExecutedContext context){}
}
