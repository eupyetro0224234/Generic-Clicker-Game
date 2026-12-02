using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame;

public class Home
{
    private const float ChromeBaseWidth = 1280f;
    private const float ChromeBaseHeight = 866f;
    private const float ChromeMin = 0.2f;
    private const float ChromeMax = 3f;
    private static readonly float TouchBoost = OperatingSystem.IsAndroid() ? 1.5f : 1f;

    private const float TitleBaseScale = 1.7f;
    private const float VersionBaseScale = 0.28f;
    private const float ButtonBaseScale = 0.40f;
    private const float MaxShadowAlpha = 40f;

    private const float ButtonBaseWidth = 380f;
    private const float ButtonBaseHeight = 64f;
    private const float ButtonBaseSpacing = 16f;

    private const float ButtonVisibleFraction = 0.85f;
    private const float TitleBlockBaseHeight = 210f;
    private const float VerticalPaddingBase = 40f;
    private const float FooterBaseHeight = 36f;
    private const float FooterBaseScale = 0.28f;

    private static readonly Color TextColor = new(47, 24, 63);
    private static readonly Color BorderColor = new(150, 150, 150);
    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color PlayColor = new(52, 152, 219);
    private static readonly Color PlayHoverColor = new(72, 172, 239);

    private const string TitleText = "Generic Clicker Game";

    private const string IntroText = "ehopyetro";
    private const float IntroBaseScale = 1.8f;
    private const float IntroFadeInSeconds = 0.9f;
    private const float IntroHoldSeconds = 1.6f;
    private const float IntroFadeOutSeconds = 1.0f;
    private const float PlayFadeSeconds = 0.6f;
    private const float IntroTotalSeconds = IntroFadeInSeconds + IntroHoldSeconds + IntroFadeOutSeconds;

    private readonly SpriteFont _font;
    private readonly string[] _labels = { "Jogar", "Conquistas", "Estatísticas", "Inventário", "Configurações", "Sair" };

    private const int PlayIndex = 0;
    private const int AchievementsIndex = 1;
    private const int StatisticsIndex = 2;
    private const int InventoryIndex = 3;
    private const int SettingsIndex = 4;
    private const int QuitIndex = 5;

    private readonly Rectangle[] _buttonRects;
    private readonly float[] _buttonScale;
    private readonly float[] _buttonShadow;
    private readonly bool[] _buttonActive;

    private bool _selectionVisible;

    private bool _returnWithSelection;
    private double _lastUpdateSeconds;
    private readonly TapTracker _tap = new();

    private int _width;
    private int _height;
    private float _c = 1f;
    private float _time;
    private float _introTime;
    private float _fadeTime;
    private RenderTarget2D _snapshot;
    private bool _snapshotPending;
    private int _selected;
    private Vector2 _titleCenter;
    private float _titleMaxWidth;
    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    public bool Visible { get; private set; }

    public bool IntroActive { get; private set; }

    public bool IntroPaused { get; set; }

    public float IntroReveal => IntroActive ? 1f - IntroBlackAlpha() : 1f;

    public bool FadingOut { get; private set; }

    public Action OnPlay { get; set; }
    public Action OnOpenAchievements { get; set; }
    public Action OnOpenStatistics { get; set; }
    public Action OnOpenInventory { get; set; }
    public Action OnOpenSettings { get; set; }
    public Action OnQuit { get; set; }

    public Func<Point, bool> PointerBlocked { get; set; }

    public Texture2D ImageIconTexture { get; set; }

    public Action OnOpenImage { get; set; }

    public Func<bool> ImageIconVisible { get; set; }

    private bool ShowImageIcon => ImageIconTexture != null && (ImageIconVisible?.Invoke() ?? true);

    public Rectangle ImageIconBounds => ShowImageIcon ? _imageIconRect : Rectangle.Empty;

    private const int ImageIconTarget = 100;
    private float _imageIconHover;
    private float _imageIconPress;

    private Rectangle _imageIconRect;

    public Home(SpriteFont font, int width, int height)
    {
        _font = font;
        _width = width;
        _height = height;

        _buttonRects = new Rectangle[_labels.Length];
        _buttonScale = new float[_labels.Length];
        _buttonShadow = new float[_labels.Length];
        _buttonActive = new bool[_labels.Length];

        for (int i = 0; i < _buttonScale.Length; i++)
        {
            _buttonScale[i] = 1f;
        }

        Layout();
    }

    public void Show(bool intro = false)
    {
        Visible = true;
        IntroActive = intro;
        _introTime = 0f;
        FadingOut = false;
        _snapshotPending = false;
        ReleaseSnapshot();
        if (_returnWithSelection && !intro)
        {
            _selectionVisible = true;
        }
        else
        {
            _selected = PlayIndex;
            _selectionVisible = false;
        }

        _returnWithSelection = false;
        _time = 0f;
        _tap.Reset();
        _previousMouseState = Mouse.GetState();
        _previousKeyboardState = Keyboard.GetState();

        Layout();

        bool useHover = !intro && !_selectionVisible && (!OperatingSystem.IsAndroid() || RawTouch.MouseActive);
        var mousePoint = CurrentMousePoint();

        for (int i = 0; i < _buttonScale.Length; i++)
        {
            bool marked = _selectionVisible
                ? i == _selected
                : useHover && ButtonAt(mousePoint) == i;

            _buttonScale[i] = marked ? 1.05f : 1f;
            _buttonShadow[i] = marked ? MaxShadowAlpha : 0f;
            _buttonActive[i] = marked;
        }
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

    private void Layout()
    {
        int count = _labels.Length;
        float footerReservedHeight = OperatingSystem.IsAndroid() ? 110f : FooterBaseHeight;
        float baseTotal = TitleBlockBaseHeight + count * ButtonBaseHeight + (count - 1) * ButtonBaseSpacing + VerticalPaddingBase * 2f + footerReservedHeight;

        float usableHeight = Math.Max(1, _height - SafeArea.Top - SafeArea.Bottom);
        float fit = usableHeight / baseTotal;

        _c = Math.Min(Math.Min(_width / ChromeBaseWidth, _height / ChromeBaseHeight * TouchBoost), fit);
        _c = Math.Clamp(_c, ChromeMin, ChromeMax);

        int padding = C(VerticalPaddingBase);
        int sideMargin = Math.Max(20, Math.Max(SafeArea.Left, SafeArea.Right));

        float hoverTextScale = ButtonBaseScale * _c * 1.05f;
        float maxTextWidth = 0f;

        foreach (string label in _labels)
        {
            maxTextWidth = Math.Max(maxTextWidth, _font.MeasureString(label).X * hoverTextScale);
        }

        int minVisibleWidth = (int)Math.Ceiling(maxTextWidth) + C(24) * 2 + Math.Max(0, SafeArea.Left);
        int buttonWidth = Math.Max(C(ButtonBaseWidth), (int)Math.Ceiling(minVisibleWidth / ButtonVisibleFraction));
        buttonWidth = Math.Max(1, Math.Min(buttonWidth, (int)((_width - sideMargin) / ButtonVisibleFraction)));
        int buttonHeight = Math.Max(20, C(ButtonBaseHeight));
        int spacing = Math.Max(2, C(ButtonBaseSpacing));
        int contentHeight = C(baseTotal);

        int top = SafeArea.Top + Math.Max(0, (int)Math.Round((usableHeight - contentHeight) / 2f));

        _titleMaxWidth = Math.Max(1, (_width - 2 * sideMargin) * 0.85f);
        _titleCenter = new Vector2(_width / 2f, top + padding + C(TitleBlockBaseHeight) * 0.42f);

        int buttonsTop = top + padding + C(TitleBlockBaseHeight);
        int buttonX = -(int)Math.Round(buttonWidth * (1f - ButtonVisibleFraction));

        for (int i = 0; i < count; i++)
        {
            _buttonRects[i] = new Rectangle(buttonX, buttonsTop + i * (buttonHeight + spacing), buttonWidth, buttonHeight);
        }

        int iconSize = Math.Max(28, C(OperatingSystem.IsAndroid() ? 84f : 58f));
        int iconLeft = Math.Max(C(16), SafeArea.Left);
        int iconBottom = Math.Max(C(16), SafeArea.Bottom);
        _imageIconRect = new Rectangle(iconLeft, _height - iconBottom - iconSize, iconSize, iconSize);
    }

    public void Update(GameTime gameTime, MouseState mouseState, KeyboardState keyboardState)
    {
        if (!Visible)
        {
            _previousMouseState = mouseState;
            _previousKeyboardState = keyboardState;
            return;
        }

        double nowSeconds = gameTime.TotalGameTime.TotalSeconds;

        if (nowSeconds - _lastUpdateSeconds > 0.1)
        {
            _previousMouseState = new MouseState(
                mouseState.X,
                mouseState.Y,
                _previousMouseState.ScrollWheelValue,
                _previousMouseState.LeftButton,
                _previousMouseState.MiddleButton,
                _previousMouseState.RightButton,
                _previousMouseState.XButton1,
                _previousMouseState.XButton2);
        }

        _lastUpdateSeconds = nowSeconds;

        if (IntroActive)
        {
            UpdateIntro(gameTime, mouseState, keyboardState);
            return;
        }

        _time += (float)gameTime.ElapsedGameTime.TotalSeconds;

        Layout();
        HandleKeyboard(keyboardState);

        if (Visible)
        {
            HandleMouse(mouseState);
        }

        if (Visible)
        {
            AnimateButtons(mouseState);
        }

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    public void AdvanceBlocked(GameTime gameTime)
    {
        if (!Visible)
        {
            return;
        }

        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _time += delta;

        if (!IntroActive)
        {
            return;
        }

        _introTime = IntroPaused
            ? Math.Min(_introTime + delta, IntroFadeInSeconds)
            : _introTime + delta;

        if (_introTime >= IntroTotalSeconds)
        {
            IntroActive = false;
            _time = 0f;
            _tap.Reset();
            Layout();
        }
    }

    public void AdvanceAnimation(GameTime gameTime)
    {
        if (!Visible || IntroActive)
        {
            return;
        }

        _time += (float)gameTime.ElapsedGameTime.TotalSeconds;
    }

    private void HandleKeyboard(KeyboardState keyboardState)
    {
        bool JustPressed(Keys key) => keyboardState.IsKeyDown(key) && !_previousKeyboardState.IsKeyDown(key);

        int count = _labels.Length;

        bool down = JustPressed(Keys.Down);
        bool up = JustPressed(Keys.Up);
        bool enter = JustPressed(Keys.Enter);

        bool mouseOnButton = false;

        if ((down || up || enter) && !_selectionVisible)
        {
            int hovered = ButtonAt(CurrentMousePoint());
            mouseOnButton = hovered >= 0;

            if (hovered >= 0)
            {
                _selected = hovered;
            }
        }

        if (down)
        {
            _selected = (_selected + 1) % count;
            _selectionVisible = true;
        }
        else if (up)
        {
            _selected = (_selected - 1 + count) % count;
            _selectionVisible = true;
        }
        else if (enter)
        {
            if (!_selectionVisible && !mouseOnButton)
            {
                return;
            }

            _returnWithSelection = _selectionVisible;
            Activate(_selected);
        }
    }

    private static Point CurrentMousePoint()
    {
        if (OperatingSystem.IsAndroid() && RawTouch.Enabled && RawTouch.MouseActive)
        {
            return new Point(RawTouch.FrameMouseX, RawTouch.FrameMouseY);
        }

        var mouse = Mouse.GetState();
        return new Point(mouse.X, mouse.Y);
    }

    private void HandleMouse(MouseState mouseState)
    {
        var mousePos = new Point(mouseState.X, mouseState.Y);

        if (mousePos != new Point(_previousMouseState.X, _previousMouseState.Y))
        {
            _selectionVisible = false;

            int hovered = ButtonAt(mousePos);

            if (hovered >= 0)
            {
                _selected = hovered;
            }
        }

        bool justClicked = mouseState.LeftButton == ButtonState.Pressed
            && _previousMouseState.LeftButton == ButtonState.Released;

        bool pressed = mouseState.LeftButton == ButtonState.Pressed;
        bool justReleased = mouseState.LeftButton == ButtonState.Released
            && _previousMouseState.LeftButton == ButtonState.Pressed;

        int hit = _tap.Update(pressed, justClicked, justReleased, mousePos, TargetAt);

        if (hit == ImageIconTarget)
        {
            _imageIconPress = 1f;
            OnOpenImage?.Invoke();
        }
        else if (hit >= 0)
        {
            _selected = hit;
            _returnWithSelection = false;
            Activate(hit);
        }
    }

    private int TargetAt(Point point)
    {
        if (ShowImageIcon && OnOpenImage != null && PointerBlocked?.Invoke(point) != true && _imageIconRect.Contains(point))
        {
            return ImageIconTarget;
        }

        return ButtonAt(point);
    }

    private void DrawImageIcon(SpriteBatch sb)
    {
        if (!ShowImageIcon)
        {
            _imageIconHover = 0f;
            _imageIconPress = 0f;
            return;
        }

        bool hovered = !OperatingSystem.IsAndroid() && !IntroActive && _imageIconRect.Contains(CurrentMousePoint());
        _imageIconHover = hovered ? Math.Min(1f, _imageIconHover + 0.15f) : Math.Max(0f, _imageIconHover - 0.15f);
        _imageIconPress = Math.Max(0f, _imageIconPress - 0.08f);

        float scale = 1f + 0.08f * _imageIconHover - 0.1f * MathF.Sin(_imageIconPress * MathF.PI);
        float rotation = MathHelper.ToRadians(4f) * _imageIconHover * MathF.Sin(_time * 6f);

        var origin = new Vector2(ImageIconTexture.Width / 2f, ImageIconTexture.Height / 2f);
        var center = _imageIconRect.Center.ToVector2();
        var drawScale = new Vector2(_imageIconRect.Width / (float)ImageIconTexture.Width, _imageIconRect.Height / (float)ImageIconTexture.Height) * scale;

        sb.Draw(ImageIconTexture, center, null, Color.White, rotation, origin, drawScale, SpriteEffects.None, 0f);
    }

    private int ButtonAt(Point point)
    {
        if (PointerBlocked?.Invoke(point) == true)
        {
            return -1;
        }

        for (int i = 0; i < _buttonRects.Length; i++)
        {
            if (_buttonRects[i].Contains(point))
            {
                return i;
            }
        }

        return -1;
    }

    private void Activate(int index)
    {
        switch (index)
        {
            case PlayIndex:
                OnPlay?.Invoke();
                break;
            case AchievementsIndex:
                OnOpenAchievements?.Invoke();
                break;
            case StatisticsIndex:
                OnOpenStatistics?.Invoke();
                break;
            case InventoryIndex:
                OnOpenInventory?.Invoke();
                break;
            case SettingsIndex:
                OnOpenSettings?.Invoke();
                break;
            case QuitIndex:
                OnQuit?.Invoke();
                break;
        }
    }

    private void AnimateButtons(MouseState mouseState)
    {
        var mouse = new Point(mouseState.X, mouseState.Y);

        for (int i = 0; i < _buttonRects.Length; i++)
        {
            bool active = _selectionVisible ? i == _selected : ButtonAt(mouse) == i;
            _buttonActive[i] = active;

            _buttonShadow[i] = active
                ? Math.Min(MaxShadowAlpha, _buttonShadow[i] + 6f)
                : Math.Max(0f, _buttonShadow[i] - 6f);

            float target = active ? 1.05f : 1f;
            _buttonScale[i] += (target - _buttonScale[i]) * 0.2f;

            if (Math.Abs(_buttonScale[i] - target) < 0.001f)
            {
                _buttonScale[i] = target;
            }
        }
    }

    private void DrawText(SpriteBatch sb, string text, Vector2 pos, Color color, float scale)
    {
        sb.DrawString(_font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void DrawCenteredText(SpriteBatch sb, string text, float centerX, float y, Color color, float scale)
    {
        float w = _font.MeasureString(text).X * scale;
        DrawText(sb, text, new Vector2(centerX - w / 2f, y), color, scale);
    }

    private void DrawBoldCenteredText(SpriteBatch sb, string text, float centerX, float y, Color color, float scale)
    {
        DrawCenteredText(sb, text, centerX + 1f, y, color, scale);
        DrawCenteredText(sb, text, centerX, y + 1f, color, scale);
        DrawCenteredText(sb, text, centerX + 1f, y + 1f, color, scale);
        DrawCenteredText(sb, text, centerX, y, color, scale);
    }

    private static void DrawRoundedRectWithBorder(SpriteBatch sb, Rectangle rect, Color fill, Color border, int radius, int thickness)
    {
        ShapeRenderer.DrawRoundedRectangle(sb, rect, border, radius);

        var inner = new Rectangle(
            rect.X + thickness,
            rect.Y + thickness,
            Math.Max(0, rect.Width - thickness * 2),
            Math.Max(0, rect.Height - thickness * 2));

        ShapeRenderer.DrawRoundedRectangle(sb, inner, fill, Math.Max(0, radius - thickness));
    }

    private void UpdateIntro(GameTime gameTime, MouseState mouseState, KeyboardState keyboardState)
    {
        float delta = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _introTime = IntroPaused
            ? Math.Min(_introTime + delta, IntroFadeInSeconds)
            : _introTime + delta;
        _time += delta;

        bool clicked = mouseState.LeftButton == ButtonState.Pressed
            && _previousMouseState.LeftButton == ButtonState.Released
            && PointerBlocked?.Invoke(new Point(mouseState.X, mouseState.Y)) != true;

        bool keyPressed = false;
        foreach (var key in keyboardState.GetPressedKeys())
        {
            if (!_previousKeyboardState.IsKeyDown(key))
            {
                keyPressed = true;
                break;
            }
        }

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;

        float fadeOutStart = IntroFadeInSeconds + IntroHoldSeconds;
        bool skip = !IntroPaused && (clicked || keyPressed);

        if (skip && _introTime < fadeOutStart)
        {
            _introTime = fadeOutStart;
        }
        else if (skip || _introTime >= IntroTotalSeconds)
        {
            IntroActive = false;
            _time = 0f;
            _tap.Reset();
            Layout();
        }
    }

    private float IntroBlackAlpha()
    {
        float fadeOutStart = IntroFadeInSeconds + IntroHoldSeconds;

        if (_introTime <= fadeOutStart)
        {
            return 1f;
        }

        return Math.Clamp(1f - (_introTime - fadeOutStart) / IntroFadeOutSeconds, 0f, 1f);
    }

    private float IntroAlpha()
    {
        if (_introTime < IntroFadeInSeconds)
        {
            return _introTime / IntroFadeInSeconds;
        }

        if (_introTime < IntroFadeInSeconds + IntroHoldSeconds)
        {
            return 1f;
        }

        return Math.Clamp(1f - (_introTime - IntroFadeInSeconds - IntroHoldSeconds) / IntroFadeOutSeconds, 0f, 1f);
    }

    private void DrawIntro(SpriteBatch sb)
    {
        float black = IntroBlackAlpha();

        if (black < 1f)
        {
            DrawMenu(sb);
        }

        if (black > 0f)
        {
            ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), Color.Black.WithAlpha(black));
        }

        float scale = IntroBaseScale * CloseButtonLayout.Scale(_width, _height);
        float measured = _font.MeasureString(IntroText).X;

        if (measured > 0f)
        {
            scale = Math.Min(scale, _width * 0.8f / measured);
        }

        float y = _height / 2f - _font.LineSpacing * scale / 2f;
        DrawBoldCenteredText(sb, IntroText, _width / 2f, y, Color.White.WithAlpha(IntroAlpha()), scale);
    }

    private float FittedTitleScale()
    {
        float scale = TitleBaseScale * _c;
        float measured = _font.MeasureString(TitleText).X;

        return measured > 0f ? Math.Min(scale, _titleMaxWidth / measured) : scale;
    }

    private void DrawRotatedText(SpriteBatch sb, string text, Vector2 center, float scale, float rotation, Color color)
    {
        Vector2 size = _font.MeasureString(text);
        sb.DrawString(_font, text, center, color, rotation, size / 2f, scale, SpriteEffects.None, 0f);
    }

    private void DrawTitle(SpriteBatch sb)
    {
        float fitted = FittedTitleScale() / 1.06f;

        float rotation = MathF.Sin(_time * 1.6f) * MathHelper.ToRadians(3.5f);
        float scale = fitted * (1f + 0.05f * MathF.Sin(_time * 3.2f));

        DrawRotatedText(sb, TitleText, _titleCenter + new Vector2(1f, 0f), scale, rotation, TextColor);
        DrawRotatedText(sb, TitleText, _titleCenter + new Vector2(0f, 1f), scale, rotation, TextColor);
        DrawRotatedText(sb, TitleText, _titleCenter + new Vector2(1f, 1f), scale, rotation, TextColor);
        DrawRotatedText(sb, TitleText, _titleCenter, scale, rotation, TextColor);
    }

    private void DrawFooter(SpriteBatch sb)
    {
        float scale = (OperatingSystem.IsAndroid() ? 0.34f : FooterBaseScale) * _c;
        int year = DateTime.Now.Year;
        string text = year > 2025 ? $"v{Info.CurrentGameVersion} (2025-{year})" : $"v{Info.CurrentGameVersion} (2025)";
        float y = _height - SafeArea.Bottom - C(14) - _font.LineSpacing * scale;

        DrawCenteredText(sb, text, _width / 2f, y, TextColor, scale);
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

        if (IntroActive)
        {
            DrawIntro(sb);
            return;
        }

        DrawMenu(sb);
    }

    private void DrawMenu(SpriteBatch sb)
    {
        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), BgColor);

        DrawTitle(sb);
        DrawFooter(sb);

        DrawImageIcon(sb);

        for (int i = 0; i < _buttonRects.Length; i++)
        {
            DrawButton(sb, i);
        }
    }

    public void StartPlayFade()
    {
        Visible = false;
        FadingOut = true;
        _fadeTime = 0f;
        _snapshotPending = true;
        _tap.Reset();
    }

    public void UpdateFade(float deltaSeconds)
    {
        if (!FadingOut || _snapshotPending)
        {
            return;
        }

        _fadeTime += deltaSeconds;

        if (_fadeTime >= PlayFadeSeconds)
        {
            FadingOut = false;
            ReleaseSnapshot();
        }
    }

    public void PrepareFadeSnapshot(SpriteBatch sb)
    {
        if (!_snapshotPending)
        {
            return;
        }

        _snapshotPending = false;

        var device = sb.GraphicsDevice;
        ReleaseSnapshot();
        _snapshot = new RenderTarget2D(device, Math.Max(1, _width), Math.Max(1, _height));

        device.SetRenderTarget(_snapshot);
        device.Clear(BgColor);
        sb.Begin(blendState: BlendState.NonPremultiplied);
        DrawMenu(sb);
        sb.End();
        device.SetRenderTarget(null);
    }

    public void DrawFadeOut(SpriteBatch sb)
    {
        if (!FadingOut || _snapshot == null || _snapshotPending)
        {
            return;
        }

        float alpha = Math.Clamp(1f - _fadeTime / PlayFadeSeconds, 0f, 1f);
        var viewport = sb.GraphicsDevice.Viewport;

        sb.Begin(blendState: BlendState.NonPremultiplied);
        sb.Draw(_snapshot, new Rectangle(0, 0, viewport.Width, viewport.Height), Color.White.WithAlpha(alpha));
        sb.End();
    }

    private void ReleaseSnapshot()
    {
        _snapshot?.Dispose();
        _snapshot = null;
    }

    private void DrawButton(SpriteBatch sb, int index)
    {
        var rect = _buttonRects[index];
        float scale = _buttonScale[index];
        float shadow = _buttonShadow[index];

        int sw = (int)(rect.Width * scale);
        int sh = (int)(rect.Height * scale);
        var scaled = new Rectangle(rect.Center.X - sw / 2, rect.Center.Y - sh / 2, sw, sh);
        int radius = (int)(C(24) * scale);

        if (shadow > 0f)
        {
            int pad = Math.Max(1, C(3));
            var shadowRect = new Rectangle(scaled.X - pad, scaled.Y - pad, scaled.Width + pad * 2, scaled.Height + pad * 2);
            ShapeRenderer.DrawRoundedRectangle(sb, shadowRect, new Color(0, 0, 0, (int)shadow), radius);
        }

        bool isPlay = index == PlayIndex;
        bool active = _buttonActive[index];
        float blend = shadow / MaxShadowAlpha;

        Color fill;
        Color border;
        Color textColor;

        if (isPlay)
        {
            fill = active ? PlayHoverColor : PlayColor;
            border = PlayColor;
            textColor = Color.White;
        }
        else
        {
            fill = new Color((int)(255 - blend * 10), (int)(255 - blend * 10), (int)(255 - blend * 5));
            border = BorderColor;
            textColor = TextColor;
        }

        DrawRoundedRectWithBorder(sb, scaled, fill, border, radius, Math.Max(1, C(2)));

        float textScale = ButtonBaseScale * _c * scale;
        float textY = scaled.Center.Y - _font.LineSpacing * textScale / 2f;

        float visibleLeft = Math.Max(scaled.Left, Math.Max(0, SafeArea.Left));
        float textCenterX = (visibleLeft + scaled.Right) / 2f;
        DrawBoldCenteredText(sb, _labels[index], textCenterX, textY, textColor, textScale);
    }
}