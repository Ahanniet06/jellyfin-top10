using System.Security.Cryptography;
using System.Text;
using System.Globalization;
namespace Jellyfin.Plugin.Top10;

public sealed record DiscoverMovie(Guid Id, string[] Genres, int Year, long Minutes, double Rating, bool Played,
    string[]? Actors=null, string[]? Directors=null, string[]? Countries=null, string[]? Tags=null, DateTime? Premiere=null);
public sealed record DiscoverSelection(string Title, Guid[] Ids, string? Family=null);
public sealed record DiscoverDay(string Date, DiscoverSelection Selection, DiscoverSelection[]? Rows=null)
{
    public DiscoverSelection[] AllRows()=>Rows??new[]{Selection};
}
public static class DiscoverCore
{
    private static ulong Score(string seed, string value) =>
        System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(seed+"|"+value)));
    public static string Day(DateTimeOffset now)=>now.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private sealed record Rule(string Title,string Family,DiscoverMovie[] Items,int Priority);
    public static DiscoverSelection Select(IReadOnlyCollection<DiscoverMovie> movies, Guid user, DateTimeOffset now, int limit=16,
        IReadOnlyCollection<DiscoverDay>? history=null, IReadOnlyCollection<DiscoverSelection>? current=null)
    {
        limit=Math.Clamp(limit,1,50);
        var day=Day(now);var seed=$"{user:N}|{day}";
        var all=movies.DistinctBy(x=>x.Id).ToArray();
        var pool=all.Where(x=>!x.Played).ToArray();
        if(pool.Length==0)pool=all;
        var used=(current??Array.Empty<DiscoverSelection>()).SelectMany(r=>r.Ids).ToHashSet();
        pool=pool.Where(x=>!used.Contains(x.Id)).ToArray();
        if(pool.Length==0)return new("À découvrir aujourd'hui",Array.Empty<Guid>());
        var previous=(history??Array.Empty<DiscoverDay>()).Where(h=>string.CompareOrdinal(h.Date,day)<0).OrderByDescending(h=>h.Date).ToArray();
        var recentTitles=previous.Take(14).SelectMany(h=>h.AllRows()).Select(r=>r.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var recentFilms=previous.Take(7).SelectMany(h=>h.AllRows()).SelectMany(r=>r.Ids).ToHashSet();
        var rules=new List<Rule>();
        int minimum=Math.Min(6,pool.Length);
        void Add(string title,string family,Func<DiscoverMovie,bool> match,int priority=0){
            var items=pool.Where(match).ToArray();
            if(items.Length>=minimum)rules.Add(new(title,family,items,priority));
        }
        bool Has(string[]? values,params string[] terms)=>values?.Any(g=>terms.Contains(g,StringComparer.OrdinalIgnoreCase))==true;
        bool Genre(DiscoverMovie x,params string[] genres)=>Has(x.Genres,genres);
        bool Tag(DiscoverMovie x,params string[] tags)=>Has(x.Tags,tags);
        if(now.Month==12)Add("La magie de Noël","saison",x=>Tag(x,"Christmas","Noël","Christmas movie","Christmas holiday")||Genre(x,"Christmas","Noël"),now.Day>=24&&now.Day<=25?3:1);
        if(now.Month==10)Add("Frissons d'Halloween","saison",x=>Genre(x,"Horror","Horreur"),now.Day==31?3:1);
        if(now.Month==2&&now.Day==14)Add("Une soirée en amoureux","saison",x=>Genre(x,"Romance"),3);
        if(now.DayOfWeek==DayOfWeek.Sunday)Add("Un dimanche sous la couette","contextuel",x=>Genre(x,"Comedy","Comédie","Family","Familial","Animation","Romance"));
        if(now.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday)Add("Les incontournables du week-end","contextuel",x=>x.Rating>=7.5);
        Add("Un film en moins de 90 minutes","format",x=>x.Minutes is >0 and <=90);
        Add("Les grandes épopées","format",x=>x.Minutes>=150);
        Add("Les chefs-d'œuvre","notes",x=>x.Rating>=8.5);
        Add("Les films les mieux notés que vous avez manqués","notes",x=>!x.Played&&x.Rating>=7.5);
        Add("Les classiques du cinéma","époque",x=>x.Year is >0 and <1980);
        Add("Adrénaline pure","genre",x=>Genre(x,"Action"));
        Add("Les films qui retournent le cerveau","thème",x=>Tag(x,"psychological thriller","psychological","mind-bending","thriller psychologique"));
        Add("Une fin que vous n'oublierez pas","thème",x=>Tag(x,"plot twist","twist ending","surprise ending"));
        Add("Direction l'espace","thème",x=>Tag(x,"space","outer space","space travel","space exploration","espace"));
        Add("L'art du braquage","thème",x=>Tag(x,"heist","bank robbery","robbery","braquage"));
        Add("Aux frontières du réel","genre",x=>Genre(x,"Mystery","Mystère","Fantasy","Fantastique"));
        Add("Les films qui font réfléchir","thème",x=>Tag(x,"philosophy","philosophical","existentialism","philosophie"));
        Add("Quand l'histoire devient cinéma","genre",x=>Genre(x,"History","Histoire"));
        Add("Inspirés de faits réels","thème",x=>Tag(x,"based on true story","based on a true story","true story","biography","histoire vraie"));
        Add("Envie d'évasion ?","genre",x=>Genre(x,"Adventure","Aventure","Fantasy","Fantastique","Science Fiction","Science-fiction"));
        Add("Frissons garantis","genre",x=>Genre(x,"Horror","Horreur","Thriller"));
        var favorite=all.Where(x=>x.Played).SelectMany(x=>x.Genres.Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(g=>g,StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        if(favorite!=null)Add("Parce que vous aimez : "+favorite.Key,"personnalisé",x=>Genre(x,favorite.Key));
        // Build indexed groups in one pass rather than scanning the catalog per person.
        void Groups(Func<DiscoverMovie,IEnumerable<string>> values,Func<string,string> title,string family){
            foreach(var group in pool.SelectMany(m=>values(m).Where(v=>!string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).Select(v=>(Name:v.Trim(),Movie:m)))
                .GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase)){
                var items=group.Select(x=>x.Movie).DistinctBy(x=>x.Id).ToArray();
                if(items.Length>=minimum)rules.Add(new(title(group.Key),family,items,0));
            }
        }
        Groups(x=>x.Actors??Array.Empty<string>(),v=>"Une soirée avec "+v,"acteur");
        Groups(x=>x.Directors??Array.Empty<string>(),v=>"L'univers de "+v,"réalisateur");
        Groups(x=>x.Countries??Array.Empty<string>(),v=>"Destination : "+v,"pays");
        Groups(x=>x.Genres,v=>"Les incontournables : "+v,"genre");
        Groups(x=>x.Year>0?new[]{x.Year.ToString(CultureInfo.InvariantCulture)}:Array.Empty<string>(),v=>"Le meilleur de "+v,"année");
        Groups(x=>x.Year>0?new[]{(x.Year/10*10).ToString(CultureInfo.InvariantCulture)}:Array.Empty<string>(),v=>"Retour dans les années "+v,"époque");
        for(int years=10;years<=50;years+=10){
            int year=now.Year-years;
            Add("Il y a "+years+" ans au cinéma","anniversaire",x=>x.Year==year);
        }
        Add("À découvrir aujourd'hui","général",x=>true);
        var currentTitles=(current??Array.Empty<DiscoverSelection>()).Select(r=>r.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentFamilies=(current??Array.Empty<DiscoverSelection>()).Select(r=>r.Family).ToHashSet();
        var distinct=rules.Where(r=>!currentTitles.Contains(r.Title)).ToArray();
        if(distinct.Length==0)return new("À découvrir aujourd'hui",Array.Empty<Guid>());
        var eligible=distinct.Where(r=>!recentTitles.Contains(r.Title)).ToArray();
        if(eligible.Length==0)eligible=distinct;
        var diverse=eligible.Where(r=>!currentFamilies.Contains(r.Family)).ToArray();
        if(diverse.Length>0)eligible=diverse;
        var priority=eligible.Max(r=>r.Priority);
        // Calendar specials have priority on the actual holiday; regular seasonal rows
        // participate in the ordinary rotation so December does not become repetitive.
        if(priority>=3)eligible=eligible.Where(r=>r.Priority==priority).ToArray();
        var families=eligible.GroupBy(r=>r.Family).OrderBy(g=>g.Key,StringComparer.Ordinal).ToArray();
        var family=families[(int)(Score(seed,"family")%(ulong)families.Length)];
        var chosen=family.OrderBy(r=>Score(seed,r.Title)).ThenBy(r=>r.Title,StringComparer.Ordinal).First();
        return new(chosen.Title,chosen.Items.OrderBy(x=>recentFilms.Contains(x.Id)).ThenBy(x=>Score(seed+"|"+chosen.Title,x.Id.ToString("N"))).Take(limit).Select(x=>x.Id).ToArray(),chosen.Family);
    }
    public static DiscoverSelection[] SelectRows(IReadOnlyCollection<DiscoverMovie> movies,Guid user,DateTimeOffset now,
        IReadOnlyCollection<DiscoverDay>? history=null,int count=3,int limit=16)
    {
        var rows=new List<DiscoverSelection>();
        for(int i=0;i<Math.Clamp(count,1,5);i++){
            var row=Select(movies,user,now,limit,history,rows);
            if(row.Ids.Length==0)break;
            rows.Add(row);
        }
        return rows.ToArray();
    }
}
