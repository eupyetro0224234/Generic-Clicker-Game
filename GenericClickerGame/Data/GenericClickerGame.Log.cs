using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GenericClickerGame.Data;

public static class Log
{
    private const string DownloadFileName = "Generic Clicker Game.log";
    private const string LegacyOldFileName = "Generic Clicker Game.old.log";

    private static readonly object Sync = new();

    public static void StartSession()
    {
        try
        {
            lock (Sync)
            {
                string dir = Save.LogDirectory;
                Directory.CreateDirectory(dir);

                File.WriteAllText(Path.Combine(dir, DownloadFileName), string.Empty, new UTF8Encoding(false));

                string legacy = Path.Combine(dir, LegacyOldFileName);

                if (File.Exists(legacy))
                {
                    File.Delete(legacy);
                }
            }
        }
        catch
        {
        }
    }

    public static void DownloadFailed(string what, string url, string reason)
    {
        Write($"[{what}] Falha ao baixar: {HideServer(reason, url)}");
    }

    private static string HideServer(string text, string url)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        text = Regex.Replace(text, @"https?://\S+", "servidor", RegexOptions.IgnoreCase);

        try
        {
            if (!string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
            {
                text = Regex.Replace(text, Regex.Escape(uri.Host) + @"(:\d+)?", "servidor", RegexOptions.IgnoreCase);
            }
        }
        catch
        {
        }

        return text;
    }

    public static void Note(string what, string message)
    {
        Write($"[{what}] {message}");
    }

    public static void DownloadFailed(string what, string url, Exception error)
    {
        DownloadFailed(what, url, Describe(error));
    }

    private static string Describe(Exception error)
    {
        if (error == null)
        {
            return "erro desconhecido";
        }

        var root = error;

        while (root is AggregateException { InnerException: not null } aggregate)
        {
            root = aggregate.InnerException;
        }

        string text = $"{root.GetType().Name}: {root.Message}";

        if (root is HttpRequestException { StatusCode: not null } http)
        {
            text = $"HTTP {(int)http.StatusCode.Value} ({http.StatusCode.Value}) - {text}";
        }
        else if (root is TaskCanceledException or OperationCanceledException)
        {
            text = $"tempo esgotado - {text}";
        }

        if (root.InnerException != null)
        {
            text += $" -> {root.InnerException.GetType().Name}: {root.InnerException.Message}";
        }

        return text;
    }

    private static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                string dir = Save.LogDirectory;
                Directory.CreateDirectory(dir);

                string path = Path.Combine(dir, DownloadFileName);

                string time = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
                File.AppendAllText(path, $"[{time}] [v{Info.CurrentGameVersion}] {message}{Environment.NewLine}", new UTF8Encoding(false));
            }
        }
        catch
        {
        }
    }
}