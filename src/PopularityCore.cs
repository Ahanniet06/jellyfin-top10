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
