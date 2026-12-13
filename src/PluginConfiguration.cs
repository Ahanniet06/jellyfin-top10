using MediaBrowser.Model.Plugins;
namespace Jellyfin.Plugin.Top10;
public sealed class PluginConfiguration : BasePluginConfiguration
{
    public int MovieCount { get; set; } = 10;
    public string Title { get; set; } = "";
    public string Source { get; set; } = "TMDB";
    public bool AutoRefresh { get; set; } = true;
    public int RefreshHourUtc { get; set; } = 9;
    public string[] HomeOrder { get; set; } = new[] {"smalllibrarytiles","uniflix-top10","uniflix-discover1","uniflix-discover2","uniflix-discover3","resume","nextup","latestmedia","none","none"};
    public long HomeRevision { get; set; }
    public static PluginConfiguration Current => Plugin.Instance?.Configuration ?? new();
    public int Limit => Math.Clamp(MovieCount, 5, 50);
    public string Heading => string.IsNullOrWhiteSpace(Title) ? Source switch {
        "Local"=>$"Top {Limit} sur ce serveur",
        "TrendingDay"=>$"Top {Limit} des tendances du jour (TMDB)",
        "TrendingWeek"=>$"Top {Limit} des tendances de la semaine (TMDB)",
        _=>$"Top {Limit} des films populaires (TMDB)"
    } : Title.Trim();
}
