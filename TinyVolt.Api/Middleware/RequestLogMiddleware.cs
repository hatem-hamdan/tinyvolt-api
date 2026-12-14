using System.Diagnostics;

namespace TinyVolt.Api.Middleware;

public class RequestLogMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLogMiddleware> _log;
    private readonly IWebHostEnvironment _env;

    public RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> log, IWebHostEnvironment env)
    {
        _next = next;
        _log = log;
        _env = env;
    }

    public async Task Invoke(HttpContext http)
    {
        if (!http.Request.Path.StartsWithSegments("/api"))
        {
            await _next(http);
            return;
        }

        var watch = Stopwatch.StartNew();

        try
        {
            await _next(http);
        }
        finally
        {
            watch.Stop();
            var line = http.Request.Method + " " + http.Request.Path + " " + http.Response.StatusCode + " " + watch.ElapsedMilliseconds + "ms ip=" + ClientIp.Of(http);
            _log.LogInformation("API {Line}", line);
            ApiLog.Write(_env, line);
        }
    }
}
