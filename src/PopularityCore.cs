using System.IO.Compression;
using System.Text.Json;
namespace Jellyfin.Plugin.Top10;
public sealed record PopularitySnapshot(DateTimeOffset UpdatedAt, string ExportDate, int LibraryIds, int MatchedIds, Dictionary<int,double> Scores);
public static class PopularityCore
{
    public static async Task<Dictionary<int,double>> ReadAsync(Stream compressed, HashSet<int> wanted, CancellationToken ct)
    {
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress, leaveOpen:true);
        using var reader = new StreamReader(gzip);
        var result = new Dictionary<int,double>();
        int lines = 0;
        while (await reader.ReadLineAsync(ct) is string line)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Length > 65536) throw new InvalidDataException("Invalid TMDB record");
            using var doc = JsonDocument.Parse(line);
            var obj = doc.RootElement;
            if (!obj.TryGetProperty("id",out var id) || !id.TryGetInt32(out int n) ||
                !obj.TryGetProperty("popularity",out var p) || !p.TryGetDouble(out double score) || !double.IsFinite(score) || score<0)
                throw new InvalidDataException("Invalid TMDB export record");
            lines++;
            if (wanted.Contains(n) && !(obj.TryGetProperty("adult",out var adult) && adult.ValueKind==JsonValueKind.True) &&
                !(obj.TryGetProperty("video",out var video) && video.ValueKind==JsonValueKind.True)) result[n]=score;
        }
        if(lines==0) throw new InvalidDataException("Empty TMDB export");
        return result;
    }
    public static async Task SaveAsync(string path, PopularitySnapshot snapshot, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary=path+".tmp";
        try {
            await using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None,65536,true)){
                await JsonSerializer.SerializeAsync(stream,snapshot,cancellationToken:ct);
                await stream.FlushAsync(ct);
                stream.Flush(flushToDisk:true);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary,path,true);
        } finally { if(File.Exists(temporary))File.Delete(temporary); }
    }
}

// Rank by the order returned by Trending, not the separate popularity field.
public static class TrendingCore
{
    public const int MaxPages=30;
    public static bool IsTrending(string source)=>source is "TrendingDay" or "TrendingWeek";
    public static async Task<Dictionary<int,double>> ReadAsync(HttpClient client,string source,string accessToken,HashSet<int> wanted,CancellationToken ct)
    {
        if(!IsTrending(source))throw new ArgumentException("Invalid trending source");
        if(string.IsNullOrWhiteSpace(accessToken))throw new InvalidOperationException("TMDB read access token required");
        string window=source=="TrendingDay"?"day":"week";
        var scores=new Dictionary<int,double>();
        int pages=MaxPages,rank=0;
        for(int p=1;p<=pages;p++){
            using var request=new HttpRequestMessage(HttpMethod.Get,$"https://api.themoviedb.org/3/trending/movie/{window}?language=en-US&page={p}");
            request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",accessToken);
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(!response.IsSuccessStatusCode)throw new HttpRequestException($"TMDB Trending HTTP {(int)response.StatusCode}");
            await using var stream=await response.Content.ReadAsStreamAsync(ct);
            using var doc=await JsonDocument.ParseAsync(stream,cancellationToken:ct);
            var root=doc.RootElement;
            if(!root.TryGetProperty("page",out var returned)||!returned.TryGetInt32(out int actual)||actual!=p||
               !root.TryGetProperty("total_pages",out var total)||!total.TryGetInt32(out int n)||n<0||
               !root.TryGetProperty("results",out var results)||results.ValueKind!=JsonValueKind.Array)
                throw new InvalidDataException("Invalid TMDB Trending response");
            pages=Math.Min(MaxPages,n);
            foreach(var item in results.EnumerateArray()){
                rank++;
                if(!item.TryGetProperty("id",out var id)||!id.TryGetInt32(out int movieId)||movieId<=0)
                    throw new InvalidDataException("Invalid TMDB Trending movie");
                if(wanted.Contains(movieId)&&!(item.TryGetProperty("adult",out var adult)&&adult.ValueKind==JsonValueKind.True)&&
                    !(item.TryGetProperty("video",out var video)&&video.ValueKind==JsonValueKind.True))
                    scores.TryAdd(movieId,100000d-rank);
            }
            if(results.GetArrayLength()==0||scores.Count==wanted.Count)break;
            if(p<pages)await Task.Delay(150,ct);
        }
        return scores;
    }
}
