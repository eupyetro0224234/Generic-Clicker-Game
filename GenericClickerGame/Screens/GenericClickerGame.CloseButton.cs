using System;
using Microsoft.Xna.Framework;

namespace GenericClickerGame;

public static class CloseButtonLayout
{
    private const float BaseWidth = 1280f;
    private const float BaseHeight = 866f;
    private const float MinScale = 0.35f;
    private const float MaxScale = 3f;
    private static readonly float SizeBoost = OperatingSystem.IsAndroid() ? 2.0f : 1f;

    public static float Scale(int width, int height)
    {
        return Math.Clamp(Math.Min(width / BaseWidth, height / BaseHeight), MinScale, MaxScale);
    }

    private static int Size(float scale) => Math.Max(28, (int)Math.Round(40f * scale * SizeBoost));

    private static int Margin(float scale) => Math.Max(5, (int)Math.Round(15f * scale));

    private static int EdgeMargin(float scale) => Math.Max(5, (int)Math.Round(40f * scale));

    private static int MarginX(float scale, int inset) => Math.Max(EdgeMargin(scale), inset);

    private static int MarginY(float scale) => Math.Max(Margin(scale), SafeArea.Top);

    public static Rectangle Right(int width, int height)
    {
        float scale = Scale(width, height);
        int size = Size(scale);
        int rightMargin = Math.Max(EdgeMargin(scale), SafeArea.Right);
        return new Rectangle(Math.Max(0, width - size - rightMargin), MarginY(scale), size, size);
    }

    public static float HeaderCenterY(int width, int height)
    {
        float scale = Scale(width, height);
        return MarginY(scale) + Size(scale) / 2f;
    }

    public static Rectangle Left(int width, int height)
    {
        float scale = Scale(width, height);
        int size = Size(scale);
        return new Rectangle(MarginX(scale, SafeArea.Left), MarginY(scale), size, size);
    }

    public static Rectangle LeftNext(int width, int height)
    {
        float scale = Scale(width, height);
        Rectangle first = Left(width, height);
        return new Rectangle(first.Right + Margin(scale), first.Y, first.Width, first.Height);
    }
}

public sealed class TapTracker
{
    private int _target = -1;
    private Point _last;
    private bool _left;

    public void Reset()
    {
        _target = -1;
        _left = false;
    }

    public int Update(bool pressed, bool justClicked, bool justReleased, Point position, Func<Point, int> targetAt)
    {
        if (justClicked)
        {
            _target = targetAt(position);
            _last = position;
            _left = false;
            return -1;
        }

        if (_target < 0)
        {
            return -1;
        }

        if (pressed)
        {
            _last = position;

            if (targetAt(position) != _target)
            {
                _left = true;
            }

            return -1;
        }

        int target = _target;
        bool android = OperatingSystem.IsAndroid();
        bool valid = justReleased
            && !_left
            && targetAt(android ? _last : position) == target;
        Reset();
        return valid ? target : -1;
    }
}