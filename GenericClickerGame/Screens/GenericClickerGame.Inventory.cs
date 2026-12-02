using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;

namespace GenericClickerGame;

public class Inventory
{
    private const float ChromeBaseWidth = 1280f;
    private const float ChromeBaseHeight = 866f;
    private const float ChromeMin = 0.35f;
    private const float ChromeMax = 3f;
    private const float HeightFitBase = 720f;
    private static readonly float TouchBoost = OperatingSystem.IsAndroid() ? 1.5f : 1f;

    private const float TitleBaseScale = 0.60f;
    private const float NameBaseScale = 0.36f;
    private const float InfoBaseScale = 0.27f;
    private const float NoteBaseScale = 0.28f;
    private const float FlipSeconds = 0.35f;

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextDark = new(47, 24, 63);
    private static readonly Color SoftText = new(70, 60, 110);
    private static readonly Color CardFill = new(255, 250, 255);
    private static readonly Color CardBorder = new(120, 160, 225);
    private static readonly Color BackFill = Color.White;
    private static readonly Color BackBorder = new(80, 120, 200);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;
    private readonly TapTracker _tap = new();

    private int _width;
    private int _height;
    private float _c = 1f;

    private Rectangle _closeButtonRect;
    private enum ItemKind { Hat, Trophy }

    private readonly record struct Item(ItemKind Kind, int Hat, Statistics.TrophyInfo Trophy);

    private const string TrophyName = "Troféu";

    private readonly List<Item> _items = new();
    private readonly List<Rectangle> _cardRects = new();
    private readonly List<float> _flip = new();
    private readonly List<bool> _flipTarget = new();
    private int _noteY;
    private float _sx = 1f;

    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    public bool Visible { get; private set; }

    public Texture2D HatTexture { get; set; }

    public Func<int, bool> HasHat { get; set; }

    public Func<int, string> HatDate { get; set; }

    public Texture2D TrophyTexture { get; set; }

    public Func<List<Statistics.TrophyInfo>> TrophiesProvider { get; set; }

    public Inventory(SpriteFont font, int width, int height, Texture2D closeIconTexture = null)
    {
        _font = font;
        _width = width;
        _height = height;
        _closeIconTexture = closeIconTexture;
        Layout();
    }

    public void Show()
    {
        Visible = true;
        _tap.Reset();
        _previousMouseState = Mouse.GetState();
        _previousKeyboardState = Keyboard.GetState();
        RefreshItems();
        Layout();
    }

    public void Hide()
    {
        Visible = false;
        _tap.Reset();
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        Layout();
    }

    private int C(float value) => (int)Math.Round(value * _c);

    private void RefreshItems()
    {
        _items.Clear();
        _flip.Clear();
        _flipTarget.Clear();

        for (int hat = 0; hat < MiniEventBonusEffect.HatNames.Length; hat++)
        {
            if (HasHat != null && HasHat(hat))
            {
                _items.Add(new Item(ItemKind.Hat, hat, default));
            }
        }

        var trophies = TrophiesProvider?.Invoke();

        if (trophies != null)
        {
            foreach (var trophy in trophies)
            {
                _items.Add(new Item(ItemKind.Trophy, -1, trophy));
            }
        }

        for (int i = 0; i < _items.Count; i++)
        {
            _flip.Add(0f);
            _flipTarget.Add(false);
        }
    }

    private void Layout()
    {
        float preferred = Math.Min(_width / ChromeBaseWidth, _height / ChromeBaseHeight * TouchBoost);
        float heightFit = _height / HeightFitBase;
        _c = Math.Clamp(Math.Min(preferred, heightFit), ChromeMin, ChromeMax);

        _closeButtonRect = CloseButtonLayout.Right(_width, _height);

        int count = Math.Max(1, _items.Count);
        int margin = Math.Max(C(40), Math.Max(SafeArea.Left, SafeArea.Right));
        int gap = C(26);
        int cardH = C(330);
        int cardW = Math.Min(C(250), Math.Max(C(80), (_width - 2 * margin - (count - 1) * gap) / count));

        int headerH = C(110);
        int noteH = C(40);
        int block = cardH + C(24) + noteH;
        int top = headerH + Math.Max(C(10), (_height - headerH - block) / 3);

        int cardsTop = top;
        int rowW = _items.Count * cardW + Math.Max(0, _items.Count - 1) * gap;
        int startX = (_width - rowW) / 2;

        _cardRects.Clear();
        for (int i = 0; i < _items.Count; i++)
        {
            _cardRects.Add(new Rectangle(startX + i * (cardW + gap), cardsTop, cardW, cardH));
        }

        _noteY = cardsTop + cardH + C(24);
    }

    public void Update(MouseState mouseState, KeyboardState keyboardState)
    {
        if (!Visible)
        {
            _previousMouseState = mouseState;
            _previousKeyboardState = keyboardState;
            return;
        }

        Layout();

        bool JustPressed(Keys key) => keyboardState.IsKeyDown(key) && !_previousKeyboardState.IsKeyDown(key);
        bool altHeld = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        if (JustPressed(Keys.Escape) || (altHeld && JustPressed(Keys.F4)))
        {
            Hide();
        }
        else
        {
            var pos = new Point(mouseState.X, mouseState.Y);
            bool pressed = mouseState.LeftButton == ButtonState.Pressed;
            bool justClicked = pressed && _previousMouseState.LeftButton == ButtonState.Released;
            bool justReleased = !pressed && _previousMouseState.LeftButton == ButtonState.Pressed;

            int TargetAt(Point p)
            {
                if (_closeButtonRect.Contains(p))
                {
                    return 0;
                }

                for (int i = 0; i < _cardRects.Count; i++)
                {
                    if (_cardRects[i].Contains(p))
                    {
                        return i + 1;
                    }
                }

                return -1;
            }

            int hit = _tap.Update(pressed, justClicked, justReleased, pos, TargetAt);
            if (hit == 0)
            {
                Hide();
            }
            else if (hit > 0 && hit - 1 < _flipTarget.Count)
            {
                _flipTarget[hit - 1] = !_flipTarget[hit - 1];
            }
        }

        float step = (1f / 60f) / FlipSeconds;
        for (int i = 0; i < _flip.Count; i++)
        {
            float target = _flipTarget[i] ? 1f : 0f;
            if (_flip[i] < target)
            {
                _flip[i] = Math.Min(target, _flip[i] + step);
            }
            else if (_flip[i] > target)
            {
                _flip[i] = Math.Max(target, _flip[i] - step);
            }
        }

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    private void DrawText(SpriteBatch sb, string text, Vector2 pos, Color color, float scale)
    {
        sb.DrawString(_font, text, pos, color, 0f, Vector2.Zero, new Vector2(scale * _sx, scale), SpriteEffects.None, 0f);
    }

    private void DrawFitCentered(SpriteBatch sb, string text, float centerX, float y, Color color, float scale, float maxWidth)
    {
        float w = _font.MeasureString(text).X * scale;
        if (w > maxWidth && w > 0f)
        {
            scale *= maxWidth / w;
            w = maxWidth;
        }

        DrawText(sb, text, new Vector2(centerX - w * _sx / 2f, y), color, scale);
    }

    private static void DrawRoundedRectWithBorder(SpriteBatch sb, Rectangle rect, Color fill, Color border, int radius, int thickness)
    {
        radius = Math.Min(radius, Math.Max(0, Math.Min(rect.Width, rect.Height) / 2));
        ShapeRenderer.DrawRoundedRectangle(sb, rect, border, radius);

        var inner = new Rectangle(
            rect.X + thickness,
            rect.Y + thickness,
            Math.Max(0, rect.Width - thickness * 2),
            Math.Max(0, rect.Height - thickness * 2));

        ShapeRenderer.DrawRoundedRectangle(sb, inner, fill, Math.Max(0, radius - thickness));
    }

    public void Draw(SpriteBatch sb, MouseState mouseState)
    {
        if (!Visible)
        {
            return;
        }

        var viewport = sb.GraphicsDevice.Viewport;
        if (viewport.Width > 0 && viewport.Height > 0 && (viewport.Width != _width || viewport.Height != _height))
        {
            Resize(viewport.Width, viewport.Height);
        }

        _sx = 1f;
        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), BgColor);

        float titleScale = TitleBaseScale * CloseButtonLayout.Scale(_width, _height);
        float titleY = CloseButtonLayout.HeaderCenterY(_width, _height) - _font.LineSpacing * titleScale / 2f;
        DrawFitCentered(sb, "Inventário", _width / 2f, titleY, TextDark, titleScale, _width * 0.6f);

        if (_items.Count == 0)
        {
            float emptyScale = NameBaseScale * _c;
            float midY = _height / 2f - _font.LineSpacing * emptyScale;
            DrawFitCentered(sb, "Você ainda não tem nenhum item.", _width / 2f, midY, TextDark, emptyScale, _width * 0.9f);
            DrawFitCentered(sb, "Você pode conseguir itens em eventos.", _width / 2f,
                midY + _font.LineSpacing * emptyScale + C(10), SoftText, InfoBaseScale * _c, _width * 0.92f);
            DrawCloseButton(sb);
            return;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            DrawCard(sb, i);
        }

        _sx = 1f;
        DrawFitCentered(sb, "Clique numa cartinha para virá-la.", _width / 2f, _noteY, SoftText, NoteBaseScale * _c, _width * 0.92f);

        DrawCloseButton(sb);
    }

    private void DrawCard(SpriteBatch sb, int index)
    {
        var item = _items[index];
        var full = _cardRects[index];

        float anim = _flip[index];
        _sx = Math.Max(0.02f, Math.Abs((float)Math.Cos(Math.PI * anim)));
        bool back = anim > 0.5f;

        int w = Math.Max(2, (int)Math.Round(full.Width * _sx));
        var rect = new Rectangle(full.Center.X - w / 2, full.Y, w, full.Height);

        int shadow = Math.Max(3, C(4));
        ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(rect.X + shadow, rect.Y + shadow, rect.Width, rect.Height), new Color(0, 0, 0, 35), Math.Min(C(18), w / 2));
        DrawRoundedRectWithBorder(sb, rect, back ? BackFill : CardFill, back ? BackBorder : CardBorder, C(18), Math.Max(2, C(3)));

        float cx = full.Center.X;
        float maxText = full.Width - C(20);

        if (back)
        {
            if (item.Kind == ItemKind.Trophy)
            {
                DrawTrophyBack(sb, item.Trophy, full, cx, maxText);
            }
            else
            {
                DrawBack(sb, item.Hat, full, cx, maxText);
            }
        }
        else if (item.Kind == ItemKind.Trophy)
        {
            DrawTrophyFront(sb, full, cx, maxText);
        }
        else
        {
            DrawFront(sb, item.Hat, full, cx, maxText);
        }

        _sx = 1f;
    }

    private void DrawFront(SpriteBatch sb, int hat, Rectangle full, float cx, float maxText)
    {
        float boxSize = Math.Min(full.Width - C(30), C(170));

        if (HatTexture != null)
        {
            int cell = HatTexture.Width / 3;
            var source = new Rectangle(hat * cell, 0, cell, HatTexture.Height);
            float scale = boxSize / Math.Max(source.Width, source.Height);
            var origin = new Vector2(source.Width / 2f, source.Height / 2f);
            var center = new Vector2(cx, full.Y + C(40) + boxSize / 2f);

            sb.Draw(HatTexture, center, source, Color.White, 0f, origin, new Vector2(scale * _sx, scale), SpriteEffects.None, 0f);
        }

        float nameY = full.Y + C(40) + boxSize + C(30);
        DrawFitCentered(sb, MiniEventBonusEffect.HatNames[hat], cx, nameY, TextDark, NameBaseScale * _c, maxText);
    }

    private void DrawTrophyFront(SpriteBatch sb, Rectangle full, float cx, float maxText)
    {
        float boxSize = Math.Min(full.Width - C(30), C(170));

        if (TrophyTexture != null)
        {
            float scale = boxSize / Math.Max(TrophyTexture.Width, TrophyTexture.Height);
            var origin = new Vector2(TrophyTexture.Width / 2f, TrophyTexture.Height / 2f);
            var center = new Vector2(cx, full.Y + C(40) + boxSize / 2f);

            sb.Draw(TrophyTexture, center, null, Color.White, 0f, origin, new Vector2(scale * _sx, scale), SpriteEffects.None, 0f);
        }

        float nameY = full.Y + C(40) + boxSize + C(30);
        DrawFitCentered(sb, TrophyName, cx, nameY, TextDark, NameBaseScale * _c, maxText);
    }

    private void DrawTrophyBack(SpriteBatch sb, Statistics.TrophyInfo trophy, Rectangle full, float cx, float maxText)
    {
        float nameScale = NameBaseScale * _c;
        float labelScale = InfoBaseScale * _c;
        float valueScale = (InfoBaseScale + 0.03f) * _c;

        string date = string.IsNullOrEmpty(trophy.Date) ? "Data não registrada" : trophy.Date;
        string eventName = string.IsNullOrWhiteSpace(trophy.EventName) ? "do troféu" : trophy.EventName;

        var lines = new List<(string Text, float Scale, Color Color, int Gap)>
        {
            (TrophyName, nameScale, TextDark, 0),

            ("Como", labelScale, SoftText, C(22)),
            ("Abrindo o jogo durante", valueScale, TextDark, C(4)),
            ($"o evento {eventName}", valueScale, TextDark, C(2)),

            ("Quando", labelScale, SoftText, C(18)),
            (date, valueScale, TextDark, C(4)),

            ("Uso", labelScale, SoftText, C(18)),
            ("Mesmo sem fazer nada,", valueScale, TextDark, C(4)),
            ("é um agradecimento especial", valueScale, TextDark, C(2)),
            ("por essa nova fase do jogo", valueScale, TextDark, C(2)),
        };

        float total = 0f;
        foreach (var l in lines)
        {
            total += l.Gap + _font.LineSpacing * l.Scale;
        }

        float y = full.Y + (full.Height - total) / 2f;

        foreach (var l in lines)
        {
            y += l.Gap;
            DrawFitCentered(sb, l.Text, cx, y, l.Color, l.Scale, maxText);
            y += _font.LineSpacing * l.Scale;
        }
    }

    private void DrawBack(SpriteBatch sb, int hat, Rectangle full, float cx, float maxText)
    {
        float nameScale = NameBaseScale * _c;
        float labelScale = InfoBaseScale * _c;
        float valueScale = (InfoBaseScale + 0.03f) * _c;

        string date = HatDate?.Invoke(hat);
        if (string.IsNullOrEmpty(date))
        {
            date = "Data não registrada";
        }

        var lines = new List<(string Text, float Scale, Color Color, int Gap)>
        {
            (MiniEventBonusEffect.HatNames[hat], nameScale, TextDark, 0),

            ("Como", labelScale, SoftText, C(22)),
            ("Caixa de Natal", valueScale, TextDark, C(4)),
            ("(evento de Natal)", valueScale, TextDark, C(2)),

            ("Quando", labelScale, SoftText, C(18)),
            (date, valueScale, TextDark, C(4)),

            ("Uso", labelScale, SoftText, C(18)),
            ("Os trabalhadores podem", valueScale, TextDark, C(4)),
            ("aparecer usando ele", valueScale, TextDark, C(2)),
        };

        float total = 0f;
        foreach (var l in lines)
        {
            total += l.Gap + _font.LineSpacing * l.Scale;
        }

        float y = full.Y + (full.Height - total) / 2f;

        foreach (var l in lines)
        {
            y += l.Gap;
            DrawFitCentered(sb, l.Text, cx, y, l.Color, l.Scale, maxText);
            y += _font.LineSpacing * l.Scale;
        }
    }

    private void DrawCloseButton(SpriteBatch sb)
    {
        _sx = 1f;

        if (_closeIconTexture != null)
        {
            sb.Draw(_closeIconTexture, _closeButtonRect, Color.White);
            return;
        }

        ShapeRenderer.DrawRoundedRectangle(sb, _closeButtonRect, CloseFallbackColor, C(8));
        ShapeRenderer.DrawX(sb, _closeButtonRect.Center.ToVector2(), 22f * _c, Color.White, Math.Max(1, C(2)));
    }
}
