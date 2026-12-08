using System;

namespace GenericClickerGame;

public static class NetworkPolicy
{
    public static Func<bool> AllowMobileData { get; set; }

    public static Func<bool> MobileDataProbe { get; set; }

    public static bool CanUseNetwork()
    {
        if (!OperatingSystem.IsAndroid())
        {
            return true;
        }

        try
        {
            if (AllowMobileData?.Invoke() ?? true)
            {
                return true;
            }

            return !(MobileDataProbe?.Invoke() ?? false);
        }
        catch
        {
            return true;
        }
    }
}
