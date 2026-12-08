using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Mods;
using GenericClickerGame.Shapes;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame;

public class Settings
{
    private const int OptionsPerRow = 2;

    private const float BaseWidth = 1280f;
    private const float BaseContentHeight = 680f;
    private const float BaseRowHeight = 62f;
    private const float MinUiScale = 0.6f;
    private const float MaxUiScale = 3f;
    private static readonly float TouchBoost = OperatingSystem.IsAndroid() ? 1.5f : 1f;

    private float _s = 1f;
    private float _chrome = 1f;
    private int _lastOutrosCount = -1;

    private int OptionHeight = 50;
    private int OptionRadius = 20;
    private int SpacingX = 15;
    private int SpacingY = 12;
    private int ContentMargin = 60;

    private int SliderWidth = 180;
    private int SliderHeight = 16;

    private int ScrollSpeed = 30;

    private int _topY = 85;
    private int _sectionHeight = 45;
    private int _sectionGap = 10;
    private int _groupGap = 35;
    private int _afterSliderGap = 20;
    private int _bottomPad = 30;
    private int _border = 2;

    private float TitleTextScale = 0.60f;
    private float SectionTextScale = 0.46f;
    private float OptionTextScale = 0.36f;
    private float ToggleValueTextScale = 0.40f;

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextColor = new(47, 24, 63);
    private static readonly Color SectionColor = new(200, 190, 255, 230);
    private static readonly Color BoxBorderColor = new(150, 150, 150);
    private static readonly Color TrackColor = new(200, 200, 200);
    private static readonly Color TrackBorderColor = new(100, 100, 100);
    private static readonly Color HandleColor = new(70, 130, 230);
    private static readonly Color HandleHoverColor = new(100, 150, 255);
    private static readonly Color HandleBorderColor = new(50, 100, 180);
    private static readonly Color RestartWarningColor = new(200, 0, 0);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);
    private static readonly Color SearchButtonColor = new(120, 180, 255);
    private static readonly Color SearchButtonBorderColor = new(60, 120, 180);

    private static readonly Dictionary<string, bool> DefaultToggles = new()
    {
        ["Clique Esquerdo"] = true,
        ["Clique Direito"] = true,
        ["Clique Botão do Meio"] = false,
        ["Rolagem do Mouse"] = false,
        ["Multitoque"] = false,
        ["Verificar atualizações"] = true,
        ["Usar dados móveis"] = true,
        ["Mostrar descrição de conquistas bloqueadas"] = false,
        ["Menu vertical"] = false,
        ["Mostrar sequência"] = true,
        ["Formatar pontuação"] = true,
        ["Exibir imagens"] = true,
        ["Auto compra"] = true,
        ["Mostrar hitbox"] = false,
    };

    private static readonly Dictionary<string, int> DefaultSliders = new()
    {
        ["Volume Conquistas"] = 100,
        ["Volume Mini Evento"] = 100,
        ["Brilho do fundo"] = 100,
    };

    private static readonly List<string> ClickKeys = new()
    {
        "Clique Esquerdo", "Clique Direito", "Clique Botão do Meio", "Rolagem do Mouse",
    };

    private static readonly List<string> PlatformToggleKeys = new()
    {
        "Clique Esquerdo", "Clique Direito", "Clique Botão do Meio", "Rolagem do Mouse", "Multitoque",
    };

    private static readonly List<string> AndroidControlesKeys = new()
    {
        "Multitoque",
    };

    private static List<string> ControlesKeys
    {
        get
        {
            if (!OperatingSystem.IsAndroid())
            {
                return ClickKeys;
            }

            return RawTouch.MouseActive ? ClickKeys : AndroidControlesKeys;
        }
    }

    private static string CurrentPlatform => OperatingSystem.IsAndroid() ? "android" : "pc";

    private static Dictionary<string, bool> BuildDefaultToggles()
    {
        var defaults = new Dictionary<string, bool>(DefaultToggles);

        if (OperatingSystem.IsAndroid())
        {
            defaults["Multitoque"] = false;
        }

        return defaults;
    }

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;
    private readonly Texture2D _statisticsIconTexture;
    private readonly Texture2D _infoIconTexture;

    private int _width;
    private int _height;

    private const string ConfigSection = "config";
    private const int ConfigVersion = 2;
    private readonly string _legacyConfigPath;

    private Dictionary<string, bool> _toggles;
    private Dictionary<string, int> _sliders;

    private bool _consoleAtivo;

    public bool ImageViewed { get; set; }

    public bool Visible { get; private set; }

    private bool _valorOriginalAtivarMods;
    public bool PrecisaReiniciar { get; private set; }

    public Action OnOpenStatistics { get; set; }

    public Func<bool> AutoBuyAvailable { get; set; }

    public Action OnOpenInfo { get; set; }

    private int _scrollY;
    private int _upHeldFrames;
    private int _downHeldFrames;
    private const int ArrowRepeatDelayFrames = 18;
    private int _maxScroll;
    private bool _isScrolling;
    private int _scrollDragStartOffset;

    private bool _touchTracking;
    private bool _touchDragging;
    private Point _touchStart;
    private Point _touchLast;
    private int _touchStartScroll;
    private string _pendingToggleKey;
    private string _pendingSliderKey;

    private string _draggingSlider;

    private Rectangle _closeButtonRect;
    private readonly TapTracker _closeTap = new();
    private Rectangle _searchButtonRect;
    private Rectangle _infoButtonRect;

    private const long IconLongPressMs = 350;
    private int _iconPress = -1;
    private long _iconPressStartMs;
    private Point _iconPressStart;
    private bool _iconPressMoved;

    private readonly List<(Rectangle Rect, string Key)> _toggleRects = new();
    private readonly List<(Rectangle Track, Rectangle Handle, string Key)> _sliderRects = new();

    private readonly Dictionary<string, float> _hoverShadow = new();
    private readonly Dictionary<string, float> _hoverScale = new();

    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    private class ConfigFile
    {
        public Dictionary<string, bool> Toggles { get; set; } = new();
        public Dictionary<string, int> Sliders { get; set; } = new();
        public Dictionary<string, bool> ModToggles { get; set; } = new();
        public Dictionary<string, int> ModSliders { get; set; } = new();
        public string Platform { get; set; }
        public int Version { get; set; }
    }

    public Settings(GraphicsDevice device, SpriteFont font, int width, int height, Texture2D closeIconTexture = null, Texture2D statisticsIconTexture = null, Texture2D infoIconTexture = null)
    {
        _font = font;
        _width = width;
        _height = height;
        _closeIconTexture = closeIconTexture;
        _statisticsIconTexture = statisticsIconTexture;
        _infoIconTexture = infoIconTexture;

        _ = device;

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string folder = Path.Combine(appData, "genericclickergame");
        Directory.CreateDirectory(folder);
        _legacyConfigPath = Path.Combine(folder, "config.json");

        RepositionFixedButtons();
        LoadConfig();
    }

    private List<string> BuildOutrosKeys()
    {
        var keys = new List<string>();

        if (ISettings.Attached)
        {
            keys.Add(ModsToggleKey);
        }

        keys.Add("Verificar atualizações");

        if (OperatingSystem.IsAndroid())
        {
            keys.Add("Usar dados móveis");
        }

        keys.Add("Mostrar descrição de conquistas bloqueadas");
        keys.Add("Menu vertical");
        keys.Add("Mostrar sequência");
        keys.Add("Formatar pontuação");

        if (OperatingSystem.IsAndroid())
        {
            if (AutoBuyAvailable?.Invoke() ?? false)
            {
                keys.Add("Auto compra");
            }

            keys.Add("Mostrar hitbox");
        }

        if (ImageViewed)
        {
            keys.Add("Exibir imagens");
        }

        if (_consoleAtivo && _toggles != null && _toggles.ContainsKey("Manter console aberto"))
        {
            keys.Add("Manter console aberto");
        }

        return keys;
    }

    private int OutrosCount() => BuildOutrosKeys().Count;

    private int S(float value) => (int)Math.Round(value * _s);

    private int C(float value) => (int)Math.Round(value * _chrome);

    private void ApplyScale()
    {
        int outrosRows = (int)Math.Ceiling(OutrosCount() / (float)OptionsPerRow);
        float baseHeight = BaseContentHeight + outrosRows * BaseRowHeight;
        float fitW = _width / BaseWidth;
        float fitH = (_height - 8f) / baseHeight;
        _s = Math.Clamp(Math.Min(fitW, fitH * TouchBoost), MinUiScale, MaxUiScale);
        _lastOutrosCount = OutrosCount();
        _chrome = Math.Clamp(Math.Min(fitW, (_height - 8f) / (BaseContentHeight + 3f * BaseRowHeight) * TouchBoost), MinUiScale, MaxUiScale);

        OptionHeight = S(50);
        OptionRadius = S(20);
        SpacingX = S(15);
        SpacingY = S(12);
        ContentMargin = Math.Max(S(60), Math.Max(SafeArea.Left, SafeArea.Right));

        SliderWidth = S(180);
        SliderHeight = Math.Max(8, S(16));

        ScrollSpeed = Math.Max(10, S(30));

        _topY = Math.Max(S(85), CloseButtonLayout.Right(_width, _height).Bottom + S(10));
        _sectionHeight = S(45);
        _sectionGap = S(10);
        _groupGap = S(35);
        _afterSliderGap = S(20);
        float statsC = Math.Clamp(Math.Min(_width / 1280f, _height / 866f * TouchBoost), 0.35f, 3f);
        _bottomPad = OperatingSystem.IsAndroid() ? Math.Max(0, (int)Math.Round(32f * statsC) - SpacingY) : 0;
        _border = Math.Max(1, S(2));

        TitleTextScale = 0.60f * CloseButtonLayout.Scale(_width, _height);
        SectionTextScale = 0.46f * _s;
        OptionTextScale = 0.36f * _s;
        ToggleValueTextScale = 0.40f * _s;
    }

    private void RepositionFixedButtons()
    {
        ApplyScale();

        _closeButtonRect = CloseButtonLayout.Right(_width, _height);
        _infoButtonRect = CloseButtonLayout.Left(_width, _height);
        _searchButtonRect = CloseButtonLayout.LeftNext(_width, _height);
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        RepositionFixedButtons();
    }

    private void LoadConfig()
    {
        _toggles = BuildDefaultToggles();
        _sliders = new Dictionary<string, int>(DefaultSliders);

        try
        {
            string json = GenericClickerGame.Data.Save.LoadSection(ConfigSection, _legacyConfigPath);

            if (!string.IsNullOrWhiteSpace(json))
            {
                var loaded = JsonSerializer.Deserialize<ConfigFile>(json);

                if (loaded != null)
                {
                    foreach (var kv in loaded.Toggles)
                    {
                        if (_toggles.ContainsKey(kv.Key) || kv.Key == "Manter console aberto")
                        {
                            _toggles[kv.Key] = kv.Value;
                        }
                    }

                    bool platformChanged = !string.IsNullOrEmpty(loaded.Platform) && loaded.Platform != CurrentPlatform;

                    if (platformChanged)
                    {
                        var platformDefaults = BuildDefaultToggles();

                        foreach (string key in PlatformToggleKeys)
                        {
                            _toggles[key] = platformDefaults[key];
                        }
                    }

                    bool versionMigrated = loaded.Version < ConfigVersion;

                    if (versionMigrated && OperatingSystem.IsAndroid())
                    {
                        _toggles["Multitoque"] = false;
                        _toggles["Clique Esquerdo"] = true;
                        _toggles["Clique Direito"] = true;
                        _toggles["Clique Botão do Meio"] = false;
                        _toggles["Rolagem do Mouse"] = false;
                    }

                    foreach (var kv in loaded.Sliders)
                    {
                        if (_sliders.ContainsKey(kv.Key))
                        {
                            _sliders[kv.Key] = kv.Value;
                        }
                    }

                    ISettings.LoadPersisted(loaded.ModToggles, loaded.ModSliders);

                    if (platformChanged || versionMigrated)
                    {
                        SaveConfig();
                    }
                }
            }
            else
            {
                SaveConfig();
            }
        }
        catch
        {
            _toggles = BuildDefaultToggles();
            _sliders = new Dictionary<string, int>(DefaultSliders);
        }

    }

    private void SaveConfig()
    {
        try
        {
            var data = new ConfigFile
            {
                Toggles = _toggles,
                Sliders = _sliders,
                ModToggles = ISettings.SnapshotToggles(),
                ModSliders = ISettings.SnapshotSliders(),
                Platform = CurrentPlatform,
                Version = ConfigVersion,
            };
            string json = JsonSerializer.Serialize(data);
            GenericClickerGame.Data.Save.SaveSection(ConfigSection, json);
        }
        catch
        {
        }
    }

    public void ResetToDefaults()
    {
        _toggles = BuildDefaultToggles();
        _sliders = new Dictionary<string, int>(DefaultSliders);

        if (_consoleAtivo)
        {
            _toggles["Manter console aberto"] = false;
        }

        var notify = ISettings.ResetToDefaults();
        SaveConfig();
        notify?.Invoke();
    }

    public void AddConsoleOption()
    {
        if (_consoleAtivo)
        {
            return;
        }

        _consoleAtivo = true;

        if (!_toggles.ContainsKey("Manter console aberto"))
        {
            _toggles["Manter console aberto"] = false;
            SaveConfig();
        }
    }

    public void RemoveConsoleOption()
    {
        if (!_consoleAtivo)
        {
            return;
        }

        _consoleAtivo = false;

        if (_toggles.Remove("Manter console aberto"))
        {
            SaveConfig();
        }
    }

    private const string ModsToggleKey = "Ativar Mods";

    public bool GetToggle(string key)
    {
        if (ISettings.IsModKey(key))
        {
            return ISettings.ReadToggle(key);
        }

        if (key == ModsToggleKey)
        {
            return ISettings.Attached && (ISettings.GetModsEnabled?.Invoke() ?? true);
        }

        return _toggles.TryGetValue(key, out var value) && value;
    }

    public void SetToggle(string key, bool value)
    {
        _toggles[key] = value;
        SaveConfig();
    }

    public int GetSlider(string key)
    {
        if (ISettings.IsModKey(key))
        {
            return ISettings.ReadSlider(key);
        }

        return _sliders.TryGetValue(key, out var value) ? value : 100;
    }

    public void FlushPending()
    {
        if (ISettings.ConsumeDirty())
        {
            SaveConfig();
        }
    }

    private readonly Dictionary<string, string> _safeTextCache = new();
    private HashSet<char> _supportedChars;

    private string SafeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        if (_safeTextCache.TryGetValue(text, out var cached))
        {
            return cached;
        }

        _supportedChars ??= new HashSet<char>(_font.Characters);

        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (!_supportedChars.Contains(chars[i]))
            {
                chars[i] = _supportedChars.Contains('?') ? '?' : ' ';
            }
        }

        string result = new string(chars);
        _safeTextCache[text] = result;
        return result;
    }

    private string DisplayLabel(string key)
    {
        if (ISettings.IsModKey(key))
        {
            return SafeText(ISettings.GetLabel(key));
        }

        return key == "Verificar atualizações" ? "Aviso de atualização disponível" : key;
    }

    public bool IsLeftClickAllowed => GetToggle("Clique Esquerdo");
    public bool IsRightClickAllowed => GetToggle("Clique Direito");
    public bool IsMiddleClickAllowed => GetToggle("Clique Botão do Meio");
    public bool IsMouseScrollAllowed => GetToggle("Rolagem do Mouse");
    public bool IsMultiTouchAllowed => GetToggle("Multitoque");

    public readonly struct VolumeSettings
    {
        public float AchievementVolume { get; init; }
        public float MiniEventVolume { get; init; }
    }

    public VolumeSettings GetVolumeSettings() => new()
    {
        AchievementVolume = GetSlider("Volume Conquistas") / 100f,
        MiniEventVolume = GetSlider("Volume Mini Evento") / 100f,
    };

    public float GetBrightnessSetting() => Math.Max(35, GetSlider("Brilho do fundo")) / 100f;

    public void Show()
    {
        Visible = true;
        _scrollY = 0;
        _iconPress = -1;
        _closeTap.Reset();
        ResetTouchTracking();
        _draggingSlider = null;
        _isScrolling = false;
        _valorOriginalAtivarMods = GetToggle("Ativar Mods");
        PrecisaReiniciar = false;
    }

    public void Hide()
    {
        Visible = false;
        _scrollY = 0;
        _iconPress = -1;
        _closeTap.Reset();
        ResetTouchTracking();
        _draggingSlider = null;
        _isScrolling = false;
    }

    public void ToggleVisibility()
    {
        if (Visible)
        {
            Hide();
        }
        else
        {
            Show();
        }
    }

    private int ContentX() => ContentMargin;

    private int ContentWidth() => _width - 2 * ContentMargin;

    private void CalculateContentHeight()
    {
        int sectionHeight = _sectionHeight + _sectionGap;
        int rowHeight = OptionHeight + SpacingY;

        int outrosKeysCount = OutrosCount();

        int total = _topY;
        total += sectionHeight;
        total += (int)Math.Ceiling(ControlesKeys.Count / (float)OptionsPerRow) * rowHeight;
        total += _groupGap;
        total += sectionHeight;
        total += 2 * rowHeight;
        total += _groupGap;
        total += sectionHeight;
        total += rowHeight;
        total += _afterSliderGap;

        int outrosRows = (int)Math.Ceiling(outrosKeysCount / (float)OptionsPerRow);
        total += outrosRows * rowHeight;

        foreach (var group in ISettings.GetGroups())
        {
            total += _groupGap + sectionHeight;
            total += (int)Math.Ceiling(group.ToggleKeys.Count / (float)OptionsPerRow) * rowHeight;
            total += group.SliderKeys.Count * rowHeight;
        }

        total += _bottomPad;

        _maxScroll = Math.Max(0, total - _height);
    }

    private (float Alpha, float Scale) Animate(string key, bool isHovered)
    {
        float alpha = _hoverShadow.TryGetValue(key, out var a) ? a : 0f;
        alpha = isHovered ? Math.Min(40f, alpha + 6f) : Math.Max(0f, alpha - 6f);
        _hoverShadow[key] = alpha;

        float scale = _hoverScale.TryGetValue(key, out var s) ? s : 1f;
        float target = isHovered ? 1.03f : 1f;
        scale += (target - scale) * 0.2f;
        if (MathF.Abs(scale - target) < 0.001f)
        {
            scale = target;
        }
        _hoverScale[key] = scale;

        return (alpha, scale);
    }

    private static void DrawRoundedRectWithBorder(SpriteBatch spriteBatch, Rectangle rect, Color fillColor, Color borderColor, int radius, int borderThickness)
    {
        if (borderThickness <= 0)
        {
            ShapeRenderer.DrawRoundedRectangle(spriteBatch, rect, fillColor, radius);
            return;
        }

        ShapeRenderer.DrawRoundedRectangle(spriteBatch, rect, borderColor, radius);

        var inner = new Rectangle(
            rect.X + borderThickness,
            rect.Y + borderThickness,
            Math.Max(0, rect.Width - borderThickness * 2),
            Math.Max(0, rect.Height - borderThickness * 2));

        ShapeRenderer.DrawRoundedRectangle(spriteBatch, inner, fillColor, Math.Max(0, radius - borderThickness));
    }

    private static void DrawBoldString(SpriteBatch spriteBatch, SpriteFont font, string text, Vector2 position, Color color, float scale)
    {
        spriteBatch.DrawString(font, text, position + new Vector2(1f, 0f), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        spriteBatch.DrawString(font, text, position + new Vector2(0f, 1f), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        spriteBatch.DrawString(font, text, position + new Vector2(1f, 1f), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        spriteBatch.DrawString(font, text, position, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private Rectangle DrawAnimatedBox(SpriteBatch spriteBatch, Rectangle rect, float alpha, float scale, int radius)
    {
        int w = (int)(rect.Width * scale);
        int h = (int)(rect.Height * scale);
        var scaledRect = new Rectangle(rect.Center.X - w / 2, rect.Center.Y - h / 2, w, h);
        int scaledRadius = Math.Max(0, (int)(radius * scale));

        if (alpha > 0f)
        {
            int pad = Math.Max(1, (int)(3 * _s * scale));
            var shadowRect = new Rectangle(scaledRect.X - pad, scaledRect.Y - pad, scaledRect.Width + pad * 2, scaledRect.Height + pad * 2);
            ShapeRenderer.DrawRoundedRectangle(spriteBatch, shadowRect, Color.Black.WithAlpha(alpha / 255f), scaledRadius);
        }

        float blend = alpha / 40f;
        var fillColor = new Color((int)(255 - blend * 10), (int)(255 - blend * 10), (int)(255 - blend * 5));
        DrawRoundedRectWithBorder(spriteBatch, scaledRect, fillColor, BoxBorderColor, scaledRadius, _border);

        return scaledRect;
    }

    private int DrawSectionTitle(SpriteBatch spriteBatch, string title, int x, int y)
    {
        int boxWidth = ContentWidth();
        int boxHeight = _sectionHeight;
        var boxRect = new Rectangle(x, y - _scrollY, boxWidth, boxHeight);

        if (boxRect.Bottom < 0 || boxRect.Top > _height)
        {
            return y + boxHeight + _sectionGap;
        }

        DrawRoundedRectWithBorder(spriteBatch, boxRect, SectionColor, BoxBorderColor, OptionRadius, _border);

        var titleSize = _font.MeasureString(title) * SectionTextScale;
        var titlePos = new Vector2(boxRect.Center.X - titleSize.X / 2f, boxRect.Center.Y - titleSize.Y / 2f);
        spriteBatch.DrawString(_font, title, titlePos, TextColor, 0f, Vector2.Zero, SectionTextScale, SpriteEffects.None, 0f);

        return y + boxHeight + _sectionGap;
    }

    private int DrawSliderOption(SpriteBatch spriteBatch, MouseState mouseState, string key, int x, int y, int width)
    {
        int drawY = y - _scrollY;
        var containerRect = new Rectangle(x, drawY, width, OptionHeight);

        if (containerRect.Bottom < 0 || containerRect.Top > _height)
        {
            return y + OptionHeight + SpacingY;
        }

        var mousePos = new Point(mouseState.X, mouseState.Y);
        bool isHovered = containerRect.Contains(mousePos) || _draggingSlider == key;
        var (alpha, scale) = Animate(key, isHovered);
        var scaledRect = DrawAnimatedBox(spriteBatch, containerRect, alpha, scale, OptionRadius);

        string label = DisplayLabel(key);
        var labelSize = _font.MeasureString(label) * OptionTextScale;
        var labelPos = new Vector2(scaledRect.X + S(20), scaledRect.Center.Y - labelSize.Y / 2f);
        spriteBatch.DrawString(_font, label, labelPos, TextColor, 0f, Vector2.Zero, OptionTextScale, SpriteEffects.None, 0f);

        int sliderX = scaledRect.X + scaledRect.Width - SliderWidth - S(25);
        int sliderY = scaledRect.Y + (scaledRect.Height - SliderHeight) / 2;
        var trackRect = new Rectangle(sliderX, sliderY, SliderWidth, SliderHeight);
        DrawRoundedRectWithBorder(spriteBatch, trackRect, TrackColor, TrackBorderColor, SliderHeight / 2, Math.Max(1, S(1)));

        int sliderMin = 0;
        int sliderMax = 100;
        string sliderSuffix = "%";
        if (ISettings.IsModKey(key))
        {
            ISettings.TryGetSliderRange(key, out sliderMin, out sliderMax, out sliderSuffix);
            sliderSuffix = SafeText(sliderSuffix);
        }

        int currentValue = GetSlider(key);
        int displayValue = key == "Brilho do fundo" ? Math.Max(35, currentValue) : currentValue;
        float sliderFraction = sliderMax > sliderMin
            ? Math.Clamp((displayValue - sliderMin) / (float)(sliderMax - sliderMin), 0f, 1f)
            : 0f;
        int sliderPos = sliderX + (int)(sliderFraction * SliderWidth);

        var handleRect = new Rectangle(sliderPos - S(6), sliderY - S(2), S(12), SliderHeight + S(4));
        bool handleHovered = handleRect.Contains(mousePos) || _draggingSlider == key;
        var handleColor = handleHovered ? HandleHoverColor : HandleColor;
        DrawRoundedRectWithBorder(spriteBatch, handleRect, handleColor, HandleBorderColor, S(8), Math.Max(1, S(1)));

        string valueText = key == "Brilho do fundo"
            ? (currentValue < 35 ? "35% (mínimo)" : $"{displayValue}%")
            : $"{currentValue}{sliderSuffix}";

        var valueSize = _font.MeasureString(valueText) * ToggleValueTextScale;
        var valuePos = new Vector2(sliderX - S(8) - valueSize.X, scaledRect.Center.Y - valueSize.Y / 2f);
        DrawBoldString(spriteBatch, _font, valueText, valuePos, TextColor, ToggleValueTextScale);

        _sliderRects.Add((trackRect, handleRect, key));
        return y + OptionHeight + SpacingY;
    }

    private int DrawOptions(SpriteBatch spriteBatch, MouseState mouseState, List<string> keys, int x, int y)
    {
        var mousePos = new Point(mouseState.X, mouseState.Y);
        int totalWidth = ContentWidth();
        int buttonWidth = (totalWidth - (OptionsPerRow - 1) * SpacingX) / OptionsPerRow;

        for (int i = 0; i < keys.Count; i++)
        {
            string key = keys[i];
            bool value = GetToggle(key);

            int row = i / OptionsPerRow;
            int col = i % OptionsPerRow;
            bool alone = i == keys.Count - 1 && keys.Count % OptionsPerRow == 1;
            int optionX = x + col * (buttonWidth + SpacingX);
            int optionY = y + row * (OptionHeight + SpacingY);
            int drawY = optionY - _scrollY;

            var optionRect = new Rectangle(optionX, drawY, alone ? totalWidth : buttonWidth, OptionHeight);
            _toggleRects.Add((optionRect, key));

            if (optionRect.Bottom < 0 || optionRect.Top > _height)
            {
                continue;
            }

            bool isHovered = optionRect.Contains(mousePos);
            var (alpha, scale) = Animate(key, isHovered);
            var scaledRect = DrawAnimatedBox(spriteBatch, optionRect, alpha, scale, OptionRadius);

            string valueText = value ? "Ativado" : "Desativado";
            var valueSize = _font.MeasureString(valueText) * ToggleValueTextScale;

            string label = DisplayLabel(key);
            float labelScale = OptionTextScale;
            var labelSize = _font.MeasureString(label) * labelScale;
            float labelMaxWidth = scaledRect.Width - S(18) * 2 - valueSize.X - S(12);
            if (labelMaxWidth > 0f && labelSize.X > labelMaxWidth)
            {
                labelScale *= labelMaxWidth / labelSize.X;
                labelSize = _font.MeasureString(label) * labelScale;
            }

            var labelPos = new Vector2(scaledRect.X + S(18), scaledRect.Center.Y - labelSize.Y / 2f);
            spriteBatch.DrawString(_font, label, labelPos, TextColor, 0f, Vector2.Zero, labelScale, SpriteEffects.None, 0f);

            var valuePos = new Vector2(scaledRect.X + scaledRect.Width - S(18) - valueSize.X, scaledRect.Center.Y - valueSize.Y / 2f);
            DrawBoldString(spriteBatch, _font, valueText, valuePos, TextColor, ToggleValueTextScale);
        }

        int totalRows = (int)Math.Ceiling(keys.Count / (float)OptionsPerRow);
        return y + totalRows * (OptionHeight + SpacingY);
    }

    private void DrawCloseButton(SpriteBatch spriteBatch)
    {
        if (_closeIconTexture != null)
        {
            var dest = new Rectangle(_closeButtonRect.X, _closeButtonRect.Y, _closeButtonRect.Width, _closeButtonRect.Height);
            spriteBatch.Draw(_closeIconTexture, dest, Color.White);
            return;
        }

        ShapeRenderer.DrawRoundedRectangle(spriteBatch, _closeButtonRect, CloseFallbackColor, C(8));
        ShapeRenderer.DrawX(spriteBatch, _closeButtonRect.Center.ToVector2(), 22f * _chrome, Color.White, Math.Max(1, C(2)));
    }

    private int IconAt(Point point)
    {
        int slop = OperatingSystem.IsAndroid() ? Math.Max(2, C(6)) : 0;

        Rectangle info = _infoButtonRect;
        info.Inflate(slop, slop);
        if (info.Contains(point))
        {
            return 0;
        }

        Rectangle stats = _searchButtonRect;
        stats.Inflate(slop, slop);
        return stats.Contains(point) ? 1 : -1;
    }

    private bool HandleIconTouch(Point mousePos, bool pressedLeft, bool justClickedLeft, bool justReleasedLeft)
    {
        if (justClickedLeft)
        {
            int hit = IconAt(mousePos);
            if (hit < 0)
            {
                _iconPress = -1;
                return false;
            }

            _iconPress = hit;
            _iconPressStartMs = Environment.TickCount64;
            _iconPressStart = mousePos;
            _iconPressMoved = false;
            return true;
        }

        if (_iconPress < 0)
        {
            return false;
        }

        if (pressedLeft)
        {
            if (Math.Abs(mousePos.X - _iconPressStart.X) > C(12) || Math.Abs(mousePos.Y - _iconPressStart.Y) > C(12))
            {
                _iconPressMoved = true;
            }

            return true;
        }

        if (justReleasedLeft)
        {
            int pressed = _iconPress;
            bool longPress = Environment.TickCount64 - _iconPressStartMs >= IconLongPressMs;
            bool moved = _iconPressMoved;
            _iconPress = -1;

            if (!moved && !longPress && IconAt(_touchLast) == pressed)
            {
                if (pressed == 0)
                {
                    OnOpenInfo?.Invoke();
                }
                else
                {
                    OnOpenStatistics?.Invoke();
                }
            }

            return true;
        }

        _iconPress = -1;
        return false;
    }

    private void DrawIconTooltip(SpriteBatch spriteBatch, MouseState mouseState)
    {
        int index = -1;

        if (OperatingSystem.IsAndroid())
        {
            if (_iconPress >= 0 && !_iconPressMoved && Environment.TickCount64 - _iconPressStartMs >= IconLongPressMs)
            {
                index = _iconPress;
            }
        }
        else if (mouseState.X >= 0 && mouseState.Y >= 0)
        {
            index = IconAt(new Point(mouseState.X, mouseState.Y));
        }

        if (index < 0)
        {
            return;
        }

        string text = index == 0 ? "Sobre" : "Estatísticas";
        Rectangle anchor = index == 0 ? _infoButtonRect : _searchButtonRect;

        float scale = 0.36f * _chrome * (OperatingSystem.IsAndroid() ? 1.4f : 1f);
        int padX = Math.Max(6, C(14));
        int padY = Math.Max(4, C(10));
        int radius = Math.Max(4, C(16));

        Vector2 size = _font.MeasureString(text) * scale;
        int w = (int)MathF.Ceiling(size.X) + padX * 2;
        int h = (int)MathF.Ceiling(size.Y) + padY * 2;

        int x = Math.Clamp(anchor.Center.X - w / 2, 4, Math.Max(4, _width - w - 4));
        int y = anchor.Bottom + Math.Max(4, C(8));
        var rect = new Rectangle(x, y, w, h);

        DrawRoundedRectWithBorder(spriteBatch, rect, new Color(195, 220, 255), new Color(150, 180, 230), radius, Math.Max(1, C(2)));
        spriteBatch.DrawString(_font, text, new Vector2(x + padX, y + padY), new Color(40, 40, 60), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void DrawInfoButton(SpriteBatch spriteBatch)
    {
        if (_infoIconTexture != null)
        {
            spriteBatch.Draw(_infoIconTexture, _infoButtonRect, Color.White);
            return;
        }

        DrawRoundedRectWithBorder(spriteBatch, _infoButtonRect, SearchButtonColor, SearchButtonBorderColor, C(20), Math.Max(1, C(2)));

        float scale = 0.5f * _chrome;
        Vector2 size = _font.MeasureString("i") * scale;
        spriteBatch.DrawString(_font, "i", new Vector2(_infoButtonRect.Center.X - size.X / 2f, _infoButtonRect.Center.Y - size.Y / 2f), Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void DrawStatisticsButton(SpriteBatch spriteBatch)
    {
        if (_statisticsIconTexture != null)
        {
            spriteBatch.Draw(_statisticsIconTexture, _searchButtonRect, Color.White);
            return;
        }

        DrawRoundedRectWithBorder(spriteBatch, _searchButtonRect, SearchButtonColor, SearchButtonBorderColor, C(20), Math.Max(1, C(2)));

        int barWidth = Math.Max(3, C(6));
        int barGap = Math.Max(2, C(3));
        int totalWidth = barWidth * 3 + barGap * 2;
        int startX = _searchButtonRect.Center.X - totalWidth / 2;
        int baseY = _searchButtonRect.Center.Y + C(10);
        int[] heights = { C(10), C(16), C(22) };

        for (int i = 0; i < heights.Length; i++)
        {
            var bar = new Rectangle(startX + i * (barWidth + barGap), baseY - heights[i], barWidth, heights[i]);
            ShapeRenderer.DrawFilledRectangle(spriteBatch, bar, Color.White);
        }
    }

    private bool GetScrollbar(out Rectangle track, out Rectangle thumb)
    {
        float c = Math.Clamp(Math.Min(_width / 1280f, _height / 866f * TouchBoost), 0.35f, 3f);

        int w = OperatingSystem.IsAndroid()
            ? Math.Max(18, (int)Math.Round(26f * c))
            : Math.Max(6, (int)Math.Round(12f * c));
        int top = (int)Math.Round(130f * c);
        int h = Math.Max(1, _height - 2 * top);

        track = new Rectangle(_width - w - Math.Max(5, SafeArea.Right), top, w, h);
        thumb = Rectangle.Empty;

        if (_maxScroll <= 0)
        {
            return false;
        }

        float visibleRatio = _height / (float)(_maxScroll + _height);
        int thumbHeight = Math.Min(h, Math.Max((int)Math.Round(30f * c), (int)(visibleRatio * h)));
        float scrollRatio = _scrollY / (float)_maxScroll;
        int thumbY = top + (int)(scrollRatio * (h - thumbHeight));

        thumb = new Rectangle(track.X, thumbY, w, thumbHeight);
        return true;
    }

    private void DrawScrollbar(SpriteBatch spriteBatch)
    {
        if (!GetScrollbar(out Rectangle track, out Rectangle thumb))
        {
            return;
        }

        int radius = track.Width / 2;
        ShapeRenderer.DrawRoundedRectangle(spriteBatch, track, new Color(200, 200, 200, 150), radius);
        DrawRoundedRectWithBorder(spriteBatch, thumb, new Color(100, 100, 100, 200), new Color(70, 70, 70), radius, 1);
    }

    public void Draw(SpriteBatch spriteBatch, MouseState mouseState)
    {
        if (!Visible)
        {
            return;
        }

        var viewport = spriteBatch.GraphicsDevice.Viewport;
        if (viewport.Width > 0 && viewport.Height > 0 && (viewport.Width != _width || viewport.Height != _height))
        {
            Resize(viewport.Width, viewport.Height);
        }
        else if (_lastOutrosCount != OutrosCount())
        {
            RepositionFixedButtons();
        }

        _toggleRects.Clear();
        _sliderRects.Clear();

        CalculateContentHeight();
        _scrollY = Math.Clamp(_scrollY, 0, _maxScroll);

        ShapeRenderer.DrawFilledRectangle(spriteBatch, new Rectangle(0, 0, _width, _height), BgColor);

        int x = ContentX();
        int sliderWidth = ContentWidth();

        const string title = "Configurações";
        var titleSize = _font.MeasureString(title) * TitleTextScale;
        var titlePos = new Vector2(_width / 2f - titleSize.X / 2f, CloseButtonLayout.HeaderCenterY(_width, _height) - titleSize.Y / 2f);
        spriteBatch.DrawString(_font, title, titlePos, TextColor, 0f, Vector2.Zero, TitleTextScale, SpriteEffects.None, 0f);

        int y = _topY;
        y = DrawSectionTitle(spriteBatch, "Controles", x, y);
        y = DrawOptions(spriteBatch, mouseState, ControlesKeys, x, y);
        y += _groupGap;

        y = DrawSectionTitle(spriteBatch, "Som", x, y);
        y = DrawSliderOption(spriteBatch, mouseState, "Volume Conquistas", x, y, sliderWidth);
        y = DrawSliderOption(spriteBatch, mouseState, "Volume Mini Evento", x, y, sliderWidth);
        y += _groupGap;

        y = DrawSectionTitle(spriteBatch, "Outros", x, y);
        y = DrawSliderOption(spriteBatch, mouseState, "Brilho do fundo", x, y, sliderWidth);
        y += _afterSliderGap;

        var outrosKeys = BuildOutrosKeys();

        y = DrawOptions(spriteBatch, mouseState, outrosKeys, x, y);

        foreach (var group in ISettings.GetGroups())
        {
            y += _groupGap;
            y = DrawSectionTitle(spriteBatch, SafeText("Mod: " + group.Title), x, y);

            if (group.ToggleKeys.Count > 0)
            {
                y = DrawOptions(spriteBatch, mouseState, group.ToggleKeys, x, y);
            }

            foreach (var sliderKey in group.SliderKeys)
            {
                y = DrawSliderOption(spriteBatch, mouseState, sliderKey, x, y, sliderWidth);
            }
        }

        if (_maxScroll > 0)
        {
            DrawScrollbar(spriteBatch);
        }

        DrawCloseButton(spriteBatch);
        DrawInfoButton(spriteBatch);
        DrawStatisticsButton(spriteBatch);
        DrawIconTooltip(spriteBatch, mouseState);

        if (PrecisaReiniciar)
        {
            const string restartText = "Reinicie o jogo para aplicar mudanças";
            var restartSize = _font.MeasureString(restartText) * OptionTextScale;
            var restartPos = new Vector2(_width / 2f - restartSize.X / 2f, _height - S(25) - restartSize.Y / 2f);
            spriteBatch.DrawString(_font, restartText, restartPos, RestartWarningColor, 0f, Vector2.Zero, OptionTextScale, SpriteEffects.None, 0f);
        }
    }

    public void SyncInput(MouseState mouseState, KeyboardState keyboardState)
    {
        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    public void Update(MouseState mouseState, KeyboardState keyboardState)
    {
        if (!Visible)
        {
            _previousMouseState = mouseState;
            _previousKeyboardState = keyboardState;
            return;
        }

        HandleKeyboard(keyboardState);
        HandleMouse(mouseState);

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    private void HandleKeyboard(KeyboardState keyboardState)
    {
        bool JustPressed(Keys key) => keyboardState.IsKeyDown(key) && !_previousKeyboardState.IsKeyDown(key);

        bool altHeld = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        if (JustPressed(Keys.Escape) || (altHeld && JustPressed(Keys.F4)))
        {
            Hide();
            return;
        }

        _upHeldFrames = keyboardState.IsKeyDown(Keys.Up) ? _upHeldFrames + 1 : 0;
        _downHeldFrames = keyboardState.IsKeyDown(Keys.Down) ? _downHeldFrames + 1 : 0;

        if (_upHeldFrames == 1)
        {
            _scrollY = Math.Max(0, _scrollY - ScrollSpeed);
        }
        else if (_upHeldFrames > ArrowRepeatDelayFrames)
        {
            _scrollY = Math.Max(0, _scrollY - Math.Max(2, ScrollSpeed / 3));
        }

        if (_downHeldFrames == 1)
        {
            _scrollY = Math.Min(_maxScroll, _scrollY + ScrollSpeed);
        }
        else if (_downHeldFrames > ArrowRepeatDelayFrames)
        {
            _scrollY = Math.Min(_maxScroll, _scrollY + Math.Max(2, ScrollSpeed / 3));
        }

        if (JustPressed(Keys.PageUp)) _scrollY = Math.Max(0, _scrollY - _height / 2);
        else if (JustPressed(Keys.PageDown)) _scrollY = Math.Min(_maxScroll, _scrollY + _height / 2);
        else if (JustPressed(Keys.Home)) _scrollY = 0;
        else if (JustPressed(Keys.End)) _scrollY = _maxScroll;
    }

    private void ResetTouchTracking()
    {
        _touchTracking = false;
        _touchDragging = false;
        _pendingToggleKey = null;
        _pendingSliderKey = null;
    }

    private void BeginTouchTracking(Point position)
    {
        _touchTracking = true;
        _touchDragging = false;
        _touchStart = position;
        _touchStartScroll = _scrollY;
    }

    private void UpdateTouchTracking(Point position)
    {
        if (!_touchTracking)
        {
            return;
        }

        int dx = position.X - _touchStart.X;
        int dy = position.Y - _touchStart.Y;

        if (!_touchDragging)
        {
            int threshold = Math.Max(8, S(12));

            if (_pendingSliderKey != null && Math.Abs(dx) > threshold && Math.Abs(dx) > Math.Abs(dy))
            {
                _draggingSlider = _pendingSliderKey;
                ResetTouchTracking();
                return;
            }

            if (OperatingSystem.IsAndroid() && Math.Abs(dy) > threshold && Math.Abs(dy) >= Math.Abs(dx))
            {
                _touchDragging = true;
                _pendingToggleKey = null;
                _pendingSliderKey = null;
                _touchStart = position;
                _touchStartScroll = _scrollY;
                return;
            }
        }

        if (_touchDragging)
        {
            _scrollY = Math.Clamp(_touchStartScroll - dy, 0, _maxScroll);
        }
    }

    private void FinishTouchTracking()
    {
        if (_touchTracking && !_touchDragging)
        {
            if (_pendingToggleKey != null)
            {
                foreach (var (rect, key) in _toggleRects)
                {
                    if (key == _pendingToggleKey && rect.Contains(_touchLast))
                    {
                        ToggleOption(key);
                        break;
                    }
                }
            }
            else if (_pendingSliderKey != null)
            {
                foreach (var (track, _, key) in _sliderRects)
                {
                    if (key == _pendingSliderKey)
                    {
                        SetSliderValueFromMouseX(key, track, _touchLast.X);
                        break;
                    }
                }
            }
        }

        ResetTouchTracking();
    }

    private void HandleMouse(MouseState mouseState)
    {
        var mousePos = new Point(mouseState.X, mouseState.Y);

        bool pressedLeft = mouseState.LeftButton == ButtonState.Pressed;

        bool justClickedLeft = pressedLeft
            && _previousMouseState.LeftButton == ButtonState.Released;

        bool justReleasedLeft = mouseState.LeftButton == ButtonState.Released
            && _previousMouseState.LeftButton == ButtonState.Pressed;

        if (pressedLeft)
        {
            _touchLast = mousePos;
        }

        if (OperatingSystem.IsAndroid() && HandleIconTouch(mousePos, pressedLeft, justClickedLeft, justReleasedLeft))
        {
            return;
        }

        int TapTargetAt(Point point)
        {
            if (_closeButtonRect.Contains(point))
            {
                return 0;
            }

            if (OperatingSystem.IsAndroid())
            {
                return -1;
            }

            if (_infoButtonRect.Contains(point))
            {
                return 1;
            }

            if (_searchButtonRect.Contains(point))
            {
                return 2;
            }

            for (int i = 0; i < _toggleRects.Count; i++)
            {
                if (_toggleRects[i].Rect.Contains(point))
                {
                    return 100 + i;
                }
            }

            return -1;
        }

        int tapHit = _closeTap.Update(pressedLeft, justClickedLeft, justReleasedLeft, mousePos, TapTargetAt);

        if (tapHit == 0)
        {
            Hide();
            return;
        }

        if (tapHit == 1)
        {
            OnOpenInfo?.Invoke();
            return;
        }

        if (tapHit == 2)
        {
            OnOpenStatistics?.Invoke();
            return;
        }

        if (tapHit >= 100)
        {
            ToggleOption(_toggleRects[tapHit - 100].Key);
            return;
        }

        if (justClickedLeft)
        {
            ResetTouchTracking();

            if (TapTargetAt(mousePos) >= 0)
            {
                return;
            }

            if (OperatingSystem.IsAndroid() && GetScrollbar(out _, out Rectangle scrollThumb) && scrollThumb.Contains(mousePos))
            {
                _isScrolling = true;
                _scrollDragStartOffset = mousePos.Y - scrollThumb.Y;
                return;
            }

            bool touchInput = OperatingSystem.IsAndroid();

            foreach (var (track, handle, key) in _sliderRects)
            {
                if (handle.Contains(mousePos) || track.Contains(mousePos))
                {
                    if (touchInput)
                    {
                        _pendingSliderKey = key;
                        BeginTouchTracking(mousePos);
                    }
                    else
                    {
                        _draggingSlider = key;
                        SetSliderValueFromMouseX(key, track, mousePos.X);
                    }

                    return;
                }
            }

            foreach (var (rect, key) in _toggleRects)
            {
                if (rect.Contains(mousePos))
                {
                    if (touchInput)
                    {
                        _pendingToggleKey = key;
                        BeginTouchTracking(mousePos);
                    }
                    else
                    {
                        ToggleOption(key);
                    }

                    return;
                }
            }

            if (OperatingSystem.IsAndroid())
            {
                BeginTouchTracking(mousePos);
            }
        }

        if (OperatingSystem.IsAndroid() && _touchTracking && pressedLeft && !justClickedLeft)
        {
            UpdateTouchTracking(mousePos);
        }

        if (justReleasedLeft)
        {
            FinishTouchTracking();
            _draggingSlider = null;
            _isScrolling = false;
        }

        int scrollDelta = mouseState.ScrollWheelValue - _previousMouseState.ScrollWheelValue;
        if (scrollDelta != 0)
        {
            int ticks = scrollDelta / 120;
            _scrollY = Math.Clamp(_scrollY - ticks * ScrollSpeed * 2, 0, _maxScroll);
        }

        if (_isScrolling && GetScrollbar(out Rectangle dragTrack, out Rectangle dragThumb))
        {
            int range = dragTrack.Height - dragThumb.Height;
            if (range > 0)
            {
                int newThumbY = Math.Clamp(mousePos.Y - _scrollDragStartOffset, dragTrack.Y, dragTrack.Y + range);
                float ratio = (newThumbY - dragTrack.Y) / (float)range;
                _scrollY = Math.Clamp((int)(ratio * _maxScroll), 0, _maxScroll);
            }

            return;
        }

        if (_draggingSlider != null)
        {
            foreach (var (track, _, key) in _sliderRects)
            {
                if (key == _draggingSlider)
                {
                    SetSliderValueFromMouseX(key, track, mousePos.X);
                    return;
                }
            }
        }
    }

    private void SetSliderValueFromMouseX(string key, Rectangle track, int mouseX)
    {
        if (ISettings.IsModKey(key))
        {
            ISettings.TryGetSliderRange(key, out int modMin, out int modMax, out _);
            float fraction = Math.Clamp((mouseX - track.Left) / (float)Math.Max(1, track.Width), 0f, 1f);
            int modValue = modMin + (int)Math.Round(fraction * (modMax - modMin));

            if (ISettings.SetSliderFromUi(key, modValue, out var sliderNotify))
            {
                SaveConfig();
                sliderNotify?.Invoke();
            }

            return;
        }

        float relativeX = mouseX - track.Left;
        int percentage = (int)Math.Clamp(relativeX / track.Width * 100f, 0f, 100f);

        if (key == "Brilho do fundo")
        {
            percentage = Math.Max(35, percentage);
        }

        _sliders[key] = percentage;
        SaveConfig();
    }

    private void ToggleOption(string key)
    {
        bool newValue = !GetToggle(key);

        if (ISettings.IsModKey(key))
        {
            if (ISettings.SetToggleFromUi(key, newValue, out var toggleNotify))
            {
                SaveConfig();
                toggleNotify?.Invoke();
            }

            return;
        }

        if (key == ModsToggleKey)
        {
            ISettings.SetModsEnabled?.Invoke(newValue);
            PrecisaReiniciar = newValue != _valorOriginalAtivarMods;
            return;
        }

        _toggles[key] = newValue;
        SaveConfig();
    }
}