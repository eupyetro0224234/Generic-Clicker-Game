using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;
using GenericClickerGame.Menus;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame;

public enum PopupStyle
{
    Achievement,
    Notice,
    Item,
    EventCompleted,
}

public class Achievement
{
    public string Id { get; }
    public string Name { get; }
    private readonly string _description;

    public Func<string> DescriptionProvider { get; set; }

    public string Description => DescriptionProvider?.Invoke() ?? _description;

    public long Threshold { get; }
    public Color ProgressColor { get; }
    public Func<long> ProgressProvider { get; set; }
    public int Number { get; set; }
    public long BaseScore { get; set; }

    public bool Unlocked { get; set; }
    public string UnlockDate { get; set; }
    public bool ViaConsole { get; set; }
    public bool Redeemed { get; set; }
    public long UnlockOrder { get; set; }

    public bool HasProgress => ProgressProvider != null && Threshold > 0;

    public string PopupHeader { get; set; }

    public float PopupHold { get; set; }

    public PopupStyle Style { get; set; } = PopupStyle.Achievement;

    public bool PopupSound { get; set; }

    public bool PopupGlow { get; set; }

    public bool GlowPending { get; set; }

    public long GlowStartMs { get; set; }

    public static string UselessDeterminationText()
    {
        return RawTouch.MouseActive
            ? "Tente clicar com o mouse sem nenhum controle do mouse ativado"
            : "Tente clicar com 2 ou mais dedos sem o multitoque ativado";
    }

    public Achievement(string id, string name, string description, long threshold = -1, Color? progressColor = null)
    {
        Id = id;
        Name = name;
        _description = description;
        Threshold = threshold;
        ProgressColor = progressColor ?? new Color(52, 152, 219);
    }
}

public class Achievements
{
    private const int BaseCardWidth = 220;
    private const int BaseCardHeight = 250;
    private const int BaseCardSpacingX = 20;
    private const int BaseCardSpacingY = 30;
    private const int BaseCardRadius = 20;
    private const float ChromeBaseHeight = 866f;
    private const float ChromeMin = 0.35f;
    private const float ChromeMax = 3f;

    private const float MinUiScale = 0.35f;
    private static readonly float MaxUiScale = OperatingSystem.IsAndroid() ? 4f : 1.6f;
    private static readonly float ChromeTouchBoost = OperatingSystem.IsAndroid() ? 1.15f : 1f;

    private int _columns = 5;
    private int _pageSize = 10;

    private float _c = 1f;
    private int GridTop = 150;
    private int _gridOffsetY;
    private int BottomReserved = 90;
    private int FilterTop = 85;
    private int FilterButtonWidth = 130;
    private int FilterButtonHeight = 40;
    private int FilterSpacing = 15;
    private int PageButtonSize = 40;

    private float TitleScale = 0.60f;
    private const float NameScale = 0.34f;
    private const float DescScale = 0.27f;
    private const float DateScale = 0.22f;
    private float FilterScale = 0.25f;
    private const float QuestionScale = 0.46f;
    private float PageTextScale = 0.24f;

    private const float PopupSpeed = 4.8f;
    private const float PopupTotalSeconds = 4.3f;
    private const float PopupHoldSeconds = PopupTotalSeconds - 2f / PopupSpeed;
    private const float PopupHeaderSeconds = 1.5f;
    private const float PopupSwapFadeSeconds = 0.15f;

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextColor = new(47, 24, 63);
    private static readonly Color UnlockedBorder = new(45, 160, 90);
    private static readonly Color LockedBorder = new(160, 160, 160);
    private static readonly Color FilterBlue = new(52, 152, 219);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);
    private static readonly Color LockedCardBg = new(240, 240, 240);

    private enum Filter { All, Unlocked, Locked }

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;
    private readonly Func<bool> _showLockedDescriptions;

    public SoundEffect UnlockSound { get; set; }
    public SoundEffect ItemSound { get; set; }
    public Func<float> VolumeProvider { get; set; }

    public Func<long> StreakProvider { get; set; }
    private readonly string _savePath;

    private int _width;
    private int _height;

    private float _s = 1f;
    private int _cardWidth = BaseCardWidth;
    private int _cardHeight = BaseCardHeight;
    private int _cardSpacingX = BaseCardSpacingX;
    private int _cardSpacingY = BaseCardSpacingY;
    private int _cardRadius = BaseCardRadius;

    private readonly List<Achievement> _achievements = new();

    private long _score;

    public bool Visible { get; private set; }
    private Filter _filter = Filter.All;
    private int _page;
    private Rectangle _closeButtonRect;
    private readonly TapTracker _tap = new();
    private readonly Rectangle[] _filterRects = new Rectangle[3];
    private bool _filtersUnlockedShown = true;
    private Rectangle _prevRect;
    private Rectangle _nextRect;
    private bool _hasNavigation;
    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;
    private bool _swipeTracking;
    private bool _swipeMoved;
    private Point _swipeStart;
    private Point _swipeLast;
    private long _unlockCounter;
    private long _consoleBonus;

    private const string VerifiedHeaderText = "Conquista Concluída";
    private const string RedemptionId = "redencao";
    private static readonly Color GlowColor = new(255, 196, 40);
    private const float CardGlowSeconds = 3f;
    private const int SwipeThreshold = 55;

    private readonly Queue<Achievement> _popupQueue = new();

    private readonly Queue<Achievement> _noticeQueue = new();
    private Achievement _popupCurrent;
    private int _popupState;
    private bool _popupDismissed;
    private Rectangle _popupBounds;
    private float _popupProgress;
    private float _popupTimer;

    private class SaveFile
    {
        public Dictionary<string, string> Unlocked { get; set; } = new();
        public Dictionary<string, long> BaseScores { get; set; } = new();
        public List<string> ConsoleUnlocked { get; set; } = new();
        public Dictionary<string, long> UnlockOrders { get; set; } = new();
        public List<string> Redeemed { get; set; } = new();
        public long ConsoleBonus { get; set; }
    }

    public IReadOnlyList<Achievement> All => _achievements;

    public static void WarmUpSerialization()
    {
        try
        {
            var data = new SaveFile();
            data.Unlocked["warmup"] = "2026-01-01 00:00:00";
            data.UnlockOrders["warmup"] = 1;
            data.BaseScores["warmup"] = 1;
            data.ConsoleUnlocked.Add("warmup");
            string json = JsonSerializer.Serialize(data);
            JsonSerializer.Deserialize<SaveFile>(json);
            JsonSerializer.Serialize(new Dictionary<string, string> { ["warmup"] = json });
        }
        catch
        {
        }
    }

    public void WarmUpSound()
    {
        WarmUp(UnlockSound);
        WarmUp(ItemSound);
    }

    private static void WarmUp(SoundEffect sound)
    {
        if (sound == null)
        {
            return;
        }

        try
        {
            using var instance = sound.CreateInstance();
            instance.Volume = 0f;
            instance.Play();
            instance.Stop();
        }
        catch
        {
        }
    }

    public Achievements(SpriteFont font, int width, int height, Func<bool> showLockedDescriptions = null, Texture2D closeIconTexture = null)
    {
        _font = font;
        _width = width;
        _height = height;
        _showLockedDescriptions = showLockedDescriptions;
        _closeIconTexture = closeIconTexture;

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string folder = Path.Combine(appData, "genericclickergame");
        Directory.CreateDirectory(folder);
        _savePath = Path.Combine(folder, "achievements.json");

        RegisterAll();
        Load();
        RepositionFixedElements();
    }

    private const string PerfectionId = "perfeicao_15";

    private void RegisterAll()
    {
        Func<long> points = () => _score;
        Func<long> streak = () => StreakProvider?.Invoke() ?? 0;
        var orange = new Color(210, 100, 50);
        var amber = new Color(255, 160, 50);

        _achievements.AddRange(new[]
        {
            new Achievement("first_click", "Primeiro ponto", "Dê seu primeiro clique", 1) { ProgressProvider = points },
            new Achievement("hundred_points", "100 Pontos", "Chegue a cem pontos", 100) { ProgressProvider = points },
            new Achievement("thousand_points", "1.000 Pontos", "Chegue a mil pontos", 1000) { ProgressProvider = points },
            new Achievement("million_points", "1.000.000 Pontos", "Chegue a um milhão de pontos", 1000000) { ProgressProvider = points },
            new Achievement("billion_points", "1.000.000.000 Pontos", "Chegue a um bilhão de pontos (parabéns)", 1000000000) { ProgressProvider = points },

            new Achievement("console", "Ativar Console", "Você descobriu o console secreto!"),
            new Achievement("mini_event_1", "Mini Evento: Primeiro Clique", "Clique pela primeira vez no mini evento", 1, orange),
            new Achievement("mini_event_10", "Mini Evento: 10 Cliques", "Clique 10 vezes no mini evento", 10, orange),
            new Achievement("mini_event_100", "Mini Evento: 100 Cliques", "Clique 100 vezes no mini evento", 100, orange),
            new Achievement("manual_phase", "Antes da automação, vem a fase manual", "Compre o upgrade Click ao Segurar"),
            new Achievement("automatico", "Finalmente a fase da automação", "Compre o upgrade de auto click"),
            new Achievement("triple_unlock", "Desbloqueio Triplo", "Desbloqueie 3 conquistas em 5 segundos"),
            new Achievement("tudo_ativo", "Tudo Ativo", "Compre todos os upgrades disponíveis"),
            new Achievement("sem_controles", "Determinação Inútil", OperatingSystem.IsAndroid()
                ? "Tente clicar com 2 ou mais dedos sem o multitoque ativado"
                : "Tente clicar sem nenhum controle ativado")
            {
                DescriptionProvider = OperatingSystem.IsAndroid() ? Achievement.UselessDeterminationText : null,
            },
            new Achievement("streak_3", "Três dias seguidos", "Acesse o jogo por 3 dias consecutivos", 3, amber) { ProgressProvider = streak },
            new Achievement("streak_10", "Dez dias seguidos", "Acesse o jogo por 10 dias consecutivos", 10, amber) { ProgressProvider = streak },
            new Achievement("streak_30", "Um mês de dedicação", "Acesse o jogo por 30 dias consecutivos", 30, amber) { ProgressProvider = streak },
            new Achievement("streak_100", "Cem dias invicto", "Acesse o jogo por 100 dias consecutivos", 100, amber) { ProgressProvider = streak },
            new Achievement("perfeicao_15", "Perfeição 1.5", "Complete todas as conquistas"),
            new Achievement(UpgradeCatalog.WorkerHighLuckAchievement, "Sorte", $"Sorteie uma recompensa de {UpgradeCatalog.WorkerHighRewardThreshold:N0} pontos ou mais em um trabalhador"),
            new Achievement(UpgradeCatalog.WorkerLowLuckAchievement, "Sorte", $"Sorteie uma recompensa abaixo de {UpgradeCatalog.WorkerLowRewardExclusive:N0} pontos em um trabalhador"),
            new Achievement("primeiros_de_muitos", "Primeiros de muitos", "Compre seu primeiro upgrade"),
            new Achievement(RedemptionId, "Redenção", "Conclua de verdade uma conquista que você ganhou pelo console"),
        });

        for (int i = 0; i < _achievements.Count; i++)
        {
            _achievements[i].Number = i + 1;
        }
    }

    private int C(float value) => (int)Math.Round(value * _c);

    private void ApplyChromeScale()
    {
        float filterWidthFit = (_width - 20f) / 420f;
        float heightFit = (_height - 8f) / ChromeBaseHeight * ChromeTouchBoost;
        _c = Math.Clamp(Math.Min(filterWidthFit, heightFit), ChromeMin, ChromeMax);

        BottomReserved = Math.Max(35, C(90));
        FilterTop = Math.Max(28, C(85));
        FilterSpacing = Math.Max(2, Math.Min(C(15), _width / 30));
        int maxFilterWidth = Math.Max(1, (_width - 20 - 2 * FilterSpacing) / 3);
        FilterButtonWidth = Math.Max(1, Math.Min(C(130), maxFilterWidth));
        FilterButtonHeight = OperatingSystem.IsAndroid() ? Math.Max(44, C(52)) : Math.Max(20, C(40));
        GridTop = Math.Max(C(150), FilterTop + FilterButtonHeight + C(15));
        PageButtonSize = OperatingSystem.IsAndroid() ? Math.Max(52, C(58)) : Math.Max(24, C(40));

        TitleScale = 0.60f * CloseButtonLayout.Scale(_width, _height);
        FilterScale = 0.25f * _c;
        PageTextScale = 0.24f * _c * (OperatingSystem.IsAndroid() ? 1.25f : 1f);
    }

    private void RepositionFixedElements()
    {
        ApplyChromeScale();

        _columns = _width >= 1150 ? 5 : _width >= 900 ? 4 : _width >= 650 ? 3 : _width >= 360 ? 2 : 1;
        if (OperatingSystem.IsAndroid())
            _columns = Math.Min(_columns, 4);
        _cardSpacingX = Math.Max(2, (int)(BaseCardSpacingX * _c));
        _cardSpacingY = Math.Max(2, (int)(BaseCardSpacingY * _c));

        float sideMargin = OperatingSystem.IsAndroid() ? C(60) : C(20);
        float availableWidth = Math.Max(1f, _width - 2f * Math.Max(sideMargin, Math.Max(SafeArea.Left, SafeArea.Right)));
        float scaleByWidth = availableWidth / (_columns * BaseCardWidth + (_columns - 1) * BaseCardSpacingX);
        float availableHeight = Math.Max(1f, _height - GridTop - BottomReserved);
        int targetRows = OperatingSystem.IsAndroid() ? 1 : (_columns >= 4 ? 2 : 3);
        float scaleByHeight = availableHeight / (targetRows * BaseCardHeight + (targetRows - 1) * BaseCardSpacingY);
        _s = Math.Clamp(Math.Min(scaleByWidth, scaleByHeight), MinUiScale, MaxUiScale);

        _cardWidth = Math.Max(1, (int)(BaseCardWidth * _s));
        _cardHeight = Math.Max(1, (int)(BaseCardHeight * _s));
        _cardSpacingX = Math.Max(2, (int)(BaseCardSpacingX * _s));
        _cardSpacingY = Math.Max(2, (int)(BaseCardSpacingY * _s));
        _cardRadius = Math.Max(2, (int)(BaseCardRadius * _s));

        int availableRows = OperatingSystem.IsAndroid()
            ? 1
            : Math.Max(1, (int)((availableHeight + _cardSpacingY) / (_cardHeight + _cardSpacingY)));
        _gridOffsetY = OperatingSystem.IsAndroid() ? Math.Max(0, (int)((availableHeight - _cardHeight) / 2f)) : 0;
        _pageSize = Math.Max(1, _columns * availableRows);

        _closeButtonRect = CloseButtonLayout.Right(_width, _height);

        UpdateFilterRects();

        int navY = _height - C(70);
        _prevRect = new Rectangle(_width / 2 - C(80), navY, PageButtonSize, PageButtonSize);
        _nextRect = new Rectangle(_width / 2 + C(40), navY, PageButtonSize, PageButtonSize);
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        RepositionFixedElements();
    }

    private void Load()
    {
        try
        {
            string json = GenericClickerGame.Data.Save.LoadSection("achievements", _savePath);

            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<SaveFile>(json);
            if (loaded?.Unlocked == null)
            {
                return;
            }

            _consoleBonus = Math.Max(0, loaded.ConsoleBonus);

            foreach (var ach in _achievements)
            {
                if (loaded.Unlocked.TryGetValue(ach.Id, out var date))
                {
                    ach.Unlocked = true;
                    ach.UnlockDate = date;
                    ach.ViaConsole = loaded.ConsoleUnlocked != null && loaded.ConsoleUnlocked.Contains(ach.Id);
                    ach.Redeemed = !ach.ViaConsole && loaded.Redeemed != null && loaded.Redeemed.Contains(ach.Id);

                    if (loaded.UnlockOrders != null && loaded.UnlockOrders.TryGetValue(ach.Id, out var order))
                    {
                        ach.UnlockOrder = order;
                        _unlockCounter = Math.Max(_unlockCounter, order);
                    }
                }

                if (loaded.BaseScores != null && loaded.BaseScores.TryGetValue(ach.Id, out var baseScore))
                {
                    ach.BaseScore = baseScore;
                }
            }
        }
        catch
        {
        }
    }

    private void SaveToDisk()
    {
        try
        {
            var data = new SaveFile { ConsoleBonus = _consoleBonus };
            foreach (var ach in _achievements)
            {
                if (ach.Unlocked)
                {
                    data.Unlocked[ach.Id] = ach.UnlockDate ?? NowBrasilia();
                    data.UnlockOrders[ach.Id] = ach.UnlockOrder;

                    if (ach.ViaConsole)
                    {
                        data.ConsoleUnlocked.Add(ach.Id);
                    }
                    else if (ach.Redeemed)
                    {
                        data.Redeemed.Add(ach.Id);
                    }
                }

                if (ach.BaseScore > 0)
                {
                    data.BaseScores[ach.Id] = ach.BaseScore;
                }
            }

            GenericClickerGame.Data.Save.SaveSection("achievements", JsonSerializer.Serialize(data));
        }
        catch
        {
        }
    }

    private static string NowBrasilia()
    {
        DateTime now;
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            now = TimeZoneInfo.ConvertTime(DateTime.UtcNow, tz);
        }
        catch
        {
            now = DateTime.Now;
        }

        return now.ToString("dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture);
    }

    public void UpdateScore(long score)
    {
        _score = score;
        ClampConsoleBonus();
    }

    private void ClampConsoleBonus()
    {
        _consoleBonus = Math.Clamp(_consoleBonus, 0, Math.Max(0, _score));
    }

    private long LegitScore => Math.Max(0, _score - _consoleBonus);

    public void NoteConsoleScore(long previousScore, long newScore)
    {
        _score = Math.Max(0, newScore);
        _consoleBonus = Math.Max(0, _consoleBonus + (newScore - previousScore));
        ClampConsoleBonus();

        if (!EvaluateScore(_score))
        {
            SaveToDisk();
        }
    }

    public void CheckClick(long scoreBefore, long scoreAfter)
    {
        EvaluateScore(scoreAfter);
    }

    private bool EvaluateScore(long scoreAfter)
    {
        _score = scoreAfter;
        ClampConsoleBonus();
        long legit = LegitScore;
        bool changed = false;

        foreach (var ach in _achievements)
        {
            if (!ach.HasProgress || ach.Id.StartsWith("mini_event_") || ach.Id.StartsWith("streak_"))
            {
                continue;
            }

            long target = ach.Threshold + ach.BaseScore;

            if (!ach.Unlocked && scoreAfter >= target)
            {
                if (legit >= target)
                {
                    Unlock(ach, save: false);
                }
                else
                {
                    UnlockUnverified(ach);
                }

                changed = true;
            }
            else if (ach.Unlocked && ach.ViaConsole && legit >= target)
            {
                Verify(ach);
                changed = true;
            }
        }

        if (changed)
        {
            SaveToDisk();
        }

        return changed;
    }

    private void UnlockUnverified(Achievement ach)
    {
        ach.Unlocked = true;
        ach.UnlockDate = NowBrasilia();
        ach.ViaConsole = true;
        ach.UnlockOrder = ++_unlockCounter;

        _popupQueue.Enqueue(new Achievement("__unverified__", "*" + ach.Name + "*", string.Empty)
        {
            PopupHeader = PopupHeaderText,
            Style = PopupStyle.Achievement,
            PopupSound = false,
        });
    }

    private void Verify(Achievement ach)
    {
        ach.ViaConsole = false;
        ach.Redeemed = true;
        ach.UnlockDate = NowBrasilia();
        ach.UnlockOrder = ++_unlockCounter;
        ach.GlowPending = true;
        ach.GlowStartMs = 0;

        _popupQueue.Enqueue(new Achievement("__verified__", ach.Name, string.Empty)
        {
            PopupHeader = VerifiedHeaderText,
            Style = PopupStyle.Achievement,
            PopupSound = true,
            PopupGlow = true,
        });

        if (ach.Id != RedemptionId)
        {
            UnlockRedemption();
        }

        if (ach.Id != PerfectionId)
        {
            CheckPerfection();
        }
    }

    private void UnlockRedemption()
    {
        var redemption = _achievements.Find(a => a.Id == RedemptionId);

        if (redemption == null)
        {
            return;
        }

        if (!redemption.Unlocked)
        {
            Unlock(redemption, save: false);
        }
        else if (redemption.ViaConsole)
        {
            Verify(redemption);
        }
    }

    public void UnlockById(string id)
    {
        var ach = _achievements.Find(a => a.Id == id);

        if (ach == null)
        {
            return;
        }

        if (!ach.Unlocked)
        {
            Unlock(ach, save: true);
        }
        else if (ach.ViaConsole)
        {
            Verify(ach);
            SaveToDisk();
        }
    }

    public bool GiveOne(int number)
    {
        var ach = _achievements.Find(a => a.Number == number);
        if (ach == null || ach.Unlocked)
        {
            return false;
        }

        ach.Unlocked = true;
        ach.UnlockDate = NowBrasilia();
        ach.ViaConsole = true;
        ach.UnlockOrder = ++_unlockCounter;
        SaveToDisk();
        return true;
    }

    private const long TripleUnlockWindowMs = 5000;
    private const int TripleUnlockCount = 3;
    private readonly Queue<long> _recentUnlockTicks = new();

    private void TrackTripleUnlock(Achievement ach)
    {
        if (ach.Id == "triple_unlock")
        {
            return;
        }

        long now = Environment.TickCount64;
        _recentUnlockTicks.Enqueue(now);

        while (_recentUnlockTicks.Count > 0 && now - _recentUnlockTicks.Peek() > TripleUnlockWindowMs)
        {
            _recentUnlockTicks.Dequeue();
        }

        if (_recentUnlockTicks.Count < TripleUnlockCount)
        {
            return;
        }

        var triple = _achievements.Find(a => a.Id == "triple_unlock");

        if (triple != null && !triple.Unlocked)
        {
            Unlock(triple, save: false);
        }
    }

    private void Unlock(Achievement ach, bool save)
    {
        ach.Unlocked = true;
        ach.UnlockDate = NowBrasilia();
        ach.ViaConsole = false;
        ach.UnlockOrder = ++_unlockCounter;
        _popupQueue.Enqueue(ach);

        if (ach.Id != PerfectionId)
        {
            CheckPerfection();
        }

        TrackTripleUnlock(ach);

        if (save)
        {
            SaveToDisk();
        }
    }

    private void CheckPerfection()
    {
        var perfection = _achievements.Find(a => a.Id == PerfectionId);

        if (perfection == null || perfection.Unlocked)
        {
            return;
        }

        foreach (var other in _achievements)
        {
            if (other.Id == "console" || other.Id == PerfectionId || other.Id == RedemptionId)
            {
                continue;
            }

            if (!other.Unlocked || other.ViaConsole)
            {
                return;
            }
        }

        Unlock(perfection, save: false);
    }

    public void ResetAll()
    {
        foreach (var ach in _achievements)
        {
            ach.Unlocked = false;
            ach.UnlockDate = null;
            ach.ViaConsole = false;
            ach.Redeemed = false;
            ach.UnlockOrder = 0;
            ach.BaseScore = 0;
            ach.GlowPending = false;
            ach.GlowStartMs = 0;
        }

        _consoleBonus = 0;

        _popupQueue.Clear();
        _popupCurrent = null;
        _popupState = 0;
        _popupProgress = 0f;
        _page = 0;

        SaveToDisk();
    }

    public void ResetOne(int number)
    {
        var ach = _achievements.Find(a => a.Number == number);
        if (ach == null)
        {
            return;
        }

        ach.Unlocked = false;
        ach.UnlockDate = null;
        ach.ViaConsole = false;
        ach.Redeemed = false;
        ach.UnlockOrder = 0;
        ach.BaseScore = ach.Id.StartsWith("mini_event_") || ach.Id.StartsWith("streak_") ? 0 : _score;

        var keep = new List<Achievement>();
        foreach (var queued in _popupQueue)
        {
            if (queued != ach)
            {
                keep.Add(queued);
            }
        }

        _popupQueue.Clear();
        foreach (var queued in keep)
        {
            _popupQueue.Enqueue(queued);
        }

        SaveToDisk();
    }

    public void Show()
    {
        Visible = true;
        _tap.Reset();
        _page = 0;
        _previousMouseState = Mouse.GetState();
        _previousKeyboardState = Keyboard.GetState();
    }

    public void Hide()
    {
        Visible = false;
        _tap.Reset();
    }

    private readonly List<SoundEffectInstance> _activeSounds = new();
    private readonly List<SoundEffectInstance> _fadingSounds = new();
    private float _soundFade = 1f;
    private const float SoundFadeSeconds = 0.2f;

    private float CurrentVolume()
    {
        try
        {
            return Math.Clamp(VolumeProvider?.Invoke() ?? 1f, 0f, 1f);
        }
        catch
        {
            return 1f;
        }
    }

    private void PlayUnlockSound()
    {
        PlaySound(UnlockSound);
    }

    private void PlayItemSound()
    {
        PlaySound(ItemSound);
    }

    private void PlaySound(SoundEffect sound)
    {
        if (sound == null)
        {
            return;
        }

        try
        {
            var instance = sound.CreateInstance();
            instance.Volume = CurrentVolume();
            instance.Play();
            _activeSounds.Add(instance);
        }
        catch
        {
        }
    }

    private void FadeOutSounds()
    {
        if (_activeSounds.Count == 0)
        {
            return;
        }

        if (_fadingSounds.Count == 0)
        {
            _soundFade = 1f;
        }

        _fadingSounds.AddRange(_activeSounds);
        _activeSounds.Clear();
    }

    private void UpdateFadingSounds(float dt)
    {
        if (_fadingSounds.Count == 0)
        {
            return;
        }

        _soundFade -= dt / SoundFadeSeconds;
        bool done = _soundFade <= 0f;
        float volume = CurrentVolume() * Math.Max(0f, _soundFade);

        for (int i = _fadingSounds.Count - 1; i >= 0; i--)
        {
            var instance = _fadingSounds[i];

            try
            {
                if (done || instance.State == SoundState.Stopped)
                {
                    instance.Stop();
                    instance.Dispose();
                    _fadingSounds.RemoveAt(i);
                }
                else
                {
                    instance.Volume = Math.Clamp(volume, 0f, 1f);
                }
            }
            catch
            {
                _fadingSounds.RemoveAt(i);
            }
        }

        if (_fadingSounds.Count == 0)
        {
            _soundFade = 1f;
        }
    }

    private void UpdateSoundVolume(float dt)
    {
        UpdateFadingSounds(dt);

        if (_activeSounds.Count == 0)
        {
            return;
        }

        float volume = CurrentVolume();

        for (int i = _activeSounds.Count - 1; i >= 0; i--)
        {
            var instance = _activeSounds[i];

            try
            {
                if (instance.State == SoundState.Stopped)
                {
                    instance.Dispose();
                    _activeSounds.RemoveAt(i);
                }
                else
                {
                    instance.Volume = volume;
                }
            }
            catch
            {
                _activeSounds.RemoveAt(i);
            }
        }
    }

    public bool PopupsHeld { get; set; }

    public bool CanDismissPopup => _popupCurrent != null && (_popupState == 1 || _popupState == 2);

    public Rectangle PopupBounds => CanDismissPopup ? _popupBounds : Rectangle.Empty;

    public void FadeOutSoundsNow()
    {
        FadeOutSounds();
    }

    public void DismissPopup()
    {
        if (!CanDismissPopup)
        {
            return;
        }

        _popupState = 3;
        _popupDismissed = true;
        FadeOutSounds();
    }

    public void ShowNotice(string header, string text, float holdSeconds, PopupStyle style = PopupStyle.Notice, bool playSound = false)
    {
        _noticeQueue.Enqueue(new Achievement("__notice__", text, string.Empty)
        {
            PopupHeader = header,
            PopupHold = holdSeconds,
            Style = style,
            PopupSound = playSound,
        });
    }

    public void UpdatePopup(GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

        UpdateSoundVolume(dt);

        if (_popupState == 0)
        {
            if (!PopupsHeld && (_noticeQueue.Count > 0 || _popupQueue.Count > 0))
            {
                _popupCurrent = _noticeQueue.Count > 0 ? _noticeQueue.Dequeue() : _popupQueue.Dequeue();
                _popupState = 1;

                if (_popupCurrent.Style == PopupStyle.Item)
                {
                    PlayItemSound();
                }
                else if (_popupCurrent.PopupHeader == null || _popupCurrent.PopupSound)
                {
                    PlayUnlockSound();
                }

                _popupProgress = 0f;
                _popupTimer = 0f;
            }

            return;
        }

        switch (_popupState)
        {
            case 1:
                _popupProgress += dt * PopupSpeed;
                if (_popupProgress >= 1f)
                {
                    _popupProgress = 1f;
                    _popupState = 2;
                }
                break;

            case 2:
                _popupTimer += dt;
                if (_popupTimer >= CurrentPopupHold())
                {
                    _popupState = 3;
                }
                break;

            case 3:
                _popupProgress -= dt * PopupSpeed * (_popupDismissed ? 1.8f : 1f);
                if (_popupProgress <= 0f)
                {
                    _popupProgress = 0f;
                    _popupState = 0;
                    _popupCurrent = null;
                    _popupDismissed = false;
                }
                break;
        }
    }

    public void Update(MouseState mouseState, KeyboardState keyboardState)
    {
        if (!Visible)
        {
            _previousMouseState = mouseState;
            _previousKeyboardState = keyboardState;
            return;
        }

        SyncFilters();

        HandleKeyboard(keyboardState);

        bool swipeConsumed = OperatingSystem.IsAndroid() && HandleSwipe(mouseState);
        if (!swipeConsumed)
        {
            HandleMouse(mouseState);
        }

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;
    }

    private bool HandleSwipe(MouseState mouseState)
    {
        bool pressed = mouseState.LeftButton == ButtonState.Pressed;
        bool wasPressed = _previousMouseState.LeftButton == ButtonState.Pressed;

        if (pressed)
        {
            var point = new Point(mouseState.X, mouseState.Y);

            if (!wasPressed)
            {
                _swipeTracking = true;
                _swipeMoved = false;
                _swipeStart = point;
                _swipeLast = point;
                return false;
            }

            if (_swipeTracking)
            {
                _swipeLast = point;

                if (Math.Abs(point.X - _swipeStart.X) >= SwipeThreshold)
                {
                    _swipeMoved = true;
                }

                return _swipeMoved;
            }

            return false;
        }

        if (wasPressed && _swipeTracking)
        {
            int dx = _swipeLast.X - _swipeStart.X;
            bool didSwipe = _swipeMoved && Math.Abs(dx) >= SwipeThreshold;
            _swipeTracking = false;
            _swipeMoved = false;

            if (didSwipe)
            {
                MoveAcrossPages(dx < 0 ? 1 : -1);
                return true;
            }
        }

        return false;
    }

    private bool ShowUnlockedFilter => _achievements.Any(a => a.Unlocked);

    private bool IsFilterVisible(Filter filter) => filter != Filter.Unlocked || ShowUnlockedFilter;

    private Filter NextVisibleFilter(Filter filter, int direction)
    {
        var next = (Filter)Math.Clamp((int)filter + direction, 0, 2);
        if (!IsFilterVisible(next))
            next = (Filter)Math.Clamp((int)next + direction, 0, 2);
        return next;
    }

    private void UpdateFilterRects()
    {
        bool showUnlocked = ShowUnlockedFilter;
        int count = showUnlocked ? 3 : 2;
        int totalWidth = count * FilterButtonWidth + (count - 1) * FilterSpacing;
        int startX = _width / 2 - totalWidth / 2;
        int slot = 0;

        for (int i = 0; i < 3; i++)
        {
            if (!IsFilterVisible((Filter)i))
            {
                _filterRects[i] = Rectangle.Empty;
                continue;
            }

            _filterRects[i] = new Rectangle(startX + slot * (FilterButtonWidth + FilterSpacing), FilterTop, FilterButtonWidth, FilterButtonHeight);
            slot++;
        }

        _filtersUnlockedShown = showUnlocked;
    }

    private void SyncFilters()
    {
        if (_filtersUnlockedShown == ShowUnlockedFilter)
            return;

        UpdateFilterRects();

        if (!IsFilterVisible(_filter))
        {
            _filter = Filter.All;
            _page = 0;
        }
    }

    private void MoveAcrossPages(int direction)
    {
        int totalPages = TotalPages(GetFiltered().Count);

        if (direction > 0)
        {
            if (_page + 1 < totalPages)
            {
                _page++;
                return;
            }

            if (_filter != Filter.Locked)
            {
                _filter = NextVisibleFilter(_filter, 1);
                _page = 0;
            }
        }
        else
        {
            if (_page > 0)
            {
                _page--;
                return;
            }

            if (_filter != Filter.All)
            {
                _filter = NextVisibleFilter(_filter, -1);
                _page = TotalPages(GetFiltered().Count) - 1;
            }
        }
    }

    private int TotalPages(int filteredCount) => Math.Max(1, (filteredCount + _pageSize - 1) / _pageSize);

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
            _filter = (Filter)(((int)_filter + 1) % 3);
            if (!IsFilterVisible(_filter))
                _filter = (Filter)(((int)_filter + 1) % 3);
            _page = 0;
            return;
        }

        if (JustPressed(Keys.Left))
        {
            MoveAcrossPages(-1);
        }
        else if (JustPressed(Keys.Right))
        {
            MoveAcrossPages(1);
        }
    }

    private void HandleMouse(MouseState mouseState)
    {
        bool pressed = mouseState.LeftButton == ButtonState.Pressed;

        bool justClicked = pressed
            && _previousMouseState.LeftButton == ButtonState.Released;

        bool justReleased = mouseState.LeftButton == ButtonState.Released
            && _previousMouseState.LeftButton == ButtonState.Pressed;

        var mousePos = new Point(mouseState.X, mouseState.Y);

        int TargetAt(Point point)
        {
            if (_closeButtonRect.Contains(point))
            {
                return 0;
            }

            for (int i = 0; i < _filterRects.Length; i++)
            {
                if (_filterRects[i].Contains(point))
                {
                    return i + 1;
                }
            }

            if (_hasNavigation)
            {
                if (InCircle(_prevRect, point))
                {
                    return 100;
                }

                if (InCircle(_nextRect, point))
                {
                    return 101;
                }
            }

            return -1;
        }

        int hit = _tap.Update(pressed, justClicked, justReleased, mousePos, TargetAt);

        if (hit < 0)
        {
            return;
        }

        if (hit == 0)
        {
            Hide();
            return;
        }

        if (hit <= _filterRects.Length)
        {
            _filter = (Filter)(hit - 1);
            _page = 0;
            return;
        }

        int totalPages = TotalPages(GetFiltered().Count);

        if (hit == 100 && _page > 0)
        {
            _page--;
        }
        else if (hit == 101 && _page < totalPages - 1)
        {
            _page++;
        }
    }

    private static bool InCircle(Rectangle rect, Point p)
    {
        float dx = p.X - rect.Center.X;
        float dy = p.Y - rect.Center.Y;
        return dx * dx + dy * dy <= (rect.Width / 2f) * (rect.Width / 2f);
    }

    private List<Achievement> GetFiltered()
    {
        var list = new List<Achievement>();
        foreach (var ach in _achievements)
        {
            if (_filter == Filter.All
                || (_filter == Filter.Unlocked && ach.Unlocked)
                || (_filter == Filter.Locked && !ach.Unlocked))
            {
                list.Add(ach);
            }
        }

        if (_filter == Filter.Unlocked)
        {
            list = list
                .Select((ach, index) => (ach, index))
                .OrderByDescending(item => ParseUnlockDate(item.ach.UnlockDate))
                .ThenByDescending(item => item.ach.UnlockOrder)
                .ThenByDescending(item => item.index)
                .Select(item => item.ach)
                .ToList();
        }

        return list;
    }

    private static DateTime ParseUnlockDate(string text)
    {
        return DateTime.TryParseExact(text, "dd/MM/yyyy - HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : DateTime.MinValue;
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

    private readonly Dictionary<(string Text, float Scale, float Width), List<string>> _wrapCache = new();

    private List<string> WrapText(string text, float scale, float maxWidth)
    {
        var key = (text ?? string.Empty, scale, maxWidth);

        if (_wrapCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        if (_wrapCache.Count > 512)
        {
            _wrapCache.Clear();
        }

        var lines = WrapTextUncached(text ?? string.Empty, scale, maxWidth);
        _wrapCache[key] = lines;
        return lines;
    }

    private List<string> WrapTextUncached(string text, float scale, float maxWidth)
    {
        var lines = new List<string>();
        string current = string.Empty;

        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string test = current.Length == 0 ? word : current + " " + word;

            if (_font.MeasureString(test).X * scale <= maxWidth)
            {
                current = test;
            }
            else
            {
                if (current.Length > 0)
                {
                    lines.Add(current);
                }

                current = word;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private float DrawWrappedCentered(SpriteBatch sb, string text, float scale, Color color, float cardX, float y, float cardWidth)
    {
        float lineHeight = _font.LineSpacing * scale;
        var lines = WrapText(text, scale, cardWidth - 20 * _s);

        for (int i = 0; i < lines.Count; i++)
        {
            DrawCenteredText(sb, lines[i], cardX + cardWidth / 2f, y + i * lineHeight, color, scale);
        }

        return y + lines.Count * lineHeight;
    }

    private void DrawWrappedInRegion(SpriteBatch sb, string text, float scale, Color color, float cardX, float preferredY, float top, float bottom, float cardWidth)
    {
        float lineHeight = _font.LineSpacing * scale;
        var lines = WrapText(text, scale, cardWidth - 20 * _s);
        float blockHeight = lines.Count * lineHeight;

        float y = Math.Min(preferredY, bottom - blockHeight);
        y = Math.Max(y, top);

        for (int i = 0; i < lines.Count; i++)
        {
            DrawCenteredText(sb, lines[i], cardX + cardWidth / 2f, y + i * lineHeight, color, scale);
        }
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

        SyncFilters();

        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), BgColor);

        DrawCenteredText(sb, "Conquistas", _width / 2f, CloseButtonLayout.HeaderCenterY(_width, _height) - _font.LineSpacing * TitleScale / 2f, TextColor, TitleScale);

        DrawFilterButtons(sb);

        bool showHidden = _showLockedDescriptions?.Invoke() ?? false;
        var filtered = GetFiltered();
        int totalPages = TotalPages(filtered.Count);
        _page = Math.Clamp(_page, 0, totalPages - 1);

        int start = _page * _pageSize;
        int end = Math.Min(start + _pageSize, filtered.Count);

        int cols = _columns;
        int displayedRows = end > start ? (end - start + cols - 1) / cols : 0;
        int availableHeight = Math.Max(1, _height - GridTop - BottomReserved);
        int availableRows = OperatingSystem.IsAndroid()
            ? 1
            : Math.Max(1, (int)((availableHeight + _cardSpacingY) / (_cardHeight + _cardSpacingY)));
        int contentHeight = displayedRows > 0
            ? displayedRows * _cardHeight + (displayedRows - 1) * _cardSpacingY
            : 0;
        int verticalOffset = displayedRows > 0 && displayedRows < availableRows
            ? Math.Max(0, (availableHeight - contentHeight) / 2)
            : 0;

        for (int i = start; i < end; i++)
        {
            int local = i - start;
            int row = local / cols;
            int col = local % cols;
            int rowStart = start + row * cols;
            int cardsInRow = Math.Min(cols, end - rowStart);
            int rowWidth = cardsInRow * _cardWidth + (cardsInRow - 1) * _cardSpacingX;
            int startX = (_width - rowWidth) / 2;
            int x = startX + col * (_cardWidth + _cardSpacingX);
            int y = GridTop + _gridOffsetY + verticalOffset + row * (_cardHeight + _cardSpacingY);

            DrawCard(sb, filtered[i], x, y, showHidden);
        }

        _hasNavigation = totalPages > 1;
        if (_hasNavigation)
        {
            DrawNavigation(sb, totalPages);
        }

        DrawCloseButton(sb);
    }

    private void DrawFilterButtons(SpriteBatch sb)
    {
        int unlockedCount = _achievements.Count(a => a.Unlocked);
        string[] labels =
        {
            $"Todas ({_achievements.Count})",
            $"Desbloqueadas ({unlockedCount})",
            $"Bloqueadas ({_achievements.Count - unlockedCount})",
        };

        for (int i = 0; i < 3; i++)
        {
            if (!IsFilterVisible((Filter)i))
                continue;

            bool active = (int)_filter == i;
            var rect = _filterRects[i];

            DrawRoundedRectWithBorder(sb, rect, active ? FilterBlue : Color.White, FilterBlue, C(22), Math.Max(1, C(2)));

            Color textColor = active ? Color.White : FilterBlue;

            float textScale = FilterScale;
            float textWidth = _font.MeasureString(labels[i]).X * textScale;
            float maxTextWidth = rect.Width * 0.9f;
            if (textWidth > maxTextWidth)
            {
                textScale *= maxTextWidth / textWidth;
            }

            float y = rect.Center.Y - _font.LineSpacing * textScale / 2f;
            DrawCenteredText(sb, labels[i], rect.Center.X, y, textColor, textScale);
        }
    }

    private static void DrawGlow(SpriteBatch sb, Rectangle rect, int radius, float strength, float scale)
    {
        if (strength <= 0f)
        {
            return;
        }

        const int Layers = 6;
        int step = Math.Max(2, (int)MathF.Round(3f * scale));

        for (int i = Layers; i >= 1; i--)
        {
            int grow = i * step;
            var r = new Rectangle(rect.X - grow, rect.Y - grow, rect.Width + grow * 2, rect.Height + grow * 2);
            float a = strength * 0.22f * (1f - (i - 1) / (float)Layers);
            ShapeRenderer.DrawRoundedRectangle(sb, r, GlowColor.WithAlpha(a), radius + grow);
        }
    }

    private void DrawCardGlow(SpriteBatch sb, Achievement ach, Rectangle cardRect)
    {
        bool permanent = ach.Redeemed && ach.Unlocked && !ach.ViaConsole;

        if (!ach.GlowPending)
        {
            if (permanent)
            {
                float idle = 0.55f + 0.2f * MathF.Sin(Environment.TickCount64 / 1000f * MathF.PI * 0.8f);
                DrawGlow(sb, cardRect, _cardRadius, idle, _s);
            }

            return;
        }

        long now = Environment.TickCount64;

        if (ach.GlowStartMs == 0)
        {
            ach.GlowStartMs = now;
        }

        float t = (now - ach.GlowStartMs) / (CardGlowSeconds * 1000f);

        if (t >= 1f)
        {
            ach.GlowPending = false;
            ach.GlowStartMs = 0;
            return;
        }

        float pulse = 0.65f + 0.35f * MathF.Sin(t * MathF.PI * 6f);
        float fade = t < 0.75f ? 1f : 1f - (t - 0.75f) / 0.25f;

        if (permanent)
        {
            fade = t < 0.75f ? 1f : 1f - (t - 0.75f) / 0.25f * 0.45f;
        }

        DrawGlow(sb, cardRect, _cardRadius, pulse * fade, _s);
    }

    private void DrawCard(SpriteBatch sb, Achievement ach, int x, int y, bool showHidden)
    {
        Color border = ach.Unlocked ? UnlockedBorder : LockedBorder;
        Color bg = ach.Unlocked ? Color.White : LockedCardBg;
        Color nameColor = ach.Unlocked ? TextColor : new Color(119, 119, 119);
        Color descColor = ach.Unlocked ? new Color(68, 68, 68) : new Color(153, 153, 153);
        Color dateColor = ach.Unlocked ? new Color(100, 100, 100) : new Color(153, 153, 153);

        var cardRect = new Rectangle(x, y, _cardWidth, _cardHeight);

        DrawCardGlow(sb, ach, cardRect);

        int shadow = Math.Max(3, (int)(4 * _s));
        ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(x + shadow, y + shadow, _cardWidth, _cardHeight), new Color(0, 0, 0, 35), _cardRadius);
        DrawRoundedRectWithBorder(sb, cardRect, bg, border, _cardRadius, Math.Max(2, (int)(2 * _s)));

        float cx = x + _cardWidth / 2f;

        var iconCenter = new Vector2(cx, y + 44 * _s);
        if (ach.Unlocked)
        {
            DrawStar(sb, iconCenter, _s);
        }
        else
        {
            DrawLock(sb, iconCenter, border, bg, _s);
        }

        float nameBottom = DrawWrappedCentered(sb, ach.Name, NameScale * _s, nameColor, x, y + 90 * _s, _cardWidth);

        if (ach.Unlocked || showHidden)
        {
            DrawWrappedInRegion(sb, ach.Unlocked && ach.ViaConsole ? "*" + ach.Description + "*" : ach.Description, DescScale * _s, descColor, x, y + 175 * _s, nameBottom + 2 * _s, y + _cardHeight - 36 * _s, _cardWidth);
        }
        else
        {
            DrawCenteredText(sb, "???", cx, y + _cardHeight - 68 * _s, descColor, QuestionScale * _s);
        }

        if (ach.Unlocked && !string.IsNullOrEmpty(ach.UnlockDate))
        {
            DrawCenteredText(sb, ach.UnlockDate, cx, y + _cardHeight - 28 * _s, dateColor, DateScale * _s);
        }

        if (!ach.Unlocked && ach.HasProgress)
        {
            DrawProgressBar(sb, ach, x, y);
        }
    }

    private void DrawProgressBar(SpriteBatch sb, Achievement ach, int cardX, int cardY)
    {
        int padding = (int)(14 * _s);
        int barH = Math.Max(8, (int)(8 * _s));

        int barW = _cardWidth - padding * 2;
        int barX = cardX + padding;
        int barY = cardY + _cardHeight - (int)(22 * _s);

        long current = ach.ProgressProvider();
        long progressValue = Math.Max(0, current - ach.BaseScore);
        float progress = Math.Clamp(progressValue / (float)ach.Threshold, 0f, 1f);

        var track = new Rectangle(barX, barY, barW, barH);
        DrawRoundedRectWithBorder(sb, track, new Color(200, 185, 195), new Color(160, 140, 155), barH / 2, 1);

        int fillW = (int)(barW * progress);
        if (fillW > barH)
        {
            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(barX, barY, fillW, barH), ach.ProgressColor, barH / 2);
        }
    }

    private static void DrawStar(SpriteBatch sb, Vector2 center, float k)
    {
        Vector2[] Build(float outer, float inner)
        {
            var pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float radius = i % 2 == 0 ? outer : inner;
                float angle = -MathHelper.PiOver2 + i * MathHelper.Pi / 5f;
                pts[i] = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            }

            return pts;
        }

        ShapeRenderer.DrawFilledPolygon(sb, Build(34f * k, 14f * k), new Color(205, 140, 15));
        ShapeRenderer.DrawFilledPolygon(sb, Build(30f * k, 12.5f * k), new Color(255, 205, 40));
        ShapeRenderer.DrawFilledPolygon(sb, Build(18f * k, 7.5f * k), new Color(255, 232, 120));
    }

    private static void DrawLock(SpriteBatch sb, Vector2 center, Color color, Color bgColor, float k)
    {
        var shackleCenter = center + new Vector2(0f, -9f * k);
        ShapeRenderer.DrawFilledCircle(sb, shackleCenter, 14f * k, color);
        ShapeRenderer.DrawFilledCircle(sb, shackleCenter, 8.5f * k, bgColor);

        var body = new Rectangle(
            (int)(center.X - 22f * k),
            (int)(center.Y - 4f * k),
            (int)(44f * k),
            (int)(34f * k));
        ShapeRenderer.DrawRoundedRectangle(sb, body, color, (int)(7f * k));

        ShapeRenderer.DrawFilledCircle(sb, center + new Vector2(0f, 10f * k), 5f * k, bgColor);
        ShapeRenderer.DrawFilledRectangle(
            sb,
            new Rectangle((int)(center.X - 2f * k), (int)(center.Y + 10f * k), Math.Max(2, (int)(4f * k)), (int)(12f * k)),
            bgColor);
    }

    private void DrawNavigation(SpriteBatch sb, int totalPages)
    {
        string pageText = $"{_page + 1}/{totalPages}";

        float halfText = _font.MeasureString(pageText).X * PageTextScale / 2f;
        int offset = (int)(halfText + 8f * _c + PageButtonSize / 2f);
        int navY = _height - C(70);
        _prevRect = new Rectangle(_width / 2 - offset - PageButtonSize / 2, navY, PageButtonSize, PageButtonSize);
        _nextRect = new Rectangle(_width / 2 + offset - PageButtonSize / 2, navY, PageButtonSize, PageButtonSize);

        DrawCenteredText(sb, pageText, _width / 2f, _prevRect.Center.Y - _font.LineSpacing * PageTextScale / 2f, new Color(100, 100, 100), PageTextScale);

        bool canPrev = _page > 0;
        bool canNext = _page < totalPages - 1;

        DrawNavCircle(sb, _prevRect, canPrev, pointLeft: true);
        DrawNavCircle(sb, _nextRect, canNext, pointLeft: false);
    }

    private static void DrawNavCircle(SpriteBatch sb, Rectangle rect, bool enabled, bool pointLeft)
    {
        var center = rect.Center.ToVector2();
        float radius = rect.Width / 2f;
        float k = radius / 20f;

        ShapeRenderer.DrawFilledCircle(sb, center, radius, enabled ? new Color(30, 100, 180) : new Color(150, 150, 150));
        ShapeRenderer.DrawFilledCircle(sb, center, radius - Math.Max(1f, 2f * k), enabled ? FilterBlue : new Color(200, 200, 200));

        float dir = pointLeft ? -1f : 1f;
        var arrow = new[]
        {
            center + new Vector2(-4f * dir * k, -6f * k),
            center + new Vector2(4f * dir * k, 0f),
            center + new Vector2(-4f * dir * k, 6f * k),
        };

        ShapeRenderer.DrawFilledPolygon(sb, arrow, enabled ? Color.White : new Color(220, 220, 220));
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

    private static readonly Color PopupFill = new(238, 190, 197);
    private static readonly Color PopupBorder = new(190, 100, 110);
    private static readonly Color PopupTrack = new(214, 150, 162);
    private static readonly Color PopupShadow = new(150, 120, 130);

    private static readonly Color ItemFill = new(206, 229, 252);
    private static readonly Color ItemBorder = new(86, 146, 216);
    private static readonly Color ItemTrack = new(150, 192, 236);
    private static readonly Color ItemText = new(24, 46, 84);
    private static readonly Color ItemShadow = new(118, 140, 172);

    private static readonly Color EventDoneFill = new(160, 196, 242);
    private static readonly Color EventDoneBorder = new(52, 108, 192);
    private static readonly Color EventDoneTrack = new(112, 156, 222);
    private static readonly Color EventDoneText = new(16, 36, 74);
    private static readonly Color EventDoneShadow = new(92, 114, 152);

    private const string PopupHeaderText = "Conquista Desbloqueada";

    private static readonly Color NoticeFill = new(208, 240, 214);
    private static readonly Color NoticeBorder = new(76, 160, 104);
    private static readonly Color NoticeTrack = new(150, 205, 168);
    private static readonly Color NoticeText = new(24, 64, 38);
    private static readonly Color NoticeShadow = new(110, 145, 122);

    private string CurrentPopupHeader()
    {
        return _popupCurrent?.PopupHeader ?? PopupHeaderText;
    }

    private float CurrentPopupHold()
    {
        return _popupCurrent != null && _popupCurrent.PopupHold > 0f ? _popupCurrent.PopupHold : PopupHoldSeconds;
    }

    private Achievement _popupCacheAch;
    private int _popupCacheW = -1;
    private int _popupCacheH = -1;
    private int _popupCacheSafe = -1;
    private float _pp;
    private int _popupW;
    private int _popupH;
    private int _popupPadX;
    private int _popupPadY;
    private int _popupGap;
    private int _popupBarH;
    private int _popupLeft;
    private int _popupAvailW;
    private float _popupHeaderScale;
    private float _popupNameScale;
    private float _popupHeaderW;
    private float _popupNameW;
    private int _popupContentH;

    private void EnsurePopupLayout()
    {
        int safeKey = SafeArea.Left * 31 + SafeArea.Right * 17 + SafeArea.Top;

        if (_popupCacheAch == _popupCurrent && _popupCacheW == _width && _popupCacheH == _height && _popupCacheSafe == safeKey)
        {
            return;
        }

        _popupCacheAch = _popupCurrent;
        _popupCacheW = _width;
        _popupCacheH = _height;
        _popupCacheSafe = safeKey;

        bool android = OperatingSystem.IsAndroid();

        float margin = Math.Max(C(12), 8);
        int left = (int)Math.Max(margin, SafeArea.Left);
        int right = (int)Math.Max(margin, SafeArea.Right);
        int availW = Math.Max(100, _width - left - right);

        float p = _c * (android ? 1.9f : 1.2f);
        p = Math.Min(p, availW / 400f);
        p = Math.Min(p, _height * 0.3f / 100f);
        p = Math.Max(p, 0.3f);
        _pp = p;

        _popupLeft = left;
        _popupAvailW = availW;
        _popupPadX = Math.Max(6, (int)(18f * p));
        _popupPadY = Math.Max(4, (int)(7f * p));
        _popupGap = Math.Max(5, (int)(10f * p));
        _popupBarH = Math.Max(3, (int)(5f * p));

        float textMaxW = Math.Max(availW - 2 * _popupPadX, 60f);

        _popupNameScale = 0.36f * p;
        _popupHeaderScale = _popupNameScale;

        float headerW = _font.MeasureString(CurrentPopupHeader()).X * _popupHeaderScale;
        float nameW = _font.MeasureString(_popupCurrent.Name).X * _popupNameScale;
        float widest = Math.Max(headerW, nameW);

        if (widest > textMaxW)
        {
            float k = textMaxW / widest;
            _popupHeaderScale *= k;
            _popupNameScale *= k;
            headerW *= k;
            nameW *= k;
            widest = textMaxW;
        }

        _popupHeaderW = headerW;
        _popupNameW = nameW;
        _popupContentH = (int)MathF.Ceiling(_font.LineSpacing * _popupNameScale);

        _popupW = (int)Math.Min(availW, MathF.Ceiling(2 * _popupPadX + widest));
        _popupH = _popupPadY + _popupContentH + (int)(5f * p) + _popupBarH + _popupPadY;
    }

    public void DrawPopup(SpriteBatch sb)
    {
        if (_popupState == 0 || _popupCurrent == null)
        {
            return;
        }

        EnsurePopupLayout();

        float p = _pp;

        PopupStyle style = _popupCurrent.PopupHeader == null ? PopupStyle.Achievement : _popupCurrent.Style;
        Color fillColor;
        Color borderColor;
        Color trackColor;
        Color textColor;
        Color shadowColor;

        switch (style)
        {
            case PopupStyle.Achievement:
                fillColor = PopupFill;
                borderColor = PopupBorder;
                trackColor = PopupTrack;
                textColor = TextColor;
                shadowColor = PopupShadow;
                break;
            case PopupStyle.Item:
                fillColor = ItemFill;
                borderColor = ItemBorder;
                trackColor = ItemTrack;
                textColor = ItemText;
                shadowColor = ItemShadow;
                break;
            case PopupStyle.EventCompleted:
                fillColor = EventDoneFill;
                borderColor = EventDoneBorder;
                trackColor = EventDoneTrack;
                textColor = EventDoneText;
                shadowColor = EventDoneShadow;
                break;
            default:
                fillColor = NoticeFill;
                borderColor = NoticeBorder;
                trackColor = NoticeTrack;
                textColor = NoticeText;
                shadowColor = NoticeShadow;
                break;
        }

        float t = Math.Clamp(_popupProgress, 0f, 1f);
        float eased = 1f - MathF.Pow(1f - t, 3f);
        float alpha = Math.Clamp(eased * 1.5f, 0f, 1f);

        int w = _popupW;
        int h = _popupH;
        int x = _popupLeft + (_popupAvailW - w) / 2;
        int topY = SafeArea.Top + Math.Max(C(14), 8);
        int y = (int)(topY - (1f - eased) * (h + topY));
        _popupBounds = new Rectangle(x, y, w, h);

        int radius = Math.Max(6, (int)(20f * p));
        int border = Math.Max(2, (int)MathF.Round(2.5f * p));

        if (_popupCurrent.PopupGlow)
        {
            float pulse = 0.7f + 0.3f * MathF.Sin(_popupTimer * MathF.PI * 2.5f);
            DrawGlow(sb, new Rectangle(x, y, w, h), radius, alpha * pulse, p);
        }

        int shadow = Math.Max(3, (int)(6f * p));
        ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(x + shadow, y + shadow, w, h), shadowColor.WithAlpha(alpha * 0.45f), radius);

        DrawRoundedRectWithBorder(sb, new Rectangle(x, y, w, h), fillColor.WithAlpha(alpha), borderColor.WithAlpha(alpha), radius, border);

        const float ShineSeconds = 0.9f;
        if (_popupState == 2 && _popupTimer < ShineSeconds)
        {
            float s = _popupTimer / ShineSeconds;
            float strength = MathF.Sin(s * MathF.PI);
            int innerLeft = x + radius;
            int innerRight = x + w - radius;
            int bandW = Math.Max(6, (int)(44f * p));
            int bandX = (int)(innerLeft - bandW + s * (innerRight - innerLeft + bandW));
            int x0 = Math.Max(bandX, innerLeft);
            int x1 = Math.Min(bandX + bandW, innerRight);

            if (x1 > x0)
            {
                var shineRect = new Rectangle(x0, y + border, x1 - x0, h - border * 2);
                ShapeRenderer.DrawFilledRectangle(sb, shineRect, Color.White.WithAlpha(alpha * strength * 0.35f));
            }
        }

        bool showHeader = _popupState == 1 || (_popupState == 2 && _popupTimer < PopupHeaderSeconds);
        float textAlpha = alpha;

        if (_popupState == 2)
        {
            float swap = showHeader
                ? (PopupHeaderSeconds - _popupTimer) / PopupSwapFadeSeconds
                : (_popupTimer - PopupHeaderSeconds) / PopupSwapFadeSeconds;
            textAlpha *= Math.Clamp(swap, 0f, 1f);
        }

        string line = showHeader ? CurrentPopupHeader() : _popupCurrent.Name;
        float lineScale = showHeader ? _popupHeaderScale : _popupNameScale;
        float lineW = showHeader ? _popupHeaderW : _popupNameW;
        float tx = x + (w - lineW) / 2f;
        float ty = y + _popupPadY + (_popupContentH - _font.LineSpacing * lineScale) / 2f;

        DrawText(sb, line, new Vector2(tx, ty), textColor.WithAlpha(textAlpha), lineScale);

        float remaining = _popupState == 1 ? 1f : _popupState == 2 ? 1f - Math.Clamp(_popupTimer / CurrentPopupHold(), 0f, 1f) : 0f;
        int barX = x + _popupPadX;
        int barW = w - _popupPadX * 2;
        int barY = y + h - _popupPadY - _popupBarH;
        int barR = _popupBarH / 2;

        ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(barX, barY, barW, _popupBarH), trackColor.WithAlpha(alpha * 0.55f), barR);

        int fillW = (int)(barW * remaining);
        if (fillW > 0)
        {
            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(barX, barY, fillW, _popupBarH), borderColor.WithAlpha(alpha), barR);
        }
    }
}