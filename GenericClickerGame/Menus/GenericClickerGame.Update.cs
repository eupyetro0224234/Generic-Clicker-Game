using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;

namespace GenericClickerGame;

public sealed class Update
{
    private static readonly Color Fill = new(204, 224, 250);
    private static readonly Color FillHover = new(222, 237, 255);
    private static readonly Color Border = new(92, 138, 206);
    private static readonly Color TextColor = new(28, 42, 74);

    private const float FadeSeconds = 0.35f;
    private const float BaseTextScale = 0.34f;

    private readonly TapTracker _tap = new();

    private string _version;
    private string _text;
    private long _shownAtMs;
    private Rectangle _rect;
    private float _s = 1f;
    private float _textScale;
    private Vector2 _textSize;
    private int _padX;
    private int _padY;

    public bool Visible => _version != null;

    public int LeftInset { get; set; }

    public float Fade { get; set; } = 1f;

    public void SetVersion(string version)
    {
        if (version == _version)
        {
            return;
        }

        _version = version;
        _text = version == null ? null : $"Atualização disponível: v{version}";
        _shownAtMs = Environment.TickCount64;
        _rect = Rectangle.Empty;
        _tap.Reset();
    }

    public Rectangle Bounds => Visible ? _rect : Rectangle.Empty;

    public bool HitsNotice(Point position) => Visible && _rect.Contains(position);

    private void Layout(SpriteFont font, int width, int height)
    {
        _s = Math.Clamp(Math.Min(width, height) / 866f * (OperatingSystem.IsAndroid() ? 1.6f : 1f), 0.6f, 2.2f);

        float margin = Math.Max(16f * _s, 8f);
        int left = Math.Max((int)Math.Max(margin, SafeArea.Left), LeftInset);
        int right = (int)Math.Max(margin, SafeArea.Right);
        int bottom = (int)Math.Max(margin, SafeArea.Bottom);

        _padX = Math.Max(10, (int)(20f * _s));
        _padY = Math.Max(5, (int)(9f * _s));

        _textScale = BaseTextScale * _s;
        _textSize = font.MeasureString(_text) * _textScale;

        float maxTextW = Math.Max(40f, width - left - right - 2 * _padX);
        if (_textSize.X > maxTextW)
        {
            _textScale *= maxTextW / _textSize.X;
            _textSize = font.MeasureString(_text) * _textScale;
        }

        int w = (int)MathF.Ceiling(_textSize.X) + 2 * _padX;
        int h = (int)MathF.Ceiling(_textSize.Y) + 2 * _padY;

        _rect = new Rectangle(left, height - bottom - h, w, h);
    }

    public bool HandleTap(SpriteFont font, int width, int height, MouseState mouse, MouseState previous)
    {
        if (!Visible || font == null)
        {
            _tap.Reset();
            return false;
        }

        Layout(font, width, height);

        bool pressed = mouse.LeftButton == ButtonState.Pressed;
        bool justClicked = pressed && previous.LeftButton == ButtonState.Released;
        bool justReleased = !pressed && previous.LeftButton == ButtonState.Pressed;

        int hit = _tap.Update(pressed, justClicked, justReleased, mouse.Position, point => _rect.Contains(point) ? 0 : -1);
        return hit == 0;
    }

    public void Draw(SpriteBatch sb, SpriteFont font, int width, int height, Point mouse)
    {
        if (!Visible || font == null || Fade <= 0f)
        {
            return;
        }

        Layout(font, width, height);

        float t = Math.Clamp((Environment.TickCount64 - _shownAtMs) / (FadeSeconds * 1000f), 0f, 1f);
        float eased = 1f - MathF.Pow(1f - t, 3f);

        float alpha = eased * Math.Clamp(Fade, 0f, 1f);

        int slide = (int)((1f - eased) * 20f * _s);
        var rect = new Rectangle(_rect.X, _rect.Y + slide, _rect.Width, _rect.Height);

        bool hovered = !OperatingSystem.IsAndroid() && _rect.Contains(mouse);
        int radius = rect.Height / 2;
        int border = Math.Max(2, (int)MathF.Round(2f * _s));

        ShapeRenderer.DrawRoundedRectangle(sb, rect, Border.WithAlpha(alpha), radius);

        var inner = new Rectangle(rect.X + border, rect.Y + border, Math.Max(0, rect.Width - border * 2), Math.Max(0, rect.Height - border * 2));
        ShapeRenderer.DrawRoundedRectangle(sb, inner, (hovered ? FillHover : Fill).WithAlpha(alpha), Math.Max(0, radius - border));

        var textPosition = new Vector2(rect.X + _padX, rect.Y + _padY);
        sb.DrawString(font, _text, textPosition, TextColor.WithAlpha(alpha), 0f, Vector2.Zero, _textScale, SpriteEffects.None, 0f);
    }
}