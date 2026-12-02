using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;
using GenericClickerGame.Mods;
using GenericClickerGame.UI;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame.Menus;

public class Upgrades : IUpgrades
{
    private static readonly Color BgColor = new Color(180, 210, 255, 180);
    private static readonly Color OptionColor = new Color(255, 255, 255, 220);
    private static readonly Color OptionHoverColor = new Color(235, 240, 250, 225);
    private static readonly Color OptionBorder = new Color(150, 180, 230, 160);
    private static readonly Color TextColor = new Color(40, 40, 60);

    private static readonly Color OptionPurchasedColor = new Color(225, 255, 232, 200);
    private static readonly Color OptionPurchasedHoverColor = new Color(232, 255, 238, 220);
    private static readonly Color OptionPurchasedBorder = new Color(215, 245, 220, 140);
    private static readonly Color PurchasedTextColor = new Color(40, 40, 60);

    private static readonly Color OptionMaxedColor = new Color(255, 225, 225, 200);
    private static readonly Color OptionMaxedHoverColor = new Color(255, 232, 232, 220);
    private static readonly Color OptionMaxedBorder = new Color(245, 215, 215, 140);

    private const int BasePanelRadius = 20;
    private const int BaseOptionRadius = 14;
    private const int BaseBorderThickness = 2;
    private const int BaseOptionHeight = 40;
    private const int BaseSpacing = 6;
    private const int BasePaddingX = 10;
    private const int BaseVerticalPadding = 12;
    private const float BaseOptionTextScale = 0.4f;
    private const int BaseIconBadgeHeight = 44;
    private const float BaseIconBadgeHorizontalPadding = 20f;

    private int PanelRadius;
    private int OptionRadius;
    private int BorderThickness;
    private int OptionHeight;
    private int Spacing;
    private int PaddingX;
    private int VerticalPadding;
    private float OptionTextScale;
    private int IconBadgeHeight;
    private float IconBadgeHorizontalPadding;
    private float _uiScale = 1f;
    private static readonly float MaxUiScale = OperatingSystem.IsAndroid() ? 3.0f : 1.2f;
    private const float MenuReferenceWidth = 474f;
    private const float MenuReferenceHeight = 272f;
    private const float MenuReferenceMaxScale = 2.6f;
    private const float MenuMatchRatio = 46f / 40f;
    private int _contentHeight;
    private int _scroll;
    private bool _touchTracking;
    private readonly Queue<(long Time, long Points)> _manualClicks = new();
    private const long ManualClickWindowMs = 1000;

    // Vira true no primeiro clique: a partir daí os indicadores /c e /s aparecem,
    // mesmo sem nenhum upgrade comprado.
    private bool _hasClicked;

    public void RecordManualClick(long points)
    {
        if (points <= 0)
        {
            return;
        }

        _hasClicked = true;
        _manualClicks.Enqueue((Environment.TickCount64, points));
    }

    private double GetManualPointsPerSecond()
    {
        long now = Environment.TickCount64;

        while (_manualClicks.Count > 0 && now - _manualClicks.Peek().Time > ManualClickWindowMs)
        {
            _manualClicks.Dequeue();
        }

        double total = 0;

        foreach (var click in _manualClicks)
        {
            total += click.Points;
        }

        return total * 1000.0 / ManualClickWindowMs;
    }
    private bool _touchMoved;
    private Point _touchStart;
    private Point _touchLast;
    private int _touchStartScroll;
    private long _touchStartMs;
    private const long LongPressMs = 350;

    private bool LongPressActive => _touchTracking && !_touchMoved && Environment.TickCount64 - _touchStartMs >= LongPressMs;
    private static readonly int MaxIconSize = OperatingSystem.IsAndroid() ? 130 : 70;
    private int _viewportWidth;
    private int _viewportHeight;
    private int _panelTop;
    private readonly int _baseX;
    private readonly int _baseY;
    private readonly int _baseWidth;

    private static readonly CultureInfo CostCulture = new CultureInfo("pt-BR");

    public Rectangle IconRect { get; private set; }
    public int X { get; private set; }
    public int Y { get; private set; }
    public int Width { get; private set; }
    public bool Visible { get; set; }

    public Rectangle PanelRect => new Rectangle(X, _panelTop, Width, GetDisplayHeight());

    public enum TouchResult
    {
        None,
        Consumed,
        Tap,
    }

    public Point TouchTapPosition { get; private set; }

    private int MaxScroll => Math.Max(0, _contentHeight - _fullHeight);

    private void ClampScroll()
    {
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
    }

    public TouchResult UpdateTouch(MouseState current, MouseState previous)
    {
        bool down = current.LeftButton == ButtonState.Pressed;
        bool wasDown = previous.LeftButton == ButtonState.Pressed;

        if (down && !wasDown)
        {
            if (Visible && _animation >= 1f && PanelRect.Contains(current.Position))
            {
                _touchTracking = true;
                _touchMoved = false;
                _touchStart = current.Position;
                _touchLast = current.Position;
                _touchStartScroll = _scroll;
                _touchStartMs = Environment.TickCount64;
                return TouchResult.Consumed;
            }

            _touchTracking = false;
            return TouchResult.None;
        }

        if (!_touchTracking)
        {
            return TouchResult.None;
        }

        if (down)
        {
            _touchLast = current.Position;
            int dy = current.Position.Y - _touchStart.Y;

            if (!_touchMoved && MaxScroll > 0 && Math.Abs(dy) > S(12))
            {
                _touchMoved = true;
            }

            if (_touchMoved)
            {
                _scroll = Math.Clamp(_touchStartScroll - dy, 0, MaxScroll);
            }

            return TouchResult.Consumed;
        }

        _touchTracking = false;

        if (_touchMoved || GetOptionIndexAt(_touchLast) != GetOptionIndexAt(_touchStart))
        {
            return TouchResult.Consumed;
        }

        TouchTapPosition = _touchStart;
        return TouchResult.Tap;
    }

    private float _animation;
    // 0..1: o indicador /s só aparece enquanto os pontos por segundo estão acima de zero.
    private float _incomeVisibility;
    private const float AnimationSpeed = 0.06f;

    private readonly List<string> _optionNames;
    private readonly SpriteFont _font;
    private readonly GraphicsDevice _device;
    private readonly Texture2D _iconTexture;

    private Texture2D _panelBgTexture;
    private Texture2D _optionNormalTexture;
    private Texture2D _optionHoverTexture;
    private Texture2D _optionPurchasedTexture;
    private Texture2D _optionPurchasedHoverTexture;
    private Texture2D _optionMaxedTexture;
    private Texture2D _optionMaxedHoverTexture;
    private Texture2D _iconBadgeTexture;
    private string _iconBadgeCachedText;
    private int _iconBadgeCachedWidth = -1;
    private Texture2D _incomeBadgeTexture;
    private string _incomeBadgeCachedText;
    private int _incomeBadgeCachedWidth = -1;

    private float _badgeDisplayWidth = -1f;
    private float _incomeBadgeDisplayWidth = -1f;
    private Rectangle _clickBadgeBounds;
    private Rectangle _incomeBadgeBounds;
    private const float BadgeWidthLerpSpeed = 0.25f;
    private Texture2D _iconCircleBgTexture;
    private Texture2D _iconCircleTexture;
    private RenderTarget2D _composited;

    private const int BaseIconCirclePadding = 6;
    private int IconCirclePadding;
    private const float IconWobbleSpeed = 0.008f;
    private const float IconWobbleMaxAngle = 0.22f;

    private float _iconWobbleTime;
    private bool _wasVisible;
    private float _iconHoverScale = 1f;

    private const float IconHoverScaleTarget = 1.12f;
    private const float IconHoverLerpSpeed = 0.18f;

    private int _fullHeight;

    private const int StageGrow = 0;
    private const int StageReveal = 1;
    private const int StageLocked = 2;
    private const int StageUnlock = 3;
    private const int ClicksToUnlock = 3;
    private const float GrowSpeed = 0.06f;
    private const float RevealSpeed = 0.05f;
    private const float ShakeSpeed = 0.05f;
    private const float UnlockSpeed = 0.035f;

    private static readonly Color LockedFillColor = new Color(208, 220, 243, 245);
    private static readonly Color LockedBorder = new Color(146, 165, 207, 235);
    private static readonly Color LockedLineColor = new Color(120, 142, 192, 200);
    private static readonly Color LockPlateColor = new Color(240, 245, 255, 255);
    private static readonly Color LockPlateBorder = new Color(138, 158, 204, 255);
    private static readonly Color LockPlateShadowColor = new Color(60, 80, 135, 70);
    private static readonly Color LockBodyTopColor = new Color(104, 122, 172);
    private static readonly Color LockBodyBottomColor = new Color(66, 82, 130);
    private static readonly Color LockShackleColor = new Color(116, 132, 176);
    private static readonly Color LockKeyholeColor = new Color(238, 243, 253);

    private sealed class LockedEntry
    {
        public int Index;
        public int Stage;
        public float Progress;
        public int Clicks;
        public float Shake = 1f;
    }

    private readonly List<LockedEntry> _lockedEntries = new();
    private readonly Vector2[] _lineCorners = new Vector2[4];
    private readonly HashSet<string> _pendingLockedIds = new(StringComparer.Ordinal);
    private Texture2D _lockedOptionTexture;
    private Texture2D _lockPlateTexture;
    private Texture2D _lockClosedTexture;
    private Texture2D _lockOpenTexture;
    private Texture2D _softLineTexture;
    private int _lockSize;

    private class UpgradeState
    {
        public int Level { get; set; }
        public double Accumulator { get; set; }
        public double PassiveAccumulator { get; set; }
    }

    private class SaveBlob
    {
        public Dictionary<int, UpgradeState> Legacy { get; set; } = new();
        public Dictionary<string, UpgradeState> ById { get; set; } = new();
        public List<string> Locked { get; set; } = new();
        public bool AutoBuyActive { get; set; } = true;
        public bool WorkerLimitEnabled { get; set; } = true;
        public bool WorkerLifeEnabled { get; set; } = true;
    }

    public Texture2D WorkerTexture { get; set; }

    /// <summary>Diz se o jogador tem o gorro de Natal 0..2 (trabalhadores podem vir usando os que ele tem).</summary>
    public Func<int, bool> WorkerHatOwned { get; set; }

    public void DrawWorkers(SpriteBatch spriteBatch)
    {
        Worker.DrawAll(spriteBatch, WorkerTexture, _workers, _viewportWidth, _viewportHeight);
    }

    private readonly List<Worker> _workers = new();
    private readonly List<int> _visibleIndices = new();
    private int _workerIndex = -1;
    private double _workerAccumulator;
    private double _autoClickAccumulator;
    private double _autoBuyTimer;

    public Action<string> AchievementUnlocker { get; set; }

    public Action UpgradePurchased { get; set; }
    public Action WorkerHired { get; set; }
    public Func<bool> AutoBuyWorkerEnabled { get; set; }
    public Action<bool> AutoBuyWorkerToggled { get; set; }
    public bool AutoBuyWorkerActive { get; private set; } = true;
    public bool AutoBuyPaused { get; set; }
    public double LongestWorkerRemaining
    {
        get
        {
            if (!Worker.LifeEnabled)
            {
                return 0;
            }

            double longest = 0;

            foreach (var worker in _workers)
            {
                if (worker.Remaining > longest)
                {
                    longest = worker.Remaining;
                }
            }

            return longest;
        }
    }
    public bool AutoBuyWorkerPurchased => GetLevel(UpgradeCatalog.AutoBuyWorker) > 0;
    public bool MiniEventWorkerPurchased => GetLevel(UpgradeCatalog.MiniEvent) > 0;
    public bool OfflineEarningsPurchased => GetLevel(UpgradeCatalog.OfflineEarnings) > 0;

    /// <summary>Pontos por segundo que o jogo rende com ele fechado (passivo + auto clicks, sem trabalhadores).</summary>
    public double GetOfflinePointsPerSecond()
    {
        double total = 0;

        foreach (var pair in _upgradeStates)
        {
            if (pair.Value.Level <= 0 || !_definitions.TryGetValue(pair.Key, out var definition))
            {
                continue;
            }

            total += Math.Max(0, definition.PointsPerSecondPerLevel) * pair.Value.Level;
            total += Math.Max(0, definition.AutoClicksPerSecondPerLevel) * pair.Value.Level;
        }

        return double.IsFinite(total) ? Math.Max(0, total) : 0;
    }

    /// <summary>True se algum trabalhador ativo esta passando por cima da area informada.</summary>
    public bool AnyWorkerOver(Rectangle area)
    {
        foreach (var worker in _workers)
        {
            if (worker.Remaining > 0 && worker.Overlaps(area, _viewportHeight))
            {
                return true;
            }
        }

        return false;
    }
    public int ActiveWorkerCount => GetIncomeWorkerCount();
    public bool WorkerLimitEnabled { get; private set; } = true;
    public bool WorkerLifeEnabled => Worker.LifeEnabled;

    private int _workerPeak;
    private bool _workerFilled;

    public void SetWorkerLifeEnabled(bool enabled)
    {
        Worker.LifeEnabled = enabled;
    }

    private int MaxWorkers => WorkerLimitEnabled ? UpgradeCatalog.MaxActiveWorkers : int.MaxValue;

    public void SetWorkerLimitEnabled(bool enabled)
    {
        WorkerLimitEnabled = enabled;
        _workerPeak = 0;
        _workerFilled = false;
    }

    public Action<long, Func<Vector2>> WorkerPointsPopup { get; set; }

    /// <summary>Chamado cada vez que um trabalhador "clica" e dá pontos (com Tempo Aprimorado comprado).</summary>
    public Action WorkerPaid { get; set; }

    public bool ImprovedTimePurchased => GetLevel(UpgradeCatalog.ImprovedTime) > 0;

    public bool Locked => _locked;

    public bool HoldClickEnabled => GetLevel(UpgradeCatalog.HoldClick) > 0;

    private readonly Dictionary<int, UpgradeState> _upgradeStates = new();
    private readonly Dictionary<int, int> _quantities = new();
    private readonly Dictionary<int, UpgradeDefinition> _definitions = new();
    private readonly Dictionary<string, int> _idToIndex = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UpgradeState> _pendingStatesById = new(StringComparer.Ordinal);
    private readonly int _legacyCount;

    private bool _locked;

    private const long TooltipDelayMs = 0;
    private int _hoverIndex = -1;
    private long _hoverStartMs;
    private bool _tooltipSuppressed;
    private Texture2D _tooltipTexture;
    private int _tooltipW, _tooltipH;

    public void SetQuantity(int index, int quantity)
    {
        if (quantity > 0)
        {
            _quantities[index] = quantity;
        }
        else
        {
            _quantities.Remove(index);
        }
    }

    public bool TryPurchase(int index, ref long score)
    {
        if (!_definitions.TryGetValue(index, out var definition))
        {
            return false;
        }

        if (IsPurchaseBlocked(index) || !IsUnlocked(index) || FindLocked(index) != null)
        {
            return false;
        }

        int cost = GetCost(index);

        if (score < cost)
        {
            return false;
        }

        score -= cost;
        ApplyLevelUp(index, definition);

        return true;
    }

    /// <summary>
    /// Bonus do mini evento: sorteia um upgrade que o jogador JA possui (e ainda nao esta no maximo)
    /// e sobe 1 nivel dele de graca. Retorna false se nenhum upgrade serve.
    /// </summary>
    public bool GrantRandomFreeLevel(out string name, out int newLevel)
    {
        name = null;
        newLevel = 0;

        var eligible = new List<int>();

        foreach (int index in _definitions.Keys)
        {
            if (GetLevelByIndex(index) >= 1 && !IsPurchaseBlocked(index) && FindLocked(index) == null)
            {
                eligible.Add(index);
            }
        }

        if (eligible.Count == 0)
        {
            return false;
        }

        int chosen = eligible[Random.Shared.Next(eligible.Count)];
        var definition = _definitions[chosen];

        ApplyLevelUp(chosen, definition);

        name = string.IsNullOrEmpty(definition.Name) ? _optionNames[chosen] : definition.Name;
        newLevel = GetLevelByIndex(chosen);
        return true;
    }

    private void ApplyLevelUp(int index, UpgradeDefinition definition)
    {
        if (!_upgradeStates.TryGetValue(index, out var state))
        {
            state = new UpgradeState { Level = 0, Accumulator = 0 };
            _upgradeStates[index] = state;
        }

        state.Level++;
        SetQuantity(index, state.Level);

        try
        {
            definition.OnPurchased?.Invoke(state.Level);
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"[Upgrades] OnPurchased de '{definition.Id}' lançou exceção: {ex}");
        }

        if (definition.Id == UpgradeCatalog.AutoBuyWorker && state.Level == 1)
        {
            AutoBuyWorkerActive = true;
            _autoBuyTimer = 0;
            AutoBuyWorkerToggled?.Invoke(true);
        }

        UpgradePurchased?.Invoke();

        if (index == _workerIndex)
        {
            WorkerHired?.Invoke();
        }

        NotifyAchievements(definition);
        RefreshVisibility(true);
    }

    private void NotifyAchievements(UpgradeDefinition definition)
    {
        var unlock = AchievementUnlocker;

        if (unlock == null)
        {
            return;
        }

        try
        {
            unlock("primeiros_de_muitos");

            if (definition.Id == UpgradeCatalog.HoldClick)
            {
                unlock("manual_phase");
            }
            else if (definition.Id == UpgradeCatalog.AutoClick || definition.Id == UpgradeCatalog.PequenoAutoClick)
            {
                unlock("automatico");
            }

            bool all = _definitions.Count > 0;
            foreach (int index in _definitions.Keys)
            {
                if (GetLevelByIndex(index) <= 0)
                {
                    all = false;
                    break;
                }
            }

            if (all)
            {
                unlock("tudo_ativo");
            }
        }
        catch
        {
        }
    }

    public void ApplyClickBonus(ref long score)
    {
        foreach (var pair in _upgradeStates)
        {
            var state = pair.Value;

            if (state.Level <= 0)
            {
                continue;
            }

            double bonus = GetClickBonusTotal(pair.Key, state.Level);

            if (bonus <= 0)
            {
                continue;
            }

            state.Accumulator += bonus;
            score = CollectWholePoints(score, state.Accumulator, out double remainder);
            state.Accumulator = remainder;
        }
    }

    // Multiplicador de renda (eventos). 1 = normal.
    public double IncomeMultiplier { get; set; } = 1.0;

    public void ApplyPassiveIncome(float deltaSeconds, ref long score)
    {
        if (deltaSeconds <= 0f)
        {
            return;
        }

        foreach (var pair in _upgradeStates)
        {
            var state = pair.Value;

            if (state.Level <= 0 || !_definitions.TryGetValue(pair.Key, out var definition) || definition.PointsPerSecondPerLevel <= 0)
            {
                continue;
            }

            state.PassiveAccumulator += definition.PointsPerSecondPerLevel * state.Level * deltaSeconds * IncomeMultiplier;
            score = CollectWholePoints(score, state.PassiveAccumulator, out double remainder);
            state.PassiveAccumulator = remainder;
        }

        ApplyAutoClicks(deltaSeconds, ref score);
        UpdateWorkers(deltaSeconds, ref score);
    }

    private void ApplyAutoClicks(float deltaSeconds, ref long score)
    {
        double rate = 0;

        foreach (var pair in _upgradeStates)
        {
            if (pair.Value.Level <= 0 || !_definitions.TryGetValue(pair.Key, out var definition) || definition.AutoClicksPerSecondPerLevel <= 0)
            {
                continue;
            }

            rate += definition.AutoClicksPerSecondPerLevel * pair.Value.Level;
        }

        if (rate <= 0)
        {
            return;
        }

        _autoClickAccumulator += rate * deltaSeconds * IncomeMultiplier;
        score = CollectWholePoints(score, _autoClickAccumulator, out double remainder);
        _autoClickAccumulator = remainder;
    }

    private void UpdateWorkers(float deltaSeconds, ref long score)
    {
        double points = 0;

        for (int i = _workers.Count - 1; i >= 0; i--)
        {
            var worker = _workers[i];
            points += worker.Update(deltaSeconds, _viewportWidth, _viewportHeight);

            if (worker.TryTakePopup(out long popupPoints))
            {
                WorkerPointsPopup?.Invoke(popupPoints, () => worker.GetPopupPosition(_viewportHeight));

                if (ImprovedTimePurchased)
                {
                    WorkerPaid?.Invoke();
                }
            }

            if (worker.Expired)
            {
                _workers.RemoveAt(i);
            }
        }

        Worker.ResolveCollisions(_workers, _viewportHeight);

        if (points > 0)
        {
            _workerAccumulator += points * IncomeMultiplier;
            score = CollectWholePoints(score, _workerAccumulator, out double remainder);
            _workerAccumulator = remainder;
        }

        // O recorde de trabalhadores ativos é registrado sempre (mesmo com a auto compra pausada),
        // assim ela sabe quantos precisa manter quando o limite está desligado.
        _workerPeak = Math.Max(_workerPeak, GetIncomeWorkerCount());

        if (_workerIndex < 0 || GetLevel(UpgradeCatalog.AutoBuyWorker) <= 0)
        {
            return;
        }

        if (AutoBuyPaused || !AutoBuyWorkerActive || (AutoBuyWorkerEnabled != null && !AutoBuyWorkerEnabled()))
        {
            return;
        }

        int activeCount = GetIncomeWorkerCount();

        bool growing = !WorkerLimitEnabled && !Worker.LifeEnabled;

        int target = WorkerLimitEnabled
            ? UpgradeCatalog.MaxActiveWorkers
            : growing
                ? int.MaxValue
                : Math.Max(UpgradeCatalog.MaxActiveWorkers, _workerPeak);

        double interval = growing
            ? UpgradeCatalog.AutoBuyIntervalSeconds
            : Math.Min(UpgradeCatalog.AutoBuyIntervalSeconds, UpgradeCatalog.WorkerLifetimeSeconds / target);

        // Sem limite e com vida ativa: os trabalhadores expiram, então a auto compra repõe na hora
        // todos os que faltam para manter a quantidade (ex.: 100). Só para se acabarem os pontos.
        if (!WorkerLimitEnabled && Worker.LifeEnabled)
        {
            if (activeCount >= target)
            {
                _workerFilled = true;
            }

            if (_workerFilled)
            {
                int guard = 0;

                while (activeCount < target && guard++ < 1000)
                {
                    if (!TryPurchase(_workerIndex, ref score))
                    {
                        break;
                    }

                    activeCount++;
                }

                _autoBuyTimer = 0;
                return;
            }
        }

        _autoBuyTimer += Math.Min(deltaSeconds, 0.2f);

        int purchases = 0;

        while (_autoBuyTimer >= interval && purchases < 50)
        {
            if (activeCount >= target)
            {
                _autoBuyTimer = 0;
                break;
            }

            _autoBuyTimer -= interval;
            purchases++;

            int before = GetIncomeWorkerCount();
            TryPurchase(_workerIndex, ref score);
            activeCount = GetIncomeWorkerCount();

            if (activeCount <= before)
            {
                _autoBuyTimer = 0;
                break;
            }
        }
    }

    private static long CollectWholePoints(long score, double accumulator, out double remainder)
    {
        if (!double.IsFinite(accumulator))
        {
            remainder = 0;
            return score;
        }

        double whole = Math.Floor(accumulator);
        remainder = accumulator - whole;

        if (whole <= 0)
        {
            return score;
        }

        double available = long.MaxValue - (double)score;
        if (whole >= available)
        {
            remainder = 0;
            return long.MaxValue;
        }

        return score + (long)whole;
    }

    public void SetAutoBuyWorkerActive(bool active)
    {
        if (AutoBuyWorkerActive == active)
        {
            return;
        }

        AutoBuyWorkerActive = active;
        _autoBuyTimer = 0;
    }

    public bool ToggleAutoBuyWorker()
    {
        if (!AutoBuyWorkerPurchased)
        {
            return false;
        }

        AutoBuyWorkerActive = !AutoBuyWorkerActive;
        _autoBuyTimer = 0;
        AutoBuyWorkerToggled?.Invoke(AutoBuyWorkerActive);
        return true;
    }

    public void ResetAll()
    {
        _lockedEntries.Clear();
        _pendingLockedIds.Clear();
        _upgradeStates.Clear();
        _quantities.Clear();
        _pendingStatesById.Clear();
        _workers.Clear();
        _workerPeak = 0;
        _workerFilled = false;
        _workerAccumulator = 0;
        _autoClickAccumulator = 0;
        _autoBuyTimer = 0;
        AutoBuyWorkerActive = true;
        RefreshVisibility();
    }

    public string SerializeStates()
    {
        var blob = new SaveBlob();
        blob.AutoBuyActive = AutoBuyWorkerActive;
        blob.WorkerLimitEnabled = WorkerLimitEnabled;
        blob.WorkerLifeEnabled = Worker.LifeEnabled;

        foreach (var pair in _upgradeStates)
        {
            if (pair.Key < _legacyCount)
            {
                blob.Legacy[pair.Key] = pair.Value;
            }
            else if (_definitions.TryGetValue(pair.Key, out var definition))
            {
                blob.ById[definition.Id] = pair.Value;
            }
        }

        foreach (var pair in _pendingStatesById)
        {
            blob.ById.TryAdd(pair.Key, pair.Value);
        }

        foreach (var entry in _lockedEntries)
        {
            if (entry.Stage != StageUnlock && _definitions.TryGetValue(entry.Index, out var lockedDefinition))
            {
                blob.Locked.Add(lockedDefinition.Id);
            }
        }

        foreach (string id in _pendingLockedIds)
        {
            if (!blob.Locked.Contains(id))
            {
                blob.Locked.Add(id);
            }
        }

        return JsonSerializer.Serialize(blob);
    }

    public void LoadStates(string blob)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(blob))
            {
                return;
            }

            Dictionary<int, UpgradeState> legacy;
            Dictionary<string, UpgradeState> byId = new Dictionary<string, UpgradeState>();
            List<string> lockedIds = new List<string>();
            bool autoBuyActive = true;
            bool limitEnabled = true;
            bool lifeEnabled = true;

            using (var document = JsonDocument.Parse(blob))
            {
                var root = document.RootElement;
                bool isNewFormat = root.ValueKind == JsonValueKind.Object &&
                                   (root.TryGetProperty("Legacy", out _) || root.TryGetProperty("ById", out _));

                if (isNewFormat)
                {
                    var parsed = JsonSerializer.Deserialize<SaveBlob>(blob);
                    legacy = parsed?.Legacy ?? new Dictionary<int, UpgradeState>();
                    byId = parsed?.ById ?? new Dictionary<string, UpgradeState>();
                    lockedIds = parsed?.Locked ?? new List<string>();
                    autoBuyActive = parsed?.AutoBuyActive ?? true;
                    limitEnabled = parsed?.WorkerLimitEnabled ?? true;
                    lifeEnabled = parsed?.WorkerLifeEnabled ?? true;
                }
                else
                {
                    legacy = JsonSerializer.Deserialize<Dictionary<int, UpgradeState>>(blob) ?? new Dictionary<int, UpgradeState>();
                }
            }

            _lockedEntries.Clear();
            _pendingLockedIds.Clear();
            _upgradeStates.Clear();
            _quantities.Clear();
            _pendingStatesById.Clear();
            AutoBuyWorkerActive = autoBuyActive;
            WorkerLimitEnabled = limitEnabled;
            Worker.LifeEnabled = lifeEnabled;

            foreach (var pair in legacy)
            {
                ApplyLoadedState(pair.Key, pair.Value);
            }

            foreach (var pair in byId)
            {
                if (_idToIndex.TryGetValue(pair.Key, out int index))
                {
                    ApplyLoadedState(index, pair.Value);
                }
                else if (pair.Value != null)
                {
                    _pendingStatesById[pair.Key] = pair.Value;
                }
            }

            _workers.Clear();
            _workerPeak = 0;
            _workerFilled = false;
            RefreshVisibility();
            RestoreLockedEntries(lockedIds);
        }
        catch
        {
        }
    }

    private void RestoreLockedEntries(List<string> ids)
    {
        foreach (string id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            if (!_idToIndex.TryGetValue(id, out int index))
            {
                _pendingLockedIds.Add(id);
                continue;
            }

            AddRestoredLock(index);
        }
    }

    private void AddRestoredLock(int index)
    {
        if (!_visibleIndices.Contains(index) || GetLevelByIndex(index) > 0 || FindLocked(index) != null)
        {
            return;
        }

        _lockedEntries.Add(new LockedEntry { Index = index, Stage = StageLocked, Progress = 1f });
    }

    private void ApplyLoadedState(int index, UpgradeState state)
    {
        if (state == null)
        {
            return;
        }

        if (state.Level < 0)
        {
            state.Level = 0;
        }

        if (_definitions.TryGetValue(index, out var definition) && definition.MaxLevel > 0 && state.Level > definition.MaxLevel)
        {
            state.Level = definition.MaxLevel;
        }

        _upgradeStates[index] = state;
        SetQuantity(index, state.Level);
    }

    public bool Register(UpgradeDefinition definition)
    {
        if (definition == null || string.IsNullOrWhiteSpace(definition.Id) || string.IsNullOrWhiteSpace(definition.Name))
        {
            System.Console.Error.WriteLine("[Upgrades] Upgrade ignorado: Id e Name são obrigatórios.");
            return false;
        }

        if (_idToIndex.ContainsKey(definition.Id))
        {
            System.Console.Error.WriteLine($"[Upgrades] Upgrade ignorado: já existe um upgrade com o id '{definition.Id}'.");
            return false;
        }

        int index = _optionNames.Count;
        _optionNames.Add(definition.Name);
        _definitions[index] = definition;
        _idToIndex[definition.Id] = index;

        if (_pendingStatesById.Remove(definition.Id, out var pending))
        {
            ApplyLoadedState(index, pending);
        }

        Resize(_viewportWidth, _viewportHeight);

        if (_pendingLockedIds.Remove(definition.Id))
        {
            AddRestoredLock(index);
        }

        return true;
    }

    public List<UpgradeInfo> GetUpgradeInfos()
    {
        var list = new List<UpgradeInfo>();

        for (int i = 0; i < _optionNames.Count; i++)
        {
            if (!_definitions.TryGetValue(i, out var definition))
            {
                continue;
            }

            list.Add(new UpgradeInfo
            {
                Number = i + 1,
                Id = definition.Id,
                Name = string.IsNullOrEmpty(definition.Name) ? _optionNames[i] : definition.Name,
                Level = GetLevelByIndex(i),
                MaxLevel = definition.MaxLevel,
                Hidden = !_visibleIndices.Contains(i),
            });
        }

        return list;
    }

    public bool ResetOne(int number)
    {
        int index = number - 1;

        if (index < 0 || index >= _optionNames.Count || !_definitions.TryGetValue(index, out var definition))
        {
            return false;
        }

        _lockedEntries.RemoveAll(entry => entry.Index == index);
        _upgradeStates.Remove(index);
        _quantities.Remove(index);
        _pendingStatesById.Remove(definition.Id);
        _pendingLockedIds.Remove(definition.Id);

        if (index == _workerIndex)
        {
            _workers.Clear();
            _workerPeak = 0;
            _workerFilled = false;
        }

        RefreshVisibility();
        return true;
    }

    public bool GiveOne(int number)
    {
        int index = number - 1;

        if (index < 0 || index >= _optionNames.Count || !_definitions.TryGetValue(index, out var definition))
        {
            return false;
        }

        if (definition.MaxLevel > 0 && GetLevelByIndex(index) >= definition.MaxLevel)
        {
            return false;
        }

        if (index == _workerIndex && GetIncomeWorkerCount() >= MaxWorkers)
        {
            return false;
        }

        if (!_upgradeStates.TryGetValue(index, out var state))
        {
            state = new UpgradeState();
            _upgradeStates[index] = state;
        }

        if (state.Level == int.MaxValue)
        {
            return false;
        }

        _lockedEntries.RemoveAll(entry => entry.Index == index);
        _pendingLockedIds.Remove(definition.Id);

        state.Level++;
        SetQuantity(index, state.Level);

        try
        {
            definition.OnPurchased?.Invoke(state.Level);
        }
        catch (Exception ex)
        {
            System.Console.Error.WriteLine($"[Upgrades] OnPurchased de '{definition.Id}' lançou exceção: {ex}");
        }

        NotifyAchievements(definition);
        RefreshVisibility(true);
        return true;
    }

    public bool IsRegistered(string id)
    {
        return id != null && _idToIndex.ContainsKey(id);
    }

    public int GetLevel(string id)
    {
        if (id != null && _idToIndex.TryGetValue(id, out int index) && _upgradeStates.TryGetValue(index, out var state))
        {
            return state.Level;
        }

        return 0;
    }

    public void SetLevel(string id, int level)
    {
        if (id == null || !_idToIndex.TryGetValue(id, out int index))
        {
            return;
        }

        level = Math.Max(0, level);

        if (_definitions.TryGetValue(index, out var definition) && definition.MaxLevel > 0)
        {
            level = Math.Min(level, definition.MaxLevel);
        }

        if (!_upgradeStates.TryGetValue(index, out var state))
        {
            state = new UpgradeState();
            _upgradeStates[index] = state;
        }

        state.Level = level;
        SetQuantity(index, level);
        RefreshVisibility(true);
    }

    private int GetLevelByIndex(int index)
    {
        return _upgradeStates.TryGetValue(index, out var state) ? state.Level : 0;
    }

    private bool IsMaxed(int index)
    {
        return _definitions.TryGetValue(index, out var definition) &&
               definition.MaxLevel > 0 &&
               GetLevelByIndex(index) >= definition.MaxLevel;
    }

    private bool IsPurchaseBlocked(int index)
    {
        return IsMaxed(index) || (index == _workerIndex && GetIncomeWorkerCount() >= MaxWorkers);
    }

    private bool IsUnlocked(int index)
    {
        if (!_definitions.TryGetValue(index, out var definition) || string.IsNullOrWhiteSpace(definition.Requires))
        {
            return true;
        }

        if (UpgradeCatalog.IsCostUnlocked(definition.Id))
        {
            if (!_idToIndex.TryGetValue(definition.Requires, out int previousIndex))
            {
                return false;
            }

            return GetLevelByIndex(previousIndex) >= 1 && GetCost(previousIndex) >= definition.BaseCost;
        }

        return GetLevel(definition.Requires) >= Math.Max(1, definition.RequiresLevel);
    }

    private bool IsSinglePurchaseDone(int index)
    {
        return _definitions.TryGetValue(index, out var definition) &&
               definition.MaxLevel == 1 &&
               GetLevelByIndex(index) >= 1;
    }

    private bool IsListed(int index)
    {
        return IsUnlocked(index) && !IsSinglePurchaseDone(index);
    }

    private List<int> BuildListedIndices()
    {
        var list = new List<int>();

        for (int i = 0; i < _optionNames.Count; i++)
        {
            if (IsListed(i))
            {
                list.Add(i);
            }
        }

        list.Sort((a, b) =>
        {
            int result = GetDisplayRank(a).CompareTo(GetDisplayRank(b));
            return result != 0 ? result : a.CompareTo(b);
        });

        return list;
    }

    private int GetDisplayRank(int index)
    {
        string id = _definitions.TryGetValue(index, out var definition) ? definition.Id : null;
        return UpgradeCatalog.GetDisplayRank(id, index);
    }

    private void RebuildVisibleList()
    {
        _visibleIndices.Clear();
        _visibleIndices.AddRange(BuildListedIndices());
    }

    private void RefreshVisibility(bool animate = false)
    {
        var expected = BuildListedIndices();
        bool changed = expected.Count != _visibleIndices.Count;

        for (int row = 0; !changed && row < expected.Count; row++)
        {
            if (_visibleIndices[row] != expected[row])
            {
                changed = true;
            }
        }

        if (!changed)
        {
            return;
        }

        HashSet<int> previous = animate && Visible ? new HashSet<int>(_visibleIndices) : null;

        Resize(_viewportWidth, _viewportHeight);

        if (previous == null)
        {
            return;
        }

        foreach (int index in _visibleIndices)
        {
            if (!previous.Contains(index) && FindLocked(index) == null)
            {
                _lockedEntries.Add(new LockedEntry { Index = index });
            }
        }
    }

    private LockedEntry FindLocked(int index)
    {
        for (int i = 0; i < _lockedEntries.Count; i++)
        {
            if (_lockedEntries[i].Index == index)
            {
                return _lockedEntries[i];
            }
        }

        return null;
    }

    private void PruneLockedEntries()
    {
        for (int i = _lockedEntries.Count - 1; i >= 0; i--)
        {
            if (!_visibleIndices.Contains(_lockedEntries[i].Index))
            {
                _lockedEntries.RemoveAt(i);
            }
        }
    }

    private bool PressLocked(LockedEntry entry)
    {
        if (entry.Stage != StageLocked)
        {
            return false;
        }

        entry.Clicks++;

        if (entry.Clicks >= ClicksToUnlock)
        {
            entry.Stage = StageUnlock;
            entry.Progress = 0f;
            return true;
        }

        entry.Shake = 0f;
        return false;
    }

    private void UpdateLockedEntries()
    {
        if (_lockedEntries.Count == 0)
        {
            return;
        }

        if (!Visible)
        {
            for (int i = _lockedEntries.Count - 1; i >= 0; i--)
            {
                var closing = _lockedEntries[i];

                if (closing.Stage == StageUnlock)
                {
                    _lockedEntries.RemoveAt(i);
                }
                else if (closing.Stage != StageLocked)
                {
                    closing.Stage = StageLocked;
                    closing.Progress = 1f;
                    closing.Shake = 1f;
                }
            }

            return;
        }

        for (int i = _lockedEntries.Count - 1; i >= 0; i--)
        {
            var entry = _lockedEntries[i];

            if (entry.Stage == StageGrow)
            {
                entry.Progress = Math.Min(1f, entry.Progress + GrowSpeed);

                if (entry.Progress >= 1f)
                {
                    entry.Stage = StageReveal;
                    entry.Progress = 0f;
                }
            }
            else if (entry.Stage == StageReveal)
            {
                entry.Progress = Math.Min(1f, entry.Progress + RevealSpeed);

                if (entry.Progress >= 1f)
                {
                    entry.Stage = StageLocked;
                    entry.Progress = 1f;
                }
            }
            else if (entry.Stage == StageLocked)
            {
                if (entry.Shake < 1f)
                {
                    entry.Shake = Math.Min(1f, entry.Shake + ShakeSpeed);
                }
            }
            else
            {
                entry.Progress = Math.Min(1f, entry.Progress + UnlockSpeed);

                if (entry.Progress >= 1f)
                {
                    _lockedEntries.RemoveAt(i);
                }
            }
        }
    }

    private float GetRowFactor(int index)
    {
        if (_lockedEntries.Count == 0)
        {
            return 1f;
        }

        var entry = FindLocked(index);

        if (entry == null || entry.Stage != StageGrow)
        {
            return 1f;
        }

        return EaseOut(entry.Progress);
    }

    private int GetDisplayHeight()
    {
        if (_lockedEntries.Count == 0)
        {
            return _fullHeight;
        }

        float total = 2 * VerticalPadding - Spacing;

        for (int row = 0; row < _visibleIndices.Count; row++)
        {
            total += GetRowFactor(_visibleIndices[row]) * (OptionHeight + Spacing);
        }

        return Math.Clamp((int)MathF.Round(total), 0, _fullHeight);
    }

    private static float Clamp01(float value) => MathHelper.Clamp(value, 0f, 1f);

    private static float Ease(float t)
    {
        t = Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float EaseOut(float t)
    {
        t = Clamp01(t);
        float inverse = 1f - t;
        return 1f - inverse * inverse * inverse;
    }

    private static float EaseOutBack(float t)
    {
        t = Clamp01(t);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float m = t - 1f;
        return 1f + c3 * m * m * m + c1 * m * m;
    }

    private string GetLabel(int index)
    {
        string name = _optionNames[index];

        if (index != _workerIndex || !WorkerLimitEnabled)
        {
            return name;
        }

        return $"{name} ({GetIncomeWorkerCount()}/{UpgradeCatalog.MaxActiveWorkers})";
    }

    public void HandleUKeyPress(bool ctrlHeld)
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

    public void CloseForce()
    {
        Visible = false;
        _locked = false;
    }

    public bool HitsIconOrPanel(Point position)
    {
        return IconRect.Contains(position)
            || (Visible && PanelRect.Contains(position))
            || _clickBadgeBounds.Contains(position)
            || _incomeBadgeBounds.Contains(position);
    }

    public bool HandleClick(Point position, ref long score)
    {
        if (IconRect.Contains(position))
        {
            ToggleVisibility();
            _locked = false;
            return false;
        }

        if (Visible && !PanelRect.Contains(position))
        {
            return false;
        }

        int? optionIndex = GetOptionIndexAt(position);
        if (optionIndex.HasValue)
        {
            var locked = FindLocked(optionIndex.Value);

            if (locked != null)
            {
                return PressLocked(locked);
            }

            return TryPurchase(optionIndex.Value, ref score);
        }

        return false;
    }

    public Upgrades(GraphicsDevice device, SpriteFont font, List<string> optionNames,
        int x = 15, int y = 15, int width = 400, Texture2D iconTexture = null)
    {
        _device = device;
        _font = font;
        _optionNames = optionNames ?? new List<string>();
        _iconTexture = iconTexture;
        _baseX = x;
        _baseY = y;
        _baseWidth = width;
        _legacyCount = _optionNames.Count;

        const int lineTextureWidth = 8;
        float[] lineProfile = { 0f, 1f, 1f, 0f };
        var lineData = new Color[lineTextureWidth * 4];

        for (int ly = 0; ly < 4; ly++)
        {
            for (int lx = 0; lx < lineTextureWidth; lx++)
            {
                float along = 1f - 0.95f * (lx / (float)(lineTextureWidth - 1));
                lineData[ly * lineTextureWidth + lx] = new Color(255, 255, 255, (int)(lineProfile[ly] * along * 255f));
            }
        }

        _softLineTexture = new Texture2D(device, lineTextureWidth, 4);
        _softLineTexture.SetData(lineData);

        var builtIn = UpgradeCatalog.Create();

        for (int i = 0; i < builtIn.Length && i < _optionNames.Count; i++)
        {
            var definition = builtIn[i];
            definition.Name = _optionNames[i];
            _definitions[i] = definition;
            _idToIndex[definition.Id] = i;

            if (definition.Id == UpgradeCatalog.Worker)
            {
                _workerIndex = i;
                definition.OnPurchased = _ => _workers.Add(new Worker(AchievementUnlocker, WorkerHatOwned));
            }
        }

        _viewportWidth = device.Viewport.Width;
        _viewportHeight = device.Viewport.Height;
        Resize(_viewportWidth, _viewportHeight);
    }

    private int S(float value) => Math.Max(1, (int)Math.Round(value * _uiScale));

    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        _viewportWidth = width;
        _viewportHeight = height;

        RebuildVisibleList();
        PruneLockedEntries();

        int baseMarginX = Math.Max(5, _baseX);
        int baseMarginY = Math.Max(5, _baseY);
        float responsiveWidth = OperatingSystem.IsAndroid() && width > height
            ? Math.Max(1f, (width - Math.Max(baseMarginX, SafeArea.Left) - Math.Max(baseMarginX, SafeArea.Right) - 36f) / 2f)
            : width - Math.Max(2f * baseMarginX, SafeArea.Left + SafeArea.Right);
        float widthFit = responsiveWidth / Math.Max(1f, _baseWidth);
        float contentBaseHeight = _optionNames.Count * (BaseOptionHeight + BaseSpacing) + 2 * BaseVerticalPadding + 90f;
        float heightFit = (height - 20f) / Math.Max(1f, contentBaseHeight);
        float fit = Math.Min(widthFit, heightFit);

        if (OperatingSystem.IsAndroid())
        {
            float menuWidthFit = (width - 30f) / MenuReferenceWidth;
            float menuHeightFit = (height - 30f) / MenuReferenceHeight;
            float menuScale = Math.Clamp(Math.Min(menuWidthFit, menuHeightFit), 0.25f, MenuReferenceMaxScale);
            fit = Math.Min(widthFit, menuScale * MenuMatchRatio);
        }

        _uiScale = Math.Clamp(fit, 0.35f, MaxUiScale);

        int marginX = Math.Max(5, S(baseMarginX));
        int marginY = Math.Max(5, S(baseMarginY));
        int marginLeft = Math.Max(marginX, SafeArea.Left);
        int marginRight = Math.Max(marginX, SafeArea.Right);
        int marginTop = Math.Max(marginY, SafeArea.Top);
        int marginBottom = Math.Max(marginY, SafeArea.Bottom);
        int iconSize = Math.Min(MaxIconSize, Math.Max(28, (int)(Math.Min(width, height) * 0.4f)));
        iconSize = Math.Min(iconSize, Math.Max(24, Math.Min(width - marginLeft - marginRight, height - marginTop - marginBottom)));
        X = marginLeft;
        Y = marginTop;
        int availablePanelWidth = Math.Max(1, width - marginLeft - marginRight);
        if (OperatingSystem.IsAndroid() && width > height)
        {
            availablePanelWidth = Math.Max(1, (width - marginLeft - marginRight - 36) / 2);
        }
        Width = Math.Max(1, Math.Min(S(_baseWidth), availablePanelWidth));
        IconRect = new Rectangle(X, Y, iconSize, iconSize);
        _panelTop = Y + iconSize + S(5);

        PanelRadius = S(BasePanelRadius);
        OptionRadius = S(BaseOptionRadius);
        BorderThickness = Math.Max(1, S(BaseBorderThickness));
        OptionHeight = S(BaseOptionHeight);
        Spacing = S(BaseSpacing);
        PaddingX = Math.Min(S(BasePaddingX), Math.Max(4, Width / 8));
        VerticalPadding = S(BaseVerticalPadding);
        OptionTextScale = BaseOptionTextScale * _uiScale;
        IconBadgeHeight = S(BaseIconBadgeHeight);
        IconBadgeHorizontalPadding = BaseIconBadgeHorizontalPadding * _uiScale;
        IconCirclePadding = S(BaseIconCirclePadding);

        _contentHeight = _visibleIndices.Count * (OptionHeight + Spacing) - Spacing + 2 * VerticalPadding;
        _fullHeight = Math.Max(0, Math.Min(_contentHeight, Math.Max(1, height - _panelTop - marginBottom)));
        ClampScroll();

        BuildTextures();
    }

    // Chaves de cache: comprar um upgrade novo muda a lista (e a altura do painel), mas nao o tamanho das
    // opcoes. Recriar todas as texturas (pixel a pixel na CPU) a cada compra causava a travadinha.
    private string _staticTexturesKey;
    private string _panelTexturesKey;

    private void BuildTextures()
    {
        string staticKey = $"{Width}|{PaddingX}|{OptionHeight}|{OptionRadius}|{BorderThickness}|{IconBadgeHeight}|{IconRect.Width}|{IconCirclePadding}";

        if (staticKey != _staticTexturesKey || _optionNormalTexture == null)
        {
            _staticTexturesKey = staticKey;
            BuildStaticTextures();
        }

        string panelKey = $"{Width}|{_fullHeight}|{PanelRadius}|{BorderThickness}";

        if (panelKey != _panelTexturesKey || _panelBgTexture == null)
        {
            _panelTexturesKey = panelKey;

            _panelBgTexture?.Dispose();
            _composited?.Dispose();
            _composited = null;

            _panelBgTexture = CreateRoundedGlassTexture(Width, Math.Max(_fullHeight, 1), BgColor, PanelRadius, withHighlight: true);

            if (_fullHeight > 0)
            {
                _composited = new RenderTarget2D(_device, Width, _fullHeight);
            }
        }
    }

    private void BuildStaticTextures()
    {
        _optionNormalTexture?.Dispose();
        _optionHoverTexture?.Dispose();
        _optionPurchasedTexture?.Dispose();
        _optionPurchasedHoverTexture?.Dispose();
        _optionMaxedTexture?.Dispose();
        _optionMaxedHoverTexture?.Dispose();
        _iconCircleBgTexture?.Dispose();
        _iconCircleTexture?.Dispose();
        _iconBadgeTexture?.Dispose();
        _incomeBadgeTexture?.Dispose();
        _tooltipTexture?.Dispose();
        _lockedOptionTexture?.Dispose();
        _lockPlateTexture?.Dispose();
        _lockClosedTexture?.Dispose();
        _lockOpenTexture?.Dispose();
        _iconBadgeTexture = null;
        _incomeBadgeTexture = null;
        _tooltipTexture = null;
        _iconBadgeCachedText = null;
        _iconBadgeCachedWidth = -1;
        _incomeBadgeCachedText = null;
        _incomeBadgeCachedWidth = -1;
        _badgeDisplayWidth = -1f;
        _incomeBadgeDisplayWidth = -1f;
        _tooltipW = -1;
        _tooltipH = -1;

        int optionWidth = Math.Max(1, Width - 2 * PaddingX);
        _optionNormalTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, OptionColor, OptionRadius, withHighlight: true);
        _optionHoverTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, OptionHoverColor, OptionRadius, withHighlight: true);
        _optionPurchasedTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, OptionPurchasedColor, OptionRadius, withHighlight: true, borderColor: OptionPurchasedBorder);
        _optionPurchasedHoverTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, OptionPurchasedHoverColor, OptionRadius, withHighlight: true, borderColor: OptionPurchasedBorder);
        _optionMaxedTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, OptionMaxedColor, OptionRadius, withHighlight: true, borderColor: OptionMaxedBorder);
        _optionMaxedHoverTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, OptionMaxedHoverColor, OptionRadius, withHighlight: true, borderColor: OptionMaxedBorder);
        _lockedOptionTexture = CreateRoundedGlassTexture(optionWidth, OptionHeight, LockedFillColor, OptionRadius, withHighlight: true, borderColor: LockedBorder);

        int plateSize = Math.Max(12, (int)MathF.Round(OptionHeight * 0.86f));
        plateSize -= plateSize % 2;
        _lockPlateTexture = CreateRoundedGlassTexture(plateSize, plateSize, LockPlateColor, plateSize / 2, withHighlight: true, borderColor: LockPlateBorder);

        int lockSize = Math.Max(10, (int)MathF.Round(OptionHeight * 0.64f));
        _lockSize = lockSize - lockSize % 2;
        _lockClosedTexture = CreateLockTexture(_lockSize, false);
        _lockOpenTexture = CreateLockTexture(_lockSize, true);

        _iconCircleBgTexture = null;
        _iconCircleTexture = null;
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

    public void ToggleVisibility() => Visible = !Visible;

    public int? GetOptionIndexAt(Point position)
    {
        if (!Visible)
        {
            return null;
        }

        float cursor = VerticalPadding - _scroll;

        for (int row = 0; row < _visibleIndices.Count; row++)
        {
            int index = _visibleIndices[row];
            var entry = FindLocked(index);
            int oy = (int)MathF.Round(cursor);
            cursor += GetRowFactor(index) * (OptionHeight + Spacing);

            if (entry != null && entry.Stage == StageGrow)
            {
                continue;
            }

            var rect = new Rectangle(X + PaddingX, _panelTop + oy, Width - 2 * PaddingX, OptionHeight);

            if (rect.Contains(position) && position.Y >= _panelTop && position.Y < _panelTop + _fullHeight)
            {
                return index;
            }
        }

        return null;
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

        UpdateLockedEntries();
    }

    public void DrawIcon(SpriteBatch spriteBatch, MouseState mouseState)
    {
        bool hovered = IconRect.Contains(mouseState.Position);
        float targetScale = hovered ? IconHoverScaleTarget : 1f;
        _iconHoverScale += (targetScale - _iconHoverScale) * IconHoverLerpSpeed;

        if (_iconTexture != null)
        {
            var iconCenter = new Vector2(
                IconRect.X + IconRect.Width / 2f,
                IconRect.Y + IconRect.Height / 2f);

            float rotation = MathF.Sin(_iconWobbleTime) * IconWobbleMaxAngle * _animation;
            // A textura tem 2 frames lado a lado: [0] normal, [1] cadeado.
            int frameWidth = _iconTexture.Width / 2;
            var frameRect = new Rectangle(_locked ? frameWidth : 0, 0, frameWidth, _iconTexture.Height);
            var origin = new Vector2(frameWidth / 2f, _iconTexture.Height / 2f);
            float fitScale = IconRect.Width / (float)frameWidth;

            spriteBatch.Draw(
                _iconTexture,
                iconCenter,
                frameRect,
                Color.White,
                rotation,
                origin,
                fitScale * _iconHoverScale,
                SpriteEffects.None,
                0f);

            DrawIconBadge(spriteBatch, iconCenter);
            return;
        }

        var text = "UPG";
        var size = _font.MeasureString(text);
        var pos = new Vector2(
            IconRect.X + (IconRect.Width - size.X) / 2f,
            IconRect.Y + (IconRect.Height - size.Y) / 2f);
        spriteBatch.DrawString(_font, text, pos, Color.White);

        DrawIconBadge(spriteBatch, new Vector2(IconRect.X + IconRect.Width / 2f, IconRect.Y + IconRect.Height / 2f));
    }

    private void DrawIconBadge(SpriteBatch spriteBatch, Vector2 iconCenter)
    {
        if (_animation <= 0f)
        {
            _clickBadgeBounds = Rectangle.Empty;
            _incomeBadgeBounds = Rectangle.Empty;
            return;
        }

        int totalQuantity = 0;
        foreach (var kv in _quantities)
        {
            totalQuantity += kv.Value;
        }

        double pointsPerSecond = GetTotalPointsPerSecond();
        bool hasAutoClick = HasPurchasedAutoClick();

        if (totalQuantity <= 0 && !hasAutoClick && !_hasClicked)
        {
            _clickBadgeBounds = Rectangle.Empty;
            _incomeBadgeBounds = Rectangle.Empty;
            return;
        }

        float incomeTarget = pointsPerSecond > 0.0001 ? 1f : 0f;
        _incomeVisibility += (incomeTarget - _incomeVisibility) * (incomeTarget > _incomeVisibility ? 0.35f : 0.12f);

        if (Math.Abs(incomeTarget - _incomeVisibility) < 0.01f)
        {
            _incomeVisibility = incomeTarget;
        }

        bool showIncome = _incomeVisibility > 0f;

        float sideGap = 14f * _uiScale;
        float badgeGap = 8f * _uiScale;
        float badgeTextScale = 0.32f * _uiScale;

        string clickText = GetTotalBonusText() + " /c";
        string incomeText = $"+{FormatDecimal(pointsPerSecond)} /s";
        var clickTextSize = _font.MeasureString(clickText) * badgeTextScale;
        var incomeTextSize = _font.MeasureString(incomeText) * badgeTextScale;

        int targetClickWidth = (int)MathF.Ceiling(Math.Max(IconBadgeHeight, clickTextSize.X + IconBadgeHorizontalPadding));
        int targetIncomeWidth = (int)MathF.Ceiling(Math.Max(IconBadgeHeight, incomeTextSize.X + IconBadgeHorizontalPadding));

        if (_badgeDisplayWidth < 0f)
        {
            _badgeDisplayWidth = targetClickWidth;
        }
        else
        {
            _badgeDisplayWidth += (targetClickWidth - _badgeDisplayWidth) * BadgeWidthLerpSpeed;
        }

        if (_incomeBadgeDisplayWidth < 0f)
        {
            _incomeBadgeDisplayWidth = targetIncomeWidth;
        }
        else
        {
            _incomeBadgeDisplayWidth += (targetIncomeWidth - _incomeBadgeDisplayWidth) * BadgeWidthLerpSpeed;
        }

        int clickBadgeWidth = (int)MathF.Round(_badgeDisplayWidth);
        int incomeBadgeWidth = (int)MathF.Round(_incomeBadgeDisplayWidth);
        EnsureBadgeTexture(clickText, clickBadgeWidth);
        EnsureIncomeBadgeTexture(incomeText, incomeBadgeWidth);

        float eased = 1f - MathF.Pow(1f - _animation, 3f);
        float alpha = _animation;

        float clickRestX = iconCenter.X + IconRect.Width / 2f + sideGap + clickBadgeWidth / 2f;
        float incomeRestX = clickRestX + clickBadgeWidth / 2f + badgeGap + incomeBadgeWidth / 2f;
        float clickX = MathHelper.Lerp(iconCenter.X, clickRestX, eased);
        float incomeX = MathHelper.Lerp(iconCenter.X, incomeRestX, eased);

        var clickCenter = new Vector2(clickX, iconCenter.Y);
        var incomeCenter = new Vector2(incomeX, iconCenter.Y);
        _clickBadgeBounds = new Rectangle(
            (int)MathF.Round(clickCenter.X - clickBadgeWidth / 2f),
            (int)MathF.Round(clickCenter.Y - IconBadgeHeight / 2f),
            clickBadgeWidth,
            IconBadgeHeight);
        _incomeBadgeBounds = showIncome
            ? new Rectangle(
                (int)MathF.Round(incomeCenter.X - incomeBadgeWidth / 2f),
                (int)MathF.Round(incomeCenter.Y - IconBadgeHeight / 2f),
                incomeBadgeWidth,
                IconBadgeHeight)
            : Rectangle.Empty;

        var clickOrigin = new Vector2(_iconBadgeTexture.Width / 2f, _iconBadgeTexture.Height / 2f);
        var incomeOrigin = new Vector2(_incomeBadgeTexture.Width / 2f, _incomeBadgeTexture.Height / 2f);
        spriteBatch.Draw(_iconBadgeTexture, clickCenter, null, Color.White * alpha, 0f, clickOrigin, 1f, SpriteEffects.None, 0f);
        float incomeAlpha = alpha * _incomeVisibility;

        if (showIncome)
        {
            spriteBatch.Draw(_incomeBadgeTexture, incomeCenter, null, Color.White * incomeAlpha, 0f, incomeOrigin, 1f, SpriteEffects.None, 0f);
        }

        var clickTextPos = new Vector2(clickCenter.X - clickTextSize.X / 2f, clickCenter.Y - clickTextSize.Y / 2f);
        var incomeTextPos = new Vector2(incomeCenter.X - incomeTextSize.X / 2f, incomeCenter.Y - incomeTextSize.Y / 2f);
        spriteBatch.DrawString(_font, clickText, clickTextPos, TextColor * alpha, 0f, Vector2.Zero, badgeTextScale, SpriteEffects.None, 0f);

        if (showIncome)
        {
            spriteBatch.DrawString(_font, incomeText, incomeTextPos, TextColor * incomeAlpha, 0f, Vector2.Zero, badgeTextScale, SpriteEffects.None, 0f);
        }
    }

    private bool HasPurchasedAutoClick()
    {
        foreach (var pair in _upgradeStates)
        {
            if (pair.Value.Level > 0 &&
                _definitions.TryGetValue(pair.Key, out var definition) &&
                definition.AutoClicksPerSecondPerLevel > 0)
            {
                return true;
            }
        }

        return false;
    }

    private double GetTotalPointsPerSecond()
    {
        double total = 0;

        foreach (var pair in _upgradeStates)
        {
            if (pair.Value.Level <= 0 || !_definitions.TryGetValue(pair.Key, out var definition))
            {
                continue;
            }

            total += Math.Max(0, definition.PointsPerSecondPerLevel) * pair.Value.Level;
            total += Math.Max(0, definition.AutoClicksPerSecondPerLevel) * pair.Value.Level;
        }
        total += GetIncomeWorkerPointsPerSecond();
        total += GetManualPointsPerSecond();

        return double.IsFinite(total) ? Math.Max(0, total) : 0;
    }

    private double GetIncomeWorkerPointsPerSecond()
    {
        double total = 0;

        foreach (var worker in _workers)
        {
            if (worker.Remaining > 0)
            {
                total += worker.PointsPerSecond;
            }
        }

        return total;
    }

    private int GetIncomeWorkerCount()
    {
        int count = 0;

        foreach (var worker in _workers)
        {
            if (worker.Remaining > 0)
            {
                count++;
            }
        }

        return count;
    }

    private void EnsureBadgeTexture(string text, int width)
    {
        if (_iconBadgeTexture != null && _iconBadgeCachedText == text && _iconBadgeCachedWidth == width)
        {
            return;
        }

        _iconBadgeTexture = CreateRoundedGlassTexture(width, IconBadgeHeight, BgColor, IconBadgeHeight / 2, withHighlight: true);
        _iconBadgeCachedText = text;
        _iconBadgeCachedWidth = width;
    }

    private void EnsureIncomeBadgeTexture(string text, int width)
    {
        if (_incomeBadgeTexture != null && _incomeBadgeCachedWidth == width)
        {
            return;
        }

        _incomeBadgeTexture?.Dispose();
        _incomeBadgeTexture = CreateRoundedGlassTexture(width, IconBadgeHeight, BgColor, IconBadgeHeight / 2, withHighlight: true);
        _incomeBadgeCachedText = text;
        _incomeBadgeCachedWidth = width;
    }

    public void PrepareComposite(SpriteBatch spriteBatch, MouseState mouseState)
    {
        if (_animation <= 0f || _fullHeight <= 0 || _composited == null)
        {
            return;
        }

        var previousTargets = _device.GetRenderTargets();
        _device.SetRenderTarget(_composited);
        _device.Clear(Color.Transparent);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        DrawPanelBackground(spriteBatch, GetDisplayHeight());

        var mousePos = new Vector2(mouseState.Position.X, mouseState.Position.Y);
        float cursor = VerticalPadding - _scroll;

        for (int row = 0; row < _visibleIndices.Count; row++)
        {
            int i = _visibleIndices[row];
            var locked = FindLocked(i);
            int oy = (int)MathF.Round(cursor);
            cursor += GetRowFactor(i) * (OptionHeight + Spacing);

            if (locked != null && locked.Stage == StageGrow)
            {
                continue;
            }

            if (locked != null && locked.Stage != StageUnlock)
            {
                DrawLockedOption(spriteBatch, locked, oy);
                continue;
            }

            var optionRectScreen = new Rectangle(X + PaddingX, _panelTop + oy, Width - 2 * PaddingX, OptionHeight);
            bool hovered = locked == null && (!OperatingSystem.IsAndroid() || RawTouch.MouseActive) && optionRectScreen.Contains(mousePos);

            DrawOption(spriteBatch, i, oy, hovered);

            if (locked != null)
            {
                DrawLockedOption(spriteBatch, locked, oy);
            }
        }

        if (MaxScroll > 0)
        {
            int trackHeight = Math.Max(1, _fullHeight - 2 * VerticalPadding);
            int thumbHeight = Math.Min(trackHeight, Math.Max(S(24), (int)(trackHeight * (_fullHeight / (float)Math.Max(1, _contentHeight)))));
            int thumbY = VerticalPadding + (int)((trackHeight - thumbHeight) * (_scroll / (float)MaxScroll));
            int thumbWidth = Math.Max(3, S(4));
            ShapeRenderer.DrawFilledRectangle(spriteBatch, new Rectangle(Width - thumbWidth - S(3), thumbY, thumbWidth, thumbHeight), new Color(90, 90, 110, 140));
        }

        spriteBatch.End();
        _device.SetRenderTargets(previousTargets);
    }

    private void DrawOption(SpriteBatch spriteBatch, int i, int oy, bool hovered)
    {
        bool purchased = _quantities.TryGetValue(i, out int quantity) && quantity > 0;
        if (i == _workerIndex)
        {
            purchased = GetIncomeWorkerCount() > 0;
        }

        bool maxed = IsPurchaseBlocked(i);

        Texture2D optionTexture;
        if (maxed)
        {
            optionTexture = hovered ? _optionMaxedHoverTexture : _optionMaxedTexture;
        }
        else if (purchased)
        {
            optionTexture = hovered ? _optionPurchasedHoverTexture : _optionPurchasedTexture;
        }
        else
        {
            optionTexture = hovered ? _optionHoverTexture : _optionNormalTexture;
        }

        spriteBatch.Draw(optionTexture, new Vector2(PaddingX, oy), Color.White);

        Color labelColor = purchased || maxed ? PurchasedTextColor : TextColor;

        string label = GetLabel(i);
        var textSize = _font.MeasureString(label) * OptionTextScale;
        var textPos = new Vector2(PaddingX + 10, oy + OptionHeight / 2f - textSize.Y / 2f);
        spriteBatch.DrawString(
            _font,
            label,
            textPos,
            labelColor,
            0f,
            Vector2.Zero,
            OptionTextScale,
            SpriteEffects.None,
            0f);

        int cost = GetCost(i);
        bool atMax = IsMaxed(i);
        if (atMax || cost > 0)
        {
            string costText = atMax ? "MAX" : $"x{cost.ToString("N0", CostCulture)}";
            var costSize = _font.MeasureString(costText) * OptionTextScale;
            var costPos = new Vector2(
                Width - 2 * PaddingX - 10 - costSize.X,
                oy + OptionHeight / 2f - costSize.Y / 2f);

            spriteBatch.DrawString(_font, costText, costPos, labelColor, 0f, Vector2.Zero, OptionTextScale, SpriteEffects.None, 0f);
        }
    }

    private void DrawPanelBackground(SpriteBatch spriteBatch, int height)
    {
        if (height >= _fullHeight)
        {
            spriteBatch.Draw(_panelBgTexture, Vector2.Zero, Color.White);
            return;
        }

        if (height <= 0)
        {
            return;
        }

        int cap = Math.Max(1, Math.Min(PanelRadius, _fullHeight / 2));
        int topHeight = Math.Min(cap, height / 2);
        int bottomHeight = Math.Min(cap, height - topHeight);
        int middleHeight = height - topHeight - bottomHeight;

        spriteBatch.Draw(
            _panelBgTexture,
            new Rectangle(0, 0, Width, topHeight),
            new Rectangle(0, 0, Width, topHeight),
            Color.White);

        if (middleHeight > 0)
        {
            spriteBatch.Draw(
                _panelBgTexture,
                new Rectangle(0, topHeight, Width, middleHeight),
                new Rectangle(0, cap, Width, Math.Max(1, _fullHeight - 2 * cap)),
                Color.White);
        }

        spriteBatch.Draw(
            _panelBgTexture,
            new Rectangle(0, height - bottomHeight, Width, bottomHeight),
            new Rectangle(0, _fullHeight - bottomHeight, Width, bottomHeight),
            Color.White);
    }

    private void DrawLockedOption(SpriteBatch spriteBatch, LockedEntry entry, int oy)
    {
        if (_lockedOptionTexture == null)
        {
            return;
        }

        int optionWidth = _lockedOptionTexture.Width;
        var center = new Vector2(PaddingX + optionWidth / 2f, oy + OptionHeight / 2f);

        float baseAlpha = 1f;
        float lineExtent = 1f;
        float lockAlpha = 1f;
        float lockScale = 1f;
        float lockRotation = 0f;
        float lockOffsetX = 0f;
        float lockOffsetY = 0f;
        bool lockOpen = false;

        if (entry.Stage == StageReveal)
        {
            float p = entry.Progress;
            baseAlpha = Ease(p / 0.45f);
            lineExtent = EaseOut((p - 0.25f) / 0.5f);
            lockAlpha = Clamp01((p - 0.55f) / 0.15f);
            lockScale = EaseOutBack((p - 0.55f) / 0.45f);
        }
        else if (entry.Stage == StageLocked)
        {
            float decay = 1f - entry.Shake;
            float wave = MathF.Sin(entry.Shake * MathF.PI * 6f) * decay;
            lockRotation = wave * 0.4f;
            lockOffsetX = wave * 2.5f * _uiScale;
        }
        else if (entry.Stage == StageUnlock)
        {
            float u = entry.Progress;
            float hop = MathF.Sin(Clamp01(u / 0.3f) * MathF.PI);
            lockOpen = u >= 0.12f;
            lockScale = 1f + 0.25f * hop + 0.3f * Ease((u - 0.4f) / 0.6f);
            lockAlpha = 1f - Ease((u - 0.4f) / 0.45f);
            lockOffsetY = -6f * _uiScale * Ease((u - 0.3f) / 0.7f);
            lockRotation = -0.18f * hop;
            lineExtent = 1f - Ease(u / 0.5f);
            baseAlpha = 1f - Ease((u - 0.4f) / 0.6f);
        }

        var origin = new Vector2(_lockedOptionTexture.Width / 2f, _lockedOptionTexture.Height / 2f);
        spriteBatch.Draw(_lockedOptionTexture, center, null, Color.White.WithAlpha(baseAlpha), 0f, origin, 1f, SpriteEffects.None, 0f);

        DrawLockLines(spriteBatch, center, optionWidth, oy, lineExtent, baseAlpha);

        if (lockAlpha > 0f && lockScale > 0f)
        {
            var anchor = new Vector2(MathF.Round(center.X), MathF.Round(center.Y));
            DrawLockPlate(spriteBatch, anchor, lockAlpha * baseAlpha, lockScale);

            var lockCenter = new Vector2(MathF.Round(anchor.X + lockOffsetX), MathF.Round(anchor.Y + lockOffsetY));
            DrawLock(spriteBatch, lockCenter, lockOpen, lockAlpha, lockScale, lockRotation);
        }
    }

    private void DrawLockLines(SpriteBatch spriteBatch, Vector2 center, int optionWidth, int oy, float extent, float alpha)
    {
        if (extent <= 0f || alpha <= 0f || _softLineTexture == null)
        {
            return;
        }

        float inset = OptionRadius * 0.3f + BorderThickness;
        float left = PaddingX + inset;
        float right = PaddingX + optionWidth - inset;
        float top = oy + inset;
        float bottom = oy + OptionHeight - inset;
        float thickness = Math.Max(1.6f, 2f * _uiScale);
        float gap = (_lockPlateTexture != null ? _lockPlateTexture.Width / 2f : 0f) + 4f * _uiScale;
        var color = LockedLineColor.WithAlpha(alpha * 0.75f);

        _lineCorners[0] = new Vector2(left, top);
        _lineCorners[1] = new Vector2(right, top);
        _lineCorners[2] = new Vector2(left, bottom);
        _lineCorners[3] = new Vector2(right, bottom);

        for (int i = 0; i < _lineCorners.Length; i++)
        {
            Vector2 corner = _lineCorners[i];
            Vector2 toCenter = center - corner;
            float distance = toCenter.Length();

            if (distance <= gap)
            {
                continue;
            }

            Vector2 end = corner + toCenter / distance * (distance - gap) * extent;
            DrawSoftLine(spriteBatch, corner, end, color, thickness);
        }
    }

    private void DrawSoftLine(SpriteBatch spriteBatch, Vector2 start, Vector2 end, Color color, float thickness)
    {
        Vector2 edge = end - start;
        float length = edge.Length();

        if (length < 0.5f)
        {
            return;
        }

        float angle = MathF.Atan2(edge.Y, edge.X);

        spriteBatch.Draw(
            _softLineTexture,
            start,
            null,
            color,
            angle,
            new Vector2(0f, 2f),
            new Vector2(length / _softLineTexture.Width, thickness * 0.5f),
            SpriteEffects.None,
            0f);
    }

    private void DrawLockPlate(SpriteBatch spriteBatch, Vector2 center, float alpha, float scale)
    {
        if (_lockPlateTexture == null || alpha <= 0f)
        {
            return;
        }

        var origin = new Vector2(_lockPlateTexture.Width / 2f, _lockPlateTexture.Height / 2f);
        var shadowOffset = new Vector2(0f, MathF.Round(2f * _uiScale * scale));
        spriteBatch.Draw(_lockPlateTexture, center + shadowOffset, null, LockPlateShadowColor.WithAlpha(alpha * 0.3f), 0f, origin, scale * 1.1f, SpriteEffects.None, 0f);
        spriteBatch.Draw(_lockPlateTexture, center, null, Color.White.WithAlpha(alpha), 0f, origin, scale, SpriteEffects.None, 0f);
    }

    private void DrawLock(SpriteBatch spriteBatch, Vector2 center, bool open, float alpha, float scale, float rotation)
    {
        var texture = open ? _lockOpenTexture : _lockClosedTexture;

        if (texture == null)
        {
            return;
        }

        var origin = new Vector2(texture.Width / 2f, MathF.Round(texture.Height * 0.58f));
        spriteBatch.Draw(texture, center, null, Color.White.WithAlpha(alpha), rotation, origin, scale, SpriteEffects.None, 0f);
    }

    private Texture2D CreateLockTexture(int size, bool open)
    {
        size = Math.Max(size, 2);

        float l = size;
        float bodyTop = 0.52f * l;
        float bodyBottom = 0.98f * l;
        float bodyCenterX = l / 2f;
        float bodyCenterY = (bodyTop + bodyBottom) / 2f;
        float bodyHalfW = 0.34f * l;
        float bodyHalfH = (bodyBottom - bodyTop) / 2f;
        float bodyRadius = 0.12f * l;

        float arcRadius = 0.17f * l;
        float stroke = Math.Max(1.8f, 0.12f * l);
        float arcCenterX = l / 2f;
        float arcCenterY = (open ? 0.26f : 0.40f) * l;
        float leftLegEnd = bodyTop + 0.02f * l;
        float rightLegEnd = open ? arcCenterY + 0.10f * l : leftLegEnd;

        float keyCircleY = bodyTop + 0.15f * l;
        float keyCircleRadius = 0.07f * l;
        float keySlotY = bodyTop + 0.26f * l;
        float keySlotHalfW = Math.Max(0.6f, 0.03f * l);
        float keySlotHalfH = 0.07f * l;

        var data = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                float bodyDist = RoundedBoxSdf(px - bodyCenterX, py - bodyCenterY, bodyHalfW, bodyHalfH, bodyRadius);
                float bodyCoverage = MathHelper.Clamp(0.5f - bodyDist, 0f, 1f);

                float dx = px - arcCenterX;
                float dy = py - arcCenterY;
                float shackleDist;

                if (dy < 0f)
                {
                    shackleDist = Math.Abs(MathF.Sqrt(dx * dx + dy * dy) - arcRadius);
                }
                else
                {
                    float legEnd = dx < 0f ? leftLegEnd : rightLegEnd;
                    float sideDist = Math.Abs(Math.Abs(dx) - arcRadius);
                    float beyond = Math.Max(0f, py - legEnd);
                    shackleDist = MathF.Sqrt(sideDist * sideDist + beyond * beyond);
                }

                float shackleCoverage = MathHelper.Clamp(0.5f - (shackleDist - stroke / 2f), 0f, 1f);

                float circleDx = px - bodyCenterX;
                float circleDy = py - keyCircleY;
                float circleDist = MathF.Sqrt(circleDx * circleDx + circleDy * circleDy) - keyCircleRadius;
                float slotDist = RoundedBoxSdf(px - bodyCenterX, py - keySlotY, keySlotHalfW, keySlotHalfH, keySlotHalfW * 0.6f);
                float keyCoverage = MathHelper.Clamp(0.5f - Math.Min(circleDist, slotDist), 0f, 1f) * bodyCoverage;

                float coverage = Math.Max(bodyCoverage, shackleCoverage);

                if (coverage <= 0f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float vertical = MathHelper.Clamp((py - bodyTop) / (bodyBottom - bodyTop), 0f, 1f);
                float bodyShare = bodyCoverage / coverage;

                float r = MathHelper.Lerp(LockShackleColor.R, MathHelper.Lerp(LockBodyTopColor.R, LockBodyBottomColor.R, vertical), bodyShare) / 255f;
                float g = MathHelper.Lerp(LockShackleColor.G, MathHelper.Lerp(LockBodyTopColor.G, LockBodyBottomColor.G, vertical), bodyShare) / 255f;
                float b = MathHelper.Lerp(LockShackleColor.B, MathHelper.Lerp(LockBodyTopColor.B, LockBodyBottomColor.B, vertical), bodyShare) / 255f;

                r = MathHelper.Lerp(r, LockKeyholeColor.R / 255f, keyCoverage);
                g = MathHelper.Lerp(g, LockKeyholeColor.G / 255f, keyCoverage);
                b = MathHelper.Lerp(b, LockKeyholeColor.B / 255f, keyCoverage);

                data[y * size + x] = new Color(
                    (byte)(MathHelper.Clamp(r, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(g, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(b, 0f, 1f) * 255f),
                    (byte)(coverage * 255f));
            }
        }

        var texture = new Texture2D(_device, size, size);
        texture.SetData(data);
        return texture;
    }

    public void Draw(SpriteBatch spriteBatch, MouseState mouseState)
    {
        UpdateHover(mouseState);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        DrawIcon(spriteBatch, mouseState);
        spriteBatch.End();

        if (_animation <= 0f || _fullHeight <= 0 || _composited == null)
        {
            DrawHitboxDebug(spriteBatch);
            return;
        }

        int visibleHeight = (int)(GetDisplayHeight() * _animation);
        if (visibleHeight <= 0)
        {
            DrawHitboxDebug(spriteBatch);
            return;
        }

        var sourceRect = new Rectangle(0, 0, Width, visibleHeight);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(_composited, new Vector2(X, _panelTop), sourceRect, Color.White);
        spriteBatch.End();

        DrawHitboxDebug(spriteBatch);
    }

    /// <summary>Quanto o cursor customizado se estende abaixo da ponta (px); os avisos desviam dele. 0 = cursor normal.</summary>
    public int CursorClearance { get; set; }

    public void DrawTooltips(SpriteBatch spriteBatch, MouseState mouseState)
    {
        DrawHoverTooltip(spriteBatch, mouseState);
        DrawBadgeHoverTooltip(spriteBatch, mouseState);
    }

    private int GetTooltipY(int pointerY, int tooltipHeight)
    {
        int y;

        if (OperatingSystem.IsAndroid())
        {
            y = pointerY - tooltipHeight - S(48);

            if (y < 4)
            {
                y = pointerY + S(48);
            }
        }
        else
        {
            y = pointerY + 20 + CursorClearance;

            // Sem espaco embaixo do foguete: poe o aviso acima da ponta (o foguete so se estende pra baixo).
            if (CursorClearance > 0 && y + tooltipHeight > _device.Viewport.Height - 4)
            {
                y = pointerY - tooltipHeight - 8;
            }
        }

        return Math.Max(4, Math.Min(y, _device.Viewport.Height - tooltipHeight - 4));
    }

    private void DrawBadgeHoverTooltip(SpriteBatch spriteBatch, MouseState mouseState)
    {
        if (!Visible || _animation < 1f || _fullHeight <= 0)
        {
            return;
        }

        string text;

        if (_clickBadgeBounds.Contains(mouseState.Position))
        {
            text = GetTotalBonusText() + " por click";
        }
        else if (_incomeBadgeBounds.Contains(mouseState.Position))
        {
            text = $"+{FormatDecimal(GetTotalPointsPerSecond())} por segundo";
        }
        else
        {
            return;
        }

        float scale = 0.36f * _uiScale;
        int padX = S(14);
        int padY = S(10);
        int radius = S(16);
        float lineHeight = _font.LineSpacing * scale;
        int width = (int)MathF.Ceiling(_font.MeasureString(text).X * scale) + padX * 2;
        int height = (int)MathF.Ceiling(lineHeight) + padY * 2;

        if (_tooltipTexture == null || _tooltipW != width || _tooltipH != height)
        {
            _tooltipTexture?.Dispose();
            _tooltipTexture = CreateRoundedGlassTexture(width, height, new Color(195, 220, 255, 248), radius, withHighlight: true);
            _tooltipW = width;
            _tooltipH = height;
        }

        int x = Math.Max(4, Math.Min(mouseState.X + 16, _device.Viewport.Width - width - 4));
        int y = GetTooltipY(mouseState.Y, height);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(_tooltipTexture, new Vector2(x, y), Color.White);
        spriteBatch.DrawString(_font, text, new Vector2(x + padX, y + padY), TextColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        spriteBatch.End();
    }

    private void DrawHitboxDebug(SpriteBatch spriteBatch)
    {
        if (!Hitbox.DebugVisible)
        {
            return;
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        ShapeRenderer.DrawRectangleBorder(spriteBatch, IconRect, Color.Cyan, 2);

        if (Visible && _animation > 0f && _fullHeight > 0)
        {
            int visibleHeight = (int)(GetDisplayHeight() * _animation);
            ShapeRenderer.DrawRectangleBorder(spriteBatch, new Rectangle(X, _panelTop, Width, visibleHeight), Color.Orange, 2);

            float cursor = VerticalPadding - _scroll;

            for (int row = 0; row < _visibleIndices.Count; row++)
            {
                int index = _visibleIndices[row];
                var entry = FindLocked(index);
                int oy = (int)MathF.Round(cursor);
                cursor += GetRowFactor(index) * (OptionHeight + Spacing);

                if (entry != null && entry.Stage == StageGrow)
                {
                    continue;
                }

                var rect = new Rectangle(X + PaddingX, _panelTop + oy, Width - 2 * PaddingX, OptionHeight);

                if (rect.Bottom <= _panelTop + visibleHeight)
                {
                    ShapeRenderer.DrawRectangleBorder(spriteBatch, rect, Color.Lime, 2);
                }
            }
        }

        spriteBatch.End();
    }

    private double GetClickBonusTotal(int index, int level)
    {
        if (level <= 0 || !_definitions.TryGetValue(index, out var definition))
        {
            return 0;
        }

        if (definition.ClickBonusFunction != null)
        {
            try
            {
                double value = definition.ClickBonusFunction(level);
                return double.IsFinite(value) ? Math.Max(0, value) : 0;
            }
            catch (Exception ex)
            {
                System.Console.Error.WriteLine($"[Upgrades] ClickBonusFunction de '{definition.Id}' lançou exceção: {ex}");
                return 0;
            }
        }

        return definition.ClickBonusPerLevel > 0 ? definition.ClickBonusPerLevel * level : 0;
    }

    private double GetTotalClickBonus()
    {
        double total = 0;

        foreach (var pair in _upgradeStates)
        {
            total += GetClickBonusTotal(pair.Key, pair.Value.Level);
        }

        return total;
    }

    private static string FormatDecimal(double value)
    {
        return value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
    }

    private int GetCost(int index)
    {
        if (!_definitions.TryGetValue(index, out var definition) || IsMaxed(index))
        {
            return 0;
        }

        int level = GetLevelByIndex(index);
        long cost = (long)definition.BaseCost + (long)definition.CostPerLevel * level;

        if (definition.CostFunction != null)
        {
            try
            {
                cost = definition.CostFunction(level);
            }
            catch (Exception ex)
            {
                System.Console.Error.WriteLine($"[Upgrades] CostFunction de '{definition.Id}' lançou exceção: {ex}");
            }
        }

        return (int)Math.Clamp(cost, 0L, (long)int.MaxValue);
    }

    private string GetBonusText(int index, int quantity)
    {
        double total = GetClickBonusTotal(index, quantity);

        if (total <= 0)
        {
            return string.Empty;
        }

        string formatted = total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        return $"+{formatted}";
    }

    private string GetTotalBonusText()
    {
        double total = 1;
        foreach (var kv in _quantities)
        {
            total += GetClickBonusTotal(kv.Key, kv.Value);
        }

        string formatted = total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        return $"+{formatted}";
    }

    private void UpdateHover(MouseState mouseState)
    {
        int newIndex = GetOptionIndexAt(mouseState.Position) ?? -1;

        if (newIndex >= 0 && FindLocked(newIndex) != null)
        {
            newIndex = -1;
        }

        if (newIndex != _hoverIndex)
        {
            _hoverIndex = newIndex;
            _hoverStartMs = Environment.TickCount64;
            _tooltipSuppressed = false;
        }
    }

    public void HandleRightClick(Point position)
    {
        if (GetOptionIndexAt(position) != null)
        {
            _tooltipSuppressed = !_tooltipSuppressed;
        }
    }

    private void DrawHoverTooltip(SpriteBatch spriteBatch, MouseState mouseState)
    {
        if (_hoverIndex < 0 || _tooltipSuppressed || _animation < 1f || Environment.TickCount64 - _hoverStartMs < TooltipDelayMs)
        {
            return;
        }

        if (OperatingSystem.IsAndroid() && !RawTouch.MouseActive && !LongPressActive)
        {
            return;
        }

        _quantities.TryGetValue(_hoverIndex, out int quantity);

        var lines = new List<string>();
        if (_hoverIndex != _workerIndex)
        {
            lines.Add($"Você tem: {quantity}");
        }

        string bonus = GetBonusText(_hoverIndex, quantity);
        if (!string.IsNullOrEmpty(bonus))
        {
            lines.Add($"Bônus: {bonus}");
        }

        if (_definitions.TryGetValue(_hoverIndex, out var hoveredDefinition))
        {
            if (hoveredDefinition.PointsPerSecondPerLevel > 0 && quantity > 0)
            {
                string passive = (hoveredDefinition.PointsPerSecondPerLevel * quantity).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
                lines.Add($"Passivo: +{passive}/s");
            }

            if (hoveredDefinition.AutoClicksPerSecondPerLevel > 0 && quantity > 0)
            {
                lines.Add($"Bônus: +{FormatDecimal(hoveredDefinition.AutoClicksPerSecondPerLevel * quantity)} por segundo");
            }

            if (_hoverIndex == _workerIndex)
            {
                lines.Add(WorkerLimitEnabled
                    ? $"Ativos: {GetIncomeWorkerCount()}/{UpgradeCatalog.MaxActiveWorkers}"
                    : $"Ativos: {GetIncomeWorkerCount()}");
            }

            if (hoveredDefinition.MaxLevel > 0)
            {
                lines.Add($"Nível: {quantity}/{hoveredDefinition.MaxLevel}");
            }

            if (_hoverIndex == _workerIndex)
            {
                string lifetime = UpgradeCatalog.WorkerLifetimeSeconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

                lines.Add(WorkerLifeEnabled
                    ? $"Dá um total aleatório de pontos durante {lifetime}s"
                    : "Dá pontos aleatórios por segundo, sem parar");

                if (WorkerLimitEnabled)
                {
                    lines.Add(WorkerLifeEnabled
                        ? $"Máximo de {UpgradeCatalog.MaxActiveWorkers} ativos - Cada um dura {lifetime}s"
                        : $"Máximo de {UpgradeCatalog.MaxActiveWorkers} ativos");
                }
                else
                {
                    lines.Add(WorkerLifeEnabled
                        ? $"Trabalhadores ilimitados - Cada um dura {lifetime}s"
                        : "Trabalhadores infinitos");
                }
            }
            else if (!string.IsNullOrWhiteSpace(hoveredDefinition.Description))
            {
                foreach (var descriptionLine in hoveredDefinition.Description.Split('\n'))
                {
                    lines.Add(descriptionLine.TrimEnd('\r'));
                }
            }
        }

        float scale = 0.36f * _uiScale;
        int padX = S(14);
        int padY = S(10);
        int lineGap = S(4);
        int radius = S(16);

        float lineH = _font.LineSpacing * scale;
        float textW = 0f;
        foreach (var line in lines)
        {
            textW = Math.Max(textW, _font.MeasureString(line).X * scale);
        }

        int w = (int)MathF.Ceiling(textW) + padX * 2;
        int h = (int)MathF.Ceiling(lineH * lines.Count + lineGap * (lines.Count - 1)) + padY * 2;

        if (_tooltipTexture == null || _tooltipW != w || _tooltipH != h)
        {
            _tooltipTexture?.Dispose();
            _tooltipTexture = CreateRoundedGlassTexture(w, h, new Color(195, 220, 255, 248), radius, withHighlight: true);
            _tooltipW = w;
            _tooltipH = h;
        }

        int x = Math.Max(4, Math.Min(mouseState.X + 16, _device.Viewport.Width - w - 4));
        int y = GetTooltipY(mouseState.Y, h);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(_tooltipTexture, new Vector2(x, y), Color.White);

        float ty = y + padY;
        foreach (var line in lines)
        {
            spriteBatch.DrawString(_font, line, new Vector2(x + padX, ty), TextColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            ty += lineH + lineGap;
        }
        spriteBatch.End();
    }

    private Texture2D CreateRoundedGlassTexture(int width, int height, Color fillColor, int radius, bool withHighlight, Color? borderColor = null)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);
        Color effectiveBorder = borderColor ?? OptionBorder;

        var data = new Color[width * height];
        float halfW = width / 2f;
        float halfH = height / 2f;
        float r = Math.Min(radius, Math.Min(halfW, halfH));

        int cornerSize = (int)MathF.Ceiling(r) + 1;
        float deepInside = BorderThickness + 1.5f;

        for (int y = 0; y < height; y++)
        {
            bool cornerY = y < cornerSize || y >= height - cornerSize;
            Color interiorColor = default;
            bool interiorReady = false;

            for (int x = 0; x < width; x++)
            {
                // Caminho rapido: o miolo (longe da borda e dos cantos) tem a mesma cor em toda a linha,
                // entao nao precisa calcular a distancia pixel a pixel.
                bool cornerX = x < cornerSize || x >= width - cornerSize;

                if (!(cornerX && cornerY))
                {
                    float edge = Math.Min(Math.Min(x + 0.5f, width - x - 0.5f), Math.Min(y + 0.5f, height - y - 0.5f));

                    if (edge > deepInside)
                    {
                        if (!interiorReady)
                        {
                            float fr = fillColor.R / 255f;
                            float fg = fillColor.G / 255f;
                            float fb = fillColor.B / 255f;

                            if (withHighlight)
                            {
                                float rowFactorFast = 1f - (y / (float)height) * 0.6f;
                                float highlightFast = MathHelper.Clamp((50f / 255f) * rowFactorFast, 0f, 1f);
                                fr = MathHelper.Lerp(fr, 1f, highlightFast);
                                fg = MathHelper.Lerp(fg, 1f, highlightFast);
                                fb = MathHelper.Lerp(fb, 1f, highlightFast);
                            }

                            interiorColor = new Color(
                                (byte)(MathHelper.Clamp(fr, 0f, 1f) * 255f),
                                (byte)(MathHelper.Clamp(fg, 0f, 1f) * 255f),
                                (byte)(MathHelper.Clamp(fb, 0f, 1f) * 255f),
                                (byte)(MathHelper.Clamp(fillColor.A / 255f, 0f, 1f) * 255f));
                            interiorReady = true;
                        }

                        data[y * width + x] = interiorColor;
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

                if (withHighlight)
                {
                    float rowFactor = 1f - (y / (float)height) * 0.6f;
                    float highlightAlpha = MathHelper.Clamp((50f / 255f) * rowFactor, 0f, 1f) * fillCoverage;
                    rF = MathHelper.Lerp(rF, 1f, highlightAlpha);
                    gF = MathHelper.Lerp(gF, 1f, highlightAlpha);
                    bF = MathHelper.Lerp(bF, 1f, highlightAlpha);
                }

                float insetCoverage = MathHelper.Clamp(0.5f - (dist + BorderThickness), 0f, 1f);
                float ringCoverage = MathHelper.Clamp(fillCoverage - insetCoverage, 0f, 1f);

                if (ringCoverage > 0f && effectiveBorder.A > 0)
                {
                    float borderA = effectiveBorder.A / 255f;
                    rF = MathHelper.Lerp(rF, effectiveBorder.R / 255f, ringCoverage * borderA);
                    gF = MathHelper.Lerp(gF, effectiveBorder.G / 255f, ringCoverage * borderA);
                    bF = MathHelper.Lerp(bF, effectiveBorder.B / 255f, ringCoverage * borderA);
                    aF = MathHelper.Lerp(aF, 1f, ringCoverage * borderA);
                }

                byte outA = (byte)(MathHelper.Clamp(aF, 0f, 1f) * fillCoverage * 255f);
                data[y * width + x] = new Color(
                    (byte)(MathHelper.Clamp(rF, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(gF, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(bF, 0f, 1f) * 255f),
                    outA);
            }
        }

        var texture = new Texture2D(_device, width, height);
        texture.SetData(data);
        return texture;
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

public sealed class UpgradeInfo
{
    public int Number { get; set; }
    public string Id { get; set; }
    public string Name { get; set; }
    public int Level { get; set; }
    public int MaxLevel { get; set; }
    public bool Hidden { get; set; }
}

public static class UpgradeCatalog
{
    public const string ClickAprimorado = "base.clique_aprimorado";
    public const string PequenoAutoClick = "base.pequeno_auto_click";
    public const string CliquePotente = "base.clique_potente";
    public const string AutoClickMedio = "base.auto_click_medio";
    public const string MegaClick = "base.mega_click";
    public const string Worker = "base.contratar_trabalhador";
    public const string HoldClick = "base.click_ao_segurar";
    public const string AutoClick = "base.auto_click";
    public const string AutoBuyWorker = "base.auto_compra_trabalhador";
    public const string OfflineEarnings = "base.ganhos_offline";
    public const string MiniEvent = "base.trabalhador_mini_evento";
    public const string ImprovedTime = "base.tempo_aprimorado";

    private static readonly string[] DisplayOrder =
    {
        ClickAprimorado,
        HoldClick,
        PequenoAutoClick,
        CliquePotente,
        AutoClick,
        AutoClickMedio,
        MegaClick,
        Worker,
        AutoBuyWorker,
        OfflineEarnings,
        MiniEvent,
        ImprovedTime
    };

    private static readonly HashSet<string> CostUnlocked = new(StringComparer.Ordinal)
    {
        HoldClick,
        CliquePotente,
        AutoClick,
        AutoClickMedio,
        MegaClick
    };

    public static bool IsCostUnlocked(string id)
    {
        return id != null && CostUnlocked.Contains(id);
    }

    public static int GetDisplayRank(string id, int index)
    {
        int position = id == null ? -1 : Array.IndexOf(DisplayOrder, id);
        return position >= 0 ? position : DisplayOrder.Length + index;
    }

    public const int MaxActiveWorkers = 10;
    public const double WorkerLifetimeSeconds = 30.0;
    public const double WorkerAverageTotalPoints = 7500.0;
    public const double WorkerRewardLogStandardDeviation = 0.22;
    public const double WorkerRareRewardChance = 0.001;
    public const int WorkerLowRewardExclusive = 1000;
    public const int WorkerHighRewardThreshold = 20000;
    public const int WorkerHighRewardMaximum = 50000;
    public const string WorkerHighLuckAchievement = "worker_lucky_high";
    public const string WorkerLowLuckAchievement = "worker_lucky_low";
    public const double AutoBuyIntervalSeconds = 1.5;
    public const float HoldClickIntervalSeconds = 0.1f;

    private static Func<int, double> Stepped(double first, double step)
    {
        return level => level <= 0 ? 0 : first + step * (level - 1);
    }

    public static UpgradeDefinition[] Create()
    {
        return new[]
        {
            new UpgradeDefinition
            {
                Id = ClickAprimorado,
                Name = "Clique Aprimorado",
                Description = "Dá +0,1 ponto por clique",
                BaseCost = 20,
                CostPerLevel = 2,
                ClickBonusPerLevel = 0.1
            },
            new UpgradeDefinition
            {
                Id = PequenoAutoClick,
                Name = "Pequeno Auto Click",
                Description = "Dá +0,5 pontos por segundo",
                BaseCost = 70,
                CostPerLevel = 7,
                AutoClicksPerSecondPerLevel = 0.5,
                Requires = HoldClick,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = CliquePotente,
                Name = "Clique Potente",
                Description = "Dá +1,5 pontos por clique",
                BaseCost = 210,
                CostPerLevel = 21,
                ClickBonusFunction = Stepped(2, 1.5),
                Requires = PequenoAutoClick,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = AutoClickMedio,
                Name = "Auto Clicker Médio",
                Description = "Dá +0,75 pontos por segundo",
                BaseCost = 1890,
                CostPerLevel = 189,
                AutoClicksPerSecondPerLevel = 0.75,
                Requires = AutoClick,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = MegaClick,
                Name = "Mega Click",
                Description = "Dá +5 pontos por clique",
                BaseCost = 5670,
                CostPerLevel = 567,
                ClickBonusFunction = Stepped(4, 5),
                Requires = AutoClickMedio,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = Worker,
                Name = "Contratar Trabalhador",
                Description = "Dá um total aleatório de pontos durante 30s\nMáximo de 10 ativos",
                BaseCost = 6000,
                CostPerLevel = 0,
                Requires = MegaClick,
                RequiresLevel = 20
            },
            new UpgradeDefinition
            {
                Id = HoldClick,
                Name = "Click ao Segurar",
                Description = "Dá +1 ponto por clique\nSegure o botão para clicar repetidamente",
                BaseCost = 60,
                CostPerLevel = 0,
                ClickBonusPerLevel = 1,
                MaxLevel = 1,
                Requires = ClickAprimorado,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = AutoClick,
                Name = "Auto Click",
                Description = "Dá +1 ponto por segundo",
                BaseCost = 630,
                CostPerLevel = 63,
                AutoClicksPerSecondPerLevel = 1,
                Requires = CliquePotente,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = AutoBuyWorker,
                Name = "Auto Compra: Trabalhador",
                Description = "Contrata trabalhadores automaticamente",
                BaseCost = 8500,
                CostPerLevel = 0,
                MaxLevel = 1,
                Requires = Worker,
                RequiresLevel = 10
            },
            new UpgradeDefinition
            {
                Id = OfflineEarnings,
                Name = "Ganhos Offline",
                Description = "Rende pontos enquanto o jogo está fechado\nCada clique no botão principal soma +1 minuto",
                BaseCost = 11000,
                CostPerLevel = 0,
                MaxLevel = 1,
                Requires = AutoBuyWorker,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = MiniEvent,
                Name = "Trabalhador: Mini Evento",
                Description = "Trabalhadores coletam o mini evento ao passar por cima dele",
                BaseCost = 14000,
                CostPerLevel = 0,
                MaxLevel = 1,
                Requires = OfflineEarnings,
                RequiresLevel = 1
            },
            new UpgradeDefinition
            {
                Id = ImprovedTime,
                Name = "Tempo Aprimorado",
                Description = "Trabalhadores também ganham +30s de tempo offline\nsempre que dão pontos",
                BaseCost = 18000,
                CostPerLevel = 0,
                MaxLevel = 1,
                Requires = MiniEvent,
                RequiresLevel = 1
            }
        };
    }
}