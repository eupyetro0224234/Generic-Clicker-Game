using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using GenericClickerGame.Data;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Keyboard = GenericClickerGame.Android.Keyboard;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame.Menus;

public class Console
{
    private class HistoryEntry
    {
        public string Cmd { get; set; }
        public string Time { get; set; }
        public List<string> Output { get; set; }
    }

    private static readonly Color PanelColor = new Color(20, 20, 40);
    private static readonly Color PanelBorderColor = new Color(100, 100, 200);
    private static readonly Color OutputTextColor = new Color(200, 200, 255);
    private static readonly Color InputTextColor = new Color(200, 255, 200);

    private const int BasePanelRadius = 22;
    private const int BasePanelBorderThickness = 2;
    private const float BaseTextScale = 0.4f;
    private const float BaseLineHeight = 24f;
    private const int BaseBottomPadding = 55;
    private const float BaseInputRowExtraOffset = 14f;
    private const int MaxLines = 200;
    private const int MaxInputLength = 100;
    private const int MinAndroidPanelWidth = 200;
    private const int HistoryPullLines = 2;

    private static readonly RasterizerState ScissorRasterizer = new RasterizerState
    {
        CullMode = CullMode.None,
        ScissorTestEnable = true,
    };

    private const float CursorBlinkInterval = 0.5f;

    private const float KeyRepeatInitialDelay = 0.4f;
    private const float KeyRepeatInterval = 0.05f;

    private float _backspaceRepeatTimer;
    private float _upScrollRepeatTimer;
    private float _downScrollRepeatTimer;
    private float _historyUpRepeatTimer;
    private float _historyDownRepeatTimer;

    private readonly RepeatKeyGroup _verticalArrowGroup = new();
    private readonly RepeatKeyGroup _horizontalArrowGroup = new();

    private readonly GraphicsDevice _device;
    private readonly SpriteFont _font;
    private readonly Texture2D _pixel;

    public Func<long> ScoreProvider { get; set; }
    public Action<long> ScoreSetter { get; set; }
    public Action UpgradesResetter { get; set; }
    public Func<IReadOnlyList<UpgradeInfo>> UpgradesListProvider { get; set; }
    public Func<int, bool> SingleUpgradeResetter { get; set; }
    public Func<int, bool> SingleUpgradeGiver { get; set; }
    public Action AchievementsResetter { get; set; }
    public Action SettingsResetter { get; set; }
    public Func<IReadOnlyList<Achievement>> AchievementsProvider { get; set; }
    public Action<int> SingleAchievementResetter { get; set; }
    public Func<int, bool> SingleAchievementGiver { get; set; }
    public Func<bool> WorkerLimitProvider { get; set; }
    public Action<bool> WorkerLimitSetter { get; set; }
    public Func<bool> WorkerLifeProvider { get; set; }
    public Action<bool> WorkerLifeSetter { get; set; }
    public Action ExitCommandRequested { get; set; }
    public Func<Point, bool> PointerBlocked { get; set; }
    public Func<Rectangle> LeftObstacle { get; set; }
    public Func<Rectangle> RightObstacle { get; set; }
    public Func<Rectangle> BottomObstacle { get; set; }
    public Action CommandUsed { get; set; }
    public Action PointsResetPerformed { get; set; }
    public Action FullResetPerformed { get; set; }

    private bool _awaitingResetAllConfirmation;

    public bool Visible { get; private set; }

    public Rectangle PanelRect => Visible ? GetPanelRect(_device.Viewport.Width, _device.Viewport.Height) : Rectangle.Empty;

    private string _inputText = "";
    private int _cursorPos;

    private List<string> _lines = new();
    private List<string> _sessionLines;
    private int _scrollOffset;

    private readonly List<HistoryEntry> _history = new();
    private int _historyIndex = -1;
    private string _draft;

    private float _blinkTimer;
    private float _cursorForceVisibleTimer;

    private bool _keyboardOpen;
    private bool _focused = true;
    private bool _caretMetricsReady;
    private float _caretTop;
    private float _caretBottom;
    private HashSet<char> _supportedChars;
    private bool _touchActive;
    private bool _touchMoved;
    private Point _touchStart;
    private int _touchStartScroll;

    private Texture2D _panelTexture;
    private Texture2D _panelSliceTexture;
    private int _panelSliceCap;
    private int _panelSliceRadius = -1;
    private int _panelSliceBorder = -1;
    private int _panelWidthCached = -1;
    private int _panelHeightCached = -1;

    public Console(GraphicsDevice device, SpriteFont font)
    {
        _device = device;
        _font = font;

        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });

        LoadHistory();
    }

    private void LoadHistory()
    {
        try
        {
            string blob = Save.LoadHistory();

            if (string.IsNullOrWhiteSpace(blob))
            {
                return;
            }

            var entries = JsonSerializer.Deserialize<List<HistoryEntry>>(blob);
            if (entries == null)
            {
                return;
            }

            foreach (var entry in entries)
            {
                entry.Output ??= new List<string>();
                _history.Add(entry);
            }
        }
        catch (JsonException)
        {
        }
        catch
        {
        }
    }

    private void SaveHistory()
    {
        try
        {
            string blob = JsonSerializer.Serialize(_history);
            long score = ScoreProvider != null ? ScoreProvider() : 0;

            Task.Run(() =>
            {
                try
                {
                    Save.SaveScoreAndHistory(score, blob);
                }
                catch
                {
                }
            });
        }
        catch
        {
        }
    }

    public void RestoreGpuResources()
    {
        _pixel?.SetData(new[] { Color.White });

        _panelTexture?.Dispose();
        _panelTexture = null;
        _panelWidthCached = -1;
        _panelHeightCached = -1;
        _panelSliceTexture?.Dispose();
        _panelSliceTexture = null;
    }

    public void Open()
    {
        Visible = true;

        if (_lines.Count == 0)
        {
            _lines.Add("Console ativado.");
        }

        _backspaceRepeatTimer = 0f;
        _verticalArrowGroup.Reset();
        _horizontalArrowGroup.Reset();
        _blinkTimer = 0f;
        _cursorForceVisibleTimer = CursorBlinkInterval;
        _awaitingResetAllConfirmation = false;
        _focused = true;

        if (OperatingSystem.IsAndroid())
        {
            Keyboard.Reset();
            _keyboardOpen = false;
            _touchActive = false;
        }
    }

    public void Blur()
    {
        if (OperatingSystem.IsAndroid() && _keyboardOpen)
        {
            _keyboardOpen = false;
            _touchActive = false;
            Keyboard.Hide();
        }
    }

    private static bool DesktopInput => !OperatingSystem.IsAndroid() || RawTouch.HardwareKeyboard;

    private bool IsInputFocused => DesktopInput ? _focused : _keyboardOpen;

    public bool TypingFocused => !DesktopInput || _focused;

    public void Focus()
    {
        if (DesktopInput)
        {
            _focused = true;
            ResetCursorBlink();
        }
    }

    public void Close()
    {
        Visible = false;
        _awaitingResetAllConfirmation = false;

        if (OperatingSystem.IsAndroid())
        {
            _keyboardOpen = false;
            _touchActive = false;
            Keyboard.Hide();
        }
    }

    public void Update(
        GameTime gameTime,
        KeyboardState keyboardState,
        KeyboardState previousKeyboardState,
        MouseState mouseState,
        MouseState previousMouseState,
        bool altF4PressedNow = false)
    {
        if (!Visible)
        {
            return;
        }

        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

        _blinkTimer += dt;
        if (_cursorForceVisibleTimer > 0f)
        {
            _cursorForceVisibleTimer -= dt;
        }

        int scrollDelta = Math.Sign(mouseState.ScrollWheelValue - previousMouseState.ScrollWheelValue);
        if (scrollDelta != 0)
        {
            _scrollOffset = Math.Clamp(_scrollOffset + scrollDelta, 0, GetMaxScroll());
        }

        bool KeyPressed(Keys key) => keyboardState.IsKeyDown(key) && !previousKeyboardState.IsKeyDown(key);

        if (KeyPressed(Keys.Escape) || altF4PressedNow)
        {
            Close();
            return;
        }

        if (OperatingSystem.IsAndroid() && DesktopInput && _keyboardOpen)
        {
            _keyboardOpen = false;
            _touchActive = false;
            _focused = true;
            Keyboard.Hide();
        }

        if (!DesktopInput)
        {
            PollSoftKeyboard();
            HandleTouch(mouseState, previousMouseState);
        }
        else
        {
            HandleFocusClick(mouseState, previousMouseState);

            if (!_focused)
            {
                return;
            }
        }

        if (KeyPressedOrRepeating(Keys.Back, keyboardState, previousKeyboardState, dt, ref _backspaceRepeatTimer))
        {
            if (_cursorPos > 0)
            {
                _inputText = _inputText.Remove(_cursorPos - 1, 1);
                _cursorPos--;
            }

            ResetCursorBlink();
            return;
        }

        if (KeyPressed(Keys.Enter))
        {
            ResetCursorBlink();
            SubmitCommand();
            return;
        }

        bool historyUp = KeyPressedOrRepeating(Keys.Up, keyboardState, previousKeyboardState, dt, ref _historyUpRepeatTimer);
        bool historyDown = KeyPressedOrRepeating(Keys.Down, keyboardState, previousKeyboardState, dt, ref _historyDownRepeatTimer);

        if (historyUp || historyDown)
        {
            if (historyUp != historyDown)
            {
                NavigateHistory(older: historyUp);
            }

            ResetCursorBlink();
            return;
        }

        if (KeyPressedOrRepeating(Keys.PageUp, keyboardState, previousKeyboardState, dt, ref _upScrollRepeatTimer))
        {
            _scrollOffset = Math.Clamp(_scrollOffset + GetPageSize(), 0, GetMaxScroll());
            return;
        }

        if (KeyPressedOrRepeating(Keys.PageDown, keyboardState, previousKeyboardState, dt, ref _downScrollRepeatTimer))
        {
            _scrollOffset = Math.Clamp(_scrollOffset - GetPageSize(), 0, GetMaxScroll());
            return;
        }

        if (_horizontalArrowGroup.Poll(Keys.Left, keyboardState, previousKeyboardState, dt, KeyRepeatInitialDelay, KeyRepeatInterval))
        {
            if (_cursorPos > 0) _cursorPos--;
            ResetCursorBlink();
            return;
        }

        if (_horizontalArrowGroup.Poll(Keys.Right, keyboardState, previousKeyboardState, dt, KeyRepeatInitialDelay, KeyRepeatInterval))
        {
            if (_cursorPos < _inputText.Length) _cursorPos++;
            ResetCursorBlink();
            return;
        }

        if (KeyPressed(Keys.Home))
        {
            _cursorPos = 0;
            ResetCursorBlink();
            return;
        }

        if (KeyPressed(Keys.End))
        {
            _cursorPos = _inputText.Length;
            ResetCursorBlink();
            return;
        }

        var typedChar = GetTypedChar(keyboardState, previousKeyboardState);
        if (typedChar.HasValue)
        {
            _inputText = _inputText.Insert(_cursorPos, typedChar.Value.ToString());
            _cursorPos++;
            ResetCursorBlink();
        }
    }

    private void ResetCursorBlink() => _cursorForceVisibleTimer = CursorBlinkInterval;

    private void HandleFocusClick(MouseState mouseState, MouseState previousMouseState)
    {
        bool pressedNow =
            (mouseState.LeftButton == ButtonState.Pressed && previousMouseState.LeftButton == ButtonState.Released) ||
            (mouseState.RightButton == ButtonState.Pressed && previousMouseState.RightButton == ButtonState.Released) ||
            (mouseState.MiddleButton == ButtonState.Pressed && previousMouseState.MiddleButton == ButtonState.Released);

        if (!pressedNow)
        {
            return;
        }

        var position = mouseState.Position;
        bool inside = PanelRect.Contains(position) && !(PointerBlocked?.Invoke(position) ?? false);

        if (inside && !_focused)
        {
            ResetCursorBlink();
        }

        _focused = inside;
    }

    private void EnsureCaretMetrics()
    {
        if (_caretMetricsReady)
        {
            return;
        }

        _caretMetricsReady = true;

        float top = float.MaxValue;
        float bottom = float.MinValue;

        try
        {
            var glyphs = _font.GetGlyphs();

            foreach (char c in "AHdlbk")
            {
                if (glyphs.TryGetValue(c, out var glyph))
                {
                    top = Math.Min(top, glyph.Cropping.Y);
                }
            }

            foreach (char c in "gjpqy")
            {
                if (glyphs.TryGetValue(c, out var glyph))
                {
                    bottom = Math.Max(bottom, glyph.Cropping.Y + glyph.BoundsInTexture.Height);
                }
            }
        }
        catch
        {
        }

        if (top == float.MaxValue || bottom == float.MinValue || bottom <= top)
        {
            _caretTop = 0f;
            _caretBottom = _font.LineSpacing;
            return;
        }

        _caretTop = top;
        _caretBottom = bottom;
    }

    private int GetPageSize()
    {
        int screenWidth = _device.Viewport.Width;
        int screenHeight = _device.Viewport.Height;
        float scale = GetUiScale(screenWidth, screenHeight);
        var panelRect = GetPanelRect(screenWidth, screenHeight);
        return Math.Max(1, GetVisibleLines(panelRect, scale) - 1);
    }

    private int GetMaxScroll()
    {
        int screenWidth = _device.Viewport.Width;
        int screenHeight = _device.Viewport.Height;
        float scale = GetUiScale(screenWidth, screenHeight);
        var panelRect = GetPanelRect(screenWidth, screenHeight);
        return Math.Max(0, _lines.Count - GetVisibleLines(panelRect, scale));
    }

    private int GetVisibleLines(Rectangle panelRect, float scale)
    {
        float lineHeight = BaseLineHeight * scale;

        if (!DesktopInput)
        {
            return Math.Max(1, (int)((panelRect.Height - 20f * scale) / lineHeight) - 1);
        }

        int bottomPadding = Math.Max(8, (int)Math.Round(BaseBottomPadding * scale));
        int inputY = panelRect.Y + panelRect.Height - bottomPadding;
        return Math.Max(1, (int)((inputY - panelRect.Y - 10 * scale) / lineHeight));
    }

    private void OpenKeyboard()
    {
        if (!Keyboard.Available)
        {
            return;
        }

        _keyboardOpen = true;
        ResetCursorBlink();
        Keyboard.Show(_inputText, _cursorPos, MaxInputLength);
    }

    private void PollSoftKeyboard()
    {
        if (Keyboard.ConsumeDismissed())
        {
            _keyboardOpen = false;
        }

        if (Keyboard.TryConsumeText(out string text, out int cursor))
        {
            cursor = Math.Clamp(cursor, 0, text.Length);

            string cleanFull = CleanInput(text);
            string cleanBeforeCursor = CleanInput(text.Substring(0, cursor));
            int cleanCursor = Math.Min(cleanBeforeCursor.Length, cleanFull.Length);

            _inputText = cleanFull;
            _cursorPos = cleanCursor;
            ResetCursorBlink();

            if (cleanFull != text)
            {
                Keyboard.ReplaceText(cleanFull, cleanCursor);
            }
        }

        if (Keyboard.ConsumeSubmit())
        {
            ResetCursorBlink();
            SubmitCommand();

            if (Visible)
            {
                Keyboard.ReplaceText(_inputText, _cursorPos);
            }
        }
    }

    private string CleanInput(string text)
    {
        _supportedChars ??= new HashSet<char>(_font.Characters);

        var builder = new System.Text.StringBuilder(text.Length);

        foreach (char c in text)
        {
            if (builder.Length >= MaxInputLength)
            {
                break;
            }

            if (_supportedChars.Contains(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private void HandleTouch(MouseState mouseState, MouseState previousMouseState)
    {
        bool pressed = mouseState.LeftButton == ButtonState.Pressed;
        bool wasPressed = previousMouseState.LeftButton == ButtonState.Pressed;
        var position = new Point(mouseState.X, mouseState.Y);

        int screenWidth = _device.Viewport.Width;
        int screenHeight = _device.Viewport.Height;
        float scale = GetUiScale(screenWidth, screenHeight);
        float lineHeight = BaseLineHeight * scale;

        if (pressed && !wasPressed)
        {
            bool insidePanel = PanelRect.Contains(position) && !(PointerBlocked?.Invoke(position) ?? false);
            _touchActive = insidePanel;

            if (!insidePanel && _keyboardOpen)
            {
                Blur();
            }

            _touchStart = position;
            _touchStartScroll = _scrollOffset;
            _touchMoved = false;
        }
        else if (pressed && _touchActive)
        {
            int dy = position.Y - _touchStart.Y;

            if (!_touchMoved && Math.Abs(dy) > Math.Max(8f, 12f * scale))
            {
                _touchMoved = true;
            }

            if (_touchMoved)
            {
                int lines = (int)Math.Round(dy / lineHeight);
                int raw = _touchStartScroll + lines;
                int maxScroll = GetMaxScroll();
                _scrollOffset = Math.Clamp(raw, 0, maxScroll);

                int pull = raw > maxScroll ? raw - maxScroll : (raw < 0 ? raw : 0);

                if (pull >= HistoryPullLines && TouchNavigateHistory(older: true))
                {
                    _touchStart = position;
                    _touchStartScroll = _scrollOffset;
                }
                else if (pull <= -HistoryPullLines && TouchNavigateHistory(older: false))
                {
                    _touchStart = position;
                    _touchStartScroll = _scrollOffset;
                }
            }
        }
        else if (!pressed && wasPressed)
        {
            if (_touchActive && !_touchMoved)
            {
                OpenKeyboard();
            }

            _touchActive = false;
        }
    }

    private bool TouchNavigateHistory(bool older)
    {
        if (older)
        {
            if (_history.Count == 0 || _historyIndex == 0)
            {
                return false;
            }
        }
        else if (_historyIndex < 0)
        {
            return false;
        }

        NavigateHistory(older);
        ResetCursorBlink();
        Keyboard.ReplaceText(_inputText, _cursorPos);
        return true;
    }

    private static bool KeyPressedOrRepeating(
        Keys key, KeyboardState keyboardState, KeyboardState previousKeyboardState, float dt, ref float repeatTimer)
    {
        bool isDown = keyboardState.IsKeyDown(key);
        bool wasDown = previousKeyboardState.IsKeyDown(key);

        if (!isDown)
        {
            repeatTimer = 0f;
            return false;
        }

        if (!wasDown)
        {
            repeatTimer = KeyRepeatInitialDelay;
            return true;
        }

        repeatTimer -= dt;
        if (repeatTimer <= 0f)
        {
            repeatTimer = KeyRepeatInterval;
            return true;
        }

        return false;
    }

    private class RepeatKeyGroup
    {
        private Keys? _activeKey;
        private float _timer;

        public void Reset()
        {
            _activeKey = null;
            _timer = 0f;
        }

        public bool Poll(
            Keys key, KeyboardState keyboardState, KeyboardState previousKeyboardState,
            float dt, float initialDelay, float interval)
        {
            bool isDown = keyboardState.IsKeyDown(key);
            bool wasDown = previousKeyboardState.IsKeyDown(key);

            if (!isDown)
            {
                if (_activeKey == key)
                {
                    _activeKey = null;
                }

                return false;
            }

            if (!wasDown)
            {
                bool switchedFromAnotherKey = _activeKey.HasValue && _activeKey.Value != key;
                _activeKey = key;
                _timer = initialDelay;

                return !switchedFromAnotherKey;
            }

            _timer -= dt;
            if (_timer <= 0f)
            {
                _timer = interval;
                return true;
            }

            return false;
        }
    }

    private void NavigateHistory(bool older)
    {
        if (older)
        {
            if (_historyIndex == -1)
            {
                if (_draft != null && _inputText.Length == 0)
                {
                    _inputText = _draft;
                    _draft = null;
                    _cursorPos = _inputText.Length;
                    return;
                }

                if (_history.Count == 0)
                {
                    return;
                }

                _draft = _inputText;
                _sessionLines = new List<string>(_lines);
                _historyIndex = _history.Count - 1;
            }
            else if (_historyIndex > 0)
            {
                _historyIndex--;
            }

            LoadHistoryState(_historyIndex);
        }
        else
        {
            if (_historyIndex == -1)
            {
                if (_inputText.Length > 0)
                {
                    _draft = _inputText;
                    _inputText = "";
                    _cursorPos = 0;
                }

                return;
            }

            if (_historyIndex < _history.Count - 1)
            {
                _historyIndex++;
                LoadHistoryState(_historyIndex);
            }
            else
            {
                _historyIndex = -1;
                _inputText = _draft ?? "";
                _draft = null;
                _lines = _sessionLines != null ? new List<string>(_sessionLines) : new List<string>();
                _sessionLines = null;
            }
        }

        _cursorPos = _inputText.Length;
        _scrollOffset = 0;
    }

    private void LoadHistoryState(int index)
    {
        var entry = _history[index];
        _inputText = entry.Cmd;
        _lines = new List<string>(entry.Output);
    }

    private void SubmitCommand()
    {
        string typed = _inputText.Trim();

        if (typed.Length == 0)
        {
            return;
        }

        if (!_awaitingResetAllConfirmation)
        {
            CommandUsed?.Invoke();
        }

        ExecuteCommand(typed);

        _history.Add(new HistoryEntry
        {
            Cmd = typed,
            Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Output = new List<string>(_lines)
        });
        SaveHistory();

        _historyIndex = -1;
        _draft = null;
        _sessionLines = null;
        _inputText = "";
        _cursorPos = 0;
        _scrollOffset = 0;
    }

    private void ExecuteCommand(string command)
    {
        string cmd = command.ToLowerInvariant().Replace("achivements","achievements");
        _lines = new List<string>();
        _scrollOffset = 0;

        if (_awaitingResetAllConfirmation)
        {
            HandleResetAllAnswer(cmd);
        }
        else if (cmd == "help" || cmd == "?")
        {
            _lines.AddRange(new[]
            {
                "Comandos disponíveis:",
                "achievements list",
                "add points n",
                "exit",
                "give achievements id, id, id",
                "give upgrades id, id, id",
                "help",
                "lock achievements id, id, id",
                "remove points n",
                "reset -a",
                "reset achievements id, id, id",
                "reset points",
                "reset settings",
                "reset upgrades id, id, id",
                "upgrades list",
                "worker life on/off",
                "worker limit on/off",
            });
        }
        else if (cmd.StartsWith("add points"))
        {
            var parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) && n >= 0)
            {
                if (ScoreProvider != null && ScoreSetter != null)
                {
                    long currentScore = ScoreProvider();
                    if (currentScore > long.MaxValue - n)
                    {
                        _lines.Add("Erro: o total ultrapassa o limite de pontos suportado.");
                    }
                    else
                    {
                        ScoreSetter(currentScore + n);
                        _lines.Add($"Foram adicionados {n} pontos.");
                    }
                }
                else
                {
                    _lines.Add("Erro: pontuação não configurada.");
                }
            }
            else
            {
                _lines.Add("Uso: add points n (número inteiro não negativo)");
            }
        }
        else if (cmd.StartsWith("remove points"))
        {
            var parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) && n >= 0)
            {
                if (ScoreProvider != null && ScoreSetter != null)
                {
                    long currentScore = ScoreProvider();
                    ScoreSetter(currentScore - Math.Min(n, currentScore));
                    _lines.Add($"Foram removidos {Math.Min(n, currentScore)} pontos.");
                }
                else
                {
                    _lines.Add("Erro: pontuação não configurada.");
                }
            }
            else
            {
                _lines.Add("Uso: remove points n (número inteiro não negativo)");
            }
        }
        else if (cmd == "reset points")
        {
            if (ScoreSetter != null)
            {
                ScoreSetter(0);
                PointsResetPerformed?.Invoke();
                _lines.Add("Pontos resetados.");
            }
            else
            {
                _lines.Add("Erro: pontuação não configurada.");
            }
        }
        else if (cmd == "give upgrades" || cmd.StartsWith("give upgrades "))
        {
            GiveUpgrades(cmd == "give upgrades" ? "" : cmd.Substring("give upgrades ".Length));
        }
        else if (cmd == "reset upgrades")
        {
            if (UpgradesResetter != null)
            {
                UpgradesResetter();
                _lines.Add("Upgrades resetados.");
            }
            else
            {
                _lines.Add("Erro: upgrades não configurados.");
            }
        }
        else if (cmd.StartsWith("reset upgrades "))
        {
            var list = UpgradesListProvider?.Invoke();

            if (list == null || SingleUpgradeResetter == null)
            {
                _lines.Add("Erro: upgrades não configurados.");
            }
            else if (!TryParseIdList(cmd.Substring("reset upgrades ".Length), out var ids))
            {
                _lines.Add("Uso: reset upgrades id, id, id");
            }
            else
            {
                foreach (int id in ids)
                {
                    UpgradeInfo target = null;
                    foreach (var u in list)
                    {
                        if (u.Number == id)
                        {
                            target = u;
                            break;
                        }
                    }

                    if (target == null)
                    {
                        _lines.Add($"Não existe upgrade com id {id}. Use 'upgrades list'.");
                    }
                    else if (target.Level <= 0)
                    {
                        _lines.Add($"O upgrade [{id}] {target.Name} já estava zerado.");
                    }
                    else if (SingleUpgradeResetter(id))
                    {
                        _lines.Add($"Upgrade [{id}] {target.Name} resetado.");
                    }
                    else
                    {
                        _lines.Add($"Não foi possível resetar o upgrade [{id}].");
                    }
                }
            }
        }
        else if (cmd == "upgrades list")
        {
            var list = UpgradesListProvider?.Invoke();

            if (list == null)
            {
                _lines.Add("Erro: upgrades não configurados.");
            }
            else
            {
                foreach (var u in list)
                {
                    string level = u.MaxLevel > 0 ? $"{u.Level}/{u.MaxLevel}" : u.Level.ToString(CultureInfo.InvariantCulture);
                    string hidden = u.Hidden ? " (oculto)" : "";
                    _lines.Add($"[{u.Number}] {u.Name} - nível {level}{hidden}");
                }
            }
        }
        else if (cmd == "give achievements" || cmd.StartsWith("give achievements "))
        {
            GiveAchievements(cmd == "give achievements" ? "" : cmd.Substring("give achievements ".Length));
        }
        else if (cmd == "lock achievements" || cmd.StartsWith("lock achievements "))
        {
            LockAchievements(cmd == "lock achievements" ? "" : cmd.Substring("lock achievements ".Length));
        }
        else if (cmd == "reset achievements")
        {
            if (AchievementsResetter != null)
            {
                AchievementsResetter();
                _lines.Add("Conquistas resetadas.");
            }
            else
            {
                _lines.Add("Erro: conquistas não configuradas.");
            }
        }
        else if (cmd.StartsWith("reset achievements "))
        {
            var list = AchievementsProvider?.Invoke();

            if (list == null || SingleAchievementResetter == null)
            {
                _lines.Add("Erro: conquistas não configuradas.");
            }
            else if (!TryParseIdList(cmd.Substring("reset achievements ".Length), out var ids))
            {
                _lines.Add("Uso: reset achievements id, id, id");
            }
            else
            {
                foreach (int id in ids)
                {
                    Achievement target = null;
                    foreach (var a in list)
                    {
                        if (a.Number == id)
                        {
                            target = a;
                            break;
                        }
                    }

                    if (target == null)
                    {
                        _lines.Add($"Não existe conquista com id {id}. Use 'achievements list'.");
                    }
                    else if (!target.Unlocked)
                    {
                        _lines.Add($"A conquista [{id}] {target.Name} já estava bloqueada.");
                    }
                    else
                    {
                        SingleAchievementResetter(id);
                        _lines.Add($"Conquista [{id}] {target.Name} resetada.");
                    }
                }
            }
        }
        else if (cmd == "achievements list")
        {
            var list = AchievementsProvider?.Invoke();

            if (list == null)
            {
                _lines.Add("Erro: conquistas não configuradas.");
            }
            else
            {
                foreach (var a in list)
                {
                    string status = !a.Unlocked
                        ? "bloqueada"
                        : string.IsNullOrEmpty(a.UnlockDate) ? "desbloqueada" : $"desbloqueada em {a.UnlockDate}";

                    _lines.Add($"[{a.Number}] {a.Name} - {a.Description} ({status})");
                }
            }
        }
        else if (cmd == "worker limit off" || cmd == "worker limit on")
        {
            if (WorkerLimitSetter != null)
            {
                bool enabled = cmd == "worker limit on";
                WorkerLimitSetter(enabled);
                _lines.Add(enabled ? "Limite de trabalhadores ativado." : "Limite de trabalhadores desativado.");
            }
            else
            {
                _lines.Add("Erro: trabalhadores não configurados.");
            }
        }
        else if (cmd == "worker life off" || cmd == "worker life on")
        {
            if (WorkerLifeSetter != null)
            {
                bool enabled = cmd == "worker life on";
                WorkerLifeSetter(enabled);
                _lines.Add(enabled ? "Vida dos trabalhadores ativada." : "Vida dos trabalhadores desativada.");
            }
            else
            {
                _lines.Add("Erro: trabalhadores não configurados.");
            }
        }
        else if (cmd == "worker life")
        {
            bool enabled = WorkerLifeProvider?.Invoke() ?? true;
            _lines.Add(enabled ? "Vida dos trabalhadores: ativada." : "Vida dos trabalhadores: desativada.");
            _lines.Add("Uso: worker life on | worker life off");
        }
        else if (cmd == "worker limit")
        {
            bool enabled = WorkerLimitProvider?.Invoke() ?? true;
            _lines.Add(enabled ? "Limite de trabalhadores: ativado." : "Limite de trabalhadores: desativado.");
            _lines.Add("Uso: worker limit on | worker limit off");
        }
        else if (cmd == "reset settings")
        {
            if (SettingsResetter != null)
            {
                SettingsResetter();
                _lines.Add("Configurações restauradas para o padrão.");
            }
            else
            {
                _lines.Add("Erro: configurações não disponíveis.");
            }
        }
        else if (cmd == "reset -a")
        {
            _awaitingResetAllConfirmation = true;
            _lines.Add("Isso vai resetar pontos, upgrades, conquistas e configurações.");
            _lines.Add("Você tem certeza? (s/n)");
        }
        else if (cmd == "exit")
        {
            _lines.Add("Console fechado.");
            Close();
            ExitCommandRequested?.Invoke();
        }
        else
        {
            _lines.Add($"Comando desconhecido: {cmd}.");
        }

        if (_lines.Count > MaxLines)
        {
            _lines = _lines.GetRange(_lines.Count - MaxLines, MaxLines);
        }
    }

    private void GiveUpgrades(string arguments)
    {
        var list = UpgradesListProvider?.Invoke();

        if (list == null || SingleUpgradeGiver == null)
        {
            _lines.Add("Erro: upgrades não configurados.");
            return;
        }

        List<int> ids;
        if (string.IsNullOrWhiteSpace(arguments) || arguments.Trim() == "all")
        {
            ids = new List<int>();
            foreach (var upgrade in list)
            {
                ids.Add(upgrade.Number);
            }
        }
        else if (!TryParseIdList(arguments, out ids))
        {
            _lines.Add("Uso: give upgrades id, id, id");
            return;
        }

        foreach (int id in ids)
        {
            UpgradeInfo target = null;
            foreach (var upgrade in list)
            {
                if (upgrade.Number == id)
                {
                    target = upgrade;
                    break;
                }
            }

            if (target == null)
            {
                _lines.Add($"Não existe upgrade com id {id}. Use 'upgrades list'.");
            }
            else if (SingleUpgradeGiver(id))
            {
                _lines.Add($"Upgrade [{id}] {target.Name} concedido.");
            }
            else if (target.MaxLevel > 0 && target.Level >= target.MaxLevel)
            {
                _lines.Add($"Upgrade [{id}] {target.Name} já está no nível máximo.");
            }
            else
            {
                _lines.Add($"Não foi possível conceder o upgrade [{id}] {target.Name}.");
            }
        }
    }

    private void GiveAchievements(string arguments)
    {
        var list = AchievementsProvider?.Invoke();

        if (list == null || SingleAchievementGiver == null)
        {
            _lines.Add("Erro: conquistas não configuradas.");
            return;
        }

        List<int> ids;
        if (string.IsNullOrWhiteSpace(arguments) || arguments.Trim() == "all")
        {
            ids = new List<int>();
            foreach (var achievement in list)
            {
                ids.Add(achievement.Number);
            }
        }
        else if (!TryParseIdList(arguments, out ids))
        {
            _lines.Add("Uso: give achievements id, id, id");
            return;
        }

        foreach (int id in ids)
        {
            Achievement target = null;
            foreach (var achievement in list)
            {
                if (achievement.Number == id)
                {
                    target = achievement;
                    break;
                }
            }

            if (target == null)
            {
                _lines.Add($"Não existe conquista com id {id}. Use 'achievements list'.");
            }
            else if (SingleAchievementGiver(id))
            {
                _lines.Add($"Conquista [{id}] {target.Name} concedida.");
            }
            else
            {
                _lines.Add($"A conquista [{id}] {target.Name} já estava desbloqueada.");
            }
        }
    }

    private void LockAchievements(string arguments)
    {
        var list = AchievementsProvider?.Invoke();

        if (list == null || SingleAchievementResetter == null)
        {
            _lines.Add("Erro: conquistas não configuradas.");
            return;
        }

        List<int> ids;
        if (string.IsNullOrWhiteSpace(arguments) || arguments.Trim() == "all")
        {
            ids = new List<int>();
            foreach (var achievement in list)
            {
                ids.Add(achievement.Number);
            }
        }
        else if (!TryParseIdList(arguments, out ids))
        {
            _lines.Add("Uso: lock achievements id, id, id");
            return;
        }

        foreach (int id in ids)
        {
            Achievement target = null;
            foreach (var achievement in list)
            {
                if (achievement.Number == id)
                {
                    target = achievement;
                    break;
                }
            }

            if (target == null)
            {
                _lines.Add($"Não existe conquista com id {id}. Use 'achievements list'.");
            }
            else if (!target.Unlocked)
            {
                _lines.Add($"A conquista [{id}] {target.Name} já estava bloqueada.");
            }
            else
            {
                SingleAchievementResetter(id);
                _lines.Add($"Conquista [{id}] {target.Name} bloqueada.");
            }
        }
    }

    private static bool TryParseIdList(string text, out List<int> ids)
    {
        ids = new List<int>();
        var tokens = text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length == 0)
        {
            return false;
        }

        foreach (var token in tokens)
        {
            if (!int.TryParse(token.Trim('"', '\''), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
            {
                return false;
            }

            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        return true;
    }

    private void HandleResetAllAnswer(string answer)
    {
        if (answer is "s" or "sim")
        {
            _awaitingResetAllConfirmation = false;

            ScoreSetter?.Invoke(0);
            UpgradesResetter?.Invoke();
            AchievementsResetter?.Invoke();
            SettingsResetter?.Invoke();
            FullResetPerformed?.Invoke();

            _lines.Add("Tudo foi resetado: pontos, upgrades, conquistas e configurações.");
        }
        else if (answer is "n" or "nao" or "não")
        {
            _awaitingResetAllConfirmation = false;
            _lines.Add("Reset cancelado.");
        }
        else
        {
            _lines.Add("Resposta inválida. Você tem certeza? (s/n)");
        }
    }

    private static char? GetTypedChar(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        bool Pressed(Keys k) => keyboardState.IsKeyDown(k) && !previousKeyboardState.IsKeyDown(k);
        bool shiftHeld = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

        for (Keys key = Keys.A; key <= Keys.Z; key++)
        {
            if (Pressed(key))
            {
                char c = (char)('a' + (key - Keys.A));
                return shiftHeld ? char.ToUpperInvariant(c) : c;
            }
        }

        for (Keys key = Keys.D0; key <= Keys.D9; key++)
        {
            if (Pressed(key))
            {
                return (char)('0' + (key - Keys.D0));
            }
        }

        for (Keys key = Keys.NumPad0; key <= Keys.NumPad9; key++)
        {
            if (Pressed(key))
            {
                return (char)('0' + (key - Keys.NumPad0));
            }
        }

        if (Pressed(Keys.Subtract)) return '-';
        if (Pressed(Keys.Decimal)) return '.';
        if (Pressed(Keys.Divide)) return '/';

        if (Pressed(Keys.Space)) return ' ';
        if (Pressed(Keys.OemMinus)) return '-';
        if (Pressed(Keys.OemComma)) return ',';
        if (Pressed(Keys.OemPeriod)) return '.';
        if (Pressed(Keys.OemQuestion)) return shiftHeld ? '?' : '/';
        if (Pressed(Keys.OemQuotes)) return shiftHeld ? '"' : '\'';

        return null;
    }

    private static float GetUiScale(int screenWidth, int screenHeight)
    {
        return Math.Clamp(Math.Min(screenWidth / 1280f, screenHeight / 720f), 0.45f, 1.6f);
    }

    private Rectangle GetPanelRect(int screenWidth, int screenHeight)
    {
        float scale = GetUiScale(screenWidth, screenHeight);
        int margin = Math.Max(5, (int)Math.Round(20f * scale));
        if (!DesktopInput)
        {
            int gap = Math.Max(6, margin / 2);
            int x0 = Math.Max(margin, SafeArea.Left);
            int x1 = screenWidth - Math.Max(margin, SafeArea.Right);
            int topEdge = margin;

            var leftBlock = LeftObstacle?.Invoke() ?? Rectangle.Empty;
            var rightBlock = RightObstacle?.Invoke() ?? Rectangle.Empty;

            if (!leftBlock.IsEmpty && !rightBlock.IsEmpty)
            {
                int candidateX0 = Math.Max(x0, leftBlock.Right + gap);
                int candidateX1 = Math.Min(x1, rightBlock.Left - gap);

                if (candidateX1 - candidateX0 >= MinAndroidPanelWidth)
                {
                    x0 = candidateX0;
                    x1 = candidateX1;
                    topEdge = Math.Max(margin, Math.Min(leftBlock.Y, rightBlock.Y));
                }
            }

            int bottom = screenHeight - Keyboard.FixedInset(screenHeight);
            return new Rectangle(x0, topEdge, Math.Max(1, x1 - x0), Math.Max(1, bottom - topEdge - margin));
        }

        int top = screenHeight / 2;
        int bottomEdge = screenHeight - margin;
        var noticeBlock = BottomObstacle?.Invoke() ?? Rectangle.Empty;

        if (!noticeBlock.IsEmpty)
        {
            bottomEdge = Math.Min(bottomEdge, noticeBlock.Y - Math.Max(4, margin / 2));
        }

        return new Rectangle(margin, top, Math.Max(1, screenWidth - margin * 2), Math.Max(1, bottomEdge - top));
    }

    public void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
        {
            return;
        }

        int screenWidth = _device.Viewport.Width;
        int screenHeight = _device.Viewport.Height;

        float scale = GetUiScale(screenWidth, screenHeight);
        float textScale = BaseTextScale * scale;
        float lineHeight = BaseLineHeight * scale;
        int bottomPadding = Math.Max(8, (int)Math.Round(BaseBottomPadding * scale));
        float inputRowExtraOffset = BaseInputRowExtraOffset * scale;
        int textMargin = Math.Max(4, (int)Math.Round(10f * scale));

        var panelRect = GetPanelRect(screenWidth, screenHeight);
        bool sliced = EnsurePanelSlice(panelRect, scale);

        if (!sliced)
        {
            EnsurePanelTexture(panelRect.Width, panelRect.Height, scale);
        }

        bool clip = !DesktopInput;

        if (clip)
        {
            _device.ScissorRectangle = Rectangle.Intersect(panelRect, _device.Viewport.Bounds);
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied, rasterizerState: clip ? ScissorRasterizer : null);

        if (sliced)
        {
            DrawPanelSlice(spriteBatch, panelRect);
        }
        else if (_panelTexture != null)
        {
            spriteBatch.Draw(_panelTexture, new Vector2(panelRect.X, panelRect.Y), Color.White);
        }

        bool topDown = !DesktopInput;
        float topY = panelRect.Y + 10f * scale;
        int inputY = panelRect.Y + panelRect.Height - bottomPadding;
        int visibleLines = GetVisibleLines(panelRect, scale);

        int maxScroll = Math.Max(0, _lines.Count - visibleLines);
        _scrollOffset = Math.Clamp(_scrollOffset, 0, maxScroll);

        int end = _lines.Count - _scrollOffset;
        int start = Math.Max(0, end - visibleLines);

        for (int i = start; i < end; i++)
        {
            float y = topDown ? topY + (i - start) * lineHeight : inputY - (end - i) * lineHeight;
            spriteBatch.DrawString(
                _font, _lines[i], new Vector2(panelRect.X + textMargin, y),
                OutputTextColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
        }

        string beforeCursor = "> " + _inputText.Substring(0, _cursorPos);
        string afterCursor = _inputText.Substring(_cursorPos);

        float inputDrawY = topDown ? topY + (end - start) * lineHeight : inputY + inputRowExtraOffset;

        var beforeSize = _font.MeasureString(beforeCursor) * textScale;
        var inputPos = new Vector2(panelRect.X + textMargin, inputDrawY);

        spriteBatch.DrawString(
            _font, beforeCursor, inputPos, InputTextColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);
        spriteBatch.DrawString(
            _font, afterCursor, new Vector2(inputPos.X + beforeSize.X, inputDrawY),
            InputTextColor, 0f, Vector2.Zero, textScale, SpriteEffects.None, 0f);

        bool cursorVisible = IsInputFocused &&
                             (_cursorForceVisibleTimer > 0f ||
                              (int)(_blinkTimer / CursorBlinkInterval) % 2 == 0);

        if (cursorVisible)
        {
            EnsureCaretMetrics();

            int caretY = (int)Math.Round(inputDrawY + _caretTop * textScale);
            int caretHeight = Math.Max(1, (int)Math.Round((_caretBottom - _caretTop) * textScale));

            spriteBatch.Draw(
                _pixel,
                new Rectangle((int)(inputPos.X + beforeSize.X), caretY, Math.Max(1, (int)(2 * scale)), caretHeight),
                InputTextColor);
        }

        spriteBatch.End();
    }

    private bool EnsurePanelSlice(Rectangle rect, float scale)
    {
        int radius = Math.Max(2, (int)Math.Round(BasePanelRadius * scale));
        int border = Math.Max(1, (int)Math.Round(BasePanelBorderThickness * scale));
        int cap = radius + border + 2;

        if (rect.Width < cap * 2 || rect.Height < cap * 2)
        {
            return false;
        }

        if (_panelSliceTexture == null || _panelSliceRadius != radius || _panelSliceBorder != border)
        {
            _panelSliceTexture?.Dispose();
            int side = cap * 2 + 2;
            _panelSliceTexture = CreateRoundedRectTexture(side, side, PanelColor, radius, PanelBorderColor, border);
            _panelSliceRadius = radius;
            _panelSliceBorder = border;
            _panelSliceCap = cap;
        }

        return true;
    }

    private void DrawPanelSlice(SpriteBatch spriteBatch, Rectangle rect)
    {
        int c = _panelSliceCap;
        var t = _panelSliceTexture;
        int midW = rect.Width - 2 * c;
        int midH = rect.Height - 2 * c;
        int x1 = rect.X + c;
        int x2 = rect.Right - c;
        int y1 = rect.Y + c;
        int y2 = rect.Bottom - c;

        spriteBatch.Draw(t, new Rectangle(rect.X, rect.Y, c, c), new Rectangle(0, 0, c, c), Color.White);
        spriteBatch.Draw(t, new Rectangle(x1, rect.Y, midW, c), new Rectangle(c, 0, 2, c), Color.White);
        spriteBatch.Draw(t, new Rectangle(x2, rect.Y, c, c), new Rectangle(c + 2, 0, c, c), Color.White);

        spriteBatch.Draw(t, new Rectangle(rect.X, y1, c, midH), new Rectangle(0, c, c, 2), Color.White);
        spriteBatch.Draw(t, new Rectangle(x1, y1, midW, midH), new Rectangle(c, c, 2, 2), Color.White);
        spriteBatch.Draw(t, new Rectangle(x2, y1, c, midH), new Rectangle(c + 2, c, c, 2), Color.White);

        spriteBatch.Draw(t, new Rectangle(rect.X, y2, c, c), new Rectangle(0, c + 2, c, c), Color.White);
        spriteBatch.Draw(t, new Rectangle(x1, y2, midW, c), new Rectangle(c, c + 2, 2, c), Color.White);
        spriteBatch.Draw(t, new Rectangle(x2, y2, c, c), new Rectangle(c + 2, c + 2, c, c), Color.White);
    }

    private void EnsurePanelTexture(int width, int height, float scale)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);

        if (_panelTexture != null && _panelWidthCached == width && _panelHeightCached == height)
        {
            return;
        }

        _panelTexture?.Dispose();
        int radius = Math.Max(2, (int)Math.Round(BasePanelRadius * scale));
        int border = Math.Max(1, (int)Math.Round(BasePanelBorderThickness * scale));
        _panelTexture = CreateRoundedRectTexture(width, height, PanelColor, radius, PanelBorderColor, border);
        _panelWidthCached = width;
        _panelHeightCached = height;
    }

    private Texture2D CreateRoundedRectTexture(
        int width, int height, Color fillColor, int radius, Color? borderColor = null, int borderThickness = 0)
    {
        var data = new Color[width * height];
        float halfW = width / 2f;
        float halfH = height / 2f;
        float r = Math.Min(radius, Math.Min(halfW, halfH));
        int cornerSize = (int)MathF.Ceiling(r) + 1;
        float deepInside = borderThickness + 1.5f;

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

                if (borderColor.HasValue && borderThickness > 0)
                {
                    float insetCoverage = MathHelper.Clamp(0.5f - (dist + borderThickness), 0f, 1f);
                    float ringCoverage = MathHelper.Clamp(fillCoverage - insetCoverage, 0f, 1f);

                    if (ringCoverage > 0f)
                    {
                        rF = MathHelper.Lerp(rF, borderColor.Value.R / 255f, ringCoverage);
                        gF = MathHelper.Lerp(gF, borderColor.Value.G / 255f, ringCoverage);
                        bF = MathHelper.Lerp(bF, borderColor.Value.B / 255f, ringCoverage);
                    }
                }

                byte outA = (byte)(fillCoverage * 255f);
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