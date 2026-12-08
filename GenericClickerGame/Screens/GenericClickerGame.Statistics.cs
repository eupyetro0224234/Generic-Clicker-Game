using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;

namespace GenericClickerGame;

public class Statistics
{
    private const float ChromeBaseWidth = 1280f;
    private const float ChromeBaseHeight = 866f;
    private const float ChromeMin = 0.35f;
    private const float ChromeMax = 3f;
    private static readonly float TouchBoost = OperatingSystem.IsAndroid() ? 1.5f : 1f;

    private const float TitleBaseScale = 0.60f;
    private const float SectionBaseScale = 0.36f;
    private const float RowBaseScale = 0.30f;
    private const float ValueBaseScale = 0.33f;

    private const float SaveIntervalSeconds = 10f;
    private const float MaxShadowAlpha = 40f;

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextColor = new(47, 24, 63);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);
    private static readonly Color SectionColor = new(200, 190, 255);
    private static readonly Color BorderColor = new(150, 150, 150);
    private static readonly Color TabBlue = new(52, 152, 219);

    private enum Tab { Session, Total }

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;
    private readonly string _savePath;

    private int _width;
    private int _height;
    private float _c = 1f;

    private float _scroll;
    private int _maxScroll;
    private bool _draggingScrollbar;
    private int _dragOffset;

    private bool _draggingContent;
    private int _contentDragStartY;
    private float _contentDragStartScroll;

    private Rectangle _closeButtonRect;
    private readonly TapTracker _tap = new();
    private readonly Rectangle[] _tabRects = new Rectangle[2];
    private Tab _tab = Tab.Session;
    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    private readonly Dictionary<string, float> _rowScale = new();
    private readonly Dictionary<string, float> _rowShadow = new();

    public const int ChristmasHatMinGap = 5;

    private readonly SaveFile _data = new();
    private bool _dirty;
    private float _saveTimer;

    private class SaveFile
    {
        public string FirstJoinDate { get; set; }
        public long MaxScore { get; set; }
        public long TotalEarned { get; set; }
        public long TotalClicks { get; set; }
        public double PlayTimeSeconds { get; set; }
        public int CurrentStreak { get; set; }
        public int MaxStreak { get; set; }
        public string LastPlayDate { get; set; }
        public long EventsParticipated { get; set; }
        public List<long> ParticipatedEventIds { get; set; } = new();
        public long MiniEvent1Total { get; set; }
        public long MiniEvent2Total { get; set; }
        public long MiniEvent3Total { get; set; }
        public List<HatRecord> ChristmasHats { get; set; } = new();
        public List<TrophyRecord> Trophies { get; set; } = new();
        public List<long> CompletedEventIds { get; set; } = new();

        public int ChristmasBoxesSinceHat { get; set; } = ChristmasHatMinGap;
        public long UpgradesPurchasedTotal { get; set; }
        public long CommandsUsed { get; set; }
        public bool ConsoleUnlocked { get; set; }
        public long SessionClicks { get; set; }
        public double SessionSeconds { get; set; }
        public long SessionMaxScore { get; set; }
        public long SessionMiniEvents { get; set; }
        public long SessionMiniEventsRare { get; set; }

        public long SessionEventsParticipated { get; set; }
        public long SessionCommands { get; set; }
        public long WorkersHiredTotal { get; set; }
        public long SessionWorkersHired { get; set; }
    }

    private class TrophyRecord
    {
        public long EventId { get; set; }
        public string EventName { get; set; }
        public string ObtainedUtc { get; set; }
        public string Date { get; set; }
    }

    public readonly record struct TrophyInfo(long EventId, string EventName, string Date);

    private class HatRecord
    {
        public int Hat { get; set; }
        public string ObtainedUtc { get; set; }
        public string Date { get; set; }
    }

    private class Section
    {
        public string Title;
        public List<KeyValuePair<string, string>> Rows = new();
    }

    public Func<long> ScoreProvider { get; set; }
    public long MiniEventsTotal => _data.MiniEvent1Total + _data.MiniEvent2Total + _data.MiniEvent3Total;
    public Func<int> UnlockedAchievementsProvider { get; set; }
    public Func<int> TotalAchievementsProvider { get; set; }
    public Func<int> UpgradesPurchasedProvider { get; set; }
    public Func<int> CurrentStreakProvider { get; set; }
    public Func<int> MaxStreakProvider { get; set; }

    public bool Visible { get; private set; }

    public Statistics(SpriteFont font, int width, int height, Texture2D closeIconTexture = null)
    {
        _font = font;
        _width = width;
        _height = height;
        _closeIconTexture = closeIconTexture;

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string folder = Path.Combine(appData, "genericclickergame");
        Directory.CreateDirectory(folder);
        _savePath = Path.Combine(folder, "statistics.json");

        Load();

        if (string.IsNullOrEmpty(_data.FirstJoinDate))
        {
            _data.FirstJoinDate = NowBrasilia().ToString("dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture);
            _dirty = true;
        }

        SaveToDisk();
        Layout();
    }

    private void Load()
    {
        try
        {
            string json = GenericClickerGame.Data.Save.LoadSection("statistics", _savePath);

            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<SaveFile>(json);
            if (loaded == null)
            {
                return;
            }

            _data.FirstJoinDate = loaded.FirstJoinDate;
            _data.MaxScore = Math.Max(0, loaded.MaxScore);
            _data.TotalEarned = Math.Max(0, loaded.TotalEarned);
            _data.TotalClicks = Math.Max(0, loaded.TotalClicks);
            _data.PlayTimeSeconds = Math.Max(0, loaded.PlayTimeSeconds);
            _data.CurrentStreak = Math.Max(0, loaded.CurrentStreak);
            _data.MaxStreak = Math.Max(0, loaded.MaxStreak);
            _data.LastPlayDate = loaded.LastPlayDate;
            _data.EventsParticipated = Math.Max(0, loaded.EventsParticipated);
            _data.ParticipatedEventIds = loaded.ParticipatedEventIds ?? new List<long>();
            _data.MiniEvent1Total = Math.Max(0, loaded.MiniEvent1Total);
            _data.MiniEvent2Total = Math.Max(0, loaded.MiniEvent2Total);
            _data.MiniEvent3Total = Math.Max(0, loaded.MiniEvent3Total);

            _data.ChristmasHats = new List<HatRecord>();

            foreach (var record in loaded.ChristmasHats ?? new List<HatRecord>())
            {
                if (record != null &&
                    record.Hat >= 0 && record.Hat < MiniEventBonusEffect.HatNames.Length &&
                    DateTime.TryParse(record.ObtainedUtc, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
                {
                    _data.ChristmasHats.Add(new HatRecord
                    {
                        Hat = record.Hat,
                        ObtainedUtc = utc.ToString("o", CultureInfo.InvariantCulture),
                        Date = ToBrasilia(utc).ToString("dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture),
                    });
                }
            }
            _data.CompletedEventIds = loaded.CompletedEventIds ?? new List<long>();
            _data.Trophies = new List<TrophyRecord>();

            foreach (var record in loaded.Trophies ?? new List<TrophyRecord>())
            {
                if (record != null && record.EventId > 0 && !_data.Trophies.Exists(t => t.EventId == record.EventId) &&
                    DateTime.TryParse(record.ObtainedUtc, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime trophyUtc))
                {
                    _data.Trophies.Add(new TrophyRecord
                    {
                        EventId = record.EventId,
                        EventName = record.EventName ?? "",
                        ObtainedUtc = trophyUtc.ToString("o", CultureInfo.InvariantCulture),
                        Date = ToBrasilia(trophyUtc).ToString("dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture),
                    });
                }
            }

            _data.ChristmasBoxesSinceHat = Math.Max(0, loaded.ChristmasBoxesSinceHat);
            _data.UpgradesPurchasedTotal = Math.Max(0, loaded.UpgradesPurchasedTotal);
            _data.CommandsUsed = Math.Max(0, loaded.CommandsUsed);
            _data.ConsoleUnlocked = loaded.ConsoleUnlocked;
            _data.SessionClicks = Math.Max(0, loaded.SessionClicks);
            _data.SessionSeconds = Math.Max(0, loaded.SessionSeconds);
            _data.SessionMaxScore = Math.Max(0, loaded.SessionMaxScore);
            _data.SessionMiniEvents = Math.Max(0, loaded.SessionMiniEvents);
            _data.SessionMiniEventsRare = Math.Max(0, loaded.SessionMiniEventsRare);
            _data.SessionEventsParticipated = Math.Max(0, loaded.SessionEventsParticipated);
            _data.SessionCommands = Math.Max(0, loaded.SessionCommands);
            _data.WorkersHiredTotal = Math.Max(0, loaded.WorkersHiredTotal);
            _data.SessionWorkersHired = Math.Max(0, loaded.SessionWorkersHired);
        }
        catch
        {
        }
    }

    private void SaveToDisk()
    {
        try
        {
            GenericClickerGame.Data.Save.SaveSection("statistics", JsonSerializer.Serialize(_data));
            _dirty = false;
        }
        catch
        {
        }
    }

    private static DateTime NowBrasilia() => ToBrasilia(DateTime.UtcNow);

    private static DateTime ToBrasilia(DateTime utc)
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            return TimeZoneInfo.ConvertTime(utc, tz);
        }
        catch
        {
            return utc.ToLocalTime();
        }
    }

    public void Track(float deltaSeconds, long score)
    {
        _data.PlayTimeSeconds += deltaSeconds;
        _data.SessionSeconds += deltaSeconds;
        _dirty = true;

        if (score > _data.MaxScore)
        {
            _data.MaxScore = score;
        }

        if (score > _data.SessionMaxScore)
        {
            _data.SessionMaxScore = score;
        }

        _saveTimer += deltaSeconds;
        if (_saveTimer >= SaveIntervalSeconds)
        {
            _saveTimer = 0f;
            if (_dirty)
            {
                SaveToDisk();
            }
        }
    }

    public void AddClick()
    {
        if (_data.TotalClicks < long.MaxValue)
        {
            _data.TotalClicks++;
            _dirty = true;
        }

        _data.SessionClicks++;
        _dirty = true;
    }

    public void ResetSessionMaxScore()
    {
        _data.SessionMaxScore = 0;
        _dirty = true;
    }

    public void ResetSession()
    {

        _data.SessionClicks = 0;
        _data.SessionSeconds = 0;
        _data.SessionMaxScore = 0;
        _data.SessionMiniEvents = 0;
        _data.SessionMiniEventsRare = 0;
        _data.SessionEventsParticipated = 0;
        _data.SessionCommands = 0;
        _data.SessionWorkersHired = 0;
        SaveToDisk();
    }

    public void UnlockConsole()
    {
        if (!_data.ConsoleUnlocked)
        {
            _data.ConsoleUnlocked = true;
            _dirty = true;
        }
    }

    public void AddUpgradePurchased()
    {
        if (_data.UpgradesPurchasedTotal < long.MaxValue)
        {
            _data.UpgradesPurchasedTotal++;
            _dirty = true;
        }
    }

    public void AddWorkerHired()
    {
        if (_data.WorkersHiredTotal < long.MaxValue)
        {
            _data.WorkersHiredTotal++;
        }

        _data.SessionWorkersHired++;
        _dirty = true;
    }

    public void AddCommandUsed()
    {
        if (_data.CommandsUsed < long.MaxValue)
        {
            _data.CommandsUsed++;
            _dirty = true;
        }

        if (_data.SessionCommands < long.MaxValue)
        {
            _data.SessionCommands++;
        }

        _data.ConsoleUnlocked = true;
    }

    public bool RegisterEventParticipation(long eventId)
    {
        if (_data.ParticipatedEventIds.Contains(eventId))
        {
            return false;
        }

        _data.ParticipatedEventIds.Add(eventId);
        AddEventParticipation();
        SaveToDisk();
        return true;
    }

    public void AddEventParticipation(int amount = 1)
    {
        if (amount <= 0)
        {
            return;
        }

        _data.EventsParticipated = _data.EventsParticipated > long.MaxValue - amount ? long.MaxValue : _data.EventsParticipated + amount;
        _data.SessionEventsParticipated = _data.SessionEventsParticipated > long.MaxValue - amount ? long.MaxValue : _data.SessionEventsParticipated + amount;
        _dirty = true;
    }

    public void AddMiniEvent(int type = 1)
    {
        if (type == 3)
        {
            if (_data.MiniEvent3Total < long.MaxValue)
            {
                _data.MiniEvent3Total++;
            }

            _data.SessionMiniEventsRare++;
        }
        else if (type == 2)
        {
            if (_data.MiniEvent2Total < long.MaxValue)
            {
                _data.MiniEvent2Total++;
            }
        }
        else if (_data.MiniEvent1Total < long.MaxValue)
        {
            _data.MiniEvent1Total++;
        }

        _data.SessionMiniEvents++;
        _dirty = true;
    }

    public bool HasChristmasHat(int hat) => _data.ChristmasHats.Exists(record => record.Hat == hat);

    public int ChristmasHatCount
    {
        get
        {
            int count = 0;

            for (int hat = 0; hat < MiniEventBonusEffect.HatNames.Length; hat++)
            {
                if (HasChristmasHat(hat))
                {
                    count++;
                }
            }

            return count;
        }
    }

    public bool MarkEventCompleted(long eventId)
    {
        if (eventId <= 0 || _data.CompletedEventIds.Contains(eventId))
        {
            return false;
        }

        _data.CompletedEventIds.Add(eventId);
        SaveToDisk();
        return true;
    }

    public bool HasTrophy(long eventId) => _data.Trophies.Exists(record => record.EventId == eventId);

    public bool AddTrophy(long eventId, string eventName)
    {
        if (eventId <= 0 || HasTrophy(eventId))
        {
            return false;
        }

        DateTime utc = DateTime.UtcNow;

        _data.Trophies.Add(new TrophyRecord
        {
            EventId = eventId,
            EventName = eventName ?? "",
            ObtainedUtc = utc.ToString("o", CultureInfo.InvariantCulture),
            Date = ToBrasilia(utc).ToString("dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture),
        });

        SaveToDisk();
        return true;
    }

    public List<TrophyInfo> GetTrophies()
    {
        var list = new List<TrophyInfo>();

        foreach (var record in _data.Trophies)
        {
            list.Add(new TrophyInfo(record.EventId, record.EventName, record.Date));
        }

        return list;
    }

    public string ChristmasHatDate(int hat)
    {
        DateTime first = DateTime.MaxValue;
        string firstText = null;

        foreach (var record in _data.ChristmasHats)
        {
            if (record.Hat != hat)
            {
                continue;
            }

            if (firstText == null)
            {
                firstText = record.Date;
            }

            if (DateTime.TryParse(record.ObtainedUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc) && utc < first)
            {
                first = utc;
                firstText = record.Date;
            }
        }

        return firstText;
    }

    public void CountChristmasBox()
    {
        if (_data.ChristmasBoxesSinceHat < int.MaxValue)
        {
            _data.ChristmasBoxesSinceHat++;
        }

        _dirty = true;
    }

    public bool ChristmasHatAllowed => _data.ChristmasBoxesSinceHat >= ChristmasHatMinGap;

    public bool AddChristmasHat(int hat, DateTime obtainedUtc)
    {
        if (hat < 0 || hat >= MiniEventBonusEffect.HatNames.Length || HasChristmasHat(hat))
        {
            return false;
        }

        obtainedUtc = obtainedUtc.ToUniversalTime();
        _data.ChristmasBoxesSinceHat = 0;

        _data.ChristmasHats.Add(new HatRecord
        {
            Hat = hat,
            ObtainedUtc = obtainedUtc.ToString("o", CultureInfo.InvariantCulture),
            Date = ToBrasilia(obtainedUtc).ToString("dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture),
        });

        SaveToDisk();
        return true;
    }

    public int RemoveInvalidChristmasHats(Func<DateTime, bool?> isInsideEvent)
    {
        if (isInsideEvent == null || _data.ChristmasHats.Count == 0)
        {
            return 0;
        }

        int removed = _data.ChristmasHats.RemoveAll(record =>
        {
            if (!DateTime.TryParse(record.ObtainedUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
            {
                return true;
            }

            return isInsideEvent(utc) == false;
        });

        if (removed > 0)
        {
            SaveToDisk();
        }

        return removed;
    }

    public void AddEarned(long points)
    {
        if (points <= 0)
        {
            return;
        }

        _data.TotalEarned = _data.TotalEarned > long.MaxValue - points ? long.MaxValue : _data.TotalEarned + points;
        _dirty = true;
    }

    public void Show()
    {
        Visible = true;
        _tab = Tab.Session;
        _scroll = 0f;
        _draggingScrollbar = false;
        _draggingContent = false;
        _tap.Reset();
        _previousMouseState = Mouse.GetState();
        _previousKeyboardState = Keyboard.GetState();
        Layout();
    }

    public void Hide()
    {
        Visible = false;
        _scroll = 0f;
        _draggingScrollbar = false;
        _draggingContent = false;
        _tap.Reset();

        if (_dirty)
        {
            SaveToDisk();
        }
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        Layout();
    }

    private int C(float value) => (int)Math.Round(value * _c);

    private int HeaderHeight => C(130);

    private int ContentTop => C(140);

    private static string FormatNumber(long value)
    {
        return value.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');
    }

    private static string FormatTime(double seconds)
    {
        long total = (long)Math.Max(0, seconds);

        long years = total / 31536000;
        total %= 31536000;
        long months = total / 2592000;
        total %= 2592000;
        long weeks = total / 604800;
        total %= 604800;
        long days = total / 86400;
        total %= 86400;
        long hours = total / 3600;
        total %= 3600;
        long minutes = total / 60;
        long secs = total % 60;

        var parts = new (long Value, string Text)[]
        {
            (years, years == 1 ? "1 ano" : $"{years} anos"),
            (months, months == 1 ? "1 mês" : $"{months} meses"),
            (weeks, $"{weeks}sem"),
            (days, $"{days}d"),
            (hours, $"{hours}h"),
            (minutes, $"{minutes}min"),
            (secs, $"{secs}s"),
        };

        int first = 0;

        while (first < parts.Length - 1 && parts[first].Value == 0)
        {
            first++;
        }

        int last = Math.Min(parts.Length - 1, first + 2);

        while (last > first && parts[last].Value == 0)
        {
            last--;
        }

        var result = new System.Text.StringBuilder();

        for (int i = first; i <= last; i++)
        {
            if (result.Length > 0)
            {
                result.Append(' ');
            }

            result.Append(parts[i].Text);
        }

        return result.ToString();
    }

    private static string FormatDays(int days)
    {
        return days == 1 ? "1 dia" : $"{days} dias";
    }

    private void SwitchTab(Tab tab)
    {
        if (_tab == tab)
        {
            return;
        }

        _tab = tab;
        _scroll = 0f;
        _draggingScrollbar = false;
        _draggingContent = false;
        Layout();
    }

    private const long SectionsRefreshMs = 100;
    private List<Section> _cachedSections;
    private Tab _cachedSectionsTab;
    private long _cachedSectionsAtMs;

    private List<Section> BuildSections()
    {
        long now = Environment.TickCount64;

        if (_cachedSections != null && _cachedSectionsTab == _tab && now - _cachedSectionsAtMs < SectionsRefreshMs)
        {
            return _cachedSections;
        }

        _cachedSections = _tab == Tab.Session ? BuildSessionSections() : BuildTotalSections();
        _cachedSectionsTab = _tab;
        _cachedSectionsAtMs = now;
        return _cachedSections;
    }

    private bool HasBoughtUpgrade(int owned) => _data.UpgradesPurchasedTotal > 0 || owned > 0;

    private bool HasClicked() => _data.TotalClicks > 0 || _data.SessionClicks > 0;

    private List<Section> BuildSessionSections()
    {
        long score = ScoreProvider?.Invoke() ?? 0;
        int unlocked = UnlockedAchievementsProvider?.Invoke() ?? 0;
        int total = TotalAchievementsProvider?.Invoke() ?? 0;
        int upgrades = UpgradesPurchasedProvider?.Invoke() ?? 0;

        var current = new Section { Title = "Sessão Atual" };
        current.Rows.Add(new("Pontuação Atual", FormatNumber(score)));
        current.Rows.Add(new("Pontuação Máxima", FormatNumber(Math.Max(_data.SessionMaxScore, score))));
        if (HasBoughtUpgrade(upgrades))
        {
            current.Rows.Add(new("Upgrades Comprados", FormatNumber(upgrades)));
        }

        if (_data.WorkersHiredTotal > 0)
        {
            current.Rows.Add(new("Trabalhadores Contratados", FormatNumber(_data.SessionWorkersHired)));
        }

        current.Rows.Add(new("Conquistas Desbloqueadas", $"{unlocked}/{total}"));
        current.Rows.Add(new("Eventos Participados", FormatNumber(_data.SessionEventsParticipated)));
        if (HasClicked())
        {
            current.Rows.Add(new("Cliques na Sessão", FormatNumber(_data.SessionClicks)));
        }
        current.Rows.Add(new("Tempo de Sessão", FormatTime(_data.SessionSeconds)));

        if (_data.ConsoleUnlocked)
        {
            current.Rows.Add(new("Comandos Usados", FormatNumber(_data.SessionCommands)));
        }

        var sections = new List<Section> { current };

        if (_data.SessionMiniEvents > 0)
        {
            var miniEvents = new Section { Title = "Mini Eventos" };
            long sessionRare = Math.Min(_data.SessionMiniEventsRare, _data.SessionMiniEvents);
            miniEvents.Rows.Add(new("Mini Eventos Sessão", FormatNumber(_data.SessionMiniEvents - sessionRare)));
            miniEvents.Rows.Add(new("Mini Eventos Raros Sessão", FormatNumber(sessionRare)));
            miniEvents.Rows.Add(new("Mini Eventos Totais Sessão", FormatNumber(_data.SessionMiniEvents)));
            sections.Add(miniEvents);
        }

        return sections;
    }

    private List<Section> BuildTotalSections()
    {
        long score = ScoreProvider?.Invoke() ?? 0;
        long maxScore = Math.Max(_data.MaxScore, score);

        var points = new Section { Title = "Pontuação" };
        points.Rows.Add(new("Pontuação Máxima", FormatNumber(maxScore)));
        points.Rows.Add(new("Pontuação Total", FormatNumber(_data.TotalEarned)));

        var progress = new Section { Title = "Progresso Geral" };
        if (HasClicked())
        {
            progress.Rows.Add(new("Cliques Totais", FormatNumber(_data.TotalClicks)));
        }

        progress.Rows.Add(new("Tempo de Jogo", FormatTime(_data.PlayTimeSeconds)));

        if (HasBoughtUpgrade(UpgradesPurchasedProvider?.Invoke() ?? 0))
        {
            progress.Rows.Add(new("Upgrades Comprados no Total", FormatNumber(_data.UpgradesPurchasedTotal)));
        }

        if (_data.WorkersHiredTotal > 0)
        {
            progress.Rows.Add(new("Trabalhadores Contratados no Total", FormatNumber(_data.WorkersHiredTotal)));
        }

        if (_data.ConsoleUnlocked)
        {
            progress.Rows.Add(new("Comandos Usados", FormatNumber(_data.CommandsUsed)));
        }

        progress.Rows.Add(new("Eventos Participados", FormatNumber(_data.EventsParticipated)));
        progress.Rows.Add(new("Versões Jogadas", FormatNumber(GenericClickerGame.Data.Save.PlayedVersionsCount())));
        progress.Rows.Add(new("Primeira Entrada", string.IsNullOrEmpty(_data.FirstJoinDate) ? "Não disponível" : _data.FirstJoinDate));
        progress.Rows.Add(new("Sequência Atual", FormatDays(CurrentStreakProvider?.Invoke() ?? _data.CurrentStreak)));
        progress.Rows.Add(new("Maior Sequência", FormatDays(MaxStreakProvider?.Invoke() ?? _data.MaxStreak)));

        var sections = new List<Section> { points, progress };

        long miniEventsTotal = _data.MiniEvent1Total + _data.MiniEvent2Total + _data.MiniEvent3Total;

        if (miniEventsTotal > 0)
        {
            var miniEvents = new Section { Title = "Mini Eventos" };
            miniEvents.Rows.Add(new("Mini Eventos", FormatNumber(_data.MiniEvent1Total + _data.MiniEvent2Total)));
            miniEvents.Rows.Add(new("Mini Eventos Raros", FormatNumber(_data.MiniEvent3Total)));
            miniEvents.Rows.Add(new("Mini Eventos Totais", FormatNumber(miniEventsTotal)));
            sections.Add(miniEvents);
        }

        return sections;
    }

    private void Layout()
    {
        _c = Math.Clamp(Math.Min(_width / ChromeBaseWidth, _height / ChromeBaseHeight * TouchBoost), ChromeMin, ChromeMax);

        _closeButtonRect = CloseButtonLayout.Right(_width, _height);

        int tabWidth = Math.Max(1, Math.Min(C(150), (_width - 20 - C(15)) / 2));
        int tabHeight = Math.Max(20, C(40));
        int tabSpacing = Math.Max(2, Math.Min(C(15), _width / 30));
        int tabsTotal = 2 * tabWidth + tabSpacing;
        int tabsStart = _width / 2 - tabsTotal / 2;
        for (int i = 0; i < _tabRects.Length; i++)
        {
            _tabRects[i] = new Rectangle(tabsStart + i * (tabWidth + tabSpacing), C(75), tabWidth, tabHeight);
        }

        var sections = BuildSections();
        int rowStep = C(50) + C(12);
        int sectionStep = C(45) + C(10);

        int total = ContentTop;
        for (int i = 0; i < sections.Count; i++)
        {
            if (i > 0)
            {
                total += C(35);
            }

            total += sectionStep + sections[i].Rows.Count * rowStep;
        }

        total += C(20);

        _maxScroll = Math.Max(0, total - _height);
        _scroll = Math.Clamp(_scroll, 0f, _maxScroll);
    }

    private bool GetScrollbar(out Rectangle track, out Rectangle thumb)
    {
        int w = OperatingSystem.IsAndroid() ? Math.Max(18, C(26)) : Math.Max(6, C(12));
        int top = HeaderHeight;
        int h = Math.Max(1, _height - 2 * top);

        track = new Rectangle(_width - w - Math.Max(5, SafeArea.Right), top, w, h);
        thumb = Rectangle.Empty;

        if (_maxScroll <= 0)
        {
            return false;
        }

        float visibleRatio = _height / (float)(_maxScroll + _height);
        int thumbHeight = Math.Min(h, Math.Max(C(30), (int)(visibleRatio * h)));
        float scrollRatio = _scroll / _maxScroll;
        int thumbY = top + (int)(scrollRatio * (h - thumbHeight));

        thumb = new Rectangle(track.X, thumbY, w, thumbHeight);
        return true;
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
        HandleMouse(mouseState);

        _scroll = Math.Clamp(_scroll, 0f, _maxScroll);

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

        if (JustPressed(Keys.Tab))
        {
            SwitchTab(_tab == Tab.Session ? Tab.Total : Tab.Session);
            return;
        }

        float step = 8f * _c;

        if (keyboardState.IsKeyDown(Keys.Up))
        {
            _scroll -= step;
        }

        if (keyboardState.IsKeyDown(Keys.Down))
        {
            _scroll += step;
        }

        if (JustPressed(Keys.PageUp))
        {
            _scroll -= _height / 2f;
        }
        else if (JustPressed(Keys.PageDown))
        {
            _scroll += _height / 2f;
        }
        else if (JustPressed(Keys.Home))
        {
            _scroll = 0f;
        }
        else if (JustPressed(Keys.End))
        {
            _scroll = _maxScroll;
        }
    }

    private void HandleMouse(MouseState mouseState)
    {
        var mousePos = new Point(mouseState.X, mouseState.Y);

        int wheelDelta = mouseState.ScrollWheelValue - _previousMouseState.ScrollWheelValue;
        if (wheelDelta != 0)
        {
            _scroll -= wheelDelta / 120f * 60f * _c;
        }

        bool justClicked = mouseState.LeftButton == ButtonState.Pressed
            && _previousMouseState.LeftButton == ButtonState.Released;

        bool pressed = mouseState.LeftButton == ButtonState.Pressed;
        bool justReleased = mouseState.LeftButton == ButtonState.Released
            && _previousMouseState.LeftButton == ButtonState.Pressed;

        int TargetAt(Point point)
        {
            if (_closeButtonRect.Contains(point))
            {
                return 0;
            }

            for (int i = 0; i < _tabRects.Length; i++)
            {
                if (_tabRects[i].Contains(point))
                {
                    return i + 1;
                }
            }

            return -1;
        }

        int hit = _tap.Update(pressed, justClicked, justReleased, mousePos, TargetAt);

        if (hit == 0)
        {
            Hide();
            return;
        }

        if (hit > 0)
        {
            SwitchTab((Tab)(hit - 1));
            return;
        }

        if (justClicked)
        {
            if (TargetAt(mousePos) >= 0)
            {
                return;
            }

            if (OperatingSystem.IsAndroid() && GetScrollbar(out _, out Rectangle thumb) && thumb.Contains(mousePos))
            {
                _draggingScrollbar = true;
                _dragOffset = mousePos.Y - thumb.Y;
            }
            else if (OperatingSystem.IsAndroid())
            {
                _draggingContent = true;
                _contentDragStartY = mousePos.Y;
                _contentDragStartScroll = _scroll;
            }
        }

        if (_draggingContent && mouseState.LeftButton == ButtonState.Pressed)
        {
            _scroll = Math.Clamp(_contentDragStartScroll - (mousePos.Y - _contentDragStartY), 0f, _maxScroll);
        }

        if (mouseState.LeftButton == ButtonState.Released)
        {
            _draggingScrollbar = false;
            _draggingContent = false;
        }

        if (_draggingScrollbar && GetScrollbar(out Rectangle track, out Rectangle currentThumb))
        {
            int range = track.Height - currentThumb.Height;
            if (range > 0)
            {
                int newThumbY = Math.Clamp(mousePos.Y - _dragOffset, track.Y, track.Y + range);
                _scroll = (newThumbY - track.Y) / (float)range * _maxScroll;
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

    private void Animate(string key, bool hovered, out float shadow, out float scale)
    {
        _rowShadow.TryGetValue(key, out shadow);
        shadow = hovered ? Math.Min(MaxShadowAlpha, shadow + 6f) : Math.Max(0f, shadow - 6f);
        _rowShadow[key] = shadow;

        if (!_rowScale.TryGetValue(key, out scale))
        {
            scale = 1f;
        }

        float target = hovered ? 1.03f : 1f;
        scale += (target - scale) * 0.2f;

        if (Math.Abs(scale - target) < 0.001f)
        {
            scale = target;
        }

        _rowScale[key] = scale;
    }

    private float DrawSectionTitle(SpriteBatch sb, string title, int x, float y, int width)
    {
        int height = C(45);
        var rect = new Rectangle(x, (int)MathF.Round(y), width, height);

        if (rect.Bottom >= 0 && rect.Top <= _height)
        {
            DrawRoundedRectWithBorder(sb, rect, SectionColor, BorderColor, C(20), Math.Max(1, C(2)));

            float scale = SectionBaseScale * _c;
            DrawCenteredText(sb, title, rect.Center.X, rect.Center.Y - _font.LineSpacing * scale / 2f, TextColor, scale);
        }

        return y + height + C(10);
    }

    private float DrawRow(SpriteBatch sb, string label, string value, int x, float y, int width, Point mouse)
    {
        int height = C(50);
        var rect = new Rectangle(x, (int)MathF.Round(y), width, height);

        if (rect.Bottom < 0 || rect.Top > _height)
        {
            return y + height + C(12);
        }

        bool hovered = mouse.Y >= HeaderHeight && rect.Contains(mouse);
        Animate(label, hovered, out float shadow, out float scale);

        int sw = (int)(rect.Width * scale);
        int sh = (int)(rect.Height * scale);
        var scaled = new Rectangle(rect.Center.X - sw / 2, rect.Center.Y - sh / 2, sw, sh);
        int radius = (int)(C(20) * scale);

        if (shadow > 0f)
        {
            int pad = Math.Max(1, C(3));
            var shadowRect = new Rectangle(scaled.X - pad, scaled.Y - pad, scaled.Width + pad * 2, scaled.Height + pad * 2);
            ShapeRenderer.DrawRoundedRectangle(sb, shadowRect, new Color(0, 0, 0, (int)shadow), radius);
        }

        float blend = shadow / MaxShadowAlpha;
        var fill = new Color((int)(255 - blend * 10), (int)(255 - blend * 10), (int)(255 - blend * 5));
        DrawRoundedRectWithBorder(sb, scaled, fill, BorderColor, radius, Math.Max(1, C(2)));

        float textScale = RowBaseScale * _c * scale;
        float textY = scaled.Center.Y - _font.LineSpacing * textScale / 2f;
        float inset = C(18) * scale;

        DrawText(sb, label, new Vector2(scaled.X + inset, textY), TextColor, textScale);

        float valueScale = ValueBaseScale * _c * scale;
        float valueWidth = _font.MeasureString(value).X * valueScale;
        float valueY = scaled.Center.Y - _font.LineSpacing * valueScale / 2f;
        DrawBoldText(sb, value, new Vector2(scaled.Right - inset - valueWidth, valueY), TextColor, valueScale);

        return y + height + C(12);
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

        int margin = Math.Max(C(60), Math.Max(SafeArea.Left, SafeArea.Right));
        int contentWidth = Math.Max(1, _width - margin * 2);
        var mouse = new Point(mouseState.X, mouseState.Y);

        float y = ContentTop - _scroll;
        var sections = BuildSections();

        for (int i = 0; i < sections.Count; i++)
        {
            if (i > 0)
            {
                y += C(35);
            }

            y = DrawSectionTitle(sb, sections[i].Title, margin, y, contentWidth);

            foreach (var row in sections[i].Rows)
            {
                y = DrawRow(sb, row.Key, row.Value, margin, y, contentWidth, mouse);
            }
        }

        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, HeaderHeight), BgColor);

        float titleScale = TitleBaseScale * CloseButtonLayout.Scale(_width, _height);
        DrawCenteredText(sb, "Estatísticas", _width / 2f, CloseButtonLayout.HeaderCenterY(_width, _height) - _font.LineSpacing * titleScale / 2f, TextColor, titleScale);

        DrawTabs(sb);
        DrawScrollbar(sb);
        DrawCloseButton(sb);
    }

    private void DrawTabs(SpriteBatch sb)
    {
        string[] labels = { "Sessão", "Ao Todo" };
        float scale = RowBaseScale * _c;

        for (int i = 0; i < _tabRects.Length; i++)
        {
            bool active = (int)_tab == i;
            var rect = _tabRects[i];

            DrawRoundedRectWithBorder(sb, rect, active ? TabBlue : Color.White, TabBlue, C(22), Math.Max(1, C(2)));

            Color textColor = active ? Color.White : TabBlue;
            DrawCenteredText(sb, labels[i], rect.Center.X, rect.Center.Y - _font.LineSpacing * scale / 2f, textColor, scale);
        }
    }

    private void DrawScrollbar(SpriteBatch sb)
    {
        if (!GetScrollbar(out Rectangle track, out Rectangle thumb))
        {
            return;
        }

        int radius = track.Width / 2;
        ShapeRenderer.DrawRoundedRectangle(sb, track, new Color(200, 200, 200, 150), radius);
        DrawRoundedRectWithBorder(sb, thumb, new Color(100, 100, 100, 200), new Color(70, 70, 70), radius, 1);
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