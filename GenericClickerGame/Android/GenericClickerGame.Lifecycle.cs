namespace GenericClickerGame;

public static class AndroidLifecycle
{
    private static volatile bool _paused;

    public static bool Paused => _paused;

    public static void SetPaused(bool paused) => _paused = paused;
}
