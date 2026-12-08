using System;
using Microsoft.Xna.Framework;
using GenericClickerGame.Mods;

namespace GenericClickerGame.Text;

public enum TextAnchor
{
    TopLeft, TopCenter, TopRight,
    MiddleLeft, MiddleCenter, MiddleRight,
    BottomLeft, BottomCenter, BottomRight
}

public static class GameContextTextExtensions
{
    public static void ShowText(
        this IGameContext context,
        string text,
        Vector2 position,
        Color color,
        float durationSeconds = 3f,
        float scale = 1f,
        string fontKey = "default",
        TextAnchor anchor = TextAnchor.TopLeft,
        string key = null,
        bool persistent = false)
    {
        if (context is Game1 game)
        {
            game.AddPendingText(text, position, color, durationSeconds, scale, fontKey, anchor, key, persistent);
        }
        else
        {
            throw new InvalidOperationException(
                "O IGameContext fornecido não expõe desenho de texto.");
        }
    }

    public static void ShowRect(
        this IGameContext context,
        Rectangle rect,
        Color color,
        float durationSeconds = 3f,
        string key = null,
        bool persistent = false)
    {
        if (context is Game1 game)
        {
            game.AddPendingRect(rect, color, durationSeconds, key, persistent);
        }
        else
        {
            throw new InvalidOperationException(
                "O IGameContext fornecido não expõe desenho de retângulos.");
        }
    }
}