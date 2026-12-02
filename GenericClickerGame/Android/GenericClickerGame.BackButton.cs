using System;

namespace GenericClickerGame;

public static class AndroidBack
{
    private static volatile bool _requested;

    public static void Request() => _requested = true;

    public static bool ConsumeRequest()
    {
        bool value = _requested;
        _requested = false;
        return value;
    }
}

public static class AndroidQuit
{
    public static Action Handler { get; set; }

    public static bool Available => Handler != null;

    public static void Request() => Handler?.Invoke();
}