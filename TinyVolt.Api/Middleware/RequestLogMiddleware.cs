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

            // TEMP: find which headers carry the real client IP. Removed in the next commit.
            if (http.Request.Headers.ContainsKey("X-Ip-Probe"))
            {
                string H(string name) => http.Request.Headers[name].ToString();
                _log.LogInformation(
                    "IPPROBE xff=[{Xff}] orig=[{Orig}] remote=[{Remote}] real=[{Real}] vercel=[{Vercel}] true=[{True}] cf=[{Cf}]",
                    H("X-Forwarded-For"), H("X-Original-For"), http.Connection.RemoteIpAddress?.ToString(),
                    H("X-Real-IP"), H("X-Vercel-Forwarded-For"), H("True-Client-IP"), H("CF-Connecting-IP"));
            }
            ApiLog.Write(_env, line);
        }
    }
}
