using System;

namespace GenericClickerGame;

public static class SafeArea
{
    private static volatile int _left;
    private static volatile int _top;
    private static volatile int _right;
    private static volatile int _bottom;
    private static volatile bool _changed;

    public static int Left => _left;

    public static int Top => _top;

    public static int Right => _right;

    public static int Bottom => _bottom;

    public static void Set(int left, int top, int right, int bottom)
    {
        left = Math.Max(0, left);
        top = Math.Max(0, top);
        right = Math.Max(0, right);
        bottom = Math.Max(0, bottom);

        if (left == _left && top == _top && right == _right && bottom == _bottom)
        {
            return;
        }

        _left = left;
        _top = top;
        _right = right;
        _bottom = bottom;
        _changed = true;
    }

    public static bool ConsumeChanged()
    {
        if (!_changed)
        {
            return false;
        }

        _changed = false;
        return true;
    }
}