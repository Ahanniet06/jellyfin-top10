using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
namespace Jellyfin.Plugin.Top10;
// Only transform the HTML document returned by Jellyfin, without writing to jellyfin-web.
public sealed class WebInjection(ILogger<WebInjection> log) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (HttpContext context, RequestDelegate downstream) =>
        {
            var path = context.Request.Path.Value ?? "";
            if (!HttpMethods.IsGet(context.Request.Method) ||
                !(path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase) || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)))
            { await downstream(context); return; }
            var response = context.Response;
            var original = response.Body;
            using var buffer = new MemoryStream();
            var headers = context.Request.Headers;
            var removed = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>();
            foreach (var name in new[] { "Accept-Encoding", "If-None-Match", "If-Modified-Since", "Range", "If-Range" })
                if (headers.TryGetValue(name, out var value)) { removed[name] = value; headers.Remove(name); }
            response.Body = buffer;
            try { await downstream(context); }
            finally { response.Body = original; foreach (var pair in removed) headers[pair.Key] = pair.Value; }
            if (!response.HasStarted && response.StatusCode == 200 && response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true && !response.Headers.ContainsKey("Content-Encoding"))
            {
                try
                {
                    var html = Encoding.UTF8.GetString(buffer.ToArray());
                    var at = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                    if (at >= 0 && !html.Contains("Top10/HomeScript", StringComparison.Ordinal))
                    {
                        var result = Encoding.UTF8.GetBytes(html.Insert(at, "<script defer src=\"../Top10/HomeScript\"></script>"));
                        response.Headers.Remove("ETag"); response.Headers.Remove("Last-Modified"); response.Headers.Remove("Accept-Ranges");
                        response.Headers.CacheControl = "no-store"; response.ContentLength = result.Length;
                        await original.WriteAsync(result, context.RequestAborted); return;
                    }
                }
                catch (Exception ex) when (!response.HasStarted) { log.LogWarning(ex, "Top10 injection skipped"); }
            }
            buffer.Position = 0; await buffer.CopyToAsync(original, context.RequestAborted);
        });
        next(app);
    };
}
