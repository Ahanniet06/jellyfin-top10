using System.Text.Json;
using MediaBrowser.Controller;
using Microsoft.Extensions.Logging;
namespace Jellyfin.Plugin.Top10;

public sealed class DiscoverHistory(IServerApplicationPaths paths,ILogger<DiscoverHistory> log)
{
    private readonly object gate=new();
    public DiscoverSelection GetOrCreate(Guid user,string day,Func<IReadOnlyCollection<DiscoverDay>,DiscoverSelection> create)
    {
        lock(gate){
            var folder=Path.Combine(paths.DataPath,"discover-history");
            var file=Path.Combine(folder,user.ToString("N")+".json");
            List<DiscoverDay> history=new();
            try{if(File.Exists(file))history=JsonSerializer.Deserialize<List<DiscoverDay>>(File.ReadAllText(file))??new();}
            catch(Exception ex){log.LogWarning(ex,"Could not read Discover history");}
            var existing=history.FirstOrDefault(x=>x.Date==day);
            if(existing!=null)return existing.Selection;
            var selection=create(history);
            // Do not permanently cache an empty selection while a library is being populated.
            if(selection.Ids.Length==0)return selection;
            history.Add(new(day,selection));
            var tmp=file+".tmp";
            try{
                Directory.CreateDirectory(folder);
                File.WriteAllText(tmp,JsonSerializer.Serialize(history.OrderByDescending(x=>x.Date,StringComparer.Ordinal).Take(30)));
                if(!OperatingSystem.IsWindows())File.SetUnixFileMode(tmp,UnixFileMode.UserRead|UnixFileMode.UserWrite);
                File.Move(tmp,file,true);
            }catch(Exception ex){log.LogWarning(ex,"Could not save Discover history");}
            finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
            return selection;
        }
    }
}
