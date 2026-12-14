namespace TinyVolt.Api;

public static class ApiLog
{
    private static readonly object Gate = new();

    public static void Write(IWebHostEnvironment env, string line)
    {
        try
        {
            var dir = Path.Combine(env.ContentRootPath, "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "api-" + DateTime.UtcNow.ToString("yyyyMMdd") + ".log");

            lock (Gate)
            {
                File.AppendAllText(path, DateTime.UtcNow.ToString("o") + " " + line + Environment.NewLine);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
