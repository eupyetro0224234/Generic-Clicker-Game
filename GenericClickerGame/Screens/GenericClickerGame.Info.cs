using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;
using GenericClickerGame.Data;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame;

public class Info
{
    private const float ChromeBaseWidth = 1280f;
    private const float ChromeBaseHeight = 866f;
    private const float ChromeMin = 0.35f;
    private const float ChromeMax = 3f;
    private static readonly float TouchBoost = OperatingSystem.IsAndroid() ? 1.5f : 1f;

    private const float TitleBaseScale = 0.60f;

    private const float CardWidth = 620f;
    private const float CardHeight = 354f;
    private const float Zoom = 1.3f;

    private const float ChangelogWidth = 420f;
    private const float ChangelogGap = 24f;
    private const float ChangelogSpeed = 0.08f;

    private const string ServerBaseUrl = "https://a.tail1c229a.ts.net/genericclickergame";
    private static string ChangelogUrl => ServerPlatformUrl("changelog");

    private static string ServerVersionUrl => ServerPlatformUrl("version");

    // O servidor tem uma pasta por plataforma: /android/... e /pc/...
    public static string ServerPlatformUrl(string resource) =>
        $"{ServerBaseUrl}/{(OperatingSystem.IsAndroid() ? "android" : "pc")}/{resource}";
    private const string UpdateAvailableSaveSection = "update_available_version";
    private const string ChangelogVersionSaveSection = "changelog_version";
    private const string CheckedAppVersionSaveSection = "update_checked_app_version";
    private const string ChangelogSaveSection = "changelog_cache";
    private const string ChangelogLastCheckSaveSection = "changelog_last_check_utc";
    // "1" quando a última checagem falhou: na próxima abertura procura de novo, sem esperar as 24h.
    private const string CheckPendingSaveSection = "update_check_pending";
    private static readonly TimeSpan ChangelogCheckInterval = TimeSpan.FromHours(24);
    private static readonly HttpClient ChangelogHttpClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(OperatingSystem.IsAndroid() ? 20 : 10)
    };

    private volatile ChangelogEntry[] _changelog = Array.Empty<ChangelogEntry>();

    private sealed class ChangelogEntry
    {
        public ChangelogEntry()
        {
        }

        [JsonPropertyName("version")]
        public string Version { get; set; } = "";

        [JsonPropertyName("date")]
        public string Date { get; set; } = "";

        [JsonPropertyName("notes")]
        public string[] Notes { get; set; } = Array.Empty<string>();
    }

    private static readonly RasterizerState ScissorState = new RasterizerState
    {
        ScissorTestEnable = true,
        CullMode = CullMode.None,
    };

    private const string GameName = "Generic Clicker Game";
    private const string Author = "ehopyetro";
    public const string CurrentGameVersion = "0.7";
    private const string Version = "v" + CurrentGameVersion;
    private const string GitHubUrl = "https://github.com/eupyetro0224234/Generic-Clicker-Game";
    public const string ItchUrl = "https://eupyetro022.itch.io/generic-clicker-game";

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextColor = new(47, 24, 63);
    private static readonly Color MutedColor = new(120, 105, 140);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);
    private static readonly Color BannerColor = new(200, 190, 255);
    private static readonly Color TileColor = new(247, 243, 255);
    private static readonly Color BorderColor = new(150, 150, 150);
    private static readonly Color GitHubColor = new(36, 41, 46);
    private static readonly Color GitHubBorder = new(15, 18, 20);
    private static readonly Color ItchColor = new(250, 92, 92);
    private static readonly Color ItchBorder = new(190, 60, 60);

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;

    private int _width;
    private int _height;
    private float _c = 1f;

    private Rectangle _closeButtonRect;
    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    private readonly Dictionary<string, float> _hover = new();
    private readonly List<(Rectangle Rect, string Url)> _linkRects = new();
    private readonly List<(Rectangle Rect, int Index)> _changelogEntryRects = new();
    private readonly HashSet<int> _expandedChangelogEntries = new();
    private bool _changelogOpen;
    private float _changelogAnim;
    private Rectangle _versionRect;
    private Rectangle _changelogPanel;
    private float _changelogScroll;
    private float _changelogMaxScroll;

    // Altura total do conteúdo do changelog, medida ANTES de desenhar (cache).
    private float _changelogContentHeight;
    private ChangelogEntry[] _changelogMeasuredFor;
    private float _changelogMeasuredWidth = -1f;
    private float _changelogMeasuredHeaderScale = -1f;
    private float _changelogMeasuredNoteScale = -1f;
    private int _changelogMeasuredExpandedKey = -1;
    private int _changelogDragId = -1;
    private int _changelogDragLastY;
    private bool _changelogPreloadStarted;
    private float _digitCenterRatio = -1f;
    private float _digitHeightRatio = -1f;

    private const long TapLongPressMs = 350;
    private const int TapNone = 0;
    private const int TapClose = 1;
    private const int TapVersion = 2;
    private const int TapLink = 3;
    private const int TapEntry = 4;
    private readonly TapTracker _mouseTap = new();
    private int _tapId = -1;
    private int _tapKind;
    private string _tapUrl;
    private int _tapEntryIndex = -1;
    private Point _tapStart;
    private Point _tapLast;
    private bool _tapMoved;
    private long _tapStartMs;

    public bool Visible { get; private set; }

    public Info(SpriteFont font, int width, int height, Texture2D closeIconTexture = null)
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
        if (!_changelogPreloadStarted)
            PreloadChangelog();
        _changelogOpen = false;
        _changelogAnim = 0f;
        _changelogScroll = 0f;
        _changelogDragId = -1;
        ResetTap();
        _previousMouseState = Mouse.GetState();
        _previousKeyboardState = Keyboard.GetState();
        Layout();
    }

    // Versão mais nova que a do jogo que o servidor anunciou (null = nenhuma).
    // Vem do save enquanto não passam 24h entre as checagens, então o aviso
    // continua aparecendo nas próximas aberturas até o jogo ser atualizado.
    private volatile string _availableUpdateVersion;

    // Checagem com o jogo aberto: se o jogo ficar aberto por mais de 24h, confere de novo sem precisar reabrir.
    // Se a checagem falhar (sem internet), tenta de novo em 30 minutos.
    private int _checkRunning;
    private DateTime _nextPeriodicCheckUtc = DateTime.MaxValue;

    // Tela preta de abertura: enquanto o app confere a versão e baixa o changelog logo após
    // instalar/atualizar (ou quando ainda não há changelog salvo). Tem um tempo máximo pra
    // não deixar o jogo preso se estiver sem internet; passado isso o jogo abre e a checagem
    // continua em segundo plano.
    private const long StartupLoadingMaxMs = 8000;
    private volatile bool _startupLoading;
    private long _startupLoadingDeadlineMs;

    public bool IsStartupLoading => _startupLoading && Environment.TickCount64 < _startupLoadingDeadlineMs;

    public string AvailableUpdateVersion => _availableUpdateVersion;

    public void PreloadChangelog()
    {
        if (_changelogPreloadStarted)
            return;

        _changelogPreloadStarted = true;
        LoadCachedChangelog();
        LoadSavedAvailableUpdate();

        try
        {
            bool mustLoadNow = _changelog.Length == 0 || Save.LoadSection(CheckedAppVersionSaveSection) != CurrentGameVersion;

            if (mustLoadNow && NetworkPolicy.CanUseNetwork())
            {
                _startupLoadingDeadlineMs = Environment.TickCount64 + StartupLoadingMaxMs;
                _startupLoading = true;
            }
        }
        catch
        {
        }

        _nextPeriodicCheckUtc = DateTime.UtcNow.AddHours(24);
        _ = CheckForUpdatesAsync();
    }

    private void LoadCachedChangelog()
    {
        try
        {
            string cachedJson = Save.LoadSection(ChangelogSaveSection);
            if (string.IsNullOrWhiteSpace(cachedJson))
            {
                _changelog = Array.Empty<ChangelogEntry>();
                return;
            }

            var cachedEntries = JsonSerializer.Deserialize<ChangelogEntry[]>(cachedJson);
            _changelog = cachedEntries ?? Array.Empty<ChangelogEntry>();
        }
        catch
        {
            _changelog = Array.Empty<ChangelogEntry>();
        }
    }

    // Lê do save a atualização que já se sabe que está disponível (se ainda for mais nova
    // que a versão instalada). Assim o aviso aparece sem precisar de internet.
    private void LoadSavedAvailableUpdate()
    {
        try
        {
            if (TryParseVersion(Save.LoadSection(UpdateAvailableSaveSection), out var savedVersion) &&
                TryParseVersion(CurrentGameVersion, out var currentVersion) &&
                savedVersion > currentVersion)
            {
                _availableUpdateVersion = savedVersion.ToString();
            }
        }
        catch
        {
        }
    }

    // Procura atualização no servidor (PC: "version", Android: "versionAndroid") no máximo
    // 1 vez a cada 24h, ou logo que o app é instalado/atualizado. O changelog só é baixado quando a versão do servidor é diferente
    // da versão pra qual ele já foi baixado (ou se não tem changelog salvo).
    // Chamar todo quadro (é barato): quando passam 24h desde a última checagem, confere de novo.
    public void UpdatePeriodicCheck()
    {
        if (_checkRunning == 0 && DateTime.UtcNow >= _nextPeriodicCheckUtc)
        {
            _nextPeriodicCheckUtc = DateTime.UtcNow.AddHours(24);
            _ = CheckForUpdatesAsync(ignoreInterval: true);
        }
    }

    private async Task CheckForUpdatesAsync(bool ignoreInterval = false)
    {
        if (System.Threading.Interlocked.Exchange(ref _checkRunning, 1) == 1)
            return;

        bool success = false;
        bool blockedByNetworkPolicy = false;

        try
        {
            bool cacheIsEmpty = _changelog.Length == 0;

            // App recém-instalado ou atualizado (a versão do app mudou desde a última checagem):
            // confere a versão e baixa o changelog na hora, sem esperar as 24h.
            bool appVersionChanged = Save.LoadSection(CheckedAppVersionSaveSection) != CurrentGameVersion;

            if (!cacheIsEmpty && !appVersionChanged && !ignoreInterval && !IsCheckPending() && !ShouldCheckChangelogNow())
            {
                success = true;
                return;
            }

            // "Usar dados móveis" desativado e a conexão atual é de dados móveis: não fala com o servidor.
            // Fica como pendente e tenta de novo logo que mudar de rede ou a opção for ligada.
            if (!NetworkPolicy.CanUseNetwork())
            {
                blockedByNetworkPolicy = true;
                return;
            }

            string[] versionUrls = { ServerVersionUrl };

            string serverVersionText = await DownloadTextAsync(versionUrls).ConfigureAwait(false);

            // Sem resposta válida: não grava o horário da checagem, então tenta de novo na próxima abertura.
            if (!TryParseVersion(serverVersionText, out var serverVersion) ||
                !TryParseVersion(CurrentGameVersion, out var currentVersion))
                return;

            string serverVersionName = serverVersion.ToString();
            bool updateAvailable = serverVersion > currentVersion;

            _availableUpdateVersion = updateAvailable ? serverVersionName : null;
            Save.SaveSection(UpdateAvailableSaveSection, updateAvailable ? serverVersionName : null);

            bool changelogIsForOlderVersion =
                !TryParseVersion(Save.LoadSection(ChangelogVersionSaveSection), out var changelogVersion) ||
                serverVersion > changelogVersion;

            if (cacheIsEmpty || appVersionChanged || changelogIsForOlderVersion)
            {
                string json = await DownloadTextAsync(new[] { ChangelogUrl }).ConfigureAwait(false);
                var entries = json == null ? null : JsonSerializer.Deserialize<ChangelogEntry[]>(json);
                if (entries == null)
                    return;

                _changelog = entries;
                Save.SaveSection(ChangelogSaveSection, JsonSerializer.Serialize(entries));
                Save.SaveSection(ChangelogVersionSaveSection, serverVersionName);
            }

            Save.SaveSection(ChangelogLastCheckSaveSection, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            Save.SaveSection(CheckedAppVersionSaveSection, CurrentGameVersion);
            success = true;
        }
        catch
        {
        }
        finally
        {
            _startupLoading = false;
            SetCheckPending(!success);
            _nextPeriodicCheckUtc = DateTime.UtcNow.Add(
                success ? TimeSpan.FromHours(24)
                : blockedByNetworkPolicy ? TimeSpan.FromMinutes(1)
                : TimeSpan.FromMinutes(30));
            System.Threading.Interlocked.Exchange(ref _checkRunning, 0);
        }
    }

    // Baixa um texto tentando as URLs em ordem. No Android tenta algumas vezes na mesma
    // abertura (a rede pode demorar pra voltar). Retorna null se nada funcionou.
    private static async Task<string> DownloadTextAsync(string[] urls)
    {
        int[] delaysMs = OperatingSystem.IsAndroid() ? new[] { 0, 3000, 8000 } : new[] { 0 };

        foreach (int delay in delaysMs)
        {
            if (delay > 0)
                await Task.Delay(delay).ConfigureAwait(false);

            if (!NetworkPolicy.CanUseNetwork())
                return null;

            foreach (string url in urls)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);

                    using var response = await ChangelogHttpClient.SendAsync(request).ConfigureAwait(false);
                    response.EnsureSuccessStatusCode();

                    string text = (await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Trim();
                    if (!string.IsNullOrWhiteSpace(text))
                        return text;
                }
                catch
                {
                }
            }
        }

        return null;
    }

    // Android: sem changelog (nem baixado, nem em cache) o botao de versao nao responde ao toque.
    private bool CanOpenChangelog() => !OperatingSystem.IsAndroid() || _changelog.Length > 0;

    private static bool IsCheckPending()
    {
        try
        {
            return Save.LoadSection(CheckPendingSaveSection) == "1";
        }
        catch
        {
            return true;
        }
    }

    private static void SetCheckPending(bool pending)
    {
        try
        {
            Save.SaveSection(CheckPendingSaveSection, pending ? "1" : null);
        }
        catch
        {
        }
    }

    private static bool ShouldCheckChangelogNow()
    {
        try
        {
            string lastCheckText = Save.LoadSection(ChangelogLastCheckSaveSection);
            if (!long.TryParse(lastCheckText, out long lastCheckUnix))
                return true;

            DateTimeOffset lastCheck = DateTimeOffset.FromUnixTimeSeconds(lastCheckUnix);
            return DateTimeOffset.UtcNow - lastCheck >= ChangelogCheckInterval;
        }
        catch
        {
            return true;
        }
    }

    private static bool TryParseVersion(string value, out System.Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        value = value.Trim().TrimStart('v', 'V');

        string[] parts = value.Split('.');
        if (parts.Length == 0 || parts.Length > 4)
            return false;

        foreach (string part in parts)
        {
            if (!int.TryParse(part, out int number) || number < 0)
                return false;
        }

        string normalized = parts.Length == 1 ? value + ".0" : value;
        return System.Version.TryParse(normalized, out version);
    }

    public void Hide()
    {
        Visible = false;
        _changelogOpen = false;
        _changelogAnim = 0f;
        _changelogScroll = 0f;
        _changelogDragId = -1;
        _expandedChangelogEntries.Clear();
        ResetTap();
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        Layout();
    }

    private int C(float value) => (int)Math.Round(value * _c);

    private int HeaderHeight => OperatingSystem.IsAndroid() ? C(70) : C(130);

    private void Layout()
    {
        _c = Math.Clamp(Math.Min(_width / ChromeBaseWidth, _height / ChromeBaseHeight * TouchBoost), ChromeMin, ChromeMax);
        _closeButtonRect = CloseButtonLayout.Right(_width, _height);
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
        HandleKeyboard(keyboardState);

        UpdateChangelogAnimation();

        if (Visible)
        {
            HandleMouse(mouseState);
        }

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    private void HandleKeyboard(KeyboardState keyboardState)
    {
        bool JustPressed(Keys key) => keyboardState.IsKeyDown(key) && !_previousKeyboardState.IsKeyDown(key);

        bool altHeld = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        if (JustPressed(Keys.Escape) || (altHeld && JustPressed(Keys.F4)))
        {
            if (_changelogOpen)
            {
                _changelogOpen = false;
            }
            else
            {
                Hide();
            }
        }
    }

    private string LinkAt(Point point)
    {
        if (point.Y < HeaderHeight)
        {
            return null;
        }

        foreach (var (rect, url) in _linkRects)
        {
            if (rect.Contains(point))
            {
                return url;
            }
        }

        return null;
    }

    private void HandleMouse(MouseState mouseState)
    {
        if (OperatingSystem.IsAndroid())
        {
            HandleTouch();
            return;
        }

        var mousePos = new Point(mouseState.X, mouseState.Y);

        int wheel = mouseState.ScrollWheelValue - _previousMouseState.ScrollWheelValue;

        if (wheel != 0 && _changelogOpen && _changelogAnim >= 1f && _changelogPanel.Contains(mousePos))
        {
            _changelogScroll = Math.Clamp(_changelogScroll - wheel * 0.5f, 0f, _changelogMaxScroll);
        }

        bool pressed = mouseState.LeftButton == ButtonState.Pressed;

        bool justClicked = pressed
            && _previousMouseState.LeftButton == ButtonState.Released;

        bool justReleased = mouseState.LeftButton == ButtonState.Released
            && _previousMouseState.LeftButton == ButtonState.Pressed;

        int TargetCode(Point point)
        {
            int kind = TapTargetAt(point, out string url, out int entryIndex);

            if (kind == TapEntry)
                return 1000 + entryIndex;

            if (kind == TapLink)
            {
                for (int i = 0; i < _linkRects.Count; i++)
                {
                    if (_linkRects[i].Url == url)
                        return 2000 + i;
                }

                return -1;
            }

            return kind == TapNone ? -1 : kind;
        }

        int hit = _mouseTap.Update(pressed, justClicked, justReleased, mousePos, TargetCode);

        if (hit == TapClose)
        {
            Hide();
        }
        else if (hit == TapVersion)
        {
            ToggleChangelog();
        }
        else if (hit >= 2000)
        {
            ExternalLink.Open(_linkRects[hit - 2000].Url);
        }
        else if (hit >= 1000)
        {
            ToggleChangelogEntry(mousePos);
        }
    }

    private void ToggleChangelog()
    {
        if (!CanOpenChangelog())
            return;

        _changelogOpen = !_changelogOpen;

        if (_changelogOpen)
            _changelogScroll = 0f;
    }

    private bool ToggleChangelogEntry(Point point)
    {
        foreach (var item in _changelogEntryRects)
        {
            if (!item.Rect.Contains(point))
                continue;

            if (!_expandedChangelogEntries.Add(item.Index))
                _expandedChangelogEntries.Remove(item.Index);

            // Nao zera _changelogMaxScroll: o Draw recalcula, e zerar aqui jogava o scroll pro topo.
            return true;
        }

        return false;
    }

    private void HandleChangelogDrag()
    {
        if (_changelogDragId >= 0)
        {
            bool found = false;

            foreach (var pointer in RawTouch.FrameDown)
            {
                if (pointer.Id == _changelogDragId)
                {
                    _changelogScroll = Math.Clamp(_changelogScroll - (pointer.Y - _changelogDragLastY), 0f, _changelogMaxScroll);
                    _changelogDragLastY = pointer.Y;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                _changelogDragId = -1;
            }

            return;
        }

        if (!_changelogOpen || _changelogAnim < 1f)
        {
            return;
        }

        foreach (var pointer in RawTouch.FramePressed)
        {
            if (_changelogPanel.Contains(new Point(pointer.X, pointer.Y)))
            {
                _changelogDragId = pointer.Id;
                _changelogDragLastY = pointer.Y;
                return;
            }
        }
    }

    // Mede a altura total do changelog com a mesma conta do desenho. Só refaz quando muda algo
    // que altera o tamanho (changelog novo, largura/escala, entradas abertas/fechadas).
    private float GetChangelogContentHeight(float maxWidth, float headerScale, float noteScale, float headerHeight, float noteHeight, float s)
    {
        int expandedKey = 17;
        foreach (int index in _expandedChangelogEntries)
            expandedKey += (index + 1) * 7919;

        if (ReferenceEquals(_changelogMeasuredFor, _changelog) &&
            _changelogMeasuredWidth == maxWidth &&
            _changelogMeasuredHeaderScale == headerScale &&
            _changelogMeasuredNoteScale == noteScale &&
            _changelogMeasuredExpandedKey == expandedKey)
        {
            return _changelogContentHeight;
        }

        float total = 0f;

        for (int i = 0; i < _changelog.Length; i++)
        {
            total += headerHeight + 8f * s;

            if (!_expandedChangelogEntries.Contains(i))
            {
                total += 5f * s;
                continue;
            }

            foreach (string note in _changelog[i].Notes)
            {
                foreach (string line in Wrap("- " + note, noteScale, maxWidth - 8f * s))
                    total += noteHeight + 3f * s;

                total += 3f * s;
            }

            total += 8f * s;
        }

        _changelogMeasuredFor = _changelog;
        _changelogMeasuredWidth = maxWidth;
        _changelogMeasuredHeaderScale = headerScale;
        _changelogMeasuredNoteScale = noteScale;
        _changelogMeasuredExpandedKey = expandedKey;
        _changelogContentHeight = total;
        return total;
    }

    private void ResetTap()
    {
        _mouseTap.Reset();
        _tapId = -1;
        _tapKind = TapNone;
        _tapUrl = null;
        _tapEntryIndex = -1;
        _tapMoved = false;
    }

    private int EntryAt(Point point)
    {
        foreach (var item in _changelogEntryRects)
        {
            if (item.Rect.Contains(point))
                return item.Index;
        }

        return -1;
    }

    private int TapTargetAt(Point point, out string url, out int entryIndex)
    {
        url = null;
        entryIndex = -1;

        if (_closeButtonRect.Contains(point))
            return TapClose;

        if (CanOpenChangelog() && _versionRect.Contains(point))
            return TapVersion;

        if (_changelogOpen)
        {
            entryIndex = EntryAt(point);
            if (entryIndex >= 0)
                return TapEntry;
        }

        url = LinkAt(point);
        return url != null ? TapLink : TapNone;
    }

    private void HandleTouch()
    {
        HandleChangelogDrag();

        if (_tapId < 0)
        {
            foreach (var pointer in RawTouch.FramePressed)
            {
                var point = new Point(pointer.X, pointer.Y);
                int kind = TapTargetAt(point, out string url, out int entryIndex);

                if (kind == TapNone)
                    continue;

                _tapId = pointer.Id;
                _tapKind = kind;
                _tapUrl = url;
                _tapEntryIndex = entryIndex;
                _tapStart = point;
                _tapLast = point;
                _tapMoved = false;
                _tapStartMs = Environment.TickCount64;
                break;
            }
        }

        if (_tapId < 0)
            return;

        bool found = false;

        foreach (var pointer in RawTouch.FrameDown)
        {
            if (pointer.Id != _tapId)
                continue;

            found = true;
            _tapLast = new Point(pointer.X, pointer.Y);

            int kindHere = TapTargetAt(_tapLast, out string urlHere, out int entryHere);

            if (kindHere != _tapKind || urlHere != _tapUrl || entryHere != _tapEntryIndex)
                _tapMoved = true;

            break;
        }

        if (found)
            return;

        int kindDone = _tapKind;
        string urlDone = _tapUrl;
        int entryDone = _tapEntryIndex;
        bool valid = !_tapMoved;
        Point last = _tapLast;
        ResetTap();

        if (!valid)
            return;

        int kindNow = TapTargetAt(last, out string urlNow, out int entryNow);

        if (kindNow != kindDone)
            return;

        switch (kindDone)
        {
            case TapClose:
                Hide();
                break;
            case TapVersion:
                ToggleChangelog();
                break;
            case TapEntry:
                if (entryNow == entryDone)
                    ToggleChangelogEntry(last);
                break;
            case TapLink:
                if (urlNow == urlDone)
                    ExternalLink.Open(urlDone);
                break;
        }
    }

    private void UpdateChangelogAnimation()
    {
        float target = _changelogOpen ? 1f : 0f;

        if (_changelogAnim < target)
        {
            _changelogAnim = Math.Min(target, _changelogAnim + ChangelogSpeed);
        }
        else if (_changelogAnim > target)
        {
            _changelogAnim = Math.Max(target, _changelogAnim - ChangelogSpeed);
        }

        // Ao fechar o changelog, os itens que estavam abertos voltam a ficar recolhidos.
        if (!_changelogOpen && _changelogAnim <= 0f && _expandedChangelogEntries.Count > 0)
            _expandedChangelogEntries.Clear();
    }

    private static Color Fade(Color color, float t)
    {
        return new Color(color.R, color.G, color.B, (int)Math.Round(color.A * t));
    }

    private List<string> Wrap(string text, float scale, float maxWidth)
    {
        var lines = new List<string>();
        string current = "";

        foreach (string word in text.Split(' '))
        {
            string candidate = current.Length == 0 ? word : current + " " + word;

            if (current.Length > 0 && _font.MeasureString(candidate).X * scale > maxWidth)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = candidate;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private void DrawChangelog(SpriteBatch sb, Rectangle card, float s, float t)
    {
        if (t <= 0.001f)
        {
            _changelogPanel = Rectangle.Empty;
            return;
        }

        int gap = (int)Math.Round(ChangelogGap * s);
        int slide = (int)Math.Round((1f - t) * 40f * s);
        int radius = (int)Math.Round(30 * s);
        int border = Math.Max(1, (int)Math.Round(3 * s));
        var panel = new Rectangle(card.Right + gap + slide, card.Y, (int)Math.Round(ChangelogWidth * s), card.Height);
        _changelogPanel = panel;

        ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(panel.X, panel.Y + (int)Math.Round(6 * s), panel.Width, panel.Height), Fade(new Color(0, 0, 0, 40), t), radius);
        DrawRoundedRectWithBorder(sb, panel, Fade(Color.White, t), Fade(BorderColor, t), radius, border);

        int pad = (int)Math.Round(24 * s);
        var banner = new Rectangle(panel.X + pad, panel.Y + (int)Math.Round(28 * s), panel.Width - pad * 2, (int)Math.Round(64 * s));
        DrawRoundedRectWithBorder(sb, banner, Fade(BannerColor, t), Fade(BorderColor, t), (int)Math.Round(22 * s), Math.Max(1, (int)Math.Round(2 * s)));
        DrawFitted(sb, "Changelog", banner, Fade(TextColor, t), 0.46f * s, true);

        int regionTop = banner.Bottom + (int)Math.Round(10 * s);
        int regionBottom = panel.Bottom - (int)Math.Round(16 * s);
        var region = new Rectangle(panel.X + border, regionTop, Math.Max(1, panel.Width - border * 2), Math.Max(1, regionBottom - regionTop));
        var clip = Rectangle.Intersect(region, sb.GraphicsDevice.Viewport.Bounds);

        float x = panel.X + pad;
        float startY = region.Y + 8f * s;
        float maxWidth = panel.Width - pad * 2f - 18f * s;
        float headerScale = 0.35f * s;
        float noteScale = 0.32f * s;
        float headerHeight = _font.LineSpacing * headerScale;
        float noteHeight = _font.LineSpacing * noteScale;

        // O limite de rolagem é calculado ANTES de desenhar, a partir da altura medida do conteúdo
        // (e não da posição de rolagem). Assim o quadro nunca é desenhado com um limite velho
        // (que causava um "pulo" de 1 quadro) e o limite não oscila por arredondamento de float
        // (que fazia o texto tremer 1px quando se chega no fim da lista).
        float contentHeight = GetChangelogContentHeight(maxWidth, headerScale, noteScale, headerHeight, noteHeight, s);
        _changelogMaxScroll = MathF.Ceiling(Math.Max(0f, contentHeight - (region.Height - 8f * s)));
        _changelogScroll = Math.Clamp(MathF.Round(_changelogScroll), 0f, _changelogMaxScroll);

        float y = startY - _changelogScroll;
        _changelogEntryRects.Clear();

        if (clip.Width > 0 && clip.Height > 0)
        {
            var device = sb.GraphicsDevice;
            var previousScissor = device.ScissorRectangle;

            sb.End();
            device.ScissorRectangle = clip;
            sb.Begin(blendState: BlendState.NonPremultiplied, rasterizerState: ScissorState);

            for (int i = 0; i < _changelog.Length; i++)
            {
                var entry = _changelog[i];
                var headerRect = new Rectangle((int)x, (int)y, (int)maxWidth, (int)Math.Ceiling(headerHeight + 8f * s));
                _changelogEntryRects.Add((headerRect, i));

                if (y + headerHeight >= region.Top && y <= region.Bottom)
                {
                    bool expanded = _expandedChangelogEntries.Contains(i);
                    string heading = expanded ? $"{entry.Version} - {entry.Date}" : entry.Version;
                    Color headingColor = Fade(TextColor, t);
                    float arrowSlot = _font.MeasureString(">").X * headerScale;
                    float arrowCx = x + arrowSlot / 2f;
                    EnsureDigitMetrics();
                    float digitH = _font.LineSpacing * _digitHeightRatio * headerScale;
                    float arrowCy = y + _font.LineSpacing * _digitCenterRatio * headerScale + 0.5f;
                    float armW = digitH * 0.17f;
                    float armH = digitH * 0.30f;
                    int arrowThick = Math.Max(2, (int)Math.Round(2.4f * s));
                    DrawChevron(sb, new Vector2(arrowCx, arrowCy), armW, armH, expanded, headingColor, arrowThick);

                    float headingX = x + arrowSlot + 9f * s;
                    DrawBoldText(sb, heading, new Vector2(headingX, y), headingColor, headerScale);
                }

                y += headerHeight + 8f * s;

                if (!_expandedChangelogEntries.Contains(i))
                {
                    y += 5f * s;
                    continue;
                }

                foreach (string note in entry.Notes)
                {
                    foreach (string line in Wrap("- " + note, noteScale, maxWidth - 8f * s))
                    {
                        if (y + noteHeight >= region.Top && y <= region.Bottom)
                            DrawText(sb, line, new Vector2(x + 12f * s, y), Fade(TextColor, t), noteScale);

                        y += noteHeight + 3f * s;
                    }

                    y += 3f * s;
                }

                y += 8f * s;
            }

            sb.End();
            device.ScissorRectangle = previousScissor;
            sb.Begin(blendState: BlendState.NonPremultiplied);
        }

        if (_changelogMaxScroll > 0f)
        {
            int barWidth = Math.Max(2, (int)Math.Round(6 * s));
            int trackHeight = region.Height;
            float visibleRatio = region.Height / (region.Height + _changelogMaxScroll);
            int thumbHeight = Math.Max((int)Math.Round(24 * s), (int)Math.Round(trackHeight * visibleRatio));
            int thumbY = region.Y + (int)Math.Round((trackHeight - thumbHeight) * (_changelogScroll / _changelogMaxScroll));
            var thumb = new Rectangle(panel.Right - (int)Math.Round(12 * s) - barWidth, thumbY, barWidth, thumbHeight);
            ShapeRenderer.DrawRoundedRectangle(sb, thumb, Fade(new Color(150, 150, 150, 200), t), barWidth / 2);
        }
    }

    private static void DrawChevron(SpriteBatch sb, Vector2 center, float depth, float halfSpan, bool down, Color color, int thickness)
    {
        Vector2 a, b, c;

        if (down)
        {
            a = new Vector2(center.X - halfSpan, center.Y - depth);
            b = new Vector2(center.X, center.Y + depth);
            c = new Vector2(center.X + halfSpan, center.Y - depth);
        }
        else
        {
            a = new Vector2(center.X - depth, center.Y - halfSpan);
            b = new Vector2(center.X + depth, center.Y);
            c = new Vector2(center.X - depth, center.Y + halfSpan);
        }

        DrawThickSegment(sb, a, b, color, thickness);
        DrawThickSegment(sb, b, c, color, thickness);
    }

    private static void DrawThickSegment(SpriteBatch sb, Vector2 from, Vector2 to, Color color, int thickness)
    {
        Vector2 delta = to - from;
        int steps = Math.Max(1, (int)Math.Ceiling(delta.Length()));
        float half = thickness / 2f;

        for (int i = 0; i <= steps; i++)
        {
            Vector2 point = from + delta * (i / (float)steps);
            ShapeRenderer.DrawFilledRectangle(sb, new Rectangle((int)Math.Round(point.X - half), (int)Math.Round(point.Y - half), thickness, thickness), color);
        }
    }

    private void EnsureDigitMetrics()
    {
        if (_digitCenterRatio >= 0f)
            return;

        _digitCenterRatio = 0.55f;
        _digitHeightRatio = 0.62f;

        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type fontType = typeof(SpriteFont);
            object glyphs = fontType.GetProperty("Glyphs", flags)?.GetValue(_font)
                ?? fontType.GetField("_glyphs", flags)?.GetValue(_font);

            if (glyphs is not Array array || _font.LineSpacing <= 0)
                return;

            foreach (object glyph in array)
            {
                Type glyphType = glyph.GetType();

                if ((char)glyphType.GetField("Character").GetValue(glyph) != '0')
                    continue;

                var crop = (Rectangle)glyphType.GetField("Cropping").GetValue(glyph);
                var bounds = (Rectangle)glyphType.GetField("BoundsInTexture").GetValue(glyph);

                if (bounds.Height <= 0)
                    return;

                _digitCenterRatio = (crop.Y + bounds.Height / 2f) / _font.LineSpacing;
                _digitHeightRatio = bounds.Height / (float)_font.LineSpacing;
                return;
            }
        }
        catch
        {
        }
    }

    private void DrawText(SpriteBatch sb, string text, Vector2 pos, Color color, float scale)
    {
        sb.DrawString(_font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void DrawBoldText(SpriteBatch sb, string text, Vector2 pos, Color color, float scale)
    {
        DrawText(sb, text, pos + new Vector2(1f, 0f), color, scale);
        DrawText(sb, text, pos + new Vector2(0f, 1f), color, scale);
        DrawText(sb, text, pos + new Vector2(1f, 1f), color, scale);
        DrawText(sb, text, pos, color, scale);
    }

    private void DrawFitted(SpriteBatch sb, string text, Rectangle area, Color color, float scale, bool bold, float yOffset = 0f)
    {
        Vector2 size = _font.MeasureString(text) * scale;
        float maxWidth = area.Width * 0.92f;
        if (size.X > maxWidth && size.X > 0f)
        {
            scale *= maxWidth / size.X;
            size = _font.MeasureString(text) * scale;
        }

        var pos = new Vector2(area.Center.X - size.X / 2f, area.Center.Y - size.Y / 2f + yOffset);

        if (bold)
        {
            DrawBoldText(sb, text, pos, color, scale);
        }
        else
        {
            DrawText(sb, text, pos, color, scale);
        }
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

    private float Hover(string key, bool hovered)
    {
        if (!_hover.TryGetValue(key, out float value))
        {
            value = 1f;
        }

        float target = hovered ? 1.05f : 1f;
        value += (target - value) * 0.2f;

        if (Math.Abs(value - target) < 0.001f)
        {
            value = target;
        }

        _hover[key] = value;
        return value;
    }

    private void DrawTile(SpriteBatch sb, Rectangle rect, string label, string value, float s)
    {
        DrawTileCore(sb, rect, label, value, s, 1f, false);
    }

    private void DrawVersionTile(SpriteBatch sb, Rectangle baseRect, float s, Point mouse)
    {
        bool hovered = CanOpenChangelog() && mouse.Y >= HeaderHeight && baseRect.Contains(mouse);
        float scale = Hover("version", hovered);
        int width = (int)Math.Round(baseRect.Width * scale);
        int height = (int)Math.Round(baseRect.Height * scale);
        var rect = new Rectangle(baseRect.Center.X - width / 2, baseRect.Center.Y - height / 2, width, height);

        if (hovered)
        {
            int pad = Math.Max(1, (int)Math.Round(3 * s));
            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(rect.X - pad, rect.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2), new Color(0, 0, 0, 40), (int)Math.Round(20 * s * scale));
        }

        DrawTileCore(sb, rect, "VERSÃO", Version, s, scale, true);
    }

    private void DrawTileCore(SpriteBatch sb, Rectangle rect, string label, string value, float s, float hoverScale, bool hovered)
    {
        int border = Math.Max(1, (int)Math.Round(2 * s));
        DrawRoundedRectWithBorder(sb, rect, TileColor, BorderColor, (int)Math.Round(20 * s * hoverScale), border);

        float labelScale = 0.24f * s * hoverScale;
        float valueScale = 0.42f * s * hoverScale;
        float labelH = _font.LineSpacing * labelScale;
        float valueH = _font.LineSpacing * valueScale;
        float gap = 6f * s;
        float startY = rect.Center.Y - (labelH + gap + valueH) / 2f;

        var labelArea = new Rectangle(rect.X, (int)Math.Round(startY), rect.Width, (int)Math.Round(labelH));
        DrawFitted(sb, label, labelArea, MutedColor, labelScale, false);

        var valueArea = new Rectangle(rect.X, (int)Math.Round(startY + labelH + gap), rect.Width, (int)Math.Round(valueH));
        DrawFitted(sb, value, valueArea, TextColor, valueScale, true);
    }

    private void DrawLinkButton(SpriteBatch sb, Rectangle baseRect, string key, string label, string url, Color fill, Color border, float s, Point mouse)
    {
        _linkRects.Add((baseRect, url));

        bool hovered = mouse.Y >= HeaderHeight && baseRect.Contains(mouse);
        float scale = Hover(key, hovered);

        int w = (int)Math.Round(baseRect.Width * scale);
        int h = (int)Math.Round(baseRect.Height * scale);
        var rect = new Rectangle(baseRect.Center.X - w / 2, baseRect.Center.Y - h / 2, w, h);
        int radius = (int)Math.Round(24 * s * scale);

        if (hovered)
        {
            int pad = Math.Max(1, (int)Math.Round(3 * s));
            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(rect.X - pad, rect.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2), new Color(0, 0, 0, 40), radius);
        }

        DrawRoundedRectWithBorder(sb, rect, fill, border, radius, Math.Max(1, (int)Math.Round(3 * s)));
        DrawFitted(sb, label, rect, Color.White, 0.40f * s * scale, true);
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

        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), BgColor);

        var mouse = new Point(mouseState.X, mouseState.Y);
        _linkRects.Clear();

        int margin = Math.Max(C(60), Math.Max(SafeArea.Left, SafeArea.Right));
        // Android: card centralizado na tela (mesma folga em cima e embaixo); PC mantem o calculo antigo
        float available = OperatingSystem.IsAndroid() ? _height - 2 * HeaderHeight : _height - HeaderHeight - C(20);
        float s = Math.Min(_c * Zoom, available / CardHeight);
        s = Math.Min(s, (_width - margin * 2) / CardWidth);
        s = Math.Max(s, 0.25f);

        float openT = _changelogAnim * _changelogAnim * (3f - 2f * _changelogAnim);
        float openScale = Math.Max(0.25f, Math.Min(s, (_width - margin * 2) / (CardWidth + ChangelogGap + ChangelogWidth)));
        s = MathHelper.Lerp(s, openScale, openT);

        int S(float v) => (int)Math.Round(v * s);

        int cardW = S(CardWidth);
        int cardH = S(CardHeight);
        int closedCardX = _width / 2 - cardW / 2;
        int openCardX = (_width - (cardW + S(ChangelogGap) + S(ChangelogWidth))) / 2;
        int cardX = (int)Math.Round(MathHelper.Lerp(closedCardX, openCardX, openT));
        int cardY = Math.Max(HeaderHeight, (_height - cardH) / 2);
        var card = new Rectangle(cardX, cardY, cardW, cardH);

        ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(card.X, card.Y + S(6), card.Width, card.Height), new Color(0, 0, 0, 40), S(30));
        DrawRoundedRectWithBorder(sb, card, Color.White, BorderColor, S(30), Math.Max(1, S(3)));

        int inner = cardW - S(48);
        int innerX = card.X + S(24);

        var banner = new Rectangle(innerX, card.Y + S(28), inner, S(64));
        DrawRoundedRectWithBorder(sb, banner, BannerColor, BorderColor, S(22), Math.Max(1, S(2)));
        DrawFitted(sb, GameName, banner, TextColor, 0.46f * s, true);

        int tileGap = S(20);
        int tileW = (inner - tileGap) / 2;
        int tileY = banner.Bottom + S(22);
        int tileH = S(84);
        DrawTile(sb, new Rectangle(innerX, tileY, tileW, tileH), "AUTOR", Author, s);
        _versionRect = new Rectangle(innerX + tileW + tileGap, tileY, tileW, tileH);
        DrawVersionTile(sb, _versionRect, s, mouse);

        int capY = tileY + tileH + S(26);
        int capH = S(28);
        float capScale = 0.26f * s;
        string caption = "Links";
        float capWidth = _font.MeasureString(caption).X * capScale;
        float capTextY = capY + (capH - _font.LineSpacing * capScale) / 2f;
        DrawText(sb, caption, new Vector2(card.Center.X - capWidth / 2f, capTextY), MutedColor, capScale);

        int lineH = Math.Max(1, S(2));
        int lineY = capY + capH / 2 - lineH / 2;
        int lineGap = S(14);
        int leftEnd = (int)(card.Center.X - capWidth / 2f) - lineGap;
        int rightStart = (int)(card.Center.X + capWidth / 2f) + lineGap;
        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(innerX, lineY, Math.Max(0, leftEnd - innerX), lineH), BorderColor);
        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(rightStart, lineY, Math.Max(0, innerX + inner - rightStart), lineH), BorderColor);

        int btnY = capY + capH + S(10);
        int btnH = S(64);
        DrawLinkButton(sb, new Rectangle(innerX, btnY, tileW, btnH), "github", "GitHub", GitHubUrl, GitHubColor, GitHubBorder, s, mouse);
        DrawLinkButton(sb, new Rectangle(innerX + tileW + tileGap, btnY, tileW, btnH), "itch", "Itch.io", ItchUrl, ItchColor, ItchBorder, s, mouse);

        DrawChangelog(sb, card, s, openT);

        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, HeaderHeight), BgColor);

        float titleScale = TitleBaseScale * CloseButtonLayout.Scale(_width, _height);
        float titleW = _font.MeasureString("Sobre").X * titleScale;
        DrawText(sb, "Sobre", new Vector2(_width / 2f - titleW / 2f, CloseButtonLayout.HeaderCenterY(_width, _height) - _font.LineSpacing * titleScale / 2f), TextColor, titleScale);

        DrawCloseButton(sb);
    }

    private void DrawCloseButton(SpriteBatch sb)
    {
        if (_closeIconTexture != null)
        {
            sb.Draw(_closeIconTexture, _closeButtonRect, Color.White);
            return;
        }

        ShapeRenderer.DrawRoundedRectangle(sb, _closeButtonRect, CloseFallbackColor, C(8));
        ShapeRenderer.DrawX(sb, _closeButtonRect.Center.ToVector2(), 22f * _c, Color.White, Math.Max(1, C(2)));
    }
}