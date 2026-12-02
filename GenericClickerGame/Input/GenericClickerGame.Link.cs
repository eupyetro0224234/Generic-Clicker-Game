using System;
using System.Diagnostics;

namespace GenericClickerGame;

public static class ExternalLink
{
    public static Action<string> Handler { get; set; }

    public static void Open(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            if (Handler != null)
            {
                Handler(url);
                return;
            }

            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
        }
    }
}
