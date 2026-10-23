namespace TinyVolt.Api.Middleware;

public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _log;
    private readonly IWebHostEnvironment _env;

    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> log, IWebHostEnvironment env)
    {
        _next = next;
        _log = log;
        _env = env;
    }

    public async Task Invoke(HttpContext http)
    {
        try
        {
            await _next(http);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Unhandled API error {Method} {Path}", http.Request.Method, http.Request.Path);
            ApiLog.Write(_env, "ERROR " + http.Request.Method + " " + http.Request.Path + " " + ex.GetType().Name);

            if (!http.Response.HasStarted)
            {
                var text = ex.ToString();
                var message = text.Contains("Currency", StringComparison.OrdinalIgnoreCase)
                    ? "The database still blocks SAR. Run the currency SQL."
                    : "Something went wrong. Please try again.";
                http.Response.StatusCode = StatusCodes.Status500InternalServerError;
                http.Response.ContentType = "application/json";
                await http.Response.WriteAsync("{\"message\":\"" + message + "\"}");
            }
        }
    }
}
