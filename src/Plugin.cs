using System.Runtime.InteropServices;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
[assembly: Guid("f605f532-27bf-47b6-899b-5ca54c160a02")]
namespace Jellyfin.Plugin.Top10;
public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static Plugin? Instance { get; private set; }
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer) : base(applicationPaths, xmlSerializer)
    {
        var assembly = typeof(Plugin).Assembly;
        var location = assembly.Location;
        SetAttributes(location, Path.GetDirectoryName(location)!, assembly.GetName().Version!);
        Instance = this;
    }

    public override string Name => "Top 10";
    public override string Description => "TMDB popularity and local rankings on Jellyfin Web.";
    public IEnumerable<PluginPageInfo> GetPages() => new[] { new PluginPageInfo { Name = "Top10Settings", DisplayName = "Top 10", EmbeddedResourcePath = "Top10.settings.html" } };
    public override Guid Id => new("f605f532-27bf-47b6-899b-5ca54c160a02");
}
public sealed class Registrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost applicationHost)
    {
        services.AddSingleton<RankingStore>();
        services.AddSingleton<DiscoverHistory>();
        services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(o=>o.Filters.Add(new HomeLayoutFilter()));
        services.AddSingleton<PopularityService>();
        services.AddHostedService<PopularityService>(sp => sp.GetRequiredService<PopularityService>());
        services.AddHostedService<PlaybackTracker>();
        services.AddTransient<IStartupFilter, WebInjection>();
    }
}
