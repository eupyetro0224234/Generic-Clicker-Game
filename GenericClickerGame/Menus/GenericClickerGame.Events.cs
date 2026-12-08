using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;
using GenericClickerGame.Data;

namespace GenericClickerGame;

public class Events
{
    private const float ChromeBaseWidth = 1280f;
    private const float ChromeBaseHeight = 866f;
    private const float ChromeMin = 0.35f;
    private const float ChromeMax = 3f;

    private const float HeightFitBase = 770f;
    private static readonly float TouchBoost = OperatingSystem.IsAndroid() ? 1.5f : 1f;

    private const float TitleBaseScale = 0.60f;
    private const float CardNameBaseScale = 0.36f;
    private const float CardInfoBaseScale = 0.30f;
    private const float ChipBaseScale = 0.24f;
    private const float PanelTitleBaseScale = 0.55f;
    private const float PanelTextBaseScale = 0.34f;
    private const float OffsetEase = 0.2f;
    private const float FlickThreshold = 0.18f;
    private const float SideCardScale = 0.84f;
    private const double UpcomingBarWindowSeconds = 86400.0;

    private static string EventsUrl => Info.ServerPlatformUrl("events");
    private const string EventsCacheSaveSection = "events_cache";
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan EndedVisibleFor = TimeSpan.FromDays(30);
    private static readonly HttpClient EventsHttpClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(OperatingSystem.IsAndroid() ? 20 : 10)
    };

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextDark = new(47, 24, 63);
    private static readonly Color SoftText = new(70, 60, 110);
    private static readonly Color CardFill = new(180, 210, 255);
    private static readonly Color CardFillSelected = new(205, 226, 255);
    private static readonly Color CardBorder = new(120, 160, 225);
    private static readonly Color PanelFill = new(255, 250, 255);
    private static readonly Color BarBack = new(225, 220, 235);
    private static readonly Color ActiveColor = new(46, 204, 113);
    private static readonly Color UpcomingColor = new(243, 156, 18);
    private static readonly Color EndedColor = new(149, 165, 166);
    private static readonly Color IncompatibleColor = new(231, 76, 60);
    private static readonly Color CompletedColor = new(52, 108, 192);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);

    private enum EventKind { DoublePoints, Christmas, NewYear, Trophy, Generic }

    private enum EventStatus { Active, Upcoming, Ended, Incompatible }

    private enum EventCategory { Active, Upcoming, Past }

    private sealed class GameEvent
    {
        public long Id;
        public string Name;
        public string Description;
        public string Reward;
        public EventKind Kind;
        public Color Accent;
        public double Multiplier = 1.0;
        public string MinVersion = "";
        public bool Compatible = true;
        public bool Completable;
        public string KindName = "";
        public DateTime StartUtc;
        public DateTime EndUtc;

        public double DurationSeconds => Math.Max(1.0, (EndUtc - StartUtc).TotalSeconds);
    }

    private sealed class EventDto
    {
        [JsonPropertyName("id")]
        public JsonElement Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("reward")]
        public string Reward { get; set; } = "";

        [JsonPropertyName("kind")]
        public string Kind { get; set; } = "";

        [JsonPropertyName("multiplier")]
        public double Multiplier { get; set; } = 1.0;

        [JsonPropertyName("minVersion")]
        public string MinVersion { get; set; } = "";

        [JsonPropertyName("accent")]
        public string Accent { get; set; } = "";

        [JsonPropertyName("completable")]
        public bool Completable { get; set; }

        [JsonPropertyName("start")]
        public DateTimeOffset Start { get; set; }

        [JsonPropertyName("end")]
        public DateTimeOffset End { get; set; }
    }

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;
    private List<GameEvent> _events = new();
    private volatile List<GameEvent> _pendingEvents;

    private volatile List<(DateTime Start, DateTime End)> _christmasWindows;
    private int _dataVersion;
    private volatile bool _fetching;
    private volatile bool _firstFetchDone;
    private readonly long _createdAtMs = Environment.TickCount64;
    private const long MaxStartupWaitMs = 5000;
    private DateTime _nextRefreshUtc = DateTime.MinValue;

    public bool StartupLoading => !_firstFetchDone && Environment.TickCount64 - _createdAtMs < MaxStartupWaitMs;
    private readonly TapTracker _tap = new();

    private int _width;
    private int _height;
    private float _c = 1f;
    private float _time;

    private int _selected;
    private float _offset;

    private bool _dragging;
    private bool _dragMoved;
    private int _dragStartX;
    private float _dragStartOffset;
    private Point _dragLast;

    private int _cardW;
    private int _cardH;
    private int _cardStep;
    private int _carouselCenterY;
    private Rectangle _carouselBand;
    private Rectangle _panelRect;
    private Rectangle _closeButtonRect;
    private Rectangle _leftRect;
    private Rectangle _rightRect;
    private readonly Rectangle[] _tabRects = new Rectangle[3];

    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    public bool Visible { get; private set; }

    public Func<long, bool> ParticipationRegistrar { get; set; }

    public Func<long, string, bool> TrophyRegistrar { get; set; }

    public Func<string, long, (int Done, int Total)> ProgressProvider { get; set; }

    public Texture2D TrophyTexture { get; set; }

    public Func<long, bool> CompletionRegistrar { get; set; }

    public Action<string> EventCompleted { get; set; }

    private float _completionTimer;

    private readonly HashSet<long> _registeredThisRun = new();

    public Events(SpriteFont font, int width, int height, Texture2D closeIconTexture = null)
    {
        _font = font;
        _width = width;
        _height = height;
        _closeIconTexture = closeIconTexture;
        LoadCachedEvents();
        RequestRefresh(force: true);
        Layout();
    }

    public double PointsMultiplier
    {
        get
        {
            DateTime now = DateTime.UtcNow;
            double best = 1.0;

            foreach (var ev in _events)
            {
                if (ev.Compatible && ev.Kind == EventKind.DoublePoints && now >= ev.StartUtc && now < ev.EndUtc && ev.Multiplier > best)
                {
                    best = ev.Multiplier;
                }
            }

            return best;
        }
    }

    public bool ChristmasActive => IsKindActive(EventKind.Christmas);

    public bool NewYearActive => IsKindActive(EventKind.NewYear);

    public int DataVersion => System.Threading.Volatile.Read(ref _dataVersion);

    public bool? WasInsideChristmasEvent(DateTime utc)
    {
        var windows = _christmasWindows;

        if (windows == null || windows.Count == 0)
        {
            return null;
        }

        foreach (var window in windows)
        {
            if (utc >= window.Start && utc < window.End)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsKindActive(EventKind kind)
    {
        DateTime now = DateTime.UtcNow;

        foreach (var ev in _events)
        {
            if (ev.Compatible && ev.Kind == kind && now >= ev.StartUtc && now < ev.EndUtc)
            {
                return true;
            }
        }

        return false;
    }

    private void RegisterActiveEvents()
    {
        var registrar = ParticipationRegistrar;

        if (registrar == null || _events.Count == 0)
        {
            return;
        }

        DateTime now = DateTime.UtcNow;

        foreach (var ev in _events)
        {
            if (!ev.Compatible || now < ev.StartUtc || now >= ev.EndUtc || _registeredThisRun.Contains(ev.Id))
            {
                continue;
            }

            registrar(ev.Id);

            if (ev.Kind == EventKind.Trophy)
            {
                TrophyRegistrar?.Invoke(ev.Id, ev.Name);
            }

            _registeredThisRun.Add(ev.Id);
        }
    }

    public void Tick()
    {
        var pending = _pendingEvents;

        if (pending != null)
        {
            _pendingEvents = null;
            ApplyEvents(pending);
        }

        RequestRefresh(force: false);
        RegisterActiveEvents();
        CheckCompletions();
    }

    private void CheckCompletions()
    {
        _completionTimer -= 1f / 60f;

        if (_completionTimer > 0f)
        {
            return;
        }

        _completionTimer = 0.5f;

        var registrar = CompletionRegistrar;

        if (registrar == null)
        {
            return;
        }

        foreach (var ev in _events)
        {
            if (IsCompleted(ev) && registrar(ev.Id))
            {
                EventCompleted?.Invoke(ev.Name);
            }
        }

        SortEvents();
    }

    public void ApplyClickBonus(long scoreBefore, ref long score)
    {
        double multiplier = PointsMultiplier;
        long gained = score - scoreBefore;

        if (multiplier <= 1.0 || gained <= 0)
        {
            return;
        }

        double extra = Math.Round(gained * (multiplier - 1.0));
        double total = (double)score + extra;
        score = total >= long.MaxValue ? long.MaxValue : (long)total;
    }

    private void ApplyEvents(List<GameEvent> incoming)
    {
        long? selectedId = _selected >= 0 && _selected < _events.Count ? _events[_selected].Id : null;

        _events = incoming;
        SortEvents();

        int index = selectedId == null ? -1 : _events.FindIndex(e => e.Id == selectedId.Value);
        _selected = _events.Count == 0 ? 0 : Math.Clamp(index < 0 ? 0 : index, 0, _events.Count - 1);

        if (!_dragging)
        {
            _offset = _selected;
        }
    }

    private void LoadCachedEvents()
    {
        try
        {
            string json = Save.LoadSection(EventsCacheSaveSection);
            var parsed = ParseEvents(json);

            if (parsed != null)
            {
                _events = parsed;
            }
        }
        catch
        {
        }
    }

    private void RequestRefresh(bool force)
    {
        if (_fetching || (!force && DateTime.UtcNow < _nextRefreshUtc))
        {
            return;
        }

        if (!NetworkPolicy.CanUseNetwork())
        {
            _nextRefreshUtc = DateTime.UtcNow + RetryInterval;
            _firstFetchDone = true;
            return;
        }

        _fetching = true;
        _nextRefreshUtc = DateTime.MaxValue;
        _ = Task.Run(FetchEventsAsync);
    }

    private async Task FetchEventsAsync()
    {
        bool success = false;

        try
        {
            string json = await EventsHttpClient.GetStringAsync(EventsUrl).ConfigureAwait(false);
            var parsed = ParseEvents(json);

            if (parsed == null)
            {
                Log.DownloadFailed("Eventos", EventsUrl, "o arquivo de eventos veio inválido");
                return;
            }

            Save.SaveSection(EventsCacheSaveSection, json);

            var windows = ParseChristmasWindows(json);

            if (windows != null)
            {
                _christmasWindows = windows;
                System.Threading.Interlocked.Increment(ref _dataVersion);
            }

            _pendingEvents = parsed;
            _nextRefreshUtc = DateTime.UtcNow + RefreshInterval;
            success = true;
        }
        catch (Exception ex)
        {
            Log.DownloadFailed("Eventos", EventsUrl, ex);
        }
        finally
        {
            if (!success)
            {
                _nextRefreshUtc = DateTime.UtcNow + RetryInterval;
            }

            _firstFetchDone = true;
            _fetching = false;
        }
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
            return long.TryParse(element.GetString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id) && id > 0;
        }

        return false;
    }

    private static List<(DateTime Start, DateTime End)> ParseChristmasWindows(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        EventDto[] dtos;

        try
        {
            dtos = JsonSerializer.Deserialize<EventDto[]>(json);
        }
        catch
        {
            return null;
        }

        if (dtos == null)
        {
            return null;
        }

        var list = new List<(DateTime Start, DateTime End)>();

        foreach (var dto in dtos)
        {
            if (dto == null || !string.Equals(dto.Kind, "christmas", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            DateTime start = dto.Start.UtcDateTime;
            DateTime end = dto.End.UtcDateTime;

            if (end > start)
            {
                list.Add((start, end));
            }
        }

        return list;
    }

    private static List<GameEvent> ParseEvents(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        EventDto[] dtos;

        try
        {
            dtos = JsonSerializer.Deserialize<EventDto[]>(json);
        }
        catch
        {
            return null;
        }

        if (dtos == null)
        {
            return null;
        }

        DateTime now = DateTime.UtcNow;
        var list = new List<GameEvent>();

        foreach (var dto in dtos)
        {
            if (dto == null || !TryReadId(dto.Id, out long eventId) || string.IsNullOrWhiteSpace(dto.Name))
            {
                continue;
            }

            DateTime start = dto.Start.UtcDateTime;
            DateTime end = dto.End.UtcDateTime;

            if (end <= start || now - end > EndedVisibleFor)
            {
                continue;
            }

            string minVersion = (dto.MinVersion ?? "").Trim();
            bool doublePoints = string.Equals(dto.Kind, "doublePoints", StringComparison.OrdinalIgnoreCase);
            bool christmas = string.Equals(dto.Kind, "christmas", StringComparison.OrdinalIgnoreCase);
            bool newYear = string.Equals(dto.Kind, "newYear", StringComparison.OrdinalIgnoreCase);
            bool trophy = string.Equals(dto.Kind, "trophy", StringComparison.OrdinalIgnoreCase);

            list.Add(new GameEvent
            {
                Id = eventId,
                Name = dto.Name,
                Description = dto.Description ?? "",
                Reward = dto.Reward ?? "",
                Kind = doublePoints ? EventKind.DoublePoints : christmas ? EventKind.Christmas : newYear ? EventKind.NewYear : trophy ? EventKind.Trophy : EventKind.Generic,
                KindName = (dto.Kind ?? "").Trim().ToLowerInvariant(),
                Completable = dto.Completable,
                Accent = ParseAccent(dto.Accent),
                Multiplier = doublePoints && dto.Multiplier >= 1.0 && dto.Multiplier <= 100.0 ? dto.Multiplier : 1.0,
                MinVersion = minVersion,
                Compatible = IsVersionSupported(minVersion),
                StartUtc = start,
                EndUtc = end,
            });
        }

        return list
            .OrderBy(e => now >= e.StartUtc && now < e.EndUtc ? 0 : now < e.StartUtc ? 1 : 2)
            .ThenBy(e => now < e.StartUtc ? e.StartUtc.Ticks : -e.EndUtc.Ticks)
            .ToList();
    }

    private static bool IsVersionSupported(string minVersion)
    {
        if (string.IsNullOrWhiteSpace(minVersion))
        {
            return true;
        }

        if (!TryParseVersion(minVersion, out var required) || !TryParseVersion(Info.CurrentGameVersion, out var current))
        {
            return false;
        }

        return current >= required;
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

    private static Color ParseAccent(string hex)
    {
        if (!string.IsNullOrEmpty(hex) && hex.Length == 7 && hex[0] == '#' &&
            int.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int rgb))
        {
            return new Color((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        return new Color(255, 200, 60);
    }

    public void Show()
    {
        Visible = true;
        RequestRefresh(force: false);
        _selected = 0;
        _offset = 0f;
        _dragging = false;
        _dragMoved = false;
        _tap.Reset();
        _previousMouseState = Mouse.GetState();
        _previousKeyboardState = Keyboard.GetState();
        Layout();
    }

    public void Hide()
    {
        Visible = false;
        _dragging = false;
        _dragMoved = false;
        _tap.Reset();
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        Layout();
    }

    private int C(float value) => (int)Math.Round(value * _c);

    private int HeaderHeight => C(110);

    private EventCategory CategoryOf(GameEvent ev)
    {
        DateTime now = DateTime.UtcNow;

        if (now >= ev.StartUtc && IsCompleted(ev))
        {
            return EventCategory.Past;
        }

        return now < ev.StartUtc ? EventCategory.Upcoming : now < ev.EndUtc ? EventCategory.Active : EventCategory.Past;
    }

    private void SortEvents()
    {
        if (_events.Count < 2)
        {
            return;
        }

        var sorted = _events
            .OrderBy(e => (int)CategoryOf(e))
            .ThenBy(e => CategoryOf(e) == EventCategory.Upcoming ? e.StartUtc.Ticks : -e.EndUtc.Ticks)
            .ToList();

        if (sorted.SequenceEqual(_events))
        {
            return;
        }

        long? selectedId = _selected >= 0 && _selected < _events.Count ? _events[_selected].Id : null;
        _events = sorted;

        int index = selectedId == null ? -1 : _events.FindIndex(e => e.Id == selectedId.Value);
        _selected = Math.Clamp(index < 0 ? 0 : index, 0, _events.Count - 1);

        if (!_dragging)
        {
            _offset = _selected;
        }
    }

    private static string CategoryLabel(int category)
    {
        return category switch
        {
            0 => "Ativos",
            1 => "Futuros",
            _ => "Passados",
        };
    }

    private int CountIn(EventCategory category)
    {
        int count = 0;

        foreach (var ev in _events)
        {
            if (CategoryOf(ev) == category)
            {
                count++;
            }
        }

        return count;
    }

    private void JumpToCategory(EventCategory category)
    {
        int index = _events.FindIndex(e => CategoryOf(e) == category);

        if (index >= 0)
        {
            Select(index);
        }
    }

    private void LayoutTabs(int y, int height)
    {
        float scale = PanelTextBaseScale * _c;
        int width = 0;

        for (int t = 0; t < _tabRects.Length; t++)
        {
            width = Math.Max(width, (int)(_font.MeasureString(CategoryLabel(t)).X * scale) + C(40));
        }

        int gapX = C(10);
        int x = (_width - (width * _tabRects.Length + gapX * (_tabRects.Length - 1))) / 2;

        for (int t = 0; t < _tabRects.Length; t++)
        {
            _tabRects[t] = new Rectangle(x + t * (width + gapX), y, width, height);
        }
    }

    private void Select(int index)
    {
        _selected = _events.Count == 0 ? 0 : Math.Clamp(index, 0, _events.Count - 1);
    }

    private static EventStatus GetStatus(GameEvent ev, out TimeSpan span)
    {
        DateTime now = DateTime.UtcNow;

        if (!ev.Compatible)
        {
            span = TimeSpan.Zero;
            return EventStatus.Incompatible;
        }

        if (now < ev.StartUtc)
        {
            span = ev.StartUtc - now;
            return EventStatus.Upcoming;
        }

        if (now < ev.EndUtc)
        {
            span = ev.EndUtc - now;
            return EventStatus.Active;
        }

        span = now - ev.EndUtc;
        return EventStatus.Ended;
    }

    private bool TryGetProgress(GameEvent ev, out int done, out int total)
    {
        done = 0;
        total = 0;

        if (!ev.Completable || !ev.Compatible || ProgressProvider == null)
        {
            return false;
        }

        try
        {
            (done, total) = ProgressProvider(ev.KindName, ev.Id);
        }
        catch
        {
            return false;
        }

        if (total <= 0)
        {
            return false;
        }

        done = Math.Clamp(done, 0, total);
        return true;
    }

    private bool IsCompleted(GameEvent ev) => TryGetProgress(ev, out int done, out int total) && done >= total;

    private static Color StatusColor(EventStatus status)
    {
        return status switch
        {
            EventStatus.Active => ActiveColor,
            EventStatus.Upcoming => UpcomingColor,
            EventStatus.Incompatible => IncompatibleColor,
            _ => EndedColor,
        };
    }

    private static string StatusLabel(EventStatus status)
    {
        return status switch
        {
            EventStatus.Active => "ATIVO",
            EventStatus.Upcoming => "EM BREVE",
            EventStatus.Incompatible => "INCOMPATÍVEL",
            _ => "ENCERRADO",
        };
    }

    private static string FormatDuration(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        int days = (int)span.TotalDays;
        if (days >= 1)
        {
            return days == 1 ? "1 dia" : $"{days} dias";
        }

        int hours = (int)span.TotalHours;
        if (hours >= 1)
        {
            return hours == 1 ? "1 hora" : $"{hours} horas";
        }

        int minutes = (int)span.TotalMinutes;
        if (minutes >= 1)
        {
            return minutes == 1 ? "1 minuto" : $"{minutes} minutos";
        }

        int seconds = Math.Max(1, (int)span.TotalSeconds);
        return seconds == 1 ? "1 segundo" : $"{seconds} segundos";
    }

    private static void DrawStroke(SpriteBatch sb, Vector2 from, Vector2 to, Color color, int thickness)
    {
        Vector2 edge = to - from;
        float length = edge.Length();

        if (length < 0.001f)
        {
            DrawDisc(sb, from, thickness / 2f, color);
            return;
        }

        var normal = new Vector2(-edge.Y, edge.X) / length;
        Vector2 shift = normal * (thickness / 2f);
        ShapeRenderer.DrawLine(sb, from - shift, to - shift, color, thickness);
        DrawDisc(sb, from, thickness / 2f, color);
        DrawDisc(sb, to, thickness / 2f, color);
    }

    private static void DrawDisc(SpriteBatch sb, Vector2 center, float radius, Color color)
    {
        int d = Math.Max(2, (int)Math.Round(radius * 2f));
        var rect = new Rectangle((int)Math.Round(center.X - d / 2f), (int)Math.Round(center.Y - d / 2f), d, d);
        ShapeRenderer.DrawRoundedRectangle(sb, rect, color, d / 2);
    }

    private static Color Alpha(Color color, int alpha)
    {
        return new Color((int)color.R, (int)color.G, (int)color.B, alpha);
    }

    private static Color Shade(Color color, float factor)
    {
        return new Color((int)(color.R * factor), (int)(color.G * factor), (int)(color.B * factor));
    }

    private void Layout()
    {
        float preferred = Math.Min(_width / ChromeBaseWidth, _height / ChromeBaseHeight * TouchBoost);
        float heightFit = _height / HeightFitBase;
        _c = Math.Clamp(Math.Min(preferred, heightFit), ChromeMin, ChromeMax);

        _closeButtonRect = CloseButtonLayout.Right(_width, _height);

        int margin = Math.Max(C(40), Math.Max(SafeArea.Left, SafeArea.Right));

        _cardW = C(250);
        _cardH = C(290);
        _cardStep = _cardW + C(26);

        int tabsH = C(34);
        int tabsGap = C(16);
        int panelH = C(230);
        int block = tabsH + tabsGap + _cardH + C(44) + panelH;
        int free = _height - HeaderHeight - block;
        int tabsTop = HeaderHeight + Math.Max(C(10), free / 3);
        int top = tabsTop + tabsH + tabsGap;

        LayoutTabs(tabsTop, tabsH);

        _carouselCenterY = top + _cardH / 2;
        _carouselBand = new Rectangle(0, top - C(10), _width, _cardH + C(20));

        int panelWidth = Math.Max(1, Math.Min(C(980), _width - margin * 2));
        _panelRect = new Rectangle((_width - panelWidth) / 2, top + _cardH + C(44), panelWidth, panelH);

        int arrow = Math.Max(24, C(52)) / 2 * 2;
        _leftRect = new Rectangle(margin, _carouselCenterY - arrow / 2, arrow, arrow);
        _rightRect = new Rectangle(_width - margin - arrow, _carouselCenterY - arrow / 2, arrow, arrow);
    }

    private Rectangle CardRect(int index, out float scale)
    {
        float dist = Math.Abs(index - _offset);
        scale = MathHelper.Lerp(1f, SideCardScale, Math.Min(1f, dist));
        float cx = _width / 2f + (index - _offset) * _cardStep;
        int w = (int)Math.Round(_cardW * scale);
        int h = (int)Math.Round(_cardH * scale);
        return new Rectangle((int)Math.Round(cx - w / 2f), _carouselCenterY - h / 2, w, h);
    }

    private int CardIndexAt(Point point)
    {
        int best = -1;
        float bestDist = float.MaxValue;

        for (int i = 0; i < _events.Count; i++)
        {
            var rect = CardRect(i, out _);
            float dist = Math.Abs(i - _offset);

            if (rect.Contains(point) && dist < bestDist)
            {
                best = i;
                bestDist = dist;
            }
        }

        return best;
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
        _time += 1f / 60f;

        if (!HandleKeyboard(keyboardState))
        {
            HandleMouse(mouseState);
        }

        if (Visible && !_dragging)
        {
            _offset += (_selected - _offset) * OffsetEase;

            if (Math.Abs(_selected - _offset) < 0.001f)
            {
                _offset = _selected;
            }
        }

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    private bool HandleKeyboard(KeyboardState keyboardState)
    {
        bool JustPressed(Keys key) => keyboardState.IsKeyDown(key) && !_previousKeyboardState.IsKeyDown(key);

        bool altHeld = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        if (JustPressed(Keys.Escape) || (altHeld && JustPressed(Keys.F4)))
        {
            Hide();
            return true;
        }

        if (JustPressed(Keys.Left))
        {
            Select(_selected - 1);
        }
        else if (JustPressed(Keys.Right))
        {
            Select(_selected + 1);
        }
        else if (JustPressed(Keys.Home))
        {
            Select(0);
        }
        else if (JustPressed(Keys.End))
        {
            Select(_events.Count - 1);
        }

        return false;
    }

    private void HandleMouse(MouseState mouseState)
    {
        var pos = new Point(mouseState.X, mouseState.Y);

        int wheel = mouseState.ScrollWheelValue - _previousMouseState.ScrollWheelValue;
        if (wheel != 0)
        {
            Select(_selected + (wheel > 0 ? -1 : 1));
        }

        bool pressed = mouseState.LeftButton == ButtonState.Pressed;
        bool justClicked = pressed && _previousMouseState.LeftButton == ButtonState.Released;
        bool justReleased = !pressed && _previousMouseState.LeftButton == ButtonState.Pressed;

        int TargetAt(Point point)
        {
            if (_closeButtonRect.Contains(point))
            {
                return 0;
            }

            if (_selected > 0 && _leftRect.Contains(point))
            {
                return 1;
            }

            if (_selected < _events.Count - 1 && _rightRect.Contains(point))
            {
                return 2;
            }

            for (int t = 0; t < _tabRects.Length; t++)
            {
                if (_tabRects[t].Contains(point) && CountIn((EventCategory)t) > 0)
                {
                    return 3 + t;
                }
            }

            return -1;
        }

        int hit = _tap.Update(pressed, justClicked, justReleased, pos, TargetAt);

        if (hit == 0)
        {
            Hide();
            return;
        }

        if (hit == 1)
        {
            Select(_selected - 1);
        }
        else if (hit == 2)
        {
            Select(_selected + 1);
        }
        else if (hit >= 3 && hit <= 5)
        {
            JumpToCategory((EventCategory)(hit - 3));
        }

        if (justClicked && _events.Count > 0 && TargetAt(pos) < 0 && _carouselBand.Contains(pos))
        {
            _dragging = true;
            _dragMoved = false;
            _dragStartX = pos.X;
            _dragStartOffset = _offset;
            _dragLast = pos;
        }

        if (!_dragging)
        {
            return;
        }

        if (pressed)
        {
            _dragLast = pos;
            int dx = pos.X - _dragStartX;

            if (!_dragMoved && Math.Abs(dx) > Math.Max(4, C(8)))
            {
                _dragMoved = true;
            }

            if (_dragMoved)
            {
                _offset = Math.Clamp(_dragStartOffset - dx / (float)_cardStep, -0.3f, _events.Count - 1 + 0.3f);
            }

            return;
        }

        _dragging = false;

        if (!_dragMoved)
        {
            int tapped = CardIndexAt(_dragLast);
            if (tapped >= 0)
            {
                Select(tapped);
            }

            return;
        }

        float delta = _offset - _dragStartOffset;
        int baseIndex = (int)Math.Round(_dragStartOffset);
        int target;

        if (Math.Abs(delta) > 1.5f)
        {
            target = (int)Math.Round(_offset);
        }
        else
        {
            target = baseIndex + (delta > FlickThreshold ? 1 : delta < -FlickThreshold ? -1 : 0);
        }

        Select(target);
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

    private void DrawBoldText(SpriteBatch sb, string text, Vector2 pos, Color color, float scale)
    {
        DrawText(sb, text, pos + new Vector2(1f, 0f), color, scale);
        DrawText(sb, text, pos + new Vector2(0f, 1f), color, scale);
        DrawText(sb, text, pos + new Vector2(1f, 1f), color, scale);
        DrawText(sb, text, pos, color, scale);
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

        var mouse = new Point(mouseState.X, mouseState.Y);

        DrawBackground(sb);
        DrawHeader(sb);

        if (_events.Count == 0)
        {
            DrawEmptyMessage(sb);
            DrawCloseButton(sb);
            return;
        }

        var order = new List<int>();
        for (int i = 0; i < _events.Count; i++)
        {
            order.Add(i);
        }

        order.Sort((a, b) => Math.Abs(b - _offset).CompareTo(Math.Abs(a - _offset)));

        foreach (int index in order)
        {
            DrawCard(sb, index, mouse);
        }

        if (_selected > 0)
        {
            DrawArrow(sb, _leftRect, true, mouse);
        }

        if (_selected < _events.Count - 1)
        {
            DrawArrow(sb, _rightRect, false, mouse);
        }
        DrawTabs(sb, mouse);
        DrawDots(sb);
        DrawPanel(sb);
        DrawCloseButton(sb);
    }

    private void DrawBackground(SpriteBatch sb)
    {
        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), BgColor);
    }

    private void DrawHeader(SpriteBatch sb)
    {
        float titleScale = TitleBaseScale * CloseButtonLayout.Scale(_width, _height);
        float titleY = CloseButtonLayout.HeaderCenterY(_width, _height) - _font.LineSpacing * titleScale / 2f;
        DrawCenteredText(sb, "Eventos", _width / 2f, titleY, TextDark, titleScale);
    }

    private void DrawCard(SpriteBatch sb, int index, Point mouse)
    {
        var ev = _events[index];
        var rect = CardRect(index, out float s);

        if (rect.Right < 0 || rect.Left > _width)
        {
            return;
        }

        EventStatus status = GetStatus(ev, out TimeSpan span);
        float focus = 1f - Math.Min(1f, Math.Abs(index - _offset));
        bool hovered = !_dragging && rect.Contains(mouse);
        bool ended = status == EventStatus.Ended || status == EventStatus.Incompatible;

        Color fill = Color.Lerp(CardFill, CardFillSelected, focus);
        if (hovered && focus < 0.5f)
        {
            fill = Color.Lerp(fill, CardFillSelected, 0.4f);
        }

        Color accent = ended ? EndedColor : ev.Accent;
        Color borderColor = Color.Lerp(CardBorder, accent, focus);
        int radius = Math.Max(4, (int)Math.Round(C(28) * s));
        int thick = Math.Max(1, (int)Math.Round(C(2) + focus * C(2)));

        if (focus > 0.5f)
        {
            int glow = Math.Max(2, C(6));
            var glowRect = new Rectangle(rect.X - glow, rect.Y - glow, rect.Width + glow * 2, rect.Height + glow * 2);
            ShapeRenderer.DrawRoundedRectangle(sb, glowRect, Alpha(accent, (int)(70 * focus)), radius + glow);
        }

        DrawRoundedRectWithBorder(sb, rect, fill, borderColor, radius, thick);

        var iconCenter = new Vector2(rect.Center.X, rect.Y + rect.Height * 0.27f);
        float iconRadius = rect.Width * 0.21f;
        DrawDisc(sb, iconCenter, iconRadius, accent);
        DrawDisc(sb, iconCenter, iconRadius - Math.Max(2, (int)Math.Round(C(3) * s)), Shade(accent, 0.7f));
        DrawIcon(sb, ev.Kind, iconCenter, iconRadius, ended, accent);

        float nameScale = CardNameBaseScale * _c * s;
        float lineH = _font.LineSpacing * nameScale;
        float nameY = rect.Y + rect.Height * 0.52f;
        var nameLines = Wrap(ev.Name, nameScale, rect.Width - C(24) * s);

        for (int i = 0; i < nameLines.Count && i < 2; i++)
        {
            DrawCenteredText(sb, nameLines[i], rect.Center.X, nameY + i * lineH, TextDark, nameScale);
        }

        int pad = (int)Math.Round(C(16) * s);
        int chipH = (int)Math.Round(C(26) * s);
        float chipScale = ChipBaseScale * _c * s;
        bool completed = IsCompleted(ev);
        string chipText = completed ? "CONCLUÍDO" : StatusLabel(status);
        int chipW = (int)(_font.MeasureString(chipText).X * chipScale) + (int)Math.Round(C(26) * s);
        var chipRect = new Rectangle(rect.Center.X - chipW / 2, rect.Bottom - pad - chipH, chipW, chipH);

        Color chipColor = completed ? CompletedColor : StatusColor(status);
        if (status == EventStatus.Active && !completed)
        {
            chipColor = Color.Lerp(chipColor, Color.White, 0.18f + 0.14f * MathF.Sin(_time * 4f));
        }

        ShapeRenderer.DrawRoundedRectangle(sb, chipRect, chipColor, chipH / 2);
        DrawCenteredText(sb, chipText, chipRect.Center.X, chipRect.Center.Y - _font.LineSpacing * chipScale / 2f, Color.White, chipScale);

        float infoScale = CardInfoBaseScale * _c * s;
        string info = status switch
        {
            EventStatus.Active => FormatDuration(span),
            EventStatus.Upcoming => "Em " + FormatDuration(span),
            EventStatus.Incompatible => "Requer v" + ev.MinVersion,
            _ => "Há " + FormatDuration(span),
        };

        float infoY = chipRect.Y - C(10) * s - _font.LineSpacing * infoScale;
        DrawCenteredText(sb, info, rect.Center.X, infoY, SoftText, infoScale);
    }

    private void DrawIcon(SpriteBatch sb, EventKind kind, Vector2 c, float r, bool ended, Color accent)
    {
        Color main = ended ? new Color(200, 200, 200) : Color.White;
        Color alt = ended ? new Color(140, 140, 140) : Shade(accent, 0.55f);

        switch (kind)
        {
            case EventKind.DoublePoints:
            {
                DrawDisc(sb, c + new Vector2(-0.22f * r, 0.12f * r), r * 0.5f, alt);
                DrawDisc(sb, c + new Vector2(-0.22f * r, 0.12f * r), r * 0.42f, main);
                DrawDisc(sb, c + new Vector2(0.22f * r, -0.12f * r), r * 0.5f, alt);
                DrawDisc(sb, c + new Vector2(0.22f * r, -0.12f * r), r * 0.42f, main);

                float scale = r * 0.011f;
                const string label = "x2";
                float w = _font.MeasureString(label).X * scale;
                DrawText(sb, label, c + new Vector2(0.22f * r - w / 2f, -0.12f * r - _font.LineSpacing * scale / 2f), alt, scale);
                break;
            }

            case EventKind.Christmas:
            {
                Color leaf = ended ? new Color(175, 175, 175) : new Color(46, 168, 90);
                Color leafDark = ended ? new Color(135, 135, 135) : new Color(26, 112, 62);
                Color trunk = ended ? new Color(110, 110, 110) : new Color(139, 90, 50);
                Color starColor = ended ? new Color(225, 225, 225) : new Color(255, 214, 64);

                Vector2 P(float x, float y) => c + new Vector2(x, y + 0.04f) * (r * 0.88f);

                void Tier(float apexY, float baseY, float halfW)
                {
                    ShapeRenderer.DrawFilledPolygon(sb, new[] { P(0f, apexY), P(halfW, baseY), P(-halfW, baseY) }, leafDark);

                    const float band = 0.09f;
                    float tierH = baseY - apexY;
                    float lightHalf = halfW * (tierH - band) / tierH;
                    ShapeRenderer.DrawFilledPolygon(sb, new[] { P(0f, apexY), P(lightHalf, baseY - band), P(-lightHalf, baseY - band) }, leaf);
                }

                ShapeRenderer.DrawFilledPolygon(sb, new[] { P(-0.11f, 0.5f), P(0.11f, 0.5f), P(0.11f, 0.84f), P(-0.11f, 0.84f) }, trunk);

                Tier(-0.12f, 0.62f, 0.74f);
                Tier(-0.46f, 0.30f, 0.58f);
                Tier(-0.80f, -0.02f, 0.42f);

                var starPts = new Vector2[10];
                Vector2 starCenter = P(0f, -0.86f);

                for (int i = 0; i < starPts.Length; i++)
                {
                    float a = -MathHelper.PiOver2 + i * MathHelper.Pi / 5f;
                    float rad = (i % 2 == 0 ? 0.17f : 0.075f) * r * 0.88f;
                    starPts[i] = starCenter + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rad;
                }

                ShapeRenderer.DrawFilledPolygon(sb, starPts, starColor);

                Color red = ended ? new Color(200, 200, 200) : new Color(231, 76, 60);
                Color yellow = ended ? new Color(215, 215, 215) : new Color(255, 214, 64);
                Color blue = ended ? new Color(190, 190, 190) : new Color(52, 152, 219);
                float ornament = r * 0.06f;

                DrawDisc(sb, P(-0.36f, 0.44f), ornament, red);
                DrawDisc(sb, P(0.30f, 0.50f), ornament, yellow);
                DrawDisc(sb, P(-0.20f, 0.12f), ornament, blue);
                DrawDisc(sb, P(0.24f, 0.02f), ornament, red);
                DrawDisc(sb, P(0.06f, -0.30f), ornament, yellow);
                break;
            }

            case EventKind.Trophy:
            {
                if (TrophyTexture == null)
                {
                    goto default;
                }

                float size = r * 1.45f;
                var origin = new Vector2(TrophyTexture.Width / 2f, TrophyTexture.Height / 2f);
                float scale = size / Math.Max(TrophyTexture.Width, TrophyTexture.Height);
                Color tint = ended ? new Color(150, 150, 150) : Color.White;
                sb.Draw(TrophyTexture, c, null, tint, 0f, origin, scale, SpriteEffects.None, 0f);
                break;
            }

            case EventKind.NewYear:
            {
                Color gold = ended ? new Color(215, 215, 215) : new Color(255, 214, 64);
                Color pink = ended ? new Color(190, 190, 190) : new Color(255, 120, 200);
                Color violet = ended ? new Color(165, 165, 165) : new Color(175, 125, 255);

                const int rays = 10;
                int thickness = Math.Max(2, (int)Math.Round(r * 0.09f));

                for (int i = 0; i < rays; i++)
                {
                    float a = -MathHelper.PiOver2 + i * MathHelper.TwoPi / rays;
                    var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    var perp = new Vector2(-dir.Y, dir.X);
                    Color rayColor = i % 3 == 0 ? gold : i % 3 == 1 ? pink : violet;

                    float inner = r * 0.24f;
                    float outer = r * (i % 2 == 0 ? 0.86f : 0.62f);

                    Vector2 shift = -perp * (thickness / 2f);
                    ShapeRenderer.DrawLine(sb, c + dir * inner + shift, c + dir * outer + shift, rayColor, thickness);
                    DrawDisc(sb, c + dir * (outer + r * 0.1f), r * 0.07f, rayColor);
                }

                DrawDisc(sb, c, r * 0.2f, main);
                break;
            }

            default:
            {
                var pts = new Vector2[10];

                for (int i = 0; i < pts.Length; i++)
                {
                    float a = -MathHelper.PiOver2 + i * MathHelper.Pi / 5f;
                    float rad = (i % 2 == 0 ? 0.78f : 0.34f) * r;
                    pts[i] = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rad;
                }

                ShapeRenderer.DrawFilledPolygon(sb, pts, main);
                break;
            }
        }
    }

    private void DrawTabs(SpriteBatch sb, Point mouse)
    {
        int shown = Math.Clamp((int)Math.Round(_offset), 0, _events.Count - 1);
        int current = (int)CategoryOf(_events[shown]);
        float scale = PanelTextBaseScale * _c;

        for (int t = 0; t < _tabRects.Length; t++)
        {
            var rect = _tabRects[t];
            bool enabled = CountIn((EventCategory)t) > 0;
            bool selected = current == t;
            bool hovered = enabled && !selected && !_dragging && rect.Contains(mouse);

            Color fill = selected ? TextDark : Alpha(PanelFill, hovered ? 255 : enabled ? 215 : 90);
            Color textColor = selected ? Color.White : enabled ? TextDark : TextDark.WithAlpha(0.4f);

            ShapeRenderer.DrawRoundedRectangle(sb, rect, fill, rect.Height / 2);
            DrawCenteredText(sb, CategoryLabel(t), rect.Center.X, rect.Center.Y - _font.LineSpacing * scale / 2f, textColor, scale);
        }
    }

    private void DrawArrow(SpriteBatch sb, Rectangle rect, bool left, Point mouse)
    {
        bool hovered = rect.Contains(mouse);
        var center = new Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);

        DrawDisc(sb, center, rect.Width / 2f, Alpha(TextDark, hovered ? 255 : 215));

        float dir = left ? -1f : 1f;
        float arm = rect.Width * 0.2f;
        var tip = center + new Vector2(dir * arm * 0.5f, 0f);
        var top = center + new Vector2(-dir * arm * 0.5f, -arm);
        var bottom = center + new Vector2(-dir * arm * 0.5f, arm);
        int thick = Math.Max(2, C(4));

        DrawStroke(sb, top, tip, Color.White, thick);
        DrawStroke(sb, bottom, tip, Color.White, thick);
    }

    private void DrawDots(SpriteBatch sb)
    {
        int count = _events.Count;
        int spacing = C(28);
        float y = _carouselCenterY + _cardH / 2f + C(24);
        float startX = _width / 2f - (count - 1) * spacing / 2f;
        int shown = Math.Clamp((int)Math.Round(_offset), 0, count - 1);

        for (int i = 0; i < count; i++)
        {
            bool active = i == shown;
            var dot = new Vector2(startX + i * spacing, y);

            if (active)
            {
                DrawDisc(sb, dot, C(10), TextDark);
                DrawDisc(sb, dot, C(5), Color.White);
            }
            else
            {
                DrawDisc(sb, dot, C(7), Alpha(TextDark, 150));
            }
        }
    }

    private void DrawEmptyMessage(SpriteBatch sb)
    {
        float scale = PanelTitleBaseScale * _c;
        const string text = "Nenhum Evento Disponível";
        float y = _height / 2f - _font.LineSpacing * scale / 2f;
        DrawCenteredText(sb, text, _width / 2f, y, TextDark, scale);
    }

    private void DrawPanel(SpriteBatch sb)
    {
        if (_events.Count == 0)
        {
            return;
        }

        int shown = Math.Clamp((int)Math.Round(_offset), 0, _events.Count - 1);
        var ev = _events[shown];
        EventStatus status = GetStatus(ev, out TimeSpan span);
        bool ended = status == EventStatus.Ended;
        Color accent = ended || status == EventStatus.Incompatible ? EndedColor : ev.Accent;

        bool revealed = DateTime.UtcNow >= ev.StartUtc;
        string descriptionText = revealed ? ev.Description : "???";
        Color hiddenColor = TextDark.WithAlpha(0.55f);
        Color descriptionColor = revealed ? TextDark : hiddenColor;

        bool showMechanic = !revealed || !string.IsNullOrWhiteSpace(ev.Reward);
        int progressDone = 0;
        int progressTotal = 0;
        bool showProgress = revealed && TryGetProgress(ev, out progressDone, out progressTotal);
        bool progressComplete = showProgress && progressDone >= progressTotal;
        string progressLabel = "Progresso:";
        string progressValue = !showProgress ? "" : progressComplete ? "Concluído!" : $"{progressDone}/{progressTotal}";
        string mechanicLabel = "Mecânica:";
        string mechanicValue = revealed ? ev.Reward : "???";

        bool completedChip = revealed && IsCompleted(ev);
        string chipText = completedChip ? "CONCLUÍDO" : StatusLabel(status);
        Color chipColor = completedChip ? CompletedColor : StatusColor(status);

        float maxH = Math.Max(_panelRect.Height, _height - _panelRect.Y - C(24));

        int pad = 0, gap = 0, innerW = 1, chipW = 0, chipH = 0, barH = 0, mechGap = 0, infoGap = 0;
        float titleScale = 0f, titleH = 0f, textScale = 0f, lineH = 0f, chipScale = 0f, headerH = 0f, fixedH = 0f;
        List<string> descLines = null;

        for (float k = 1f; ; k -= 0.04f)
        {
            int K(float value) => Math.Max(1, (int)Math.Round(C(value) * k));

            pad = K(26);
            gap = K(14);
            innerW = Math.Max(1, _panelRect.Width - pad * 2);

            titleScale = PanelTitleBaseScale * _c * k;
            titleH = _font.LineSpacing * titleScale;
            textScale = PanelTextBaseScale * _c * Math.Max(k, 0.8f);
            lineH = _font.LineSpacing * textScale;

            chipScale = ChipBaseScale * _c * 1.15f * k;
            chipW = (int)(_font.MeasureString(chipText).X * chipScale) + K(28);
            chipH = K(30);
            headerH = Math.Max(titleH, chipH);

            descLines = Wrap(descriptionText, textScale, innerW);

            barH = Math.Max(6, K(22));
            mechGap = K(8);
            infoGap = K(10);

            fixedH = pad * 2 + headerH + gap
                + (showMechanic ? lineH + mechGap : 0f)
                + (showProgress ? lineH + mechGap : 0f)
                + lineH + infoGap + barH;

            float needed = fixedH + (descLines.Count > 0 ? descLines.Count * lineH + gap : 0f);

            if (needed <= maxH || k <= 0.7f)
            {
                break;
            }
        }

        int maxLines = Math.Max(1, (int)Math.Floor((maxH - fixedH - gap) / lineH));

        if (descLines.Count > maxLines)
        {
            descLines = descLines.GetRange(0, maxLines);
            descLines[maxLines - 1] += "...";
        }

        float descH = descLines.Count * lineH;
        float totalH = fixedH + (descLines.Count > 0 ? descH + gap : 0f);

        var panel = new Rectangle(_panelRect.X, _panelRect.Y, _panelRect.Width, (int)Math.Ceiling(totalH));
        DrawRoundedRectWithBorder(sb, panel, PanelFill, accent, C(28), Math.Max(2, C(3)));

        int left = panel.X + pad;
        float centerX = panel.X + panel.Width / 2f;
        float y = panel.Y + pad;

        var chipRect = new Rectangle(panel.Right - pad - chipW, (int)(y + headerH / 2f - chipH / 2f), chipW, chipH);
        ShapeRenderer.DrawRoundedRectangle(sb, chipRect, chipColor, chipH / 2);
        DrawCenteredText(sb, chipText, chipRect.Center.X, chipRect.Center.Y - _font.LineSpacing * chipScale / 2f, Color.White, chipScale);

        float titleW = _font.MeasureString(ev.Name).X * titleScale;
        float titleX = centerX - titleW / 2f;
        float titleMaxX = chipRect.X - C(12) - titleW;

        if (titleX > titleMaxX)
        {
            titleX = Math.Max(left, titleMaxX);
        }

        DrawBoldText(sb, ev.Name, new Vector2(titleX, y + (headerH - titleH) / 2f), TextDark, titleScale);
        y += headerH + gap;

        for (int i = 0; i < descLines.Count; i++)
        {
            DrawCenteredText(sb, descLines[i], centerX, y, descriptionColor, textScale);
            y += lineH;
        }

        if (descLines.Count > 0)
        {
            y += gap;
        }

        if (showMechanic)
        {
            float mechLabelW = _font.MeasureString(mechanicLabel + " ").X * textScale;
            float mechValueW = _font.MeasureString(mechanicValue).X * textScale;
            float mechStartX = centerX - (mechLabelW + mechValueW) / 2f;

            DrawText(sb, mechanicLabel, new Vector2(mechStartX, y), TextDark, textScale);
            DrawBoldText(sb, mechanicValue, new Vector2(mechStartX + mechLabelW, y), revealed ? Shade(accent, 0.6f) : hiddenColor, textScale);
            y += lineH + mechGap;
        }

        if (showProgress)
        {
            float progLabelW = _font.MeasureString(progressLabel + " ").X * textScale;
            float progValueW = _font.MeasureString(progressValue).X * textScale;
            float progStartX = centerX - (progLabelW + progValueW) / 2f;

            DrawText(sb, progressLabel, new Vector2(progStartX, y), TextDark, textScale);
            DrawBoldText(sb, progressValue, new Vector2(progStartX + progLabelW, y), progressComplete ? CompletedColor : TextDark, textScale);
            y += lineH + mechGap;
        }

        string label;
        string value;
        float fraction;
        Color barColor = StatusColor(status);

        switch (status)
        {
            case EventStatus.Active:
                label = "Termina em";
                value = FormatDuration(span);
                fraction = (float)Math.Clamp(span.TotalSeconds / ev.DurationSeconds, 0.0, 1.0);
                break;
            case EventStatus.Upcoming:
                label = "Começa em";
                value = FormatDuration(span);
                fraction = (float)Math.Clamp(1.0 - span.TotalSeconds / UpcomingBarWindowSeconds, 0.0, 1.0);
                break;
            case EventStatus.Incompatible:
                label = "Atualize o jogo para a versão";
                value = ev.MinVersion;
                fraction = 0f;
                break;
            default:
                label = "Encerrado há";
                value = FormatDuration(span);
                fraction = 1f;
                break;
        }

        float valueW = _font.MeasureString(value).X * textScale;
        float labelFullW = _font.MeasureString(label + " ").X * textScale;
        float startX = centerX - (labelFullW + valueW) / 2f;
        DrawText(sb, label, new Vector2(startX, y), TextDark, textScale);
        DrawBoldText(sb, value, new Vector2(startX + labelFullW, y), TextDark, textScale);
        y += lineH + infoGap;

        int barY = (int)Math.Round(y);
        var barRect = new Rectangle(left, barY, innerW, barH);
        ShapeRenderer.DrawRoundedRectangle(sb, barRect, BarBack, barH / 2);

        if (fraction > 0.001f)
        {
            int fillW = Math.Max(barH, (int)Math.Round(innerW * fraction));
            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(left, barY, Math.Min(innerW, fillW), barH), barColor, barH / 2);
        }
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