using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;

namespace GenericClickerGame.Menus;

public class Menu
{
    private static readonly Color BgColor = new Color(180, 210, 255, 180);
    private static readonly Color OptionColor = new Color(255, 255, 255, 220);
    private static readonly Color OptionHoverColor = new Color(235, 240, 250, 225);
    private static readonly Color OptionBorder = new Color(150, 180, 230, 160);
    private static readonly Color TextColor = new Color(40, 40, 60);

    private static readonly HashSet<string> FullWidthOptions = new();

    private const int BaseIconCirclePadding = 6;
    private const float IconImageScale = 1.3f;
    private const int BaseBorderThickness = 2;

    private const float IconHoverScaleTarget = 1.12f;
    private const float IconHoverLerpSpeed = 0.18f;

    private const float IconWobbleSpeed = 0.008f;
    private const float IconWobbleMaxAngle = 0.22f;

    private const int BasePanelRadius = 20;
    private const int BaseOptionRadius = 14;
    private const int BaseOptionHeight = 46;
    private const int BaseButtonWidth = 220;
    private const int BaseSpacingX = 10;
    private const int BaseSpacingY = 8;
    private const int BasePaddingX = 12;
    private const int BaseVerticalPadding = 14;
    private const float BaseOptionTextScale = 0.4f;

    private int PanelRadius;
    private int OptionRadius;
    private int BorderThickness;
    private int OptionHeight;
    private int ButtonWidth;
    private int SpacingX;
    private int SpacingY;
    private int PaddingX;
    private int VerticalPadding;
    private int Columns = 2;
    private int IconCirclePadding;
    private float OptionTextScale;
    private float _scale = 1f;
    private static readonly float MaxScale = OperatingSystem.IsAndroid() ? 2.6f : 1.0f;
    private static readonly int MaxIconSize = OperatingSystem.IsAndroid() ? 130 : 70;
    private int _viewportWidth;
    private int _viewportHeight;
    private int _panelY;
    private int _margin;
    private int MarginLeft => Math.Max(_margin, SafeArea.Left);
    private int MarginTop => Math.Max(_margin, SafeArea.Top);
    private int MarginRight => Math.Max(_margin, SafeArea.Right);
    private int MarginBottom => Math.Max(_margin, SafeArea.Bottom);
    private bool _iconOnRight;
    private readonly int _baseX;
    private readonly int _baseY;
    private readonly int _baseIconSize;
    private readonly int _baseRightMargin;

    private const float AnimationSpeed = 0.10f;

    public Rectangle IconRect { get; private set; }

    public IReadOnlyList<string> Options => _optionNames;

    public bool Visible { get; private set; }

    public Rectangle PanelRect => new Rectangle(_panelX, _panelY, _panelWidth, _panelHeight);

    private readonly List<string> _optionNames;
    private readonly GraphicsDevice _device;
    private readonly SpriteFont _font;
    private readonly Texture2D _iconTexture;

    private Texture2D _iconCircleBgTexture;
    private Texture2D _iconCircleTexture;
    private Texture2D _panelBgTexture;
    private Texture2D _optionNormalTexture;
    private Texture2D _optionHoverTexture;
    private Texture2D _optionFullNormalTexture;
    private Texture2D _optionFullHoverTexture;
    private RenderTarget2D _composited;

    private float _iconHoverScale = 1f;
    private float _animation;
    private float _iconWobbleTime;
    private bool _wasVisible;
    private bool _locked;
    private bool _vertical;

    private int _panelWidth;
    private int _panelHeight;
    private int _panelX;
    private int _iconSize;
    private Rectangle[] _optionRects;
    private bool[] _optionIsFullWidth;

    public Menu(GraphicsDevice device, SpriteFont font, List<string> optionNames, int x, int y, int size = 70, Texture2D iconTexture = null, bool iconOnRight = false)
    {
        _device = device;
        _font = font;
        _optionNames = optionNames != null ? new List<string>(optionNames) : new List<string>();
        _iconTexture = iconTexture;
        _viewportWidth = device.Viewport.Width;
        _viewportHeight = device.Viewport.Height;
        _iconOnRight = iconOnRight;
        _baseX = x;
        _baseY = y;
        _baseIconSize = size;
        _baseRightMargin = Math.Max(0, _viewportWidth - x - size);
        Resize(_viewportWidth, _viewportHeight);
        Layout();
        BuildTextures();
    }

    private int S(float value) => Math.Max(1, (int)Math.Round(value * _scale));

    public void SetVertical(bool vertical)
    {
        if (_vertical == vertical)
        {
            return;
        }

        _vertical = vertical;
        Resize(_viewportWidth, _viewportHeight);
    }

    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        _viewportWidth = width;
        _viewportHeight = height;
        int baseLeftMargin = Math.Max(15, SafeArea.Left);
        int baseRightMargin = Math.Max(15, SafeArea.Right);
        float responsiveWidth = OperatingSystem.IsAndroid() && width > height
            ? Math.Max(1f, (width - baseLeftMargin - baseRightMargin - 36f) / 2f)
            : width - 30f;

        float widthFit = _vertical
            ? responsiveWidth / (BaseButtonWidth + 2f * BasePaddingX)
            : responsiveWidth / (2f * BaseButtonWidth + BaseSpacingX + 2f * BasePaddingX);
        float scale = Math.Clamp(widthFit, 0.25f, MaxScale);

        int regularCount = 0;
        int fullCount = 0;
        foreach (string option in _optionNames)
        {
            if (FullWidthOptions.Contains(option))
            {
                fullCount++;
            }
            else
            {
                regularCount++;
            }
        }

        for (int i = 0; i < 2; i++)
        {
            _scale = scale;
            int margin = Math.Max(5, S(15));
            int availableWidth = Math.Max(1, width - margin * 2);
            int twoColumnWidth = 2 * S(BaseButtonWidth) + S(BaseSpacingX) + 2 * S(BasePaddingX);
            int columns = !_vertical && availableWidth >= twoColumnWidth ? 2 : 1;
            int rows;

            if (columns == 2)
            {
                int remainingRegular = regularCount;
                int effectiveFullCount = fullCount;
                if (remainingRegular % 2 == 1 && remainingRegular > 0)
                {
                    remainingRegular--;
                    effectiveFullCount++;
                }
                rows = (int)Math.Ceiling(remainingRegular / 2f) + effectiveFullCount;
            }
            else
            {
                rows = regularCount + fullCount;
            }

            float contentHeight = rows * BaseOptionHeight + Math.Max(0, rows - 1) * BaseSpacingY
                + 2 * BaseVerticalPadding + _baseIconSize + 20f;
            float heightFit = (height - 30f) / Math.Max(1f, contentHeight);
            scale = Math.Clamp(Math.Min(widthFit, heightFit), 0.25f, MaxScale);
        }

        if (OperatingSystem.IsAndroid() && width > height && !_vertical)
        {
            for (int i = 0; i < 8; i++)
            {
                _scale = scale;
                int fitMargin = Math.Max(5, S(15));
                int fitLeft = Math.Max(fitMargin, SafeArea.Left);
                int fitRight = Math.Max(fitMargin, SafeArea.Right);
                int fitAvailable = Math.Max(1, (width - fitLeft - fitRight - 36) / 2);
                int fitPadding = Math.Min(S(BasePaddingX), Math.Max(1, (width - 2 * fitMargin) / 8));
                int fitNeeded = 2 * S(BaseButtonWidth) + S(BaseSpacingX) + 2 * fitPadding;

                if (fitNeeded <= fitAvailable || scale <= 0.25f)
                {
                    break;
                }

                scale = Math.Max(0.25f, scale * fitAvailable / (float)fitNeeded * 0.995f);
            }
        }

        _scale = scale;
        _margin = Math.Max(5, S(15));
        int availableIconSize = Math.Max(1, Math.Min(width - 2 * _margin, height - 2 * _margin));
        _iconSize = Math.Min(Math.Max(1, Math.Min(MaxIconSize, Math.Max(28, (int)(Math.Min(width, height) * 0.4f)))), availableIconSize);
        int iconX = _iconOnRight
            ? width - Math.Max(MarginRight, S(_baseRightMargin)) - _iconSize
            : Math.Clamp(S(_baseX), MarginLeft, Math.Max(MarginLeft, width - _iconSize - MarginRight));
        int iconY = Math.Clamp(S(_baseY), MarginTop, Math.Max(MarginTop, height - _iconSize - MarginBottom));
        IconRect = new Rectangle(iconX, iconY, _iconSize, _iconSize);

        PanelRadius = S(BasePanelRadius);
        OptionRadius = S(BaseOptionRadius);
        BorderThickness = Math.Max(1, S(BaseBorderThickness));
        OptionHeight = S(BaseOptionHeight);
        SpacingX = S(BaseSpacingX);
        SpacingY = S(BaseSpacingY);
        PaddingX = Math.Min(S(BasePaddingX), Math.Max(1, (width - 2 * _margin) / 8));
        VerticalPadding = S(BaseVerticalPadding);
        IconCirclePadding = S(BaseIconCirclePadding);
        OptionTextScale = BaseOptionTextScale * _scale;

        int availablePanelWidth = Math.Max(1, width - MarginLeft - MarginRight);
        if (OperatingSystem.IsAndroid() && width > height)
        {
            availablePanelWidth = Math.Max(1, (width - MarginLeft - MarginRight - 36) / 2);
        }
        int twoColumnWidthFinal = 2 * S(BaseButtonWidth) + SpacingX + 2 * PaddingX;
        Columns = !_vertical && availablePanelWidth >= twoColumnWidthFinal ? 2 : 1;
        ButtonWidth = Columns == 2
            ? S(BaseButtonWidth)
            : _vertical
                ? Math.Max(1, Math.Min(S(BaseButtonWidth), availablePanelWidth - 2 * PaddingX))
                : Math.Max(1, availablePanelWidth - 2 * PaddingX);
        Layout();

        int desiredPanelY = IconRect.Bottom + S(10);
        _panelY = desiredPanelY + _panelHeight <= height - MarginBottom
            ? desiredPanelY
            : Math.Max(MarginTop, IconRect.Top - _panelHeight - S(10));
        _panelY = Math.Clamp(_panelY, MarginTop, Math.Max(MarginTop, height - _panelHeight - MarginBottom));

        if (_panelBgTexture != null || _optionNormalTexture != null)
        {
            if (TexturesKey() != _texturesKey)
            {
                BuildTextures();
            }
        }
    }

    private string _texturesKey;

    private string TexturesKey()
    {
        return $"{_panelWidth}|{_panelHeight}|{ButtonWidth}|{OptionHeight}|{PanelRadius}|{OptionRadius}|{BorderThickness}|{PaddingX}|{_iconSize}|{IconCirclePadding}";
    }

    private void Layout()
    {
        _optionRects = new Rectangle[_optionNames.Count];
        _optionIsFullWidth = new bool[_optionNames.Count];

        var regularIndices = new List<int>();
        var fullIndices = new List<int>();

        for (int i = 0; i < _optionNames.Count; i++)
        {
            if (FullWidthOptions.Contains(_optionNames[i]))
            {
                fullIndices.Add(i);
                _optionIsFullWidth[i] = true;
            }
            else
            {
                regularIndices.Add(i);
            }
        }

        if (Columns > 1 && regularIndices.Count % Columns == 1)
        {
            int last = regularIndices[regularIndices.Count - 1];
            regularIndices.RemoveAt(regularIndices.Count - 1);
            fullIndices.Insert(0, last);
            _optionIsFullWidth[last] = true;
        }

        _panelWidth = Columns * ButtonWidth + Math.Max(0, Columns - 1) * SpacingX + 2 * PaddingX;

        int regularRows = (int)Math.Ceiling(regularIndices.Count / (float)Columns);

        for (int j = 0; j < regularIndices.Count; j++)
        {
            int col = j % Columns;
            int row = j / Columns;
            int localX = PaddingX + col * (ButtonWidth + SpacingX);
            int localY = VerticalPadding + row * (OptionHeight + SpacingY);
            _optionRects[regularIndices[j]] = new Rectangle(localX, localY, ButtonWidth, OptionHeight);
        }

        int fullWidth = Math.Max(1, _panelWidth - 2 * PaddingX);

        for (int k = 0; k < fullIndices.Count; k++)
        {
            int row = regularRows + k;
            int localX = PaddingX;
            int localY = VerticalPadding + row * (OptionHeight + SpacingY);
            _optionRects[fullIndices[k]] = new Rectangle(localX, localY, fullWidth, OptionHeight);
        }

        int totalRows = regularRows + fullIndices.Count;
        _panelHeight = totalRows > 0
            ? totalRows * (OptionHeight + SpacingY) - SpacingY + 2 * VerticalPadding
            : 0;

        int maxPanelWidth = Math.Max(1, _viewportWidth - MarginLeft - MarginRight);
        if (OperatingSystem.IsAndroid() && _viewportWidth > _viewportHeight)
        {
            maxPanelWidth = Math.Max(1, (_viewportWidth - MarginLeft - MarginRight - 36) / 2);
        }
        _panelWidth = Math.Min(_panelWidth, maxPanelWidth);
        _panelX = _iconOnRight ? IconRect.Right - _panelWidth : IconRect.Left;
        _panelX = Math.Clamp(_panelX, MarginLeft, Math.Max(MarginLeft, _viewportWidth - _panelWidth - MarginRight));
    }

    public bool HasOption(string name) => _optionNames.Contains(name);

    public void AddOption(string name, string beforeOption = null)
    {
        if (_optionNames.Contains(name))
        {
            return;
        }

        int index = beforeOption != null ? _optionNames.IndexOf(beforeOption) : -1;

        if (index < 0)
        {
            _optionNames.Add(name);
        }
        else
        {
            _optionNames.Insert(index, name);
        }

        Relayout();
    }

    public void RemoveOption(string name)
    {
        if (_optionNames.Remove(name))
        {
            Relayout();
        }
    }

    private void Relayout()
    {
        Layout();
        int desiredPanelY = IconRect.Bottom + S(10);
        _panelY = desiredPanelY + _panelHeight <= _viewportHeight - MarginBottom
            ? desiredPanelY
            : Math.Max(MarginTop, IconRect.Top - _panelHeight - S(10));
        _panelY = Math.Clamp(_panelY, MarginTop, Math.Max(MarginTop, _viewportHeight - _panelHeight - MarginBottom));
        BuildPanelTextures();
    }

    public static Menu CreateMirroredFromUpgrades(
        GraphicsDevice device,
        SpriteFont font,
        List<string> optionNames,
        int viewportWidth,
        Texture2D iconTexture,
        int upgradesX = 15,
        int upgradesY = 15,
        int iconSize = 70)
    {
        int x = viewportWidth - upgradesX - iconSize;
        return new Menu(device, font, optionNames, x, upgradesY, iconSize, iconTexture, true);
    }

    private void BuildPanelTextures()
    {
        _panelBgTexture?.Dispose();
        _panelBgTexture = null;
        _optionNormalTexture?.Dispose();
        _optionNormalTexture = null;
        _optionHoverTexture?.Dispose();
        _optionHoverTexture = null;
        _optionFullNormalTexture?.Dispose();
        _optionFullNormalTexture = null;
        _optionFullHoverTexture?.Dispose();
        _optionFullHoverTexture = null;
        _composited?.Dispose();
        _composited = null;

        if (_panelHeight <= 0)
        {
            return;
        }

        _panelBgTexture = CreateRoundedGlassTexture(_panelWidth, _panelHeight, BgColor, PanelRadius, OptionBorder);

        _optionNormalTexture = CreateRoundedGlassTexture(ButtonWidth, OptionHeight, OptionColor, OptionRadius, OptionBorder);
        _optionHoverTexture = CreateRoundedGlassTexture(ButtonWidth, OptionHeight, OptionHoverColor, OptionRadius, OptionBorder);

        int fullWidth = Math.Max(1, _panelWidth - 2 * PaddingX);
        _optionFullNormalTexture = CreateRoundedGlassTexture(fullWidth, OptionHeight, OptionColor, OptionRadius, OptionBorder);
        _optionFullHoverTexture = CreateRoundedGlassTexture(fullWidth, OptionHeight, OptionHoverColor, OptionRadius, OptionBorder);

        _composited = new RenderTarget2D(_device, _panelWidth, _panelHeight);
    }

    private void BuildTextures()
    {
        _texturesKey = TexturesKey();
        BuildPanelTextures();

        _iconCircleBgTexture?.Dispose();
        _iconCircleTexture?.Dispose();
        _iconCircleBgTexture = null;
        _iconCircleTexture = null;
    }

    public void ToggleVisibility() => Visible = !Visible;

    public void CloseForce()
    {
        Visible = false;
        _locked = false;
    }

    public bool Locked => _locked;

    public void Reopen()
    {
        Visible = true;
    }

    public void HandleMKeyPress(bool ctrlHeld)
    {
        if (ctrlHeld)
        {
            if (!Visible)
            {
                Visible = true;
                _locked = true;
            }
            else if (_locked)
            {
                Visible = false;
                _locked = false;
            }
            else
            {
                _locked = true;
            }
        }
        else if (Visible)
        {
            Visible = false;
            _locked = false;
        }
        else
        {
            Visible = true;
            _locked = false;
        }
    }

    public string HandleClick(Point position)
    {
        if (IconRect.Contains(position))
        {
            ToggleVisibility();
            _locked = false;
            return null;
        }

        if (Visible)
        {
            int? index = GetOptionIndexAt(position);
            if (index.HasValue)
            {
                if (!_locked)
                {
                    Visible = false;
                }

                return _optionNames[index.Value];
            }
        }

        return null;
    }

    public bool HitsIconOrPanel(Point position)
    {
        return IconRect.Contains(position) || (Visible && PanelRect.Contains(position));
    }

    public int? GetOptionIndexAt(Point position)
    {
        if (!Visible)
        {
            return null;
        }

        for (int i = 0; i < _optionNames.Count; i++)
        {
            var rect = GetOptionRect(i);
            if (rect.Contains(position))
            {
                return i;
            }
        }

        return null;
    }

    private Rectangle GetOptionRect(int index)
    {
        var local = _optionRects[index];
        return new Rectangle(_panelX + local.X, PanelRect.Y + local.Y, local.Width, local.Height);
    }

    public void UpdateAnimation()
    {
        _animation = Visible
            ? Math.Min(1f, _animation + AnimationSpeed)
            : Math.Max(0f, _animation - AnimationSpeed);

        if (Visible && !_wasVisible)
        {
            _iconWobbleTime = 0f;
        }
        _wasVisible = Visible;

        _iconWobbleTime += IconWobbleSpeed;
    }

    public void PrepareComposite(SpriteBatch spriteBatch, MouseState mouseState)
    {
        if (_animation <= 0f || _panelHeight <= 0 || _composited == null)
        {
            return;
        }

        var previousTargets = _device.GetRenderTargets();
        _device.SetRenderTarget(_composited);
        _device.Clear(Color.Transparent);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(_panelBgTexture, Vector2.Zero, Color.White);

        var mousePos = new Vector2(mouseState.Position.X, mouseState.Position.Y);

        for (int i = 0; i < _optionNames.Count; i++)
        {
            var optionRectScreen = GetOptionRect(i);
            bool hovered = optionRectScreen.Contains(mousePos);
            var local = _optionRects[i];

            Texture2D optionTexture = _optionIsFullWidth[i]
                ? (hovered ? _optionFullHoverTexture : _optionFullNormalTexture)
                : (hovered ? _optionHoverTexture : _optionNormalTexture);

            spriteBatch.Draw(optionTexture, new Vector2(local.X, local.Y), Color.White);

            string label = _optionNames[i];
            var textSize = _font.MeasureString(label) * OptionTextScale;
            var textPos = new Vector2(
                local.X + local.Width / 2f - textSize.X / 2f,
                local.Y + local.Height / 2f - textSize.Y / 2f);
            spriteBatch.DrawString(_font, label, textPos, TextColor, 0f, Vector2.Zero, OptionTextScale, SpriteEffects.None, 0f);
        }

        spriteBatch.End();
        _device.SetRenderTargets(previousTargets);
    }

    public void Draw(SpriteBatch spriteBatch, MouseState mouseState)
    {
        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        DrawIcon(spriteBatch, mouseState);
        spriteBatch.End();

        if (_animation <= 0f || _panelHeight <= 0 || _composited == null)
        {
            DrawHitboxDebug(spriteBatch);
            return;
        }

        int visibleHeight = (int)(_panelHeight * _animation);
        if (visibleHeight <= 0)
        {
            DrawHitboxDebug(spriteBatch);
            return;
        }

        var sourceRect = new Rectangle(0, 0, _panelWidth, visibleHeight);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(_composited, new Vector2(_panelX, PanelRect.Y), sourceRect, Color.White);
        spriteBatch.End();

        DrawHitboxDebug(spriteBatch);
    }

    private void DrawHitboxDebug(SpriteBatch spriteBatch)
    {
        if (!Hitbox.DebugVisible)
        {
            return;
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        ShapeRenderer.DrawRectangleBorder(spriteBatch, IconRect, Color.Cyan, 2);

        if (Visible && _animation > 0f && _optionRects != null)
        {
            int visibleHeight = (int)(_panelHeight * _animation);
            ShapeRenderer.DrawRectangleBorder(spriteBatch, new Rectangle(_panelX, PanelRect.Y, _panelWidth, visibleHeight), Color.Orange, 2);

            for (int i = 0; i < _optionNames.Count; i++)
            {
                var rect = GetOptionRect(i);

                if (rect.Bottom <= PanelRect.Y + visibleHeight)
                {
                    ShapeRenderer.DrawRectangleBorder(spriteBatch, rect, Color.Lime, 2);
                }
            }
        }

        spriteBatch.End();
    }

    public void DrawIcon(SpriteBatch spriteBatch, MouseState mouseState)
    {
        if (_iconTexture == null)
        {
            return;
        }

        bool hovered = IconRect.Contains(mouseState.Position);
        float targetScale = hovered ? IconHoverScaleTarget : 1f;
        _iconHoverScale += (targetScale - _iconHoverScale) * IconHoverLerpSpeed;

        var iconCenter = new Vector2(IconRect.X + IconRect.Width / 2f, IconRect.Y + IconRect.Height / 2f);

        float rotation = -MathF.Sin(_iconWobbleTime) * IconWobbleMaxAngle * _animation;

        int frameWidth = _iconTexture.Width / 2;
        var frameRect = new Rectangle(_locked ? frameWidth : 0, 0, frameWidth, _iconTexture.Height);
        var origin = new Vector2(frameWidth / 2f, _iconTexture.Height / 2f);
        float fitScale = IconRect.Width / (float)frameWidth;
        spriteBatch.Draw(_iconTexture, iconCenter, frameRect, Color.White, rotation, origin, fitScale * _iconHoverScale, SpriteEffects.None, 0f);
    }

    private Texture2D CreateRoundedGlassTexture(int width, int height, Color fillColor, int radius, Color borderColor)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);

        var data = new Color[width * height];
        float halfW = width / 2f;
        float halfH = height / 2f;
        float r = Math.Min(radius, Math.Min(halfW, halfH));
        int cornerSize = (int)MathF.Ceiling(r) + 1;
        float deepInside = BorderThickness + 1.5f;

        for (int y = 0; y < height; y++)
        {
            bool cornerY = y < cornerSize || y >= height - cornerSize;
            Color rowInterior = default;
            bool rowInteriorSet = false;

            for (int x = 0; x < width; x++)
            {
                bool deep = false;

                if (!((x < cornerSize || x >= width - cornerSize) && cornerY))
                {
                    float edge = Math.Min(Math.Min(x + 0.5f, width - x - 0.5f), Math.Min(y + 0.5f, height - y - 0.5f));
                    deep = edge > deepInside;

                    if (deep && rowInteriorSet)
                    {
                        data[y * width + x] = rowInterior;
                        continue;
                    }
                }

                float px = x + 0.5f - halfW;
                float py = y + 0.5f - halfH;
                float dist = RoundedBoxSdf(px, py, halfW, halfH, r);

                float fillCoverage = MathHelper.Clamp(0.5f - dist, 0f, 1f);

                if (fillCoverage <= 0f)
                {
                    data[y * width + x] = Color.Transparent;
                    continue;
                }

                float rF = fillColor.R / 255f;
                float gF = fillColor.G / 255f;
                float bF = fillColor.B / 255f;
                float aF = fillColor.A / 255f;

                float rowFactor = 1f - (y / (float)height) * 0.6f;
                float highlightAlpha = MathHelper.Clamp((50f / 255f) * rowFactor, 0f, 1f) * fillCoverage;
                rF = MathHelper.Lerp(rF, 1f, highlightAlpha);
                gF = MathHelper.Lerp(gF, 1f, highlightAlpha);
                bF = MathHelper.Lerp(bF, 1f, highlightAlpha);

                float insetCoverage = MathHelper.Clamp(0.5f - (dist + BorderThickness), 0f, 1f);
                float ringCoverage = MathHelper.Clamp(fillCoverage - insetCoverage, 0f, 1f);

                if (ringCoverage > 0f && borderColor.A > 0)
                {
                    float borderA = borderColor.A / 255f;
                    rF = MathHelper.Lerp(rF, borderColor.R / 255f, ringCoverage * borderA);
                    gF = MathHelper.Lerp(gF, borderColor.G / 255f, ringCoverage * borderA);
                    bF = MathHelper.Lerp(bF, borderColor.B / 255f, ringCoverage * borderA);
                    aF = MathHelper.Lerp(aF, 1f, ringCoverage * borderA);
                }

                byte outA = (byte)(MathHelper.Clamp(aF, 0f, 1f) * fillCoverage * 255f);
                data[y * width + x] = new Color(
                    (byte)(MathHelper.Clamp(rF, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(gF, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(bF, 0f, 1f) * 255f),
                    outA);

                if (deep)
                {
                    rowInterior = data[y * width + x];
                    rowInteriorSet = true;
                }
            }
        }

        var texture = new Texture2D(_device, width, height);
        texture.SetData(data);
        return texture;
    }

    private Texture2D ApplyCircularMask(Texture2D source, int size)
    {
        size = Math.Max(size, 1);

        var sourceData = new Color[source.Width * source.Height];
        source.GetData(sourceData);

        var outData = new Color[size * size];
        float halfSize = size / 2f;
        float radius = halfSize - 1f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f - halfSize;
                float py = y + 0.5f - halfSize;
                float dist = MathF.Sqrt(px * px + py * py);
                float coverage = MathHelper.Clamp(radius - dist + 1f, 0f, 1f);

                if (coverage <= 0f)
                {
                    outData[y * size + x] = Color.Transparent;
                    continue;
                }

                int srcX = (int)((x / (float)size) * source.Width);
                int srcY = (int)((y / (float)size) * source.Height);
                srcX = Math.Clamp(srcX, 0, source.Width - 1);
                srcY = Math.Clamp(srcY, 0, source.Height - 1);

                var srcColor = sourceData[srcY * source.Width + srcX];
                outData[y * size + x] = srcColor * coverage;
            }
        }

        var masked = new Texture2D(_device, size, size);
        masked.SetData(outData);
        return masked;
    }

    private static float RoundedBoxSdf(float px, float py, float halfW, float halfH, float r)
    {
        float qx = Math.Abs(px) - halfW + r;
        float qy = Math.Abs(py) - halfH + r;
        float outsideX = Math.Max(qx, 0f);
        float outsideY = Math.Max(qy, 0f);
        float outsideDist = MathF.Sqrt(outsideX * outsideX + outsideY * outsideY);
        return outsideDist + Math.Min(Math.Max(qx, qy), 0f) - r;
    }
}