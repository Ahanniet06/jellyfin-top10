using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
namespace Jellyfin.Plugin.Top10;
public sealed class HomeLayoutFilter : IActionFilter
{
    public static readonly string[] Defaults={"smalllibrarytiles","uniflix-top10","uniflix-discover1","uniflix-discover2","uniflix-discover3","resume","nextup","latestmedia","none","none"};
    private static readonly string[] NativeDefaults={"smalllibrarytiles","resume","resumeaudio","resumebook","livetv","nextup","latestmedia","none","none","none"};
    private static readonly HashSet<string> Choices=new(StringComparer.Ordinal)
        {"uniflix-top10","uniflix-discover1","uniflix-discover2","uniflix-discover3"};
    private static readonly HashSet<string> Native=new(StringComparer.Ordinal)
        {"smalllibrarytiles","librarybuttons","activerecordings","resume","resumeaudio","resumebook","latestmedia","nextup","livetv","none"};
    public static bool Valid(string[]? slots)=>slots is {Length:10}&&slots.All(x=>x!=null&&(Native.Contains(x)||Choices.Contains(x)))&&slots.Where(x=>Choices.Contains(x)).Distinct().Count()==slots.Count(x=>Choices.Contains(x));
    public static string[] DefaultOrder(PluginConfiguration c)=>Valid(c.HomeOrder)?c.HomeOrder:Defaults;
    private static bool Target(FilterContext c)=>string.Equals(c.RouteData.Values["controller"]?.ToString(),"DisplayPreferences",StringComparison.OrdinalIgnoreCase)
        &&string.Equals(c.RouteData.Values["displayPreferencesId"]?.ToString(),"usersettings",StringComparison.OrdinalIgnoreCase)
        &&string.Equals(c.HttpContext.Request.Query["client"].ToString(),"emby",StringComparison.OrdinalIgnoreCase);
    private static string Revision(PluginConfiguration c)=>c.HomeRevision.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static bool Current(Dictionary<string,string?> p,PluginConfiguration c)=>p.GetValueOrDefault("uniflix-revision")==Revision(c)
        ||(c.HomeRevision==0&&!p.ContainsKey("uniflix-revision")&&p.GetValueOrDefault("uniflix-layout")=="1");
    private static string[] Read(Dictionary<string,string?> p)=>Enumerable.Range(0,10).Select(i=>{
        string? value=p.GetValueOrDefault("homesection"+i);
        if(value=="uniflix-clear")return "none";
        if(value!=null&&Choices.Contains(value))return value;
        if((value=="none"||(string.IsNullOrEmpty(value)&&i>=7))&&p.GetValueOrDefault("uniflix-section-"+i) is string custom&&Choices.Contains(custom))return custom;
        return value!=null&&Native.Contains(value)?value:NativeDefaults[i];
    }).ToArray();
    private static void Write(Dictionary<string,string?> p,string[] slots,PluginConfiguration c,bool personal){
        var seen=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<10;i++){
            string key="uniflix-section-"+i, value=slots[i];
            p.Remove(key);
            if(Choices.Contains(value)){
                if(seen.Add(value))p[key]=value;
                p["homesection"+i]="none";
            }else p["homesection"+i]=value;
        }
        p["uniflix-layout"]="1";p["uniflix-revision"]=Revision(c);p["uniflix-mode"]=personal?"personal":"default";
    }
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if(!Target(context)||!HttpMethods.IsPost(context.HttpContext.Request.Method)||context.ActionArguments.Values.OfType<DisplayPreferencesDto>().FirstOrDefault() is not { } dto)return;
        var p=dto.CustomPrefs;var c=PluginConfiguration.Current;var defaults=DefaultOrder(c);
        // Ignore outdated home layouts after an admin reset, but preserve all unrelated settings.
        if(!Current(p,c)){Write(p,defaults,c,false);return;}
        var order=Read(p);
        Write(p,order,c,!order.SequenceEqual(defaults));
    }
    public void OnActionExecuted(ActionExecutedContext context)
    {
        if(!Target(context)||!HttpMethods.IsGet(context.HttpContext.Request.Method)||context.Result is not ObjectResult {Value:DisplayPreferencesDto dto})return;
        var p=dto.CustomPrefs;var c=PluginConfiguration.Current;
        bool personal=Current(p,c)&&p.GetValueOrDefault("uniflix-layout")=="1"&&p.GetValueOrDefault("uniflix-mode")!="default";
        Write(p,personal?Read(p):DefaultOrder(c),c,personal);
    }
}
