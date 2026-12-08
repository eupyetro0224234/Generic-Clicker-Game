using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Data;
using GenericClickerGame.Menus;
using GenericClickerGame.Shapes;

namespace GenericClickerGame;

public sealed class Image
{
    public const int TargetWidth = 1280;
    public const int TargetHeight = 720;

    private const string StateSaveSection = "image_viewer";
    private const long MaxImageBytes = 16L * 1024 * 1024;
    private const float OpenSeconds = 0.35f;
    private const float CloseSeconds = 0.25f;
    private const float ImageFadeSeconds = 0.25f;
    private const float CheckAnimSeconds = 0.18f;
    private const long MaxStartupWaitMs = 5000;
    private const string DontShowLabel = "Não mostrar novamente";

    private static string ManifestUrl => Info.ServerPlatformUrl("image");
    private static string FileUrl => Info.ServerPlatformUrl("image/file");
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

    private static readonly HttpClient ImageHttpClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(OperatingSystem.IsAndroid() ? 20 : 10)
    };

    private static readonly Color BoxFill = new(255, 182, 193);
    private static readonly Color BoxBorder = new(200, 200, 200);
    private static readonly Color PlaceholderFill = new(255, 214, 222);
    private static readonly Color CheckEdge = new(214, 150, 172);
    private static readonly Color CheckAccent = new(222, 92, 128);
    private static readonly Color CheckAccentDark = new(186, 62, 100);
    private static readonly Color LabelColor = new(110, 45, 75);
    private static readonly Color PillColor = new(255, 236, 241);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);

    private sealed class ManifestDto
    {
        [JsonPropertyName("id")]
        public JsonElement Id { get; set; }

        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonPropertyName("showOnce")]
        public bool ShowOnce { get; set; }

        [JsonPropertyName("intervalHours")]
        public double IntervalHours { get; set; }

        [JsonPropertyName("start")]
        public DateTimeOffset? Start { get; set; }

        [JsonPropertyName("end")]
        public DateTimeOffset? End { get; set; }

        [JsonPropertyName("minVersion")]
        public string MinVersion { get; set; } = "";

        [JsonPropertyName("hash")]
        public string Hash { get; set; } = "";
    }

    private sealed class StateDto
    {
        [JsonPropertyName("viewed")]
        public bool Viewed { get; set; }

        [JsonPropertyName("seen")]
        public List<long> Seen { get; set; } = new();

        [JsonPropertyName("lastShown")]
        public Dictionary<string, DateTime> LastShown { get; set; } = new();
    }

    private sealed class PendingImage
    {
        public long Id;
        public bool ShowOnce;
        public bool AutoEligible;
        public byte[] Bytes;
    }

    private readonly GraphicsDevice _device;
    private readonly SpriteFont _font;
    private readonly Texture2D _closeIcon;
    private readonly TapTracker _tap = new();
    private readonly object _stateLock = new();
    private readonly HashSet<long> _shownThisSession = new();

    private StateDto _state;

    private volatile PendingImage _pending;
    private volatile bool _fetching;
    private DateTime _nextRefreshUtc = DateTime.MinValue;
    private long _startedAtMs = -1;
    private bool _blockedThisSession;
    private bool _autoReady;

    private volatile bool _noImage;

    private Texture2D _texture;
    private Color[] _pixels;
    private long _currentId;
    private bool _currentShowOnce;
    private long _textureAtMs;

    private Blur _blur;
    private Texture2D _pixel;
    private Texture2D _checkOff;
    private Texture2D _checkOn;
    private int _checkTextureSize;

    private bool _openedAuto;
    private long _openedAtMs;
    private long _closingAtMs;
    private bool _closing;
    private bool _dontShowAgain;
    private float _checkT;
    private long _lastDrawMs;

    private int _layoutWidth = -1;
    private int _layoutHeight = -1;
    private Rectangle _container;
    private Rectangle _imageRect;
    private Rectangle _closeRect;
    private Rectangle _checkRect;
    private Rectangle _checkHitRect;
    private Vector2 _labelPosition;
    private float _labelScale;
    private int _radius;
    private int _border;
    private float _slideScale = 1f;

    public Func<bool> EnabledProvider { get; set; }

    public Action<bool> EnabledSetter { get; set; }

    public Action ViewedChanged { get; set; }

    public bool Visible { get; private set; }

    public float Reveal { get; set; } = 1f;

    public bool Viewed
    {
        get
        {
            lock (_stateLock)
            {
                return _state.Viewed;
            }
        }
    }

    public bool Loading
    {
        get
        {
            if (_startedAtMs < 0 || Environment.TickCount64 - _startedAtMs > MaxStartupWaitMs)
            {
                return false;
            }

            return _fetching || _pending != null;
        }
    }

    public float Opacity
    {
        get
        {
            if (!Visible)
            {
                return 0f;
            }

            float reveal = Math.Clamp(Reveal, 0f, 1f);

            return Appear * reveal;
        }
    }

    private float Appear
    {
        get
        {
            long now = Environment.TickCount64;

            if (_closing)
            {
                float closeT = Math.Clamp((now - _closingAtMs) / (CloseSeconds * 1000f), 0f, 1f);
                return 1f - closeT * closeT;
            }

            float t = Math.Clamp((now - _openedAtMs) / (OpenSeconds * 1000f), 0f, 1f);
            return 1f - MathF.Pow(1f - t, 3f);
        }
    }

    public Image(GraphicsDevice device, SpriteFont font, Texture2D closeIcon)
    {
        _device = device;
        _font = font;
        _closeIcon = closeIcon;
        _state = LoadState();
    }

    private bool ImagesEnabled()
    {
        try
        {
            return EnabledProvider?.Invoke() ?? true;
        }
        catch
        {
            return true;
        }
    }

    private static StateDto LoadState()
    {
        try
        {
            string json = Save.LoadSection(StateSaveSection);

            if (!string.IsNullOrWhiteSpace(json))
            {
                var loaded = JsonSerializer.Deserialize<StateDto>(json);

                if (loaded != null)
                {
                    loaded.Seen ??= new List<long>();
                    loaded.LastShown ??= new Dictionary<string, DateTime>();
                    return loaded;
                }
            }
        }
        catch
        {
        }

        return new StateDto();
    }

    private void SaveState()
    {
        try
        {
            string json;

            lock (_stateLock)
            {
                json = JsonSerializer.Serialize(_state);
            }

            Save.SaveSection(StateSaveSection, json);
        }
        catch
        {
        }
    }

    public bool HasImage => _texture != null && !_texture.IsDisposed;

    public void Start()
    {
        _startedAtMs = Environment.TickCount64;
        _blockedThisSession = !ImagesEnabled();
        RequestRefresh();
    }

    public void SuppressAutoShow()
    {
        _blockedThisSession = true;
        _autoReady = false;
    }

    public void OpenManual()
    {
        if (Visible || !HasImage)
        {
            return;
        }

        _autoReady = false;
        _openedAuto = false;
        Open();
    }

    private void RequestRefresh()
    {
        if (_fetching || _pending != null || DateTime.UtcNow < _nextRefreshUtc)
        {
            return;
        }

        if (!NetworkPolicy.CanUseNetwork())
        {
            _nextRefreshUtc = DateTime.UtcNow + RetryInterval;
            return;
        }

        _fetching = true;
        _nextRefreshUtc = DateTime.MaxValue;
        _ = Task.Run(FetchAsync);
    }

    private async Task FetchAsync()
    {
        bool success = false;

        try
        {
            long knownId = _texture != null ? _currentId : 0;
            var result = await DownloadAsync(knownId).ConfigureAwait(false);
            success = result.Success;

            if (result.Success && result.Image == null)
            {
                _noImage = true;
            }
            else if (result.Image != null)
            {
                _pending = result.Image;
            }
        }
        catch (Exception ex)
        {
            Log.DownloadFailed("Imagem", ManifestUrl, ex);
        }
        finally
        {
            _nextRefreshUtc = success ? DateTime.MaxValue : DateTime.UtcNow + RetryInterval;
            _fetching = false;
        }
    }

    private async Task<(bool Success, PendingImage Image)> DownloadAsync(long knownId)
    {
        using var response = await ImageHttpClient.GetAsync(ManifestUrl).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return (true, null);
        }

        if (!response.IsSuccessStatusCode)
        {
            Log.DownloadFailed("Imagem", ManifestUrl, $"HTTP {(int)response.StatusCode} ({response.StatusCode})");
            return (false, null);
        }

        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "null")
        {
            return (true, null);
        }

        var manifest = JsonSerializer.Deserialize<ManifestDto>(json);

        if (manifest == null || !TryReadId(manifest.Id, out long id))
        {
            Log.DownloadFailed("Imagem", ManifestUrl, "o manifest.json veio inválido ou sem id");
            return (false, null);
        }

        if (!IsAvailable(manifest))
        {
            return (true, null);
        }

        bool autoEligible = ShouldAutoShow(manifest, id);

        if (knownId == id)
        {
            return (true, new PendingImage { Id = id, ShowOnce = manifest.ShowOnce, AutoEligible = autoEligible, Bytes = null });
        }

        string url = string.IsNullOrWhiteSpace(manifest.Hash)
            ? FileUrl
            : $"{FileUrl}?v={Uri.EscapeDataString(manifest.Hash)}";

        using var fileResponse = await ImageHttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);

        if (!fileResponse.IsSuccessStatusCode)
        {
            Log.DownloadFailed("Imagem", url, $"HTTP {(int)fileResponse.StatusCode} ({fileResponse.StatusCode})");
            return (false, null);
        }

        long? length = fileResponse.Content.Headers.ContentLength;

        if (length.HasValue && length.Value > MaxImageBytes)
        {
            Log.DownloadFailed("Imagem", url, $"arquivo grande demais ({length.Value} bytes)");
            return (false, null);
        }

        byte[] bytes = await fileResponse.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

        if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
        {
            Log.DownloadFailed("Imagem", url, bytes.Length == 0 ? "o arquivo veio vazio" : $"arquivo grande demais ({bytes.Length} bytes)");
            return (false, null);
        }

        return (true, new PendingImage { Id = id, ShowOnce = manifest.ShowOnce, AutoEligible = autoEligible, Bytes = bytes });
    }

    private static bool IsAvailable(ManifestDto manifest)
    {
        if (!manifest.Enabled)
        {
            return false;
        }

        var now = DateTime.UtcNow;

        if (manifest.Start.HasValue && now < manifest.Start.Value.UtcDateTime)
        {
            return false;
        }

        if (manifest.End.HasValue && now >= manifest.End.Value.UtcDateTime)
        {
            return false;
        }

        return IsVersionSupported(manifest.MinVersion);
    }

    private bool ShouldAutoShow(ManifestDto manifest, long id)
    {
        var now = DateTime.UtcNow;

        lock (_stateLock)
        {
            if (_shownThisSession.Contains(id))
            {
                return false;
            }

            if (manifest.ShowOnce && _state.Seen.Contains(id))
            {
                return false;
            }

            if (manifest.IntervalHours > 0
                && _state.LastShown.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out var last)
                && now - last < TimeSpan.FromHours(manifest.IntervalHours))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryReadId(JsonElement element, out long id)
    {
        id = 0;

        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetInt64(out id) && id > 0;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return long.TryParse(element.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
        }

        return false;
    }

    private static bool IsVersionSupported(string minVersion)
    {
        if (string.IsNullOrWhiteSpace(minVersion))
        {
            return true;
        }

        return TryParseVersion(minVersion, out var required)
            && TryParseVersion(Info.CurrentGameVersion, out var current)
            && current >= required;
    }

    private static bool TryParseVersion(string text, out Version version)
    {
        version = null;
        text = text.Trim().TrimStart('v', 'V');

        if (!text.Contains('.'))
        {
            text += ".0";
        }

        if (!Version.TryParse(text, out var parsed))
        {
            return false;
        }

        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
        return true;
    }

    public void Tick(bool canShow)
    {
        if (!_blockedThisSession && !Visible && !ImagesEnabled())
        {
            _blockedThisSession = true;
        }

        if (_blockedThisSession)
        {
            _autoReady = false;
        }

        if (_noImage)
        {
            _noImage = false;
            _autoReady = false;

            if (!Visible && _texture != null)
            {
                _texture.Dispose();
                _texture = null;
                _pixels = null;
                _currentId = 0;
            }
        }

        var pending = _pending;

        if (pending != null)
        {
            _pending = null;

            bool alreadyShown;

            lock (_stateLock)
            {
                alreadyShown = _shownThisSession.Contains(pending.Id);
            }

            if (AcceptImage(pending) && pending.AutoEligible && !alreadyShown && !_blockedThisSession && !Visible)
            {
                _autoReady = true;
            }
        }

        if (Visible && _closing && Environment.TickCount64 - _closingAtMs >= CloseSeconds * 1000f)
        {
            Visible = false;
            _closing = false;
            return;
        }

        if (!Visible && _autoReady && canShow && HasImage)
        {
            _autoReady = false;
            _openedAuto = true;
            Open();
        }

        if (!Visible)
        {
            RequestRefresh();
        }
    }

    private bool AcceptImage(PendingImage image)
    {
        if (_texture != null && image.Id == _currentId)
        {
            _currentShowOnce = image.ShowOnce;
            return true;
        }

        if (!BuildTexture(image.Bytes))
        {
            return false;
        }

        _currentId = image.Id;
        _currentShowOnce = image.ShowOnce;
        _textureAtMs = Environment.TickCount64;
        return true;
    }

    private bool BuildTexture(byte[] bytes)
    {
        Texture2D source = null;

        try
        {
            using (var stream = new MemoryStream(bytes))
            {
                source = Texture2D.FromStream(_device, stream);
            }

            var pixels = new Color[TargetWidth * TargetHeight];

            if (source.Width == TargetWidth && source.Height == TargetHeight)
            {
                source.GetData(pixels);
            }
            else
            {
                ResizeToTarget(source, pixels);
            }

            var texture = new Texture2D(_device, TargetWidth, TargetHeight);
            texture.SetData(pixels);

            _texture?.Dispose();
            _texture = texture;
            _pixels = pixels;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            source?.Dispose();
        }
    }

    private void ResizeToTarget(Texture2D source, Color[] output)
    {
        var previousTargets = _device.GetRenderTargets();
        var temps = new List<RenderTarget2D>();

        using var batch = new SpriteBatch(_device);

        try
        {
            Texture2D current = source;

            while (Math.Min(TargetWidth / (float)current.Width, TargetHeight / (float)current.Height) < 0.5f
                   && current.Width > 1 && current.Height > 1)
            {
                var half = new RenderTarget2D(_device, Math.Max(1, current.Width / 2), Math.Max(1, current.Height / 2));
                temps.Add(half);

                _device.SetRenderTarget(half);
                _device.Clear(Color.Transparent);
                batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
                batch.Draw(current, new Rectangle(0, 0, half.Width, half.Height), Color.White);
                batch.End();

                current = half;
            }

            float fit = Math.Min(TargetWidth / (float)current.Width, TargetHeight / (float)current.Height);
            int drawWidth = Math.Clamp((int)MathF.Round(current.Width * fit), 1, TargetWidth);
            int drawHeight = Math.Clamp((int)MathF.Round(current.Height * fit), 1, TargetHeight);
            var destination = new Rectangle((TargetWidth - drawWidth) / 2, (TargetHeight - drawHeight) / 2, drawWidth, drawHeight);

            using var final = new RenderTarget2D(_device, TargetWidth, TargetHeight);

            _device.SetRenderTarget(final);
            _device.Clear(Color.Transparent);
            batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(current, destination, Color.White);
            batch.End();

            _device.SetRenderTargets(previousTargets);
            final.GetData(output);
        }
        finally
        {
            _device.SetRenderTargets(previousTargets);

            foreach (var temp in temps)
            {
                temp.Dispose();
            }
        }
    }

    private void Open()
    {
        Visible = true;
        _closing = false;
        _openedAtMs = Environment.TickCount64;
        _dontShowAgain = !ImagesEnabled();
        _checkT = _dontShowAgain ? 1f : 0f;
        _lastDrawMs = 0;
        _layoutWidth = -1;
        _tap.Reset();

        if (_texture != null && _currentId > 0)
        {
            lock (_stateLock)
            {
                _shownThisSession.Add(_currentId);
            }
        }
    }

    private void BeginClose()
    {
        if (!Visible || _closing)
        {
            return;
        }

        _closing = true;
        _closingAtMs = Environment.TickCount64;
        _tap.Reset();

        if (_texture == null)
        {
            return;
        }

        bool firstView;

        lock (_stateLock)
        {
            firstView = !_state.Viewed;
            _state.Viewed = true;

            if (_currentId > 0)
            {
                _shownThisSession.Add(_currentId);

                if (_openedAuto)
                {
                    _state.LastShown[_currentId.ToString(CultureInfo.InvariantCulture)] = DateTime.UtcNow;

                    if (_currentShowOnce && !_state.Seen.Contains(_currentId))
                    {
                        _state.Seen.Add(_currentId);
                    }
                }
            }
        }

        SaveState();

        if (firstView)
        {
            ViewedChanged?.Invoke();
        }
    }

    public void RestoreGpuResources()
    {
        try
        {
            _pixel?.SetData(new[] { Color.White });

            if (_texture != null && _pixels != null)
            {
                _texture.SetData(_pixels);
            }

            _checkOff?.Dispose();
            _checkOn?.Dispose();
            _checkOff = null;
            _checkOn = null;
            _checkTextureSize = 0;
        }
        catch
        {
        }
    }

    private void Layout(int width, int height)
    {
        if (width == _layoutWidth && height == _layoutHeight)
        {
            return;
        }

        _layoutWidth = width;
        _layoutHeight = height;

        bool android = OperatingSystem.IsAndroid();
        float s = CloseButtonLayout.Scale(width, height);

        int closeSize = Math.Max(28, (int)MathF.Round(40f * s * (android ? 1.6f : 1f)));
        int box = Math.Max(16, (int)MathF.Round(20f * s * (android ? 1.6f : 1f)));
        int pad = Math.Max(8, (int)MathF.Round(20f * s));
        int pillPadX = Math.Max(6, (int)MathF.Round(box * 0.55f));
        int pillHeight = (int)MathF.Round(box * 1.75f);
        int top = Math.Max((int)MathF.Round(60f * s), closeSize + pad);
        int bottom = Math.Max((int)MathF.Round(56f * s), pillHeight + pad);

        int areaLeft = SafeArea.Left;
        int areaTop = SafeArea.Top;
        int areaWidth = Math.Max(1, width - SafeArea.Left - SafeArea.Right);
        int areaHeight = Math.Max(1, height - SafeArea.Top - SafeArea.Bottom);

        float maxFraction = android ? 0.92f : 0.8f;
        float maxImageWidth = Math.Max(16f, areaWidth * maxFraction - pad * 2);
        float maxImageHeight = Math.Max(9f, areaHeight * maxFraction - top - bottom);

        float imageWidth = Math.Min(maxImageWidth, maxImageHeight * TargetWidth / TargetHeight);
        float imageHeight = imageWidth * TargetHeight / TargetWidth;

        int iw = Math.Max(16, (int)MathF.Round(imageWidth));
        int ih = Math.Max(9, (int)MathF.Round(imageHeight));

        int containerWidth = iw + pad * 2;
        int containerHeight = ih + top + bottom;
        int cx = areaLeft + (areaWidth - containerWidth) / 2;
        int cy = areaTop + (areaHeight - containerHeight) / 2;

        _container = new Rectangle(cx, cy, containerWidth, containerHeight);
        _imageRect = new Rectangle(cx + pad, cy + top, iw, ih);
        _closeRect = new Rectangle(_container.Right - closeSize - Math.Max(6, (int)MathF.Round(15f * s)), cy + (top - closeSize) / 2, closeSize, closeSize);

        _labelScale = box * 1.15f / Math.Max(1f, _font.LineSpacing);
        var labelSize = _font.MeasureString(DontShowLabel) * _labelScale;
        int labelGap = (int)MathF.Round(box * 0.55f);
        int pillWidth = pillPadX + box + labelGap + (int)MathF.Ceiling(labelSize.X) + pillPadX;

        int pillX = cx + (containerWidth - pillWidth) / 2;
        int pillY = _imageRect.Bottom + (bottom - pillHeight) / 2;
        _checkRect = new Rectangle(pillX + pillPadX, pillY + (pillHeight - box) / 2, box, box);
        _labelPosition = new Vector2(_checkRect.Right + labelGap, _checkRect.Center.Y - labelSize.Y / 2f);
        _checkHitRect = new Rectangle(pillX, pillY, pillWidth, pillHeight);

        _slideScale = Math.Clamp(Math.Min(width, height) / 866f * (android ? 1.6f : 1f), 0.6f, 2.2f);
        _radius = Math.Max(8, (int)MathF.Round(30f * s));
        _border = Math.Max(1, (int)MathF.Round(2f * s));
    }

    private int TargetAt(Point point)
    {
        if (_closeRect.Contains(point))
        {
            return 0;
        }

        if (_checkHitRect.Contains(point))
        {
            return 1;
        }

        if (!_container.Contains(point))
        {
            return 2;
        }

        return -1;
    }

    public void Update(MouseState mouse, MouseState previous, bool closePressed, int width, int height)
    {
        if (!Visible || _closing)
        {
            _tap.Reset();
            return;
        }

        Layout(width, height);

        if (closePressed)
        {
            BeginClose();
            return;
        }

        bool pressed = mouse.LeftButton == ButtonState.Pressed;
        bool justClicked = pressed && previous.LeftButton == ButtonState.Released;
        bool justReleased = !pressed && previous.LeftButton == ButtonState.Pressed;

        int hit = _tap.Update(pressed, justClicked, justReleased, mouse.Position, TargetAt);

        if (hit == 0 || hit == 2)
        {
            BeginClose();
        }
        else if (hit == 1)
        {
            _dontShowAgain = !_dontShowAgain;
            EnabledSetter?.Invoke(!_dontShowAgain);
        }
    }

    public void Draw(SpriteBatch sb, Texture2D scene, int width, int height, Point pointer)
    {
        if (!Visible)
        {
            return;
        }

        Layout(width, height);
        EnsureCheckTextures();

        float alpha = Opacity;
        var full = new Rectangle(0, 0, width, height);

        if (_pixel == null || _pixel.IsDisposed)
        {
            _pixel = new Texture2D(_device, 1, 1);
            _pixel.SetData(new[] { Color.White });
        }

        Texture2D blurred = null;

        if (scene != null && !scene.IsDisposed)
        {
            try
            {
                _blur ??= new Blur(_device);
                blurred = _blur.Render(sb, scene);
            }
            catch
            {
                blurred = null;
            }

            sb.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.LinearClamp);
            sb.Draw(scene, new Rectangle(0, 0, scene.Width, scene.Height), Color.White);
            sb.End();
        }

        sb.Begin(blendState: BlendState.NonPremultiplied, samplerState: SamplerState.LinearClamp);

        if (blurred != null && !blurred.IsDisposed)
        {
            sb.Draw(blurred, full, Color.White.WithAlpha(alpha));
        }

        sb.Draw(_pixel, full, Color.Black.WithAlpha(alpha * (100f / 255f)));

        int slide = (int)MathF.Round((1f - Appear) * 20f * _slideScale);
        var container = Shift(_container, slide);
        var image = Shift(_imageRect, slide);
        var close = Shift(_closeRect, slide);
        var check = Shift(_checkRect, slide);
        var labelPos = _labelPosition + new Vector2(0f, slide);

        ShapeRenderer.DrawRoundedRectangle(sb, container, BoxBorder.WithAlpha(alpha), _radius);
        var inner = new Rectangle(container.X + _border, container.Y + _border, Math.Max(0, container.Width - _border * 2), Math.Max(0, container.Height - _border * 2));
        ShapeRenderer.DrawRoundedRectangle(sb, inner, BoxFill.WithAlpha(alpha), Math.Max(0, _radius - _border));

        DrawImageArea(sb, image, alpha);

        bool hover = !OperatingSystem.IsAndroid() && _closeRect.Contains(pointer);

        if (_closeIcon != null)
        {
            var closeDraw = close;

            if (hover)
            {
                int grow = Math.Max(1, close.Width / 25);
                closeDraw.Inflate(grow, grow);
            }

            sb.Draw(_closeIcon, closeDraw, Color.White.WithAlpha(alpha));
        }
        else
        {
            ShapeRenderer.DrawRoundedRectangle(sb, close, CloseFallbackColor.WithAlpha(alpha), Math.Max(2, close.Width / 5));
            ShapeRenderer.DrawX(sb, close.Center.ToVector2(), close.Width * 0.55f, Color.White.WithAlpha(alpha), Math.Max(1, _border));
        }

        DrawCheckOption(sb, Shift(_checkHitRect, slide), check, labelPos, alpha, pointer);

        sb.End();
    }

    private void DrawImageArea(SpriteBatch sb, Rectangle image, float alpha)
    {
        float imageAlpha = 0f;

        if (HasImage)
        {
            imageAlpha = Math.Clamp((Environment.TickCount64 - _textureAtMs) / (ImageFadeSeconds * 1000f), 0f, 1f);
        }

        if (imageAlpha < 1f)
        {
            int radius = Math.Max(4, image.Height / 30);
            ShapeRenderer.DrawRoundedRectangle(sb, image, PlaceholderFill.WithAlpha(alpha * (1f - imageAlpha)), radius);
        }

        if (imageAlpha > 0f)
        {
            sb.Draw(_texture, image, Color.White.WithAlpha(alpha * imageAlpha));
        }
    }

    private void DrawCheckOption(SpriteBatch sb, Rectangle pill, Rectangle check, Vector2 labelPos, float alpha, Point pointer)
    {
        long now = Environment.TickCount64;
        float delta = _lastDrawMs == 0 ? 0f : Math.Clamp((now - _lastDrawMs) / 1000f, 0f, 0.1f);
        _lastDrawMs = now;

        float target = _dontShowAgain ? 1f : 0f;
        float step = delta / CheckAnimSeconds;
        _checkT = _checkT < target ? Math.Min(target, _checkT + step) : Math.Max(target, _checkT - step);
        float t = 1f - MathF.Pow(1f - _checkT, 3f);

        bool hover = !OperatingSystem.IsAndroid() && !_closing && _checkHitRect.Contains(pointer);

        var pillColor = hover ? Color.White : PillColor;
        ShapeRenderer.DrawRoundedRectangle(sb, pill, pillColor.WithAlpha(alpha * (hover ? 0.9f : 0.75f)), pill.Height / 2);

        if (_checkOff != null)
        {
            sb.Draw(_checkOff, check, Color.White.WithAlpha(alpha * (1f - t * 0.999f)));
        }

        if (_checkOn != null && t > 0f)
        {
            float popScale = 0.78f + 0.22f * t + 0.08f * MathF.Sin(MathF.PI * t);
            int w = (int)MathF.Round(check.Width * popScale);
            int h = (int)MathF.Round(check.Height * popScale);
            var onRect = new Rectangle(check.Center.X - w / 2, check.Center.Y - h / 2, w, h);
            sb.Draw(_checkOn, onRect, Color.White.WithAlpha(alpha * t));
        }

        sb.DrawString(_font, DontShowLabel, labelPos, LabelColor.WithAlpha(alpha), 0f, Vector2.Zero, _labelScale, SpriteEffects.None, 0f);
    }

    private void EnsureCheckTextures()
    {
        int size = Math.Max(8, _checkRect.Width * 2);

        if (_checkOff != null && _checkOn != null && !_checkOff.IsDisposed && !_checkOn.IsDisposed && _checkTextureSize == size)
        {
            return;
        }

        _checkOff?.Dispose();
        _checkOn?.Dispose();
        _checkOff = BuildCheckTexture(size, false);
        _checkOn = BuildCheckTexture(size, true);
        _checkTextureSize = size;
    }

    private Texture2D BuildCheckTexture(int size, bool on)
    {
        var data = new Color[size * size];
        float half = size / 2f;
        float extent = half - 1f;
        float radius = size * 0.28f;
        float edge = Math.Max(1.5f, size * 0.11f);

        var a = new Vector2(size * 0.27f, size * 0.53f);
        var b = new Vector2(size * 0.43f, size * 0.69f);
        var c = new Vector2(size * 0.74f, size * 0.36f);
        float stroke = size * 0.075f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                float d = RoundedBoxDistance(px - half, py - half, extent, extent, radius);
                float cover = Math.Clamp(0.5f - d, 0f, 1f);

                if (cover <= 0f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float insideT = Math.Clamp(0.5f - (d + edge), 0f, 1f);
                Color color;

                if (on)
                {
                    color = Color.Lerp(CheckAccentDark, CheckAccent, insideT);
                    float gloss = Math.Clamp(1f - py / (size * 0.55f), 0f, 1f) * 0.12f * insideT;
                    color = Color.Lerp(color, Color.White, gloss);

                    var p = new Vector2(px, py);
                    float dist = Math.Min(SegmentDistance(p, a, b), SegmentDistance(p, b, c));
                    float mark = Math.Clamp(stroke + 0.5f - dist, 0f, 1f);
                    color = Color.Lerp(color, Color.White, mark);
                }
                else
                {
                    color = Color.Lerp(CheckEdge, Color.White, insideT);
                }

                data[y * size + x] = new Color(color.R, color.G, color.B, (byte)MathF.Round(cover * 255f));
            }
        }

        var texture = new Texture2D(_device, size, size);
        texture.SetData(data);
        return texture;
    }

    private static float RoundedBoxDistance(float x, float y, float halfWidth, float halfHeight, float radius)
    {
        float qx = MathF.Abs(x) - halfWidth + radius;
        float qy = MathF.Abs(y) - halfHeight + radius;
        float outside = MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f));
        float inside = MathF.Min(MathF.Max(qx, qy), 0f);
        return outside + inside - radius;
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var ap = p - a;
        float lengthSquared = ab.X * ab.X + ab.Y * ab.Y;
        float t = lengthSquared <= 0f ? 0f : Math.Clamp((ap.X * ab.X + ap.Y * ab.Y) / lengthSquared, 0f, 1f);
        var closest = a + ab * t;
        float dx = p.X - closest.X;
        float dy = p.Y - closest.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static Rectangle Shift(Rectangle rect, int dy)
    {
        return new Rectangle(rect.X, rect.Y + dy, rect.Width, rect.Height);
    }
}
