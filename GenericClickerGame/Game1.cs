using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using GenericClickerGame.UI;
using GenericClickerGame.Text;
using GenericClickerGame.Graphics;
using GenericClickerGame.Mods;
using GenericClickerGame.Data;
using GenericClickerGame.Shapes;
using GenericClickerGame.Menus;
using Console = GenericClickerGame.Menus.Console;

namespace GenericClickerGame;

public class Game1 : Game, IGameContext
{
    private readonly GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch;
    private SpriteFont _defaultFont;

    private Background _background;

    private Texture2D _buttonSpriteSheet;
    private Button _button;
    private Rectangle _buttonRect;
    private Vector2 _scoreTextPosition;
    private float _scoreTextScale = 1f;
    private int _lastResponsiveWidth = -1;
    private int _lastResponsiveHeight = -1;

    private Upgrades _upgrades;
    private Menu _configMenu;

    private enum LastOpenedMenu
    {
        None,
        Upgrades,
        Config,
    }

    private LastOpenedMenu _lastOpenedMenu = LastOpenedMenu.None;
    private bool _previousUpgradesVisible;
    private bool _previousConfigMenuVisible;
    private const float IconHoldLockSeconds = 0.35f;
    private const int IconPressMarker = -2;
    private int _upgradePressIndex = -1;
    private int _configPressIndex = -1;
    private bool _configPressOnIcon;
    private Point _configPressStart;
    private Point _configLastPos;
    private int _iconHoldTarget;
    private float _iconHoldSeconds;
    private bool _iconHoldArmed;
    private bool _iconHoldDone;
    private bool _upgradesIconDeferred;
    private bool _configIconDeferred;
    private Point _upgradesIconLastPos;
    private Exit _exitHandler;
    private Controls _controls;
    private ControlsPanel _controlsPanel;
    private Console _console;
    private Settings _settings;
    private Achievements _achievements;
    private Statistics _statistics;
    private Events _events;
    private Inventory _inventory;
    private Info _info;
    private Image _image;
    private Home _home;
    private Streak _streak;
    private Texture2D _eventTexture;
    private MiniEvent _miniEvent;
    private NewYearEffect _newYear;
    private MiniEventBonusEffect _miniEventBonus;
    private int _hatsCheckedVersion;

    private bool _reopenConfigMenuOnReturn;
    private bool _reopenHomeOnReturn;
    private bool _consoleEnabled;
    private Shortcuts _shortcuts;
    private bool _previousFullScreenMenuOpen;

    private long _score = 0;
    private bool _saveLoaded;
    private readonly Offline _offline = new();
    private static readonly int MaxMainButtonSize = OperatingSystem.IsAndroid() ? 1400 : 550;
    private static readonly float MaxScoreTextScale = OperatingSystem.IsAndroid() ? 2.4f : 1.1f;

    private readonly GenericClickerGame.Graphics.Effect _effect = new();

    private KeyboardState _previousKeyboardState;
    private MouseState _previousMouseState;
    private MouseState _androidPointerState;

    private const string ScoreTextKey = "__score__";

    private readonly Dictionary<string, SpriteFont> _fonts = new();
    private readonly List<PendingText> _pendingTexts = new();
    private readonly List<PendingRect> _pendingRects = new();
    private Texture2D _uiPixel;
    private readonly Update _update = new();

    private float _startupFadeAlpha = 1f;
    private const float StartupFadeSpeed = 1.8f / 255f;

    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_SetHint")]
    private static extern int SDL_SetHint(string name, string value);

    private const string SdlHintNoCloseOnAltF4 = "SDL_WINDOWS_NO_CLOSE_ON_ALT_F4";

    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetWindowFlags")]
    private static extern uint SDL_GetWindowFlags(IntPtr window);

    private const uint SdlWindowInputFocus = 0x00000200;

    private bool _introFocusReached;

    private bool WindowHasRealFocus()
    {
        try
        {
            return (SDL_GetWindowFlags(Window.Handle) & SdlWindowInputFocus) != 0;
        }
        catch
        {
            return true;
        }
    }

    private class PendingText
    {
        public string Text;
        public Vector2 Position;
        public Color Color;
        public float Scale;
        public string FontKey;
        public TextAnchor Anchor;
        public string Key;
        public bool Persistent;
        public DateTime ExpiresAt;
    }

    private class PendingRect
    {
        public Rectangle Rect;
        public Color Color;
        public string Key;
        public bool Persistent;
        public DateTime ExpiresAt;
    }

    public event EventHandler<EventArgs> OnButtonClicked;
    public event EventHandler<EventArgs> OnScoreChanged;
    public event EventHandler<EventArgs> OnGameInitialized;
    public event EventHandler<EventArgs> OnGameUnloading;

    internal Button MainButton => _button;

    IBackground IGameContext.Background => _background;

    IUpgrades IGameContext.Upgrades => _upgrades;

    public Game1()
    {
        TryDisableNativeAltF4Close();

        _graphics = new GraphicsDeviceManager(this);

        Content.RootDirectory = "Content";
        IsMouseVisible = false;

        Window.Title = "Generic Clicker Game";
    }

    private static void TryDisableNativeAltF4Close()
    {
        try
        {
            SDL_SetHint(SdlHintNoCloseOnAltF4, "1");
        }
        catch
        {
        }
    }

    private static int DesktopWindowHeight(DisplayMode mode) => mode.Height + 1;

    protected override void Initialize()
    {
        Exiting += (s, e) =>
        {
            if (_saveLoaded)
            {
                WriteProgress();
            }
        };

        if (OperatingSystem.IsAndroid())
        {
            _graphics.IsFullScreen = true;

            Deactivated += (s, e) =>
            {
                if (_saveLoaded)
                {
                    SaveUpgradeStates();
                }
            };
        }
        else
        {
            var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            Window.IsBorderless = true;
            _graphics.IsFullScreen = false;
            _graphics.PreferredBackBufferWidth = mode.Width;
            _graphics.PreferredBackBufferHeight = DesktopWindowHeight(mode);
            _graphics.ApplyChanges();
            Window.Position = Point.Zero;

            Activated += (s, e) =>
            {
                var currentMode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;

                int targetHeight = DesktopWindowHeight(currentMode);

                bool sizeChanged = _graphics.PreferredBackBufferWidth != currentMode.Width
                    || _graphics.PreferredBackBufferHeight != targetHeight
                    || GraphicsDevice.Viewport.Width != currentMode.Width
                    || GraphicsDevice.Viewport.Height != targetHeight;

                if (sizeChanged)
                {
                    _graphics.PreferredBackBufferWidth = currentMode.Width;
                    _graphics.PreferredBackBufferHeight = targetHeight;
                    _graphics.ApplyChanges();
                }

                if (Window.Position != Point.Zero)
                {
                    Window.Position = Point.Zero;
                }

                if (sizeChanged)
                {
                    ApplyResponsiveLayout(true);
                }
            };
        }

        OnScoreChanged += (s, e) => UpdateScoreDisplay();
        OnScoreChanged += (s, e) => _achievements?.UpdateScore(_score);

        Save.Hook(this);
        Save.GameVersion = Info.CurrentGameVersion;

        base.Initialize();
    }

    protected override void LoadContent()
    {
        Log.StartSession();
        _score = Save.LoadScore();

        if (OperatingSystem.IsAndroid())
        {
            LoadAndroidKeyboardRatio();
        }

        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _defaultFont = Content.Load<SpriteFont>("Fonts/Font");
        _fonts["default"] = _defaultFont;

        var consoleFont = Content.Load<SpriteFont>("Fonts/ConsoleFont");
        _fonts["console"] = consoleFont;

        _uiPixel = new Texture2D(GraphicsDevice, 1, 1);
        _uiPixel.SetData(new[] { Color.White });

        ShapeRenderer.Invalidate();
        GraphicsDevice.DeviceReset += (s, e) => RestoreGpuResources();

        _background = new Background(GraphicsDevice);

        _buttonSpriteSheet = Content.Load<Texture2D>("UI/Button");
        var upgradesIconTexture = Content.Load<Texture2D>("UI/Upgrades");
        var menuIconTexture = Content.Load<Texture2D>("UI/Menu");
        var closeIconTexture = Content.Load<Texture2D>("UI/Close");
        var statisticsIconTexture = Content.Load<Texture2D>("UI/Statistics");
        var infoIconTexture = Content.Load<Texture2D>("UI/Info");

        _buttonRect = new Rectangle(0, 0, 1, 1);
        _button = new Button(_buttonSpriteSheet, 160, 160, 115, 5, 4, 17f, _buttonRect);

        _upgrades = new Upgrades(
            GraphicsDevice,
            _defaultFont,
            new List<string>
            {
                "Clique Aprimorado",
                "Pequeno Auto Click",
                "Clique Potente",
                "Auto Clicker Médio",
                "Mega Click",
                "Contratar Trabalhador",
                "Click ao Segurar",
                "Auto Click",
                "Auto Compra: Trabalhador",
                "Ganhos Offline",
                "Trabalhador: Mini Evento",
                "Tempo Aprimorado",
            },
            iconTexture: upgradesIconTexture);

        _upgrades.AchievementUnlocker = id => _achievements?.UnlockById(id);
        _upgrades.WorkerTexture = Content.Load<Texture2D>("Assets/Worker");

        _configMenu = Menu.CreateMirroredFromUpgrades(
            GraphicsDevice,
            _defaultFont,
            new List<string> { "Configurações", "Controles", "Conquistas", "Inventário", "Eventos", "Sair" },
            GraphicsDevice.Viewport.Width,
            menuIconTexture);

        _exitHandler = new Exit(GraphicsDevice, _defaultFont, _defaultFont);
        _controlsPanel = new ControlsPanel(
            GraphicsDevice,
            _defaultFont,
            key => _settings.GetToggle(key),
            () => _upgrades.AutoBuyWorkerPurchased,
            () => _upgrades.AutoBuyWorkerActive);
        _exitHandler.ExitConfirmed += () =>
        {
            Save.SaveScore(_score);
            _offline.Save();
            WriteProgress();
        };

        _console = new Console(GraphicsDevice, consoleFont)
        {
            ScoreProvider = GetCurrentScore,
            BottomObstacle = () => _update.Bounds,
            ScoreSetter = SetScore,
            UpgradesResetter = ResetUpgrades,
            UpgradesListProvider = () => _upgrades?.GetUpgradeInfos(),
            SingleUpgradeResetter = ResetSingleUpgrade,
            SingleUpgradeGiver = GiveSingleUpgrade,
            AchievementsResetter = ResetAchievements,
            SettingsResetter = () => _settings?.ResetToDefaults(),
            AchievementsProvider = () => _achievements?.All,
            SingleAchievementResetter = n => _achievements.ResetOne(n),
            SingleAchievementGiver = n => _achievements.GiveOne(n),
            WorkerLimitProvider = () => _upgrades?.WorkerLimitEnabled ?? true,
            WorkerLimitSetter = enabled =>
            {
                _upgrades?.SetWorkerLimitEnabled(enabled);
                SaveUpgradeStates();
            },
            WorkerLifeProvider = () => _upgrades?.WorkerLifeEnabled ?? true,
            WorkerLifeSetter = enabled =>
            {
                _upgrades?.SetWorkerLifeEnabled(enabled);
                SaveUpgradeStates();
            },
            ExitCommandRequested = DisableConsole,
            PointerBlocked = point => (_configMenu?.HitsIconOrPanel(point) ?? false) || (_upgrades?.HitsIconOrPanel(point) ?? false),
            LeftObstacle = () => _upgrades?.IconRect ?? Rectangle.Empty,
            RightObstacle = () => _configMenu?.IconRect ?? Rectangle.Empty,
        };

        _settings = new Settings(
            GraphicsDevice,
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            closeIconTexture,
            statisticsIconTexture,
            infoIconTexture);

        NetworkPolicy.AllowMobileData = () => _settings.GetToggle("Usar dados móveis");

        _image = new Image(GraphicsDevice, _defaultFont, closeIconTexture)
        {
            EnabledProvider = () => _settings.GetToggle("Exibir imagens"),
            EnabledSetter = value => _settings.SetToggle("Exibir imagens", value),
            ViewedChanged = () => _settings.ImageViewed = true,
        };
        _settings.ImageViewed = _image.Viewed;

        _configMenu.SetVertical(_settings.GetToggle("Menu vertical"));
        _formatScore = _settings.GetToggle("Formatar pontuação");

        _button.LeftClickAllowed = () => _settings.IsLeftClickAllowed;
        _button.RightClickAllowed = () => _settings.IsRightClickAllowed;
        _button.MiddleClickAllowed = () => _settings.IsMiddleClickAllowed;
        _button.MouseScrollAllowed = () => _settings.IsMouseScrollAllowed;
        _button.MultiTouchAllowed = () => _settings.IsMultiTouchAllowed;

        _achievements = new Achievements(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            showLockedDescriptions: () => _settings.GetToggle("Mostrar descrição de conquistas bloqueadas"),
            closeIconTexture: closeIconTexture);
        try
        {
            _achievements.UnlockSound = Content.Load<SoundEffect>("Songs/Achievements");
        }
        catch
        {
        }

        try
        {
            _achievements.ItemSound = Content.Load<SoundEffect>("Songs/Item");
        }
        catch
        {
        }

        _achievements.VolumeProvider = () => _settings.GetVolumeSettings().AchievementVolume;
        _achievements.StreakProvider = () => _streak?.Max ?? 0;

        _streak = new Streak { Texture = Content.Load<Texture2D>("Assets/Streak") };
        _eventTexture = Content.Load<Texture2D>("Assets/Event");
        _miniEvent = new MiniEvent { Texture = _eventTexture };
        _miniEvent.CreateGoldSkin(GraphicsDevice);

        _statistics = new Statistics(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            closeIconTexture)
        {
            ScoreProvider = () => _score,
            UnlockedAchievementsProvider = () => CountAchievements(unlockedOnly: true),
            TotalAchievementsProvider = () => CountAchievements(unlockedOnly: false),
            UpgradesPurchasedProvider = CountPurchasedUpgrades,
            CurrentStreakProvider = () => _streak.Current,
            MaxStreakProvider = () => _streak.Max,
        };

        foreach (var achievement in _achievements.All)
        {
            if (achievement.Id.StartsWith("mini_event_"))
            {
                achievement.ProgressProvider = () => _statistics.MiniEventsTotal;
            }
        }

        _events = new Events(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            closeIconTexture);
        _events.ParticipationRegistrar = _statistics.RegisterEventParticipation;

        var trophyTexture = Content.Load<Texture2D>("Events/Trophy");
        _events.TrophyTexture = trophyTexture;
        _events.TrophyRegistrar = (id, name) =>
        {
            bool added = _statistics.AddTrophy(id, name);

            if (added)
            {
                _achievements.ShowNotice("Novo Item", "Troféu", 5f, PopupStyle.Item);
            }

            return added;
        };
        _events.CompletionRegistrar = _statistics.MarkEventCompleted;
        _events.EventCompleted = name => _achievements.ShowNotice("Evento Concluído", name, 5f, PopupStyle.EventCompleted, playSound: true);
        _events.ProgressProvider = (kind, id) => kind switch
        {
            "christmas" => (_statistics.ChristmasHatCount, MiniEventBonusEffect.HatNames.Length),
            "trophy" => (_statistics.HasTrophy(id) ? 1 : 0, 1),
            _ => (0, 0),
        };

        _inventory = new Inventory(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            closeIconTexture)
        {
            HatTexture = Content.Load<Texture2D>("Events/Christmas"),
            HasHat = _statistics.HasChristmasHat,
            HatDate = _statistics.ChristmasHatDate,
            TrophyTexture = trophyTexture,
            TrophiesProvider = _statistics.GetTrophies,
        };
        _miniEvent.UseAlternateSprite = () => _events.ChristmasActive;
        _miniEvent.BlockedAreas = () => new[] { _buttonRect, _upgrades.IconRect, _configMenu.IconRect };
        _newYear = new NewYearEffect { Texture = Content.Load<Texture2D>("Events/NewYear") };
        _miniEventBonus = new MiniEventBonusEffect { Texture = Content.Load<Texture2D>("Events/Christmas") };

        _info = new Info(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            closeIconTexture);

        _controls = new Controls(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            closeIconTexture,
            key => _settings.GetToggle(key),
            () => _upgrades.AutoBuyWorkerPurchased,
            () => _consoleEnabled);

        _settings.OnOpenStatistics = () => _statistics.Show();
        _settings.OnOpenInfo = () => _info.Show();

        _home = new Home(
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height)
        {
            OnPlay = () => _home.StartPlayFade(),
            OnOpenAchievements = () => OpenFromHome(_achievements.Show),
            OnOpenStatistics = () => OpenFromHome(_statistics.Show),
            OnOpenInventory = () => OpenFromHome(_inventory.Show),
            OnOpenSettings = () => OpenFromHome(_settings.Show),
            OnQuit = () => _exitHandler.Start(_spriteBatch, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height),
            PointerBlocked = point => _home.IntroReveal > 0f && _update.HitsNotice(point),
        };
        _home.ImageIconTexture = Content.Load<Texture2D>("UI/Image");
        _home.OnOpenImage = () => _image.OpenManual();
        _home.ImageIconVisible = () => _image.HasImage && _image.Viewed;
        _home.Show(intro: true);

        _upgrades.UpgradePurchased = _statistics.AddUpgradePurchased;
        _upgrades.WorkerHired = _statistics.AddWorkerHired;
        _upgrades.WorkerHatOwned = _statistics.HasChristmasHat;
        _upgrades.AutoBuyWorkerToggled = active =>
        {
            ((IGameContext)this).ShowText(
                active ? "Auto compra: ligada" : "Auto compra: desligada",
                new Vector2(GraphicsDevice.Viewport.Width / 2f, 40f),
                Color.Black,
                durationSeconds: 2f,
                scale: 0.5f,
                anchor: TextAnchor.TopCenter,
                key: "__autobuy__");
            if (OperatingSystem.IsAndroid())
            {
                _settings.SetToggle("Auto compra", active);
            }

            SaveUpgradeStates();
        };
        _exitHandler.ActiveWorkersProvider = () => _upgrades.ActiveWorkerCount;
        _exitHandler.WorkersRemainingProvider = () => _upgrades.LongestWorkerRemaining;
        _upgrades.WorkerPaid = () =>
        {
            if (_upgrades.OfflineEarningsPurchased)
            {
                _offline.AddSeconds(Offline.SecondsPerWorkerClick);
            }
        };
        _upgrades.WorkerPointsPopup = (points, positionProvider) => _effect.AddFollowing(points, positionProvider, _scoreTextScale, Color.Black);
        _console.CommandUsed = _statistics.AddCommandUsed;
        _console.PointsResetPerformed = _statistics.ResetSessionMaxScore;
        _console.FullResetPerformed = _statistics.ResetSession;

        _shortcuts = new Shortcuts(
            _upgrades,
            _configMenu,
            () => _consoleEnabled,
            OpenConsoleFromShortcut,
            OpenSettingsFromShortcut,
            OpenAchievementsFromShortcut,
            () => _button.ShowHitboxDebug = !_button.ShowHitboxDebug,
            OpenControlsFromShortcut,
            () => _controlsPanel.Toggle(),
            OpenEventsFromShortcut,
            OpenStatisticsFromShortcut,
            OpenInfoFromShortcut,
            OpenInventoryFromShortcut);

        ApplyResponsiveLayout(true);

        _achievements.UpdateScore(_score);
        LoadUpgradeStates();
        ApplyOfflineEarnings();
        _saveLoaded = true;
        _info.PreloadChangelog();
        _image.Start();

        if (_settings.GetToggle("Manter console aberto"))
        {
            AddConsoleOption();
        }

        UpdateScoreDisplay();
        WarmUpFirstUse();

        OnGameInitialized?.Invoke(this, EventArgs.Empty);
    }

    private void WarmUpFirstUse()
    {
        if (OperatingSystem.IsAndroid())
        {
            return;
        }

        _achievements.WarmUpSound();

        var thread = new System.Threading.Thread(() =>
        {
            Achievements.WarmUpSerialization();
            Save.WarmUpSerialization();
            PrepareGameMethods();
        })
        {
            IsBackground = true,
            Priority = System.Threading.ThreadPriority.BelowNormal,
            Name = "WarmUp"
        };

        thread.Start();
    }

    private static void PrepareGameMethods()
    {
        const System.Reflection.BindingFlags flags =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.DeclaredOnly;

        Type[] types;

        try
        {
            types = typeof(Game1).Assembly.GetTypes();
        }
        catch (System.Reflection.ReflectionTypeLoadException ex)
        {
            types = Array.FindAll(ex.Types, t => t != null);
        }

        foreach (var type in types)
        {
            if (type.ContainsGenericParameters)
            {
                continue;
            }

            System.Reflection.MethodBase[] methods;

            try
            {
                methods = [.. type.GetMethods(flags), .. type.GetConstructors(flags)];
            }
            catch
            {
                continue;
            }

            foreach (var method in methods)
            {
                if (method.IsAbstract || method.ContainsGenericParameters ||
                    (method.MethodImplementationFlags & System.Reflection.MethodImplAttributes.InternalCall) != 0 ||
                    (method.Attributes & System.Reflection.MethodAttributes.PinvokeImpl) != 0 ||
                    method.GetMethodBody() == null)
                {
                    continue;
                }

                try
                {
                    System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
                }
                catch
                {
                }
            }
        }
    }

    protected override void UnloadContent()
    {
        _offline.Save();
        OnGameUnloading?.Invoke(this, EventArgs.Empty);
        _settings?.FlushPending();

        base.UnloadContent();
    }

    protected override void Update(GameTime gameTime)
    {
        if (OperatingSystem.IsAndroid() && AndroidLifecycle.Paused)
        {
            return;
        }

        if (!OperatingSystem.IsAndroid() && !IsActive)
        {
            return;
        }

        if (OperatingSystem.IsAndroid())
        {
            Android.Touch.BeginFrame(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
        }

        _settings?.FlushPending();

        if (_configMenu != null && _settings != null)
        {
            _configMenu.SetVertical(_settings.GetToggle("Menu vertical"));
        }

        RefreshScoreFormatSetting();

        if (SafeArea.ConsumeChanged())
        {
            ApplyResponsiveLayout(true);
        }

        ApplyResponsiveLayout();

        bool startupLoading = _info != null && _info.IsStartupLoading;

        if (_startupFadeAlpha > 0f && !startupLoading)
        {
            _startupFadeAlpha = Math.Max(0f, _startupFadeAlpha - StartupFadeSpeed);
        }

        _achievements.PopupsHeld = _home.Visible || _reopenHomeOnReturn;
        _achievements.UpdatePopup(gameTime);
        _statistics.Track((float)gameTime.ElapsedGameTime.TotalSeconds, _score);
        _events.Tick();

        int eventsVersion = _events.DataVersion;

        if (eventsVersion != _hatsCheckedVersion)
        {
            _hatsCheckedVersion = eventsVersion;
            int removedHats = _statistics.RemoveInvalidChristmasHats(_events.WasInsideChristmasEvent);

            if (removedHats > 0)
            {
                System.Console.WriteLine($"[Gorros] {removedHats} gorro(s) removido(s): foram obtidos fora do periodo do evento de Natal.");
            }
        }

        bool newYearActive = _events.NewYearActive;
        _newYear.Active = newYearActive;

        if (OperatingSystem.IsAndroid())
        {

            bool androidIntroNameShowing = _home.IntroActive && _home.IntroReveal <= 0f;
            Android.Touch.HidePointer = newYearActive || androidIntroNameShowing;
        }

        if (!OperatingSystem.IsAndroid())
        {

            bool introNameShowing = _home.IntroActive && _home.IntroReveal <= 0f;
            IsMouseVisible = !newYearActive && !introNameShowing;
        }

        _newYear.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        _miniEventBonus.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        _info.UpdatePeriodicCheck();
        _streak.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        CheckStreakAchievements();

        _effect.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        _home.UpdateFade((float)gameTime.ElapsedGameTime.TotalSeconds);

        _update.SetVersion(_settings.GetToggle("Verificar atualizações") ? _info.AvailableUpdateVersion : null);
        UpdateNoticeInset();

        if (startupLoading)
        {
            base.Update(gameTime);
            return;
        }

        if (!OperatingSystem.IsAndroid() && !_introFocusReached)
        {
            if (WindowHasRealFocus())
            {
                _introFocusReached = true;
            }

            _home.IntroPaused = !_introFocusReached || StartupDataLoading();
        }
        else
        {
            _home.IntroPaused = StartupDataLoading();
        }

        var keyboardState = Keyboard.GetState();

        if (!OperatingSystem.IsAndroid())
        {
            keyboardState = ApplyGamePadBAsEscape(keyboardState);
        }

        var mouseState = OperatingSystem.IsAndroid() ? ReadAndroidMouseState() : Mouse.GetState();
        _androidPointerState = mouseState;

        if (OperatingSystem.IsAndroid())
        {
            UpdatePopupSwipe(mouseState);
        }
        else
        {
            keyboardState = HandlePopupEscape(keyboardState);
        }

        if (OperatingSystem.IsAndroid())
        {
            keyboardState = ApplyAndroidBackAsEscape(keyboardState);
        }
        else if (GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed)
        {
            SaveProgress();
            Exit();
        }

        bool escapePressedNow = keyboardState.IsKeyDown(Keys.Escape) && !_previousKeyboardState.IsKeyDown(Keys.Escape);

        bool altHeldNow = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);
        bool f4PressedNow = keyboardState.IsKeyDown(Keys.F4) && !_previousKeyboardState.IsKeyDown(Keys.F4);
        bool altF4PressedNow = altHeldNow && f4PressedNow;

        bool closeOrToggleKeyPressed = escapePressedNow || altF4PressedNow;

        bool switchedScreen = !_exitHandler.Active && TrySwitchScreenByShortcut(keyboardState);
        bool returnedHome = !_exitHandler.Active && !switchedScreen && TryReturnHomeByShortcut(keyboardState);

        if (_exitHandler.Active)
        {
            _exitHandler.Update(gameTime, keyboardState, _previousKeyboardState, mouseState, _previousMouseState, altF4PressedNow);

            if (_exitHandler.QuitFadeAlpha > 0f)
            {
                _achievements.FadeOutSoundsNow();
            }

            _home.AdvanceAnimation(gameTime);

            if (_exitHandler.ConsumeDetectedConsole())
            {
                EnableConsole();
            }

            if (_exitHandler.ReadyToQuit)
            {
                SaveProgress();
                Exit();
            }
        }
        else if (switchedScreen || returnedHome)
        {
            _settings.SyncInput(mouseState, keyboardState);
        }
        else if (_controls.Visible)
        {
            _controls.Update(mouseState, keyboardState);
            _settings.SyncInput(mouseState, keyboardState);
        }
        else if (_info.Visible)
        {
            _info.Update(mouseState, keyboardState);
            _settings.SyncInput(mouseState, keyboardState);
        }
        else if (_statistics.Visible)
        {
            _statistics.Update(mouseState, keyboardState);
            _settings.SyncInput(mouseState, keyboardState);
        }
        else if (_settings.Visible)
        {
            _settings.Update(mouseState, keyboardState);
        }
        else if (_inventory.Visible)
        {
            _inventory.Update(mouseState, keyboardState);
        }
        else if (_events.Visible)
        {
            _events.Update(mouseState, keyboardState);
        }
        else if (_achievements.Visible)
        {
            _achievements.Update(mouseState, keyboardState);
        }
        else if (_image.Visible)
        {
            _home.AdvanceBlocked(gameTime);
            _image.Update(mouseState, _previousMouseState, closeOrToggleKeyPressed, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
        }
        else if (_home.Visible)
        {
            bool wasIntro = _home.IntroActive;

            _home.Update(gameTime, mouseState, keyboardState);

            if (wasIntro && !_home.IntroActive)
            {
                _startupFadeAlpha = 0f;
            }

            if (_home.Visible && !wasIntro && !_home.IntroActive && closeOrToggleKeyPressed)
            {
                _exitHandler.Start(_spriteBatch, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            }

            if (_home.Visible && _home.IntroReveal > 0f
                && _update.HandleTap(_defaultFont, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, mouseState, _previousMouseState))
            {
                ExternalLink.Open(Info.ItchUrl);
            }
        }
        else
        {
            if (_console.Visible)
            {
                _console.Update(gameTime, keyboardState, _previousKeyboardState, mouseState, _previousMouseState, altF4PressedNow);

                if (_console.Visible && !_console.TypingFocused && !closeOrToggleKeyPressed)
                {
                    _shortcuts.Update(keyboardState, _previousKeyboardState);
                }
            }
            else if (escapePressedNow && _controlsPanel.Visible)
            {
                _controlsPanel.Hide();
            }
            else if (closeOrToggleKeyPressed && ((_upgrades.Visible && !_upgrades.Locked) || (_configMenu.Visible && !_configMenu.Locked)))
            {
                CloseOneMenu();
            }
            else if (closeOrToggleKeyPressed)
            {
                _exitHandler.Start(_spriteBatch, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            }
            else if (!_console.Visible)
            {
                _shortcuts.Update(keyboardState, _previousKeyboardState);
            }

            if (_update.HandleTap(_defaultFont, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, mouseState, _previousMouseState))
            {
                ExternalLink.Open(Info.ItchUrl);
            }

            bool mouseOverNotice = _update.HitsNotice(mouseState.Position);

            bool mouseOverMenuUi = _configMenu.HitsIconOrPanel(mouseState.Position) || _upgrades.HitsIconOrPanel(mouseState.Position);
            bool mouseOverConsole = _console.Visible && !mouseOverMenuUi && _console.PanelRect.Contains(mouseState.Position);
            bool mouseOverConfigPanel = _configMenu.Visible && _configMenu.PanelRect.Contains(mouseState.Position);
            bool mouseOverUpgradesPanel = _upgrades.Visible && _upgrades.PanelRect.Contains(mouseState.Position);
            bool mouseOverOverlay = mouseOverConsole || mouseOverConfigPanel || mouseOverUpgradesPanel || mouseOverNotice || _configMenu.HitsIconOrPanel(mouseState.Position) || _upgrades.HitsIconOrPanel(mouseState.Position);

            bool mouseOverMiniEvent = !mouseOverOverlay && _miniEvent.Hits(mouseState.Position);
            bool miniEventPressed = mouseState.LeftButton == ButtonState.Pressed &&
                                    _previousMouseState.LeftButton == ButtonState.Released;

            if (mouseOverMiniEvent && miniEventPressed)
            {
                HitMiniEvent(mouseState.Position);
            }

            MouseState buttonMouseState = (mouseOverOverlay || mouseOverMiniEvent) ? MaskMousePosition(mouseState) : mouseState;

            _button.HoldClickInterval = _upgrades.HoldClickEnabled ? UpgradeCatalog.HoldClickIntervalSeconds : 0f;
            _button.TouchBlocked = point => (_console.Visible && _console.PanelRect.Contains(point)) || _configMenu.HitsIconOrPanel(point) || _upgrades.HitsIconOrPanel(point) || _update.HitsNotice(point) || _miniEvent.Hits(point);

            bool clicked = _button.Update(gameTime, buttonMouseState, keyboardState);

            if (OperatingSystem.IsAndroid() && _button.MultiTouchAttempted && !_settings.IsMultiTouchAllowed)
            {
                _achievements.UnlockById("sem_controles");
            }

            if (OperatingSystem.IsAndroid() && Android.Touch.Enabled && Android.Touch.MouseActive &&
                !_settings.IsLeftClickAllowed && !_settings.IsRightClickAllowed &&
                !_settings.IsMiddleClickAllowed && !_settings.IsMouseScrollAllowed &&
                !mouseOverOverlay && !mouseOverMiniEvent &&
                _button.TouchHitsButton(new Point(Android.Touch.FrameMouseX, Android.Touch.FrameMouseY)))
            {
                bool mouseLeftAttempt = false;

                foreach (var mousePress in Android.Touch.FramePressed)
                {
                    if (mousePress.Mouse)
                    {
                        mouseLeftAttempt = true;
                        break;
                    }
                }

                if (mouseLeftAttempt ||
                    Android.Touch.FrameRightPress > 0 ||
                    Android.Touch.FrameMiddlePress > 0 ||
                    Android.Touch.FrameWheel > 0)
                {
                    _achievements.UnlockById("sem_controles");
                }
            }

            if (!OperatingSystem.IsAndroid() &&
                !_settings.IsLeftClickAllowed && !_settings.IsRightClickAllowed &&
                !_settings.IsMiddleClickAllowed && !_settings.IsMouseScrollAllowed &&
                !mouseOverOverlay && !mouseOverMiniEvent &&
                _button.TouchHitsButton(mouseState.Position))
            {
                bool attemptedClick =
                    (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released) ||
                    (mouseState.RightButton == ButtonState.Pressed && _previousMouseState.RightButton == ButtonState.Released) ||
                    (mouseState.MiddleButton == ButtonState.Pressed && _previousMouseState.MiddleButton == ButtonState.Released) ||
                    mouseState.ScrollWheelValue != _previousMouseState.ScrollWheelValue;

                if (attemptedClick)
                {
                    _achievements.UnlockById("sem_controles");
                }
            }

            if (clicked)
            {
                var clickPositions = _button.ClickPositions;
                int clickCount = Math.Max(1, clickPositions.Count);

                for (int clickIndex = 0; clickIndex < clickCount; clickIndex++)
                {
                    var clickPoint = clickPositions.Count > 0 ? clickPositions[clickIndex] : _button.ClickPosition;

                    long scoreBefore = _score;
                    if (_score < long.MaxValue)
                    {
                        _score++;
                    }
                    _upgrades.ApplyClickBonus(ref _score);
                    _events.ApplyClickBonus(scoreBefore, ref _score);
                    _achievements.CheckClick(scoreBefore, _score);
                    _statistics.AddClick();

                    if (_upgrades.OfflineEarningsPurchased)
                    {
                        _offline.AddClick();
                    }

                    _statistics.AddEarned(_score - scoreBefore);

                    _effect.Add(_score - scoreBefore, new Vector2(clickPoint.X, clickPoint.Y), _scoreTextScale);
                    _newYear.Spawn(new Vector2(clickPoint.X, clickPoint.Y));
                    _upgrades.RecordManualClick(_score - scoreBefore);

                    OnButtonClicked?.Invoke(this, EventArgs.Empty);
                    OnScoreChanged?.Invoke(this, EventArgs.Empty);
                }
            }

            bool pressedNow = mouseState.LeftButton == ButtonState.Pressed &&
                              _previousMouseState.LeftButton == ButtonState.Released;

            if (!OperatingSystem.IsAndroid())
            {
                bool rightNow = _settings.IsRightClickAllowed &&
                                mouseState.RightButton == ButtonState.Pressed &&
                                _previousMouseState.RightButton == ButtonState.Released;

                bool middleNow = _settings.IsMiddleClickAllowed &&
                                 mouseState.MiddleButton == ButtonState.Pressed &&
                                 _previousMouseState.MiddleButton == ButtonState.Released;

                bool wheelNow = _settings.IsMouseScrollAllowed &&
                                mouseState.ScrollWheelValue != _previousMouseState.ScrollWheelValue;

                pressedNow = pressedNow || rightNow || middleNow || wheelNow;
            }

            bool outsideClick = pressedNow &&
                                !mouseOverConsole &&
                                !mouseOverNotice &&
                                !_upgrades.HitsIconOrPanel(mouseState.Position) &&
                                !_configMenu.HitsIconOrPanel(mouseState.Position) &&
                                !IsMenuIconHeldByFinger();

            UpdateUpgradeMenuVisual(mouseState, allowClick: !mouseOverConsole && !mouseOverConfigPanel && !mouseOverNotice);
            UpdateConfigMenuVisual(mouseState, allowClick: !mouseOverConsole && !mouseOverUpgradesPanel && !mouseOverNotice);

            if (outsideClick)
            {
                CloseOneMenu();
            }

            if (_upgrades.Visible && !_previousUpgradesVisible)
            {
                _lastOpenedMenu = LastOpenedMenu.Upgrades;
            }
            if (_configMenu.Visible && !_previousConfigMenuVisible)
            {
                _lastOpenedMenu = LastOpenedMenu.Config;
            }

            UpdateIconHoldLock((float)gameTime.ElapsedGameTime.TotalSeconds);

            _previousUpgradesVisible = _upgrades.Visible;
            _previousConfigMenuVisible = _configMenu.Visible;
        }

        if (!_exitHandler.Active)
        {
            _background.Update(gameTime);
        }

        if (_saveLoaded)
        {
            if (OperatingSystem.IsAndroid() && _upgrades.AutoBuyWorkerPurchased)
            {
                bool wantAutoBuy = _settings.GetToggle("Auto compra");

                if (_upgrades.AutoBuyWorkerActive != wantAutoBuy)
                {
                    _upgrades.SetAutoBuyWorkerActive(wantAutoBuy);
                    SaveUpgradeStates();
                }
            }

            if (OperatingSystem.IsAndroid())
            {
                bool wantHitbox = _settings.GetToggle("Mostrar hitbox");
                Hitbox.DebugVisible = wantHitbox;
                _button.ShowHitboxDebug = wantHitbox;
            }
        }

        if (OperatingSystem.IsAndroid() && _saveLoaded && !_exitHandler.Active)
        {
            _autoSaveTimer += gameTime.ElapsedGameTime.TotalSeconds;

            if (_autoSaveTimer >= AutoSaveIntervalSeconds)
            {
                _autoSaveTimer = 0;
                WriteProgress();
            }
        }

        bool onHome = _home.Visible || _reopenHomeOnReturn;

        _upgrades.AutoBuyPaused = _exitHandler.Active || onHome;

        long scoreBeforePassive = _score;
        if (!onHome)
        {
            _upgrades.ApplyPassiveIncome((float)gameTime.ElapsedGameTime.TotalSeconds, ref _score);
            _events.ApplyClickBonus(scoreBeforePassive, ref _score);
        }

        if (_score != scoreBeforePassive)
        {
            _statistics.AddEarned(_score - scoreBeforePassive);
            OnScoreChanged?.Invoke(this, EventArgs.Empty);
        }

        bool fullScreenMenuOpen = _settings.Visible || _achievements.Visible || _statistics.Visible || _events.Visible || _inventory.Visible || _info.Visible || _controls.Visible;

        _image.Reveal = _home.Visible ? _home.IntroReveal : 1f;
        _image.Tick(_saveLoaded && _home.Visible && _home.IntroReveal > 0f && !fullScreenMenuOpen && !_exitHandler.Active);

        bool imageOpen = _image.Visible;

        _miniEvent.Update(
            (float)gameTime.ElapsedGameTime.TotalSeconds,
            _saveLoaded && !onHome && !fullScreenMenuOpen && !_exitHandler.Active && !imageOpen,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height);

        if (_miniEvent.Active
            && _upgrades.MiniEventWorkerPurchased
            && _saveLoaded && !onHome && !fullScreenMenuOpen && !_exitHandler.Active && !imageOpen)
        {
            bool workerOver = _upgrades.AnyWorkerOver(_miniEvent.Bounds);

            if (_miniEvent.Gold ? _miniEvent.RegisterWorkerContact(workerOver) : workerOver)
            {
                CollectMiniEvent(_miniEvent.Bounds.Center);
            }
        }

        if (_reopenConfigMenuOnReturn && _previousFullScreenMenuOpen && !fullScreenMenuOpen)
        {
            _configMenu.Reopen();
            _reopenConfigMenuOnReturn = false;
        }

        if (_reopenHomeOnReturn && _previousFullScreenMenuOpen && !fullScreenMenuOpen)
        {
            _home.Show();
            _reopenHomeOnReturn = false;
        }

        _previousFullScreenMenuOpen = fullScreenMenuOpen;

        _previousKeyboardState = keyboardState;
        _previousMouseState = mouseState;

        base.Update(gameTime);
    }

    private void ApplyResponsiveLayout(bool force = false)
    {
        int width = GraphicsDevice.Viewport.Width;
        int height = GraphicsDevice.Viewport.Height;

        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (!force && width == _lastResponsiveWidth && height == _lastResponsiveHeight)
        {
            return;
        }

        _lastResponsiveWidth = width;
        _lastResponsiveHeight = height;

        if (OperatingSystem.IsAndroid())
        {
            Android.Keyboard.SetScreenHeight(height);
        }

        int shortSide = Math.Min(width, height);
        int buttonSize = Math.Clamp((int)Math.Round(shortSide * 0.62f), 1, MaxMainButtonSize);
        int verticalOffset = (int)Math.Round(shortSide * 0.045f);

        int buttonY = Math.Clamp((height - buttonSize) / 2 + verticalOffset, 0, Math.Max(0, height - buttonSize));
        _buttonRect = new Rectangle(
            (width - buttonSize) / 2,
            buttonY,
            buttonSize,
            buttonSize);

        if (_button != null)
        {
            _button.Rect = _buttonRect;
        }

        _scoreTextPosition = new Vector2(_buttonRect.Center.X, _buttonRect.Y + Math.Max(4, (int)Math.Round(buttonSize * 0.055f)));
        _scoreTextScale = Math.Clamp(buttonSize / 550f, 0.25f, MaxScoreTextScale);

        _upgrades?.Resize(width, height);
        _configMenu?.Resize(width, height);
        _settings?.Resize(width, height);
        _achievements?.Resize(width, height);
        _statistics?.Resize(width, height);
        _events?.Resize(width, height);
        _inventory?.Resize(width, height);
        _info?.Resize(width, height);
        _controls?.Resize(width, height);
        _home?.Resize(width, height);
        _exitHandler?.Resize(width, height);

        if (_scoreTextPosition != Vector2.Zero && _score >= 0)
        {
            UpdateScoreDisplay();
        }
    }

    private bool IsMenuIconHeldByFinger()
    {
        if (!OperatingSystem.IsAndroid())
        {
            return false;
        }

        foreach (var pointer in Android.Touch.FrameDown)
        {
            var point = new Point(pointer.X, pointer.Y);

            if (_upgrades.IconRect.Contains(point) || _configMenu.IconRect.Contains(point))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateIconHoldLock(float deltaSeconds)
    {
        if (!OperatingSystem.IsAndroid())
        {
            return;
        }

        int target = 0;

        foreach (var pointer in Android.Touch.FrameDown)
        {
            var point = new Point(pointer.X, pointer.Y);

            if (_upgrades.IconRect.Contains(point))
            {
                target = 1;
                break;
            }

            if (_configMenu.IconRect.Contains(point))
            {
                target = 2;
                break;
            }
        }

        if (target == 0)
        {
            _iconHoldTarget = 0;
            _iconHoldSeconds = 0f;
            _iconHoldArmed = false;
            _iconHoldDone = false;
            return;
        }

        if (target != _iconHoldTarget)
        {
            _iconHoldTarget = target;
            _iconHoldSeconds = 0f;
            _iconHoldDone = false;
            _iconHoldArmed = target == 1
                ? _upgradesIconDeferred || (_upgrades.Visible && !_previousUpgradesVisible)
                : _configIconDeferred || (_configMenu.Visible && !_previousConfigMenuVisible);
            return;
        }

        if (!_iconHoldArmed && (target == 1 ? _upgradesIconDeferred : _configIconDeferred))
        {
            _iconHoldArmed = true;
        }

        if (_iconHoldDone || !_iconHoldArmed)
        {
            return;
        }

        _iconHoldSeconds += deltaSeconds;

        if (_iconHoldSeconds < IconHoldLockSeconds)
        {
            return;
        }

        _iconHoldDone = true;

        if (target == 1)
        {
            _upgradesIconDeferred = false;

            if (_upgrades.Visible && !_upgrades.Locked)
            {
                _upgrades.HandleUKeyPress(true);
            }
        }
        else
        {
            _configIconDeferred = false;

            if (_configMenu.Visible && !_configMenu.Locked)
            {
                _configMenu.HandleMKeyPress(true);
            }
        }
    }

    private void CloseOneMenu()
    {
        bool upgradesClosable = _upgrades.Visible && !_upgrades.Locked;
        bool configClosable = _configMenu.Visible && !_configMenu.Locked;

        if (!upgradesClosable && !configClosable)
        {
            return;
        }

        bool closeConfigFirst = configClosable &&
                                (_lastOpenedMenu == LastOpenedMenu.Config || !upgradesClosable);

        if (closeConfigFirst)
        {
            _configMenu.CloseForce();
            _configMenu.UpdateAnimation();
        }
        else
        {
            _upgrades.CloseForce();
            _upgrades.UpdateAnimation();
        }
    }

    private void UpdateUpgradeMenuVisual(MouseState mouseState, bool allowClick)
    {
        if (allowClick)
        {
            bool handledByTouch = false;

            if (OperatingSystem.IsAndroid())
            {
                var touch = _upgrades.UpdateTouch(mouseState, _previousMouseState);
                handledByTouch = touch != Upgrades.TouchResult.None;

                if (touch == Upgrades.TouchResult.Tap && _upgrades.HandleClick(_upgrades.TouchTapPosition, ref _score))
                {
                    OnScoreChanged?.Invoke(this, EventArgs.Empty);
                    SaveUpgradeStates();
                }
            }

            bool justClicked = !handledByTouch &&
                                mouseState.LeftButton == ButtonState.Pressed &&
                                _previousMouseState.LeftButton == ButtonState.Released;

            bool upgradeClickNow = false;
            Point upgradeClickPos = mouseState.Position;

            if (OperatingSystem.IsAndroid())
            {
                upgradeClickNow = justClicked;

                if (justClicked && _upgrades.Visible && !_upgrades.Locked && _upgrades.IconRect.Contains(mouseState.Position))
                {
                    upgradeClickNow = false;
                    _upgradesIconDeferred = true;
                    _upgradesIconLastPos = mouseState.Position;
                }
                else if (_upgradesIconDeferred)
                {
                    if (mouseState.LeftButton == ButtonState.Pressed)
                    {
                        _upgradesIconLastPos = mouseState.Position;
                    }
                    else
                    {
                        _upgradesIconDeferred = false;

                        if (_upgrades.Visible && !_upgrades.Locked && _upgrades.IconRect.Contains(_upgradesIconLastPos))
                        {
                            upgradeClickNow = true;
                            upgradeClickPos = _upgradesIconLastPos;
                        }
                    }
                }
            }
            else if (justClicked)
            {
                _upgradePressIndex = _upgrades.IconRect.Contains(mouseState.Position)
                    ? IconPressMarker
                    : _upgrades.GetOptionIndexAt(mouseState.Position) ?? -1;
            }
            else if (mouseState.LeftButton == ButtonState.Released &&
                     _previousMouseState.LeftButton == ButtonState.Pressed &&
                     _upgradePressIndex != -1)
            {
                int pressedIndex = _upgradePressIndex;
                _upgradePressIndex = -1;
                upgradeClickNow = pressedIndex == IconPressMarker
                    ? _upgrades.IconRect.Contains(mouseState.Position)
                    : _upgrades.GetOptionIndexAt(mouseState.Position) == pressedIndex;
            }

            if (upgradeClickNow)
            {
                bool purchased = _upgrades.HandleClick(upgradeClickPos, ref _score);
                if (purchased)
                {
                    OnScoreChanged?.Invoke(this, EventArgs.Empty);
                    SaveUpgradeStates();
                }
            }

            bool justRightClicked = mouseState.RightButton == ButtonState.Pressed &&
                                     _previousMouseState.RightButton == ButtonState.Released;

            if (justRightClicked)
            {
                _upgrades.HandleRightClick(mouseState.Position);
            }
        }

        else if (mouseState.LeftButton == ButtonState.Released)
        {
            _upgradePressIndex = -1;
            _upgradesIconDeferred = false;
        }

        _upgrades.UpdateAnimation();
    }

    private void UpdateConfigMenuVisual(MouseState mouseState, bool allowClick)
    {
        if (allowClick)
        {
            bool justClicked = mouseState.LeftButton == ButtonState.Pressed &&
                                _previousMouseState.LeftButton == ButtonState.Released;

            bool configClickNow = false;
            Point configClickPos = mouseState.Position;
            bool android = OperatingSystem.IsAndroid();

            if (mouseState.LeftButton == ButtonState.Pressed)
            {
                if (justClicked)
                {
                    _configPressStart = mouseState.Position;
                    _configPressOnIcon = _configMenu.IconRect.Contains(mouseState.Position);
                    _configPressIndex = _configPressOnIcon
                        ? IconPressMarker
                        : _configMenu.GetOptionIndexAt(mouseState.Position) ?? -1;

                    if (android && _configPressOnIcon)
                    {
                        if (_configMenu.Visible && !_configMenu.Locked)
                        {
                            _configIconDeferred = true;
                        }
                        else
                        {
                            configClickNow = true;
                        }

                        _configPressIndex = -1;
                    }
                }

                _configLastPos = mouseState.Position;

                if (_configPressIndex != -1 && _configPressIndex != IconPressMarker &&
                    _configMenu.GetOptionIndexAt(mouseState.Position) != _configPressIndex)
                {
                    _configPressIndex = -1;
                }
            }
            else if (_previousMouseState.LeftButton == ButtonState.Pressed && _configPressIndex != -1)
            {
                int pressedIndex = _configPressIndex;
                _configPressIndex = -1;
                configClickPos = android ? _configLastPos : mouseState.Position;
                configClickNow = pressedIndex == IconPressMarker
                    ? _configMenu.IconRect.Contains(configClickPos)
                    : _configMenu.GetOptionIndexAt(configClickPos) == pressedIndex;
            }

            if (_configIconDeferred && mouseState.LeftButton != ButtonState.Pressed)
            {
                _configIconDeferred = false;

                if (_configMenu.Visible && !_configMenu.Locked && _configMenu.IconRect.Contains(_configLastPos))
                {
                    configClickNow = true;
                    configClickPos = _configLastPos;
                }
            }

            if (configClickNow)
            {
                string clickedOption = _configMenu.HandleClick(configClickPos);
                if (clickedOption == "Configurações")
                {
                    _settings.Show();
                    _reopenConfigMenuOnReturn = true;
                }
                else if (clickedOption == "Controles")
                {
                    _controls.Show();
                    _reopenConfigMenuOnReturn = true;
                }
                else if (clickedOption == "Conquistas")
                {
                    _achievements.Show();
                    _reopenConfigMenuOnReturn = true;
                }
                else if (clickedOption == "Inventário")
                {
                    _inventory.Show();
                    _reopenConfigMenuOnReturn = true;
                }
                else if (clickedOption == "Eventos")
                {
                    _events.Show();
                    _reopenConfigMenuOnReturn = true;
                }
                else if (clickedOption == "Console")
                {
                    _configMenu.Reopen();

                    if (_console.Visible)
                    {
                        _console.Close();
                    }
                    else
                    {
                        OpenConsole();
                    }
                }
                else if (clickedOption == "Sair")
                {
                    _configMenu.Reopen();
                    _console.Blur();
                    _exitHandler.Start(_spriteBatch, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
                }
            }
        }

        else if (mouseState.LeftButton == ButtonState.Released)
        {
            _configPressIndex = -1;
            _configIconDeferred = false;
        }

        _configMenu.UpdateAnimation();
    }

    private void OpenConsoleFromShortcut()
    {
        if (_console.Visible)
        {
            _console.Focus();
        }
        else
        {
            OpenConsole();
        }
    }

    private void OpenFromHome(Action open)
    {
        _home.Hide();
        _reopenHomeOnReturn = true;
        open();
    }

    private void OpenSettingsFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _settings.Show();
    }

    private void OpenControlsFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _controls.Show();
    }

    private void OpenAchievementsFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _achievements.Show();
    }

    private void OpenEventsFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _events.Show();
    }

    private void OpenStatisticsFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _statistics.Show();
    }

    private void OpenInventoryFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _inventory.Show();
    }

    private void OpenInfoFromShortcut()
    {
        _reopenConfigMenuOnReturn = _configMenu.Visible;
        _info.Show();
    }

    private bool _swallowEscape;
    private int _popupSwipeStartY = int.MinValue;

    private KeyboardState HandlePopupEscape(KeyboardState keyboardState)
    {
        bool escapeDown = keyboardState.IsKeyDown(Keys.Escape);

        if (_swallowEscape)
        {
            if (!escapeDown)
            {
                _swallowEscape = false;
                return keyboardState;
            }

            return WithoutKey(keyboardState, Keys.Escape);
        }

        if (escapeDown && !_previousKeyboardState.IsKeyDown(Keys.Escape) && _achievements.CanDismissPopup && !AnythingOpenOnScreen())
        {
            _achievements.DismissPopup();
            _swallowEscape = true;
            return WithoutKey(keyboardState, Keys.Escape);
        }

        return keyboardState;
    }

    private bool AnythingOpenOnScreen()
    {
        return (_upgrades?.Visible ?? false)
            || (_configMenu?.Visible ?? false)
            || (_console?.Visible ?? false)
            || (_controlsPanel?.Visible ?? false)
            || (_settings?.Visible ?? false)
            || (_achievements?.Visible ?? false)
            || (_statistics?.Visible ?? false)
            || (_events?.Visible ?? false)
            || (_inventory?.Visible ?? false)
            || (_info?.Visible ?? false)
            || (_controls?.Visible ?? false)
            || (_image?.Visible ?? false)
            || (_exitHandler?.Active ?? false);
    }

    private static KeyboardState WithoutKey(KeyboardState state, Keys key)
    {
        var keys = new List<Keys>(state.GetPressedKeys());
        keys.Remove(key);
        return new KeyboardState(keys.ToArray(), state.CapsLock, state.NumLock);
    }

    private int _popupSwipeId = -1;

    private void UpdatePopupSwipe(MouseState mouse)
    {
        var bounds = _achievements.PopupBounds;

        if (bounds.IsEmpty)
        {
            _popupSwipeId = -1;
            _popupSwipeStartY = int.MinValue;
            return;
        }

        var area = bounds;
        area.Inflate(bounds.Height, bounds.Height);
        int threshold = Math.Max(16, bounds.Height / 4);

        if (Android.Touch.Enabled)
        {
            foreach (var pointer in Android.Touch.FramePressed)
            {
                if (area.Contains(pointer.X, pointer.Y))
                {
                    _popupSwipeId = pointer.Id;
                    _popupSwipeStartY = pointer.Y;
                }
            }

            if (_popupSwipeId < 0)
            {
                return;
            }

            bool found = false;

            foreach (var pointer in Android.Touch.FrameDown)
            {
                if (pointer.Id != _popupSwipeId)
                {
                    continue;
                }

                found = true;

                if (_popupSwipeStartY - pointer.Y >= threshold)
                {
                    _achievements.DismissPopup();
                    _popupSwipeId = -1;
                    _popupSwipeStartY = int.MinValue;
                }

                break;
            }

            if (!found)
            {
                _popupSwipeId = -1;
                _popupSwipeStartY = int.MinValue;
            }

            return;
        }

        bool pressed = mouse.LeftButton == ButtonState.Pressed;

        if (!pressed)
        {
            _popupSwipeStartY = int.MinValue;
            return;
        }

        if (_popupSwipeStartY == int.MinValue)
        {
            if (area.Contains(mouse.Position))
            {
                _popupSwipeStartY = mouse.Y;
            }

            return;
        }

        if (_popupSwipeStartY - mouse.Y >= threshold)
        {
            _achievements.DismissPopup();
            _popupSwipeStartY = int.MinValue;
        }
    }

    private void UpdateNoticeInset()
    {
        var icon = _home.Visible ? _home.ImageIconBounds : Rectangle.Empty;
        _update.LeftInset = icon.IsEmpty ? 0 : icon.Right + Math.Max(8, icon.Width / 4);
    }

    private bool StartupDataLoading()
    {
        return _image.Loading || _events.StartupLoading;
    }

    private bool TryReturnHomeByShortcut(KeyboardState keyboardState)
    {
        if (_home.Visible || _image.Visible)
        {
            return false;
        }

        bool ctrl = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);
        bool shift = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);
        bool alt = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        if (!ctrl || shift || alt || !keyboardState.IsKeyDown(Keys.L) || _previousKeyboardState.IsKeyDown(Keys.L))
        {
            return false;
        }

        bool anyScreen = _settings.Visible || _achievements.Visible || _statistics.Visible || _events.Visible || _inventory.Visible || _info.Visible || _controls.Visible;

        if (!anyScreen && _console.Visible && _console.TypingFocused)
        {
            return false;
        }

        ReturnToHome();
        return true;
    }

    private void ReturnToHome()
    {
        _settings.Hide();
        _achievements.Hide();
        _statistics.Hide();
        _events.Hide();
        _inventory.Hide();
        _info.Hide();
        _controls.Hide();
        _controlsPanel.Hide();

        if (_upgrades.Visible)
        {
            _upgrades.CloseForce();
        }

        if (_configMenu.Visible)
        {
            _configMenu.CloseForce();
        }

        _reopenConfigMenuOnReturn = false;
        _reopenHomeOnReturn = false;
        _image.SuppressAutoShow();

        SaveProgress();
        _home.Show();
    }

    private bool TrySwitchScreenByShortcut(KeyboardState keyboardState)
    {
        bool anyScreen = _settings.Visible || _achievements.Visible || _statistics.Visible || _events.Visible || _inventory.Visible || _info.Visible;

        if (!anyScreen || _controls.Visible)
        {
            return false;
        }

        bool ctrl = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);
        bool shift = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);
        bool alt = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        if (!ctrl || alt)
        {
            return false;
        }

        bool Pressed(Keys key) => keyboardState.IsKeyDown(key) && !_previousKeyboardState.IsKeyDown(key);

        Action target = null;
        bool alreadyThere = false;

        if (Pressed(Keys.C) && shift)
        {
            target = _controls.Show;
        }
        else if (Pressed(Keys.C))
        {
            target = _settings.Show;
            alreadyThere = _settings.Visible && !_info.Visible;
        }
        else if (Pressed(Keys.A) && !shift)
        {
            target = _achievements.Show;
            alreadyThere = _achievements.Visible;
        }
        else if (Pressed(Keys.E) && !shift)
        {
            target = _events.Show;
            alreadyThere = _events.Visible;
        }
        else if (Pressed(Keys.S) && !shift)
        {
            target = _statistics.Show;
            alreadyThere = _statistics.Visible && !_info.Visible;
        }
        else if (Pressed(Keys.I) && shift)
        {
            target = _inventory.Show;
            alreadyThere = _inventory.Visible;
        }
        else if (Pressed(Keys.I))
        {
            target = _info.Show;
            alreadyThere = _info.Visible;
        }

        if (target == null || alreadyThere)
        {
            return false;
        }

        _settings.Hide();
        _achievements.Hide();
        _statistics.Hide();
        _events.Hide();
        _inventory.Hide();
        _info.Hide();

        target();
        return true;
    }

    private void AddConsoleOption()
    {
        _consoleEnabled = true;
        _statistics?.UnlockConsole();
        _configMenu.AddOption("Console", "Sair");
        _settings.AddConsoleOption();
    }

    private void EnableConsole()
    {
        AddConsoleOption();
        OpenConsole();
    }

    private void OpenConsole()
    {
        _console.Open();
        _achievements.UnlockById("console");
    }

    private void DisableConsole()
    {
        _consoleEnabled = false;
        _console.Close();
        _configMenu.RemoveOption("Console");
        _settings.RemoveConsoleOption();
    }

    private void LoadUpgradeStates()
    {
        _upgrades.LoadStates(Save.LoadUpgrades());
    }

    private void ApplyOfflineEarnings()
    {
        _offline.Load();

        if (_upgrades.OfflineEarningsPurchased)
        {
            long gained = _offline.ConsumeEarnings(_upgrades.GetOfflinePointsPerSecond(), out double seconds);

            if (gained > 0)
            {
                _score = _score > long.MaxValue - gained ? long.MaxValue : _score + gained;
                _statistics.AddEarned(gained);
                _achievements.UpdateScore(_score);
                _achievements.ShowNotice("Ganhos Offline", Offline.FormatEarnings(gained, seconds), 9f);
            }
        }

        _offline.Save();
    }

    private double _autoSaveTimer;
    private const double AutoSaveIntervalSeconds = 60.0;

    private void SaveUpgradeStates()
    {
        if (!OperatingSystem.IsAndroid())
        {
            return;
        }

        WriteProgress();
    }

    private void WriteProgress()
    {
        try
        {
            Save.SaveScoreAndUpgrades(_score, _upgrades.SerializeStates());
            _offline.Save();
        }
        catch
        {
        }
    }

    private void RestoreGpuResources()
    {
        try
        {
            ShapeRenderer.Invalidate();
            TouchIcons.Invalidate();
            MouseArt.Invalidate();
            _uiPixel?.SetData(new[] { Color.White });
            _console?.RestoreGpuResources();
            _image?.RestoreGpuResources();
        }
        catch
        {
        }
    }

    private const string AndroidSection = "android";

    private sealed class AndroidSettings
    {
        public float KeyboardHeightRatio { get; set; }
    }

    private static void LoadAndroidKeyboardRatio()
    {
        try
        {
            string json = Save.LoadSection(AndroidSection);

            if (!string.IsNullOrWhiteSpace(json))
            {
                var loaded = System.Text.Json.JsonSerializer.Deserialize<AndroidSettings>(json);

                if (loaded != null)
                {
                    Android.Keyboard.StoredRatio = loaded.KeyboardHeightRatio;
                }
            }
        }
        catch
        {
        }

        Android.Keyboard.RatioChanged = ratio =>
        {
            try
            {
                Save.SaveSection(AndroidSection, System.Text.Json.JsonSerializer.Serialize(new AndroidSettings { KeyboardHeightRatio = ratio }));
            }
            catch
            {
            }
        };
    }

    internal void SaveProgress()
    {
        if (_saveLoaded)
        {
            WriteProgress();
        }
    }

    private void ResetUpgrades()
    {
        _upgrades.ResetAll();
        _offline.ResetMinutes();
        SaveUpgradeStates();
    }

    private bool ResetSingleUpgrade(int number)
    {
        bool reset = _upgrades.ResetOne(number);

        if (reset)
        {
            SaveUpgradeStates();
        }

        return reset;
    }

    private bool GiveSingleUpgrade(int number)
    {
        bool given = _upgrades.GiveOne(number);

        if (given)
        {
            SaveUpgradeStates();
        }

        return given;
    }

    private void ResetAchievements()
    {
        _achievements.ResetAll();
    }

    private static KeyboardState ApplyGamePadBAsEscape(KeyboardState raw)
    {
        bool padB = false;

        try
        {
            padB = GamePad.GetState(PlayerIndex.One).Buttons.B == ButtonState.Pressed;
        }
        catch
        {
        }

        if (!padB || raw.IsKeyDown(Keys.Escape))
        {
            return raw;
        }

        var keys = new List<Keys>(raw.GetPressedKeys()) { Keys.Escape };
        return new KeyboardState(keys.ToArray());
    }

    private const long BackEscapeDebounceMs = 350;

    private bool _previousPadBack;
    private bool _previousRawEscape;
    private long _lastBackEscapeTick;

    private KeyboardState ApplyAndroidBackAsEscape(KeyboardState raw)
    {
        bool padBack = GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed;
        bool padBackEdge = padBack && !_previousPadBack;
        _previousPadBack = padBack;

        bool rawEscape = raw.IsKeyDown(Keys.Escape);
        bool rawEscapeEdge = rawEscape && !_previousRawEscape;
        _previousRawEscape = rawEscape;

        bool activityBack = AndroidBack.ConsumeRequest();

        var keys = new List<Keys>();
        foreach (var key in raw.GetPressedKeys())
        {
            if (key != Keys.Escape)
            {
                keys.Add(key);
            }
        }

        if (padBackEdge || rawEscapeEdge || activityBack)
        {
            long now = Environment.TickCount64;

            if (now - _lastBackEscapeTick >= BackEscapeDebounceMs)
            {
                _lastBackEscapeTick = now;
                keys.Add(Keys.Escape);
            }
        }

        return new KeyboardState(keys.ToArray());
    }

    private int _mouseTouchId = -1;
    private bool _mouseTouchOnUi;

    private MouseState ReadAndroidMouseState()
    {
        if (!Android.Touch.Enabled)
        {
            return GetAndroidMouseState();
        }

        var hardwareMouse = Mouse.GetState();
        var down = Android.Touch.FrameDown;
        var fresh = Android.Touch.FramePressed;

        Point? chosen = null;

        bool uiHeld = false;

        if (_mouseTouchId >= 0 && _mouseTouchOnUi)
        {
            foreach (var pointer in down)
            {
                if (pointer.Id == _mouseTouchId)
                {
                    uiHeld = true;
                    break;
                }
            }
        }

        Android.Touch.Pointer? newest = null;

        for (int i = fresh.Count - 1; i >= 0; i--)
        {
            var candidate = fresh[i];

            if (uiHeld && _button != null && _button.TouchHitsButton(new Point(candidate.X, candidate.Y)))
            {
                continue;
            }

            newest = candidate;
            break;
        }

        if (newest.HasValue)
        {
            var picked = newest.Value;
            _mouseTouchId = picked.Id;
            _mouseTouchOnUi = _button == null || !_button.TouchHitsButton(new Point(picked.X, picked.Y));
            chosen = new Point(picked.X, picked.Y);

            foreach (var pointer in down)
            {
                if (pointer.Id == picked.Id)
                {
                    chosen = new Point(pointer.X, pointer.Y);
                    break;
                }
            }

            if (_previousMouseState.LeftButton == ButtonState.Pressed)
            {
                _previousMouseState = new MouseState(
                    _previousMouseState.X,
                    _previousMouseState.Y,
                    _previousMouseState.ScrollWheelValue,
                    ButtonState.Released,
                    _previousMouseState.MiddleButton,
                    _previousMouseState.RightButton,
                    _previousMouseState.XButton1,
                    _previousMouseState.XButton2,
                    _previousMouseState.HorizontalScrollWheelValue);
            }
        }
        else if (_mouseTouchId >= 0)
        {
            foreach (var pointer in down)
            {
                if (pointer.Id == _mouseTouchId)
                {
                    chosen = new Point(pointer.X, pointer.Y);
                    break;
                }
            }

            if (chosen == null)
            {
                _mouseTouchId = -1;
                _mouseTouchOnUi = false;
            }
        }

        if (chosen == null)
        {

            if (Android.Touch.MouseActive)
            {
                return new MouseState(
                    Android.Touch.FrameMouseX,
                    Android.Touch.FrameMouseY,
                    hardwareMouse.ScrollWheelValue,
                    ButtonState.Released,
                    hardwareMouse.MiddleButton,
                    hardwareMouse.RightButton,
                    hardwareMouse.XButton1,
                    hardwareMouse.XButton2,
                    hardwareMouse.HorizontalScrollWheelValue);
            }

            return hardwareMouse;
        }

        return new MouseState(
            chosen.Value.X,
            chosen.Value.Y,
            hardwareMouse.ScrollWheelValue,
            ButtonState.Pressed,
            hardwareMouse.MiddleButton,
            hardwareMouse.RightButton,
            hardwareMouse.XButton1,
            hardwareMouse.XButton2,
            hardwareMouse.HorizontalScrollWheelValue);
    }

    private MouseState GetPointerState()
    {
        return OperatingSystem.IsAndroid() ? _androidPointerState : Mouse.GetState();
    }

    private static MouseState GetAndroidMouseState()
    {
        var hardwareMouse = Mouse.GetState();
        var touches = TouchPanel.GetState();

        foreach (var touch in touches)
        {
            if (touch.State == TouchLocationState.Pressed || touch.State == TouchLocationState.Moved)
            {
                return new MouseState(
                    (int)touch.Position.X,
                    (int)touch.Position.Y,
                    hardwareMouse.ScrollWheelValue,
                    ButtonState.Pressed,
                    hardwareMouse.MiddleButton,
                    hardwareMouse.RightButton,
                    hardwareMouse.XButton1,
                    hardwareMouse.XButton2,
                    hardwareMouse.HorizontalScrollWheelValue);
            }
        }

        return hardwareMouse;
    }

    private static MouseState MaskMousePosition(MouseState source)
    {
        return new MouseState(
            -1, -1,
            source.ScrollWheelValue,
            source.LeftButton,
            source.MiddleButton,
            source.RightButton,
            source.XButton1,
            source.XButton2,
            source.HorizontalScrollWheelValue);
    }

    private RenderTarget2D _sceneTarget;
    private bool _sceneCapturing;

    private void BeginScene(bool captureForImage = false)
    {
        _sceneCapturing = false;

        if (_exitHandler.Active || captureForImage)
        {
            try
            {
                var viewport = GraphicsDevice.Viewport;
                int width = Math.Max(1, viewport.Width);
                int height = Math.Max(1, viewport.Height);

                if (_sceneTarget == null || _sceneTarget.IsDisposed || _sceneTarget.Width != width || _sceneTarget.Height != height)
                {
                    _sceneTarget?.Dispose();
                    _sceneTarget = new RenderTarget2D(GraphicsDevice, width, height);
                }

                GraphicsDevice.SetRenderTarget(_sceneTarget);
                _sceneCapturing = true;
            }
            catch
            {
                _sceneCapturing = false;
                GraphicsDevice.SetRenderTarget(null);
            }
        }

        GraphicsDevice.Clear(Color.CornflowerBlue);
    }

    private void DrawExitOverlay()
    {
        if (_sceneCapturing)
        {
            _sceneCapturing = false;
            GraphicsDevice.SetRenderTarget(null);
            _exitHandler.DrawLive(_spriteBatch, _sceneTarget);
            return;
        }

        _exitHandler.Draw(_spriteBatch);
    }

    private void DrawImage(MouseState pointerState)
    {
        if (!_image.Visible)
        {
            return;
        }

        Texture2D scene = null;

        if (_sceneCapturing && !_exitHandler.Active)
        {
            _sceneCapturing = false;
            GraphicsDevice.SetRenderTarget(null);
            scene = _sceneTarget;
        }

        _image.Draw(_spriteBatch, scene, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, pointerState.Position);
    }

    protected override void Draw(GameTime gameTime)
    {
        DrawFrame(gameTime);

        bool introNameShowing = _home?.IntroActive == true && _home.IntroReveal <= 0f;

        bool cursorAvailable = !OperatingSystem.IsAndroid() || (Android.Touch.Enabled && Android.Touch.MouseActive);

        if (cursorAvailable
            && _newYear != null
            && _newYear.Active
            && !introNameShowing)
        {
            Point cursorPosition;
            bool cursorPressed;

            if (OperatingSystem.IsAndroid())
            {
                cursorPosition = new Point(Android.Touch.FrameMouseX, Android.Touch.FrameMouseY);
                cursorPressed = Android.Touch.FrameMouseDown;
            }
            else
            {
                var mouse = Mouse.GetState();
                cursorPosition = mouse.Position;
                cursorPressed = mouse.LeftButton == ButtonState.Pressed;
            }

            var viewport = GraphicsDevice.Viewport;

            _newYear.DrawCursor(
                _spriteBatch,
                cursorPosition,
                cursorPressed,
                viewport.Width,
                viewport.Height);
        }
    }

    private void DrawFrame(GameTime gameTime)
    {
        if (OperatingSystem.IsAndroid() && AndroidLifecycle.Paused)
        {
            return;
        }

        _home.PrepareFadeSnapshot(_spriteBatch);

        if (_controls.Visible)
        {
            BeginScene();
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _controls.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();
            DrawExitOverlay();
            return;
        }

        if (_info.Visible)
        {
            BeginScene();
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _info.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();
            DrawExitOverlay();
            return;
        }

        if (_statistics.Visible)
        {
            BeginScene();
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _statistics.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();
            DrawExitOverlay();
            return;
        }

        if (_settings.Visible)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            _spriteBatch.Begin();
            _settings.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _spriteBatch.End();
            return;
        }

        if (_inventory.Visible)
        {
            BeginScene();
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _inventory.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();
            DrawExitOverlay();
            return;
        }

        if (_events.Visible)
        {
            BeginScene();
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _events.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();
            DrawExitOverlay();
            return;
        }

        if (_achievements.Visible)
        {
            BeginScene();
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _achievements.Draw(_spriteBatch, OperatingSystem.IsAndroid() ? GetPointerState() : Mouse.GetState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();
            DrawExitOverlay();
            return;
        }

        if (_home.Visible)
        {
            BeginScene(_image.Visible);

            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _home.Draw(_spriteBatch, GetPointerState());
            _achievements.DrawPopup(_spriteBatch);
            _spriteBatch.End();

            DrawImage(GetPointerState());

            DrawExitOverlay();

            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _update.Fade = (1f - _exitHandler.QuitFadeAlpha) * _home.IntroReveal * (1f - _image.Opacity);
            _update.Draw(_spriteBatch, _defaultFont, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, GetPointerState().Position);
            _spriteBatch.End();

            if (_startupFadeAlpha > 0f && !_home.IntroActive)
            {
                _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
                _spriteBatch.Draw(
                    _uiPixel,
                    new Rectangle(0, 0, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height),
                    Color.Black.WithAlpha(_startupFadeAlpha));
                _spriteBatch.End();
            }

            return;
        }

        var pointerState = GetPointerState();

        _upgrades.PrepareComposite(_spriteBatch, pointerState);
        _configMenu.PrepareComposite(_spriteBatch, pointerState);

        BeginScene();

        _spriteBatch.Begin();
        _background.Draw(_spriteBatch, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
        _spriteBatch.End();

        _effect.DrawFollowing(_spriteBatch, _defaultFont, _scoreTextScale);
        _upgrades.DrawWorkers(_spriteBatch);

        _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        _button.Draw(_spriteBatch);
        _spriteBatch.End();

        _miniEvent.Draw(_spriteBatch, _defaultFont);
        _newYear.DrawExplosions(_spriteBatch, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
        _miniEventBonus.Draw(_spriteBatch, _defaultFont, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);

        _effect.Draw(_spriteBatch, _defaultFont, _scoreTextScale);

        if (_settings.GetToggle("Mostrar sequência"))
        {
            _streak.Draw(_spriteBatch, _defaultFont, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, _scoreTextScale);
        }

        bool hasRects = _pendingRects.Count > 0;
        bool hasTexts = _pendingTexts.Count > 0;

        if (hasRects || hasTexts)
        {
            var now = DateTime.UtcNow;
            _pendingRects.RemoveAll(r => !r.Persistent && r.ExpiresAt <= now);
            _pendingTexts.RemoveAll(t => !t.Persistent && t.ExpiresAt <= now);

            if (_pendingRects.Count > 0 || _pendingTexts.Count > 0)
            {
                _spriteBatch.Begin();

                foreach (var pendingRect in _pendingRects)
                {
                    _spriteBatch.Draw(_uiPixel, pendingRect.Rect, pendingRect.Color);
                }

                foreach (var pending in _pendingTexts)
                {
                    var font = _fonts.TryGetValue(pending.FontKey, out var f) ? f : _defaultFont;
                    var size = font.MeasureString(pending.Text) * pending.Scale;
                    var origin = GetAnchorOrigin(pending.Anchor, size / pending.Scale);

                    _spriteBatch.DrawString(
                        font,
                        pending.Text,
                        pending.Position,
                        pending.Color,
                        0f,
                        origin,
                        pending.Scale,
                        SpriteEffects.None,
                        0f);
                }

                _spriteBatch.End();
            }
        }

        _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        _offline.Draw(
            _spriteBatch,
            _defaultFont,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            new Point(_buttonRect.Center.X, (int)(_scoreTextPosition.Y - _defaultFont.LineSpacing * _scoreTextScale * 0.9f)),
            _saveLoaded && _upgrades.OfflineEarningsPurchased,
            1f);
        _spriteBatch.End();

        _console.Draw(_spriteBatch);
        _upgrades.Draw(_spriteBatch, pointerState);
        _configMenu.Draw(_spriteBatch, pointerState);
        _upgrades.CursorClearance = OperatingSystem.IsAndroid()
            ? 0
            : _newYear.CursorDrawHeight(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
        _upgrades.DrawTooltips(_spriteBatch, pointerState);

        Rectangle noticeBounds = _update.Bounds;
        _controlsPanel.Draw(
            _spriteBatch,
            GraphicsDevice.Viewport.Width,
            GraphicsDevice.Viewport.Height,
            noticeBounds.IsEmpty ? int.MaxValue : noticeBounds.Y);

        _home.DrawFadeOut(_spriteBatch);

        _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        _achievements.DrawPopup(_spriteBatch);
        _spriteBatch.End();

        DrawExitOverlay();

        _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        _update.Fade = 1f - _exitHandler.QuitFadeAlpha;
        _update.Draw(_spriteBatch, _defaultFont, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, pointerState.Position);
        _spriteBatch.End();

        if (_startupFadeAlpha > 0f)
        {
            _spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            _spriteBatch.Draw(
                _uiPixel,
                new Rectangle(0, 0, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height),
                Color.Black.WithAlpha(_startupFadeAlpha));
            _spriteBatch.End();
        }

        base.Draw(gameTime);
    }

    public long GetCurrentScore()
    {
        return _score;
    }

    private int CountAchievements(bool unlockedOnly)
    {
        int count = 0;
        var list = _achievements?.All;

        if (list == null)
        {
            return 0;
        }

        foreach (var achievement in list)
        {
            if (achievement.Id == "console")
            {
                continue;
            }

            if (!unlockedOnly || achievement.Unlocked)
            {
                count++;
            }
        }

        return count;
    }

    private int CountPurchasedUpgrades()
    {
        int total = 0;
        var list = _upgrades?.GetUpgradeInfos();

        if (list == null)
        {
            return 0;
        }

        foreach (var upgrade in list)
        {
            total += Math.Max(0, upgrade.Level);
        }

        return total;
    }

    private void HitMiniEvent(Point position)
    {
        if (_miniEvent.RegisterHit())
        {
            CollectMiniEvent(position);
        }
    }

    private void CollectMiniEvent(Point position)
    {
        bool wasGold = _miniEvent.Gold;
        long reward = wasGold ? MiniEvent.RollGoldReward(_score) : MiniEvent.RollReward(_score);
        bool wasAlternate = _miniEvent.Alternate;
        _miniEvent.Collect();

        if (reward > 0)
        {
            _score += reward;
            _statistics.AddEarned(reward);
            _effect.Add(reward, new Vector2(position.X, position.Y), _scoreTextScale);
        }

        _statistics.AddMiniEvent(wasGold ? 3 : (wasAlternate ? 2 : 1));

        var popupPosition = new Vector2(position.X, position.Y);

        bool upgradeBonus = wasGold ? MiniEvent.RollGoldUpgradeBonus() : MiniEvent.RollUpgradeBonus();

        if (upgradeBonus && _upgrades.GrantRandomFreeLevel(out string upgradeName, out int upgradeLevel))
        {
            _miniEventBonus.ShowText(popupPosition, $"Upgrade grátis: {upgradeName} (nv. {upgradeLevel})");
        }

        if (wasAlternate && _events.ChristmasActive)
        {

            _statistics.CountChristmasBox();

            if (_statistics.ChristmasHatAllowed)
            {
                int hat = MiniEvent.RollChristmasHat(_statistics.HasChristmasHat);

                if (hat >= 0 && _statistics.AddChristmasHat(hat, DateTime.UtcNow))
                {
                    _miniEventBonus.ShowHat(popupPosition, hat);
                    _achievements.ShowNotice("Novo Item", MiniEventBonusEffect.HatNames[hat], 5f, PopupStyle.Item);
                }
            }
        }

        long miniEventsTotal = _statistics.MiniEventsTotal;

        if (miniEventsTotal >= 1)
        {
            _achievements.UnlockById("mini_event_1");
        }

        if (miniEventsTotal >= 10)
        {
            _achievements.UnlockById("mini_event_10");
        }

        if (miniEventsTotal >= 100)
        {
            _achievements.UnlockById("mini_event_100");
        }

        OnScoreChanged?.Invoke(this, EventArgs.Empty);
    }

    private int _lastCheckedStreak = -1;

    private void CheckStreakAchievements()
    {
        int streak = _streak?.Max ?? 0;

        if (streak == _lastCheckedStreak)
        {
            return;
        }

        _lastCheckedStreak = streak;

        if (streak >= 3) _achievements.UnlockById("streak_3");
        if (streak >= 10) _achievements.UnlockById("streak_10");
        if (streak >= 30) _achievements.UnlockById("streak_30");
        if (streak >= 100) _achievements.UnlockById("streak_100");
    }

    public void SetScore(long newScore)
    {
        long previous = _score;
        _score = Math.Max(0L, newScore);
        _achievements?.NoteConsoleScore(previous, _score);
        OnScoreChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool _formatScore = true;

    private static readonly string[] ScoreSuffixes = { "", "K", "M", "B", "T", "Qa", "Qi" };

    internal static string FormatScoreCompact(long value)
    {
        if (value > -1000 && value < 1000)
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        bool negative = value < 0;
        decimal number = Math.Abs((decimal)value);
        int index = 0;

        while (number >= 1000m && index < ScoreSuffixes.Length - 1)
        {
            number /= 1000m;
            index++;
        }

        decimal truncated = Math.Truncate(number * 100m) / 100m;
        string text = truncated.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        return (negative ? "-" : "") + text + ScoreSuffixes[index];
    }

    private void RefreshScoreFormatSetting()
    {
        bool format = _settings?.GetToggle("Formatar pontuação") ?? true;

        if (format != _formatScore)
        {
            _formatScore = format;
            UpdateScoreDisplay();
        }
    }

    private void UpdateScoreDisplay()
    {
        ((IGameContext)this).ShowText(
            _formatScore ? FormatScoreCompact(_score) : _score.ToString(),
            _scoreTextPosition,
            Color.Black,
            scale: _scoreTextScale,
            fontKey: "default",
            anchor: TextAnchor.BottomCenter,
            key: ScoreTextKey,
            persistent: true);
    }

    internal void AddPendingRect(
        Rectangle rect, Color color,
        float durationSeconds, string key = null, bool persistent = false)
    {
        if (key != null)
        {
            _pendingRects.RemoveAll(r => r.Key == key);
        }

        _pendingRects.Add(new PendingRect
        {
            Rect = rect,
            Color = color,
            Key = key,
            Persistent = persistent,
            ExpiresAt = DateTime.UtcNow.AddSeconds(durationSeconds)
        });
    }

    internal void AddPendingText(
        string text, Vector2 position, Color color,
        float durationSeconds, float scale, string fontKey, TextAnchor anchor,
        string key = null, bool persistent = false)
    {
        if (key != null)
        {
            _pendingTexts.RemoveAll(t => t.Key == key);
        }

        _pendingTexts.Add(new PendingText
        {
            Text = text,
            Position = position,
            Color = color,
            Scale = scale,
            FontKey = fontKey,
            Anchor = anchor,
            Key = key,
            Persistent = persistent,
            ExpiresAt = DateTime.UtcNow.AddSeconds(durationSeconds)
        });
    }

    private static Vector2 GetAnchorOrigin(TextAnchor anchor, Vector2 size)
    {
        float x = anchor switch
        {
            TextAnchor.TopLeft or TextAnchor.MiddleLeft or TextAnchor.BottomLeft => 0f,
            TextAnchor.TopCenter or TextAnchor.MiddleCenter or TextAnchor.BottomCenter => size.X / 2f,
            TextAnchor.TopRight or TextAnchor.MiddleRight or TextAnchor.BottomRight => size.X,
            _ => 0f
        };

        float y = anchor switch
        {
            TextAnchor.TopLeft or TextAnchor.TopCenter or TextAnchor.TopRight => 0f,
            TextAnchor.MiddleLeft or TextAnchor.MiddleCenter or TextAnchor.MiddleRight => size.Y / 2f,
            TextAnchor.BottomLeft or TextAnchor.BottomCenter or TextAnchor.BottomRight => size.Y,
            _ => 0f
        };

        return new Vector2(x, y);
    }
}

public static class ShapeContextExtensions
{
    public static void DrawLine(
        this IGameContext context,
        Vector2 start,
        Vector2 end,
        Color color,
        int thickness = 1)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawLine(sb, start, end, color, thickness);
                sb.End();
            }
        }
    }

    public static void DrawDot(
        this IGameContext context,
        Vector2 position,
        Color color,
        int size = 8)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawDot(sb, position, color, size);
                sb.End();
            }
        }
    }

    public static void DrawFilledRectangle(
        this IGameContext context,
        Rectangle rect,
        Color color)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawFilledRectangle(sb, rect, color);
                sb.End();
            }
        }
    }

    public static void DrawRectangleBorder(
        this IGameContext context,
        Rectangle rect,
        Color color,
        int thickness = 1)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawRectangleBorder(sb, rect, color, thickness);
                sb.End();
            }
        }
    }

    public static void DrawPolygon(
        this IGameContext context,
        System.Collections.Generic.List<Vector2> points,
        Color color,
        int thickness = 1)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawPolygon(sb, points, color, thickness);
                sb.End();
            }
        }
    }

    public static void DrawCircle(
        this IGameContext context,
        Vector2 center,
        float radius,
        Color color,
        int thickness = 1,
        int segments = 32)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawCircleBorder(sb, center, radius, color, thickness, segments);
                sb.End();
            }
        }
    }

    public static void DrawCross(
        this IGameContext context,
        Vector2 center,
        float size,
        Color color,
        int thickness = 1)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawCross(sb, center, size, color, thickness);
                sb.End();
            }
        }
    }

    public static void DrawArrow(
        this IGameContext context,
        Vector2 start,
        Vector2 end,
        Color color,
        int thickness = 1,
        float arrowHeadSize = 10f)
    {
        if (context is Game1 game)
        {
            var sb = GetSpriteBatchFromGame(game);
            if (sb != null)
            {
                sb.Begin();
                ShapeRenderer.DrawArrow(sb, start, end, color, thickness, arrowHeadSize);
                sb.End();
            }
        }
    }

    private static SpriteBatch GetSpriteBatchFromGame(Game1 game)
    {
        var field = typeof(Game1).GetField("_spriteBatch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return field?.GetValue(game) as SpriteBatch;
    }
}