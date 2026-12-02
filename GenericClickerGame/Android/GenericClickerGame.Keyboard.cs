using System;

namespace GenericClickerGame.Android;

public static class Keyboard
{
    private static readonly object Gate = new();

    private static string _pendingText;
    private static int _pendingCursor;
    private static bool _pendingSubmit;
    private static bool _pendingDismissed;
    private static volatile int _height;

    public static Action<string, int, int> ShowHandler { get; set; }

    public static Action HideHandler { get; set; }

    public static Action<string, int> ReplaceHandler { get; set; }

    public static bool Available => ShowHandler != null;

    public static int Height => _height;

    private const float FallbackRatio = 0.56f;
    private const int StableTicksRequired = 4;

    private static volatile int _sessionInset;
    private static volatile int _screenHeight;
    private static int _lastRawHeight;
    private static int _stableTicks;

    public static float StoredRatio { get; set; }

    public static Action<float> RatioChanged { get; set; }

    public static void SetScreenHeight(int height) => _screenHeight = Math.Max(0, height);

    public static int FixedInset(int screenHeight)
    {
        if (screenHeight <= 0)
        {
            return 0;
        }

        if (_sessionInset <= 0)
        {
            float ratio = StoredRatio > 0.15f && StoredRatio < 0.85f ? StoredRatio : FallbackRatio;
            _sessionInset = (int)Math.Round(screenHeight * ratio);
        }

        return _sessionInset;
    }

    public static void Show(string text, int cursor, int maxLength) => ShowHandler?.Invoke(text ?? "", cursor, maxLength);

    public static void Hide() => HideHandler?.Invoke();

    public static void ReplaceText(string text, int cursor) => ReplaceHandler?.Invoke(text ?? "", cursor);

    public static void PublishHeight(int height)
    {
        height = Math.Max(0, height);
        _height = height;

        if (height > 0 && height == _lastRawHeight)
        {
            _stableTicks++;
        }
        else
        {
            _stableTicks = 0;
        }

        _lastRawHeight = height;

        if (_stableTicks == StableTicksRequired)
        {
            ObserveSettledHeight(height);
        }
    }

    private static void ObserveSettledHeight(int measured)
    {
        int screenHeight = _screenHeight;

        if (measured <= 0 || screenHeight <= 0)
        {
            return;
        }

        if (measured > _sessionInset)
        {
            _sessionInset = measured;
        }

        float ratio = Math.Clamp(measured / (float)screenHeight, 0.15f, 0.85f);

        if (Math.Abs(ratio - StoredRatio) > 0.01f)
        {
            StoredRatio = ratio;
            RatioChanged?.Invoke(ratio);
        }
    }

    public static void PublishText(string text, int cursor)
    {
        lock (Gate)
        {
            _pendingText = text ?? "";
            _pendingCursor = cursor;
        }
    }

    public static void PublishSubmit()
    {
        lock (Gate)
        {
            _pendingSubmit = true;
        }
    }

    public static void PublishDismissed()
    {
        lock (Gate)
        {
            _pendingDismissed = true;
        }
    }

    public static bool TryConsumeText(out string text, out int cursor)
    {
        lock (Gate)
        {
            text = _pendingText;
            cursor = _pendingCursor;

            if (text == null)
            {
                return false;
            }

            _pendingText = null;
            return true;
        }
    }

    public static bool ConsumeSubmit()
    {
        lock (Gate)
        {
            bool value = _pendingSubmit;
            _pendingSubmit = false;
            return value;
        }
    }

    public static bool ConsumeDismissed()
    {
        lock (Gate)
        {
            bool value = _pendingDismissed;
            _pendingDismissed = false;
            return value;
        }
    }

    public static void Reset()
    {
        lock (Gate)
        {
            _pendingText = null;
            _pendingCursor = 0;
            _pendingSubmit = false;
            _pendingDismissed = false;
        }

        _height = 0;
        _lastRawHeight = 0;
        _stableTicks = 0;
    }
}