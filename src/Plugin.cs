using System.Runtime.InteropServices;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
[assembly: Guid("f605f532-27bf-47b6-899b-5ca54c160a02")]
namespace Jellyfin.Plugin.Top10;
public sealed class Plugin : BasePlugin
{
    public Plugin()
    {
        var assembly = typeof(Plugin).Assembly;
        var location = assembly.Location;
        SetAttributes(location, Path.GetDirectoryName(location)!, assembly.GetName().Version!);
    }

    public override string Name => "Top 10";
    public override string Description => "Weekly most watched movies on Jellyfin Web.";
    public override Guid Id => new("f605f532-27bf-47b6-899b-5ca54c160a02");
}
public sealed class Registrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost applicationHost)
    {
        services.AddSingleton<RankingStore>();
        services.AddHostedService<PlaybackTracker>();
        services.AddTransient<IStartupFilter, WebInjection>();
    }
}
