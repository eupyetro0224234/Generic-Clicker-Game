using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GenericClickerGame.Graphics;

public class Effect
{
    private struct Popup
    {
        public Vector2 Position;
        public Func<Vector2> PositionProvider;
        public float Age;
        public string Text;
        public Color TextColor;
        public Vector2 Offset;
    }

    private const float Duration = 0.8f;
    private const float RiseSpeed = 70f;
    private const float FollowRiseSpeed = 18f;
    private const int MaxPopups = 30;
    private static readonly float MaxPopupTextScale = OperatingSystem.IsAndroid() ? 1.6f : 0.7f;

    private readonly List<Popup> _popups = new();
    private readonly Random _random = new();

    public void Add(long points, Vector2 position, float scale)
    {
        AddPopup(points, position, null, scale, Color.White, new Vector2(0f, -10f));
    }

    public void AddFollowing(long points, Func<Vector2> positionProvider, float scale, Color textColor)
    {
        if (positionProvider == null)
        {
            return;
        }

        AddPopup(points, Vector2.Zero, positionProvider, scale, textColor, new Vector2(0f, -10f));
    }

    private void AddPopup(long points, Vector2 position, Func<Vector2> positionProvider, float scale, Color textColor, Vector2 offset)
    {
        if (points <= 0)
        {
            return;
        }

        float jitter = (float)(_random.NextDouble() * 24.0 - 12.0) * scale;

        _popups.Add(new Popup
        {
            Position = position,
            PositionProvider = positionProvider,
            Age = 0f,
            Text = "+" + points.ToString(),
            TextColor = textColor,
            Offset = offset + new Vector2(jitter, 0f)
        });

        if (_popups.Count > MaxPopups)
        {
            _popups.RemoveAt(0);
        }
    }

    public void Update(float deltaSeconds)
    {
        for (int i = _popups.Count - 1; i >= 0; i--)
        {
            var popup = _popups[i];
            popup.Age += deltaSeconds;

            if (popup.Age >= Duration)
            {
                _popups.RemoveAt(i);
            }
            else
            {
                _popups[i] = popup;
            }
        }
    }

    public void Draw(SpriteBatch spriteBatch, SpriteFont font, float scale)
    {
        DrawInternal(spriteBatch, font, scale, false);
    }

    public void DrawFollowing(SpriteBatch spriteBatch, SpriteFont font, float scale)
    {
        DrawInternal(spriteBatch, font, scale, true);
    }

    private void DrawInternal(SpriteBatch spriteBatch, SpriteFont font, float scale, bool following)
    {
        if (_popups.Count == 0)
        {
            return;
        }

        bool hasMatchingPopup = false;
        foreach (var popup in _popups)
        {
            if ((popup.PositionProvider != null) == following)
            {
                hasMatchingPopup = true;
                break;
            }
        }

        if (!hasMatchingPopup)
        {
            return;
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);

        float textScale = Math.Clamp(scale * 0.6f, 0.3f, MaxPopupTextScale);

        foreach (var popup in _popups)
        {
            if ((popup.PositionProvider != null) != following)
            {
                continue;
            }

            float t = popup.Age / Duration;
            float alpha = 1f - t * t;
            var size = font.MeasureString(popup.Text);
            var origin = new Vector2(size.X / 2f, size.Y);
            Vector2 anchor = popup.PositionProvider != null ? popup.PositionProvider() : popup.Position;
            float riseSpeed = popup.PositionProvider != null ? FollowRiseSpeed : RiseSpeed;
            var position = anchor + popup.Offset - new Vector2(0f, popup.Age * riseSpeed);
            Color shadowColor = popup.TextColor == Color.Black
                ? Color.White * (alpha * 0.7f)
                : Color.Black * (alpha * 0.6f);

            spriteBatch.DrawString(font, popup.Text, position + new Vector2(2f, 2f), shadowColor, 0f, origin, textScale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(font, popup.Text, position, popup.TextColor * alpha, 0f, origin, textScale, SpriteEffects.None, 0f);
        }

        spriteBatch.End();
    }

}