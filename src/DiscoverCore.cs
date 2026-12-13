using System.Security.Cryptography;
using System.Text;
namespace Jellyfin.Plugin.Top10;

public sealed record DiscoverMovie(Guid Id, string[] Genres, int Year, long Minutes, double Rating, bool Played);
public sealed record DiscoverSelection(string Title, Guid[] Ids);
public static class DiscoverCore
{
    private static ulong Score(string seed, Guid id) =>
        System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(seed + "|" + id)));
    public static DiscoverSelection Select(IReadOnlyCollection<DiscoverMovie> movies, Guid user, DateTimeOffset now, int limit=16)
    {
        var seed = $"{user:N}|{now:yyyy-MM-dd}|{now.Hour / 6}";
        var unseen = movies.Where(x => !x.Played).DistinctBy(x=>x.Id).ToArray();
        if (unseen.Length == 0) return new("À découvrir de nouveau", movies.DistinctBy(x=>x.Id).OrderBy(x=>Score(seed,x.Id)).Take(limit).Select(x=>x.Id).ToArray());
        var rules = new List<(string Title, Func<DiscoverMovie,bool> Match)>();
        void Add(string title, Func<DiscoverMovie,bool> match) => rules.Add((title,match));
        bool Genre(DiscoverMovie x, params string[] genres) => x.Genres.Any(g=>genres.Contains(g,StringComparer.OrdinalIgnoreCase));
        if(now.Month==12) Add("La magie de Noël", x=>Genre(x,"Christmas","Noël","Holiday"));
        if(now.Hour>=18 || now.Hour<6) Add("Un film avant de dormir",x=>x.Minutes is >0 and <=90);
        if(now.Hour>=18 || now.Hour<6) Add("Frissons en soirée",x=>Genre(x,"Horror","Horreur","Thriller"));
        if(now.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday) Add("Les incontournables du week-end",x=>x.Rating>=7.5);
        if(now.DayOfWeek==DayOfWeek.Sunday) Add("Un dimanche sous la couette",x=>Genre(x,"Comedy","Comédie","Family","Familial","Animation","Romance"));
        var favorite = movies.Where(x=>x.Played).SelectMany(x=>x.Genres.Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(g=>g,StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        if(favorite != null) Add("Parce que vous aimez : "+favorite.Key,x=>Genre(x,favorite.Key));
        Add("Retour dans les années 2000",x=>x.Year is >=2000 and <=2009);
        Add("Les années 90",x=>x.Year is >=1990 and <=1999);
        Add("Les films les mieux notés que vous avez manqués",x=>x.Rating>=7.5);
        Add("Envie d'évasion ?",x=>Genre(x,"Adventure","Aventure","Fantasy","Fantastique","Science Fiction","Science-fiction"));
        Add("Place à l'action",x=>Genre(x,"Action","Thriller"));
        Add("À découvrir aujourd'hui",x=>true);
        var viable = rules.Select(r=>(r.Title, Items:unseen.Where(r.Match).ToArray())).Where(r=>r.Items.Length>=Math.Min(6,unseen.Length)).ToArray();
        var chosen = viable[(int)(Score(seed,Guid.Empty)%(ulong)viable.Length)];
        return new(chosen.Title,chosen.Items.OrderBy(x=>Score(seed+"|"+chosen.Title,x.Id)).Take(limit).Select(x=>x.Id).ToArray());
    }
}
