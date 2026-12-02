using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Shapes;
using Keyboard = GenericClickerGame.Android.Keyboard;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame.Menus;

public class Exit
{
    private static readonly Color TextColor = new Color(40, 40, 60);
    private static readonly Color BgBoxColor = new Color(180, 210, 255);
    private static readonly Color BoxColor = new Color(255, 255, 255);
    private static readonly Color BorderColor = new Color(200, 200, 200);

    private static readonly float DialogScaleFactor = OperatingSystem.IsAndroid() ? 1.0f : 0.8f;
    private static readonly float MaxDialogUiScale = OperatingSystem.IsAndroid() ? 3.0f : 1.6f;
    private const int BasePanelRadius = 24;
    private const int BaseInputRadius = 12;
    private const int BaseInputBorderThickness = 3;
    private const int BaseInputWidth = 360;
    private const int BaseInputHeight = 50;
    private const int BaseBgHeight = 160;
    private const int BaseBgPadding = 50;
    private const int BaseMinBgWidth = 480;

    private const float FadeInSeconds = 0.2125f;
    private const float KeyboardSlideSpeed = 14f;
    private const float ExitFadeSpeed = 15f / 255f;
    private const float CancelFadeSpeed = 20f / 255f;

    private const int BlackFramesBeforeQuit = 6;

    private const int MaxTextLength = 20;
    private const float CursorBlinkInterval = 0.5f;

    private const float KeyRepeatInitialDelay = 0.4f;
    private const float KeyRepeatInterval = 0.05f;
    private float _backspaceRepeatTimer;

    private readonly RepeatKeyGroup _horizontalArrowGroup = new();

    private const float BasePromptTextScale = 0.55f;
    private const float BaseInputTextScale = 0.6f;

    private float _uiScale = 1f;
    private float _promptTextScale = BasePromptTextScale;
    private float _inputTextScale = BaseInputTextScale;
    private int _inputWidth;
    private int _inputHeight;

    private const string PromptBase = "Tem certeza que deseja sair?";
    private const string PromptTrabalhadores = " Todos os trabalhadores ativos serão perdidos.";
    private const string PromptConfirmacao = " Digite 'sim' para confirmar:";
    private const string PromptTempo = "Tempo para todos os trabalhadores acabarem: ";

    private readonly GraphicsDevice _device;
    private readonly SpriteFont _font;
    private readonly SpriteFont _promptFont;
    private readonly Texture2D _pixel;
    private readonly Texture2D _inputTexture;

    private int _width;
    private int _height;

    private string _userText = "";
    private int _cursorPos;
    private Rectangle _inputRect;
    private Rectangle _bgRect;
    private Texture2D _bgTexture;
    private Texture2D _blurResult;
    private Blur _blur;

    private float _fadeAlpha;
    private bool _fadeInComplete;
    private bool _fadingOut;
    private float _exitAlpha;
    private bool _fadingCancel;
    private float _cancelAlpha;

    private float _blinkTimer;
    private float _cursorForceVisibleTimer;

    private bool _keyboardOpen;
    private float _keyboardOpenTime;
    private float _keyboardInsetTarget;
    private float _keyboardInsetShown;
    private long _lastTicks;
    private bool _quitSent;
    private int _blackFrames;
    private HashSet<char> _supportedChars;

    public bool Active { get; private set; }

    // 0 a 1: quanto a tela já escureceu no fade de saída (depois de confirmar). Usado pra apagar o aviso de atualização junto.
    public float QuitFadeAlpha => _exitAlpha;

    public bool DetectedConsole { get; private set; }

    public bool ConsumeDetectedConsole()
    {
        if (!DetectedConsole)
        {
            return false;
        }

        DetectedConsole = false;
        return true;
    }

    public bool ReadyToQuit { get; private set; }

    public Func<int> ActiveWorkersProvider { get; set; }

    public Func<double> WorkersRemainingProvider { get; set; }

    public event Action ExitConfirmed;

    public Exit(GraphicsDevice device, SpriteFont font, SpriteFont promptFont)
    {
        _device = device;
        _font = font;
        _promptFont = promptFont;

        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });

        _inputTexture = CreateRoundedRectTexture(
            BaseInputWidth, BaseInputHeight, BoxColor, BaseInputRadius, BorderColor, BaseInputBorderThickness);
    }

    private void UpdateResponsiveLayout()
    {
        _uiScale = Math.Clamp(Math.Min(_width / 1280f, _height / 720f), 0.4f, MaxDialogUiScale) * DialogScaleFactor;

        if (_keyboardInsetTarget > 0f)
        {
            float fit = (_height - _keyboardInsetTarget - 16f) / BaseBgHeight;
            _uiScale = Math.Min(_uiScale, Math.Max(0.3f, fit));
        }

        int visibleBottom = _height - (int)Math.Round(_keyboardInsetShown);
        int margin = Math.Max(8, (int)Math.Round(10f * _uiScale));
        _inputWidth = Math.Min(Math.Max(1, (int)Math.Round(BaseInputWidth * _uiScale)), Math.Max(1, _width - margin * 2));
        _inputHeight = Math.Min(Math.Max(1, (int)Math.Round(BaseInputHeight * _uiScale)), Math.Max(1, _height / 4));
        int inputY = Math.Clamp(
            DialogCenterY() + (int)Math.Round(20f * _uiScale),
            margin,
            Math.Max(margin, visibleBottom - _inputHeight - margin));
        _inputRect = new Rectangle((_width - _inputWidth) / 2, inputY, _inputWidth, _inputHeight);
        _bgRect = CalculateBgRect();
    }

    private int DialogCenterY()
    {
        int inset = (int)Math.Round(_keyboardInsetShown);
        int visibleBottom = _height - inset;
        int center = visibleBottom / 2;

        if (inset > 0)
        {
            int minCenter = 8 + (int)Math.Round(75f * _uiScale);
            int maxCenter = visibleBottom - 8 - (int)Math.Round(85f * _uiScale);
            center = Math.Clamp(center, minCenter, Math.Max(minCenter, maxCenter));
        }

        return center;
    }

    public void Resize(int width, int height)
    {
        if (!Active || width <= 0 || height <= 0)
        {
            return;
        }

        _width = width;
        _height = height;
        UpdateResponsiveLayout();
        RebuildBgTexture();
    }

    private string GetPromptText()
    {
        int trabalhadoresAtivos = ActiveWorkersProvider?.Invoke() ?? 0;

        return trabalhadoresAtivos > 0
            ? PromptBase + PromptTrabalhadores + PromptConfirmacao
            : PromptBase + PromptConfirmacao;
    }

    private string GetTimeText()
    {
        int trabalhadoresAtivos = ActiveWorkersProvider?.Invoke() ?? 0;
        double restante = WorkersRemainingProvider?.Invoke() ?? 0;

        if (trabalhadoresAtivos <= 0 || restante <= 0)
        {
            return null;
        }

        long total = (long)Math.Ceiling(restante);
        return PromptTempo + $"{total / 60:00}:{total % 60:00}";
    }

    private Rectangle CalculateBgRect()
    {
        string prompt = GetPromptText();
        int horizontalPadding = Math.Max(8, (int)Math.Round(BaseBgPadding * _uiScale));
        int availableWidth = Math.Max(1, _width - Math.Max(12, (int)Math.Round(20f * _uiScale)));
        float promptWidth = _promptFont.MeasureString(prompt).X;
        _promptTextScale = Math.Min(BasePromptTextScale * _uiScale, (availableWidth - horizontalPadding * 2f) / Math.Max(1f, promptWidth));
        _promptTextScale = Math.Max(0.12f, _promptTextScale);
        _inputTextScale = BaseInputTextScale * _uiScale;

        var promptSize = _promptFont.MeasureString(prompt) * _promptTextScale;
        int bgWidth = (int)Math.Min(availableWidth, Math.Max(promptSize.X + horizontalPadding * 2, BaseMinBgWidth * _uiScale));
        int bgHeight = Math.Min(Math.Max(1, _height - 16), Math.Max(1, (int)Math.Round(BaseBgHeight * _uiScale)));
        int bgX = _width / 2 - bgWidth / 2;
        int visibleBottom = _height - (int)Math.Round(_keyboardInsetShown);
        int bgY = Math.Clamp(DialogCenterY() - (int)Math.Round(75f * _uiScale), 8, Math.Max(8, visibleBottom - bgHeight - 8));

        return new Rectangle(bgX, bgY, bgWidth, bgHeight);
    }

    public void Start(SpriteBatch spriteBatch, int width, int height)
    {
        Active = true;
        DetectedConsole = false;
        ReadyToQuit = false;
        _userText = "";
        _cursorPos = 0;

        _fadeAlpha = 0f;
        _fadeInComplete = false;
        _fadingOut = false;
        _exitAlpha = 0f;
        _fadingCancel = false;
        _cancelAlpha = 0f;

        _blinkTimer = 0f;
        _cursorForceVisibleTimer = CursorBlinkInterval;
        _backspaceRepeatTimer = 0f;
        _horizontalArrowGroup.Reset();
        _keyboardOpen = false;
        _keyboardOpenTime = 0f;
        _keyboardInsetTarget = 0f;
        _keyboardInsetShown = 0f;
        _quitSent = false;
        _blackFrames = 0;
        Keyboard.Reset();

        _width = width;
        _height = height;
        UpdateResponsiveLayout();

        RebuildBgTexture();
        _lastTicks = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    public void Update(
        GameTime gameTime,
        KeyboardState keyboardState,
        KeyboardState previousKeyboardState,
        MouseState mouseState,
        MouseState previousMouseState,
        bool altF4PressedNow = false)
    {
        if (!Active)
        {
            return;
        }

        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

        long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        float realDt = _lastTicks == 0 ? 0f : Math.Min(0.05f, (nowTicks - _lastTicks) / (float)System.Diagnostics.Stopwatch.Frequency);
        _lastTicks = nowTicks;

        UpdateKeyboardInset(realDt);

        if (_width != _device.Viewport.Width || _height != _device.Viewport.Height)
        {
            Resize(_device.Viewport.Width, _device.Viewport.Height);
        }
        else
        {
            UpdateResponsiveLayout();
            EnsureBgTexture();
        }

        if (_fadingOut)
        {
            _exitAlpha = Math.Min(1f, _exitAlpha + ExitFadeSpeed);
            if (_exitAlpha >= 1f)
            {
                if (OperatingSystem.IsAndroid() && AndroidQuit.Available)
                {
                    // Deixa alguns quadros 100% pretos serem desenhados antes de fechar, senao o Android
                    // tira a miniatura dos apps recentes de um quadro ainda um pouco transparente.
                    _blackFrames++;

                    if (!_quitSent && _blackFrames >= BlackFramesBeforeQuit)
                    {
                        _quitSent = true;
                        AndroidQuit.Request();
                    }
                }
                else
                {
                    ReadyToQuit = true;
                }
            }
            return;
        }

        if (_fadingCancel)
        {
            _cancelAlpha = Math.Min(1f, _cancelAlpha + CancelFadeSpeed);
            if (_cancelAlpha >= 1f)
            {
                Active = false;
                _fadingCancel = false;
            }
            return;
        }

        if (!_fadeInComplete)
        {
            _fadeAlpha = Math.Min(1f, _fadeAlpha + realDt / FadeInSeconds);
            if (_fadeAlpha >= 1f)
            {
                _fadeInComplete = true;
            }
        }

        _blinkTimer += dt;
        if (_cursorForceVisibleTimer > 0f)
        {
            _cursorForceVisibleTimer -= dt;
        }

        if (OperatingSystem.IsAndroid())
        {
            PollSoftKeyboard();

            if (_fadingOut || !Active)
            {
                return;
            }
        }

        if (altF4PressedNow)
        {
            BeginCancel();
            return;
        }

        bool justClicked = mouseState.LeftButton == ButtonState.Pressed &&
                            previousMouseState.LeftButton == ButtonState.Released;

        if (justClicked && !_bgRect.Contains(mouseState.Position))
        {
            BeginCancel();
            return;
        }

        // Com teclado fisico nao abre o teclado virtual: o dialogo fica parado no lugar, como no PC.
        if (justClicked && OperatingSystem.IsAndroid() && !RawTouch.HardwareKeyboard && _inputRect.Contains(mouseState.Position))
        {
            OpenKeyboard();
            return;
        }

        HandleKeyboard(keyboardState, previousKeyboardState, dt);
    }

    private void HandleKeyboard(KeyboardState keyboardState, KeyboardState previousKeyboardState, float dt)
    {
        bool KeyPressed(Keys key) => keyboardState.IsKeyDown(key) && !previousKeyboardState.IsKeyDown(key);

        if (KeyPressedOrRepeating(Keys.Back, keyboardState, previousKeyboardState, dt, ref _backspaceRepeatTimer))
        {
            if (_cursorPos > 0)
            {
                _userText = _userText.Remove(_cursorPos - 1, 1);
                _cursorPos--;
            }

            ResetCursorBlink();
            return;
        }

        if (KeyPressed(Keys.Enter))
        {
            Submit();
            return;
        }

        if (KeyPressed(Keys.Escape))
        {
            BeginCancel();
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
            if (_cursorPos < _userText.Length) _cursorPos++;
            ResetCursorBlink();
            return;
        }

        if (_userText.Length < MaxTextLength)
        {
            char? typedChar = GetPressedLetter(keyboardState, previousKeyboardState);

            if (typedChar.HasValue)
            {
                _userText = _userText.Insert(_cursorPos, typedChar.Value.ToString());
                _cursorPos++;
                ResetCursorBlink();
            }
        }
    }

    private void UpdateKeyboardInset(float realDt)
    {
        if (_keyboardOpen && OperatingSystem.IsAndroid() && RawTouch.HardwareKeyboard)
        {
            CloseKeyboard();
        }

        if (_keyboardOpen)
        {
            _keyboardOpenTime += realDt;
            int measured = Keyboard.Height;

            if (measured > 0)
            {
                _keyboardInsetTarget = measured;
            }
            else if (_keyboardInsetTarget <= 0f)
            {
                _keyboardInsetTarget = Keyboard.FixedInset(_height);
            }
        }
        else
        {
            _keyboardInsetTarget = 0f;
        }

        float diff = _keyboardInsetTarget - _keyboardInsetShown;

        if (Math.Abs(diff) < 0.5f)
        {
            _keyboardInsetShown = _keyboardInsetTarget;
        }
        else
        {
            _keyboardInsetShown += diff * (1f - MathF.Exp(-KeyboardSlideSpeed * realDt));
        }
    }

    private void EnsureBgTexture()
    {
        if (_bgTexture == null || _bgTexture.Width != _bgRect.Width || _bgTexture.Height != _bgRect.Height)
        {
            RebuildBgTexture();
        }
    }

    private void ResetCursorBlink() => _cursorForceVisibleTimer = CursorBlinkInterval;

    private void Submit()
    {
        ResetCursorBlink();

        string typed = _userText.Trim().ToLowerInvariant();

        if (typed == "sim" || typed == "s")
        {
            _fadingOut = true;
            CloseKeyboard();
            ExitConfirmed?.Invoke();
        }
        else if (typed == "console")
        {
            DetectedConsole = true;
            Active = false;
            CloseKeyboard();
        }
    }

    private void BeginCancel()
    {
        _fadingCancel = true;
        CloseKeyboard();
    }

    private void OpenKeyboard()
    {
        if (!Keyboard.Available || RawTouch.HardwareKeyboard)
        {
            return;
        }

        _keyboardOpen = true;
        _keyboardOpenTime = 0f;
        ResetCursorBlink();
        Keyboard.Show(_userText, _cursorPos, MaxTextLength);
    }

    private void CloseKeyboard()
    {
        _keyboardOpen = false;

        if (OperatingSystem.IsAndroid())
        {
            Keyboard.Hide();
        }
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

            _userText = cleanFull;
            _cursorPos = cleanCursor;
            ResetCursorBlink();

            if (cleanFull != text)
            {
                Keyboard.ReplaceText(cleanFull, cleanCursor);
            }
        }

        if (Keyboard.ConsumeSubmit())
        {
            Submit();
        }
    }

    private string CleanInput(string text)
    {
        _supportedChars ??= new HashSet<char>(_font.Characters);

        var builder = new StringBuilder(text.Length);

        foreach (char c in text)
        {
            if (builder.Length >= MaxTextLength)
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

    private static char? GetPressedLetter(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        bool shiftHeld = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

        for (Keys key = Keys.A; key <= Keys.Z; key++)
        {
            if (keyboardState.IsKeyDown(key) && !previousKeyboardState.IsKeyDown(key))
            {
                char c = (char)('a' + (key - Keys.A));
                return shiftHeld ? char.ToUpperInvariant(c) : c;
            }
        }

        return null;
    }

    public void Draw(SpriteBatch spriteBatch)
    {
        if (!Active)
        {
            return;
        }

        if (_fadingOut)
        {
            spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            DrawBlurredBackground(spriteBatch, _fadeAlpha);
            DrawBox(spriteBatch, _fadeAlpha);
            spriteBatch.Draw(_pixel, new Rectangle(0, 0, _width, _height), Color.Black.WithAlpha(_exitAlpha));
            spriteBatch.End();
            return;
        }

        if (_fadingCancel)
        {
            float alpha = Math.Max(0f, 1f - _cancelAlpha);

            spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
            DrawBlurredBackground(spriteBatch, alpha);
            DrawBox(spriteBatch, alpha);
            spriteBatch.End();
            return;
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        DrawBlurredBackground(spriteBatch, _fadeAlpha);
        DrawBox(spriteBatch, _fadeAlpha);
        spriteBatch.End();
    }

    /// <summary>
    /// Desenha a tela de saída com o fundo borrado AO VIVO: a cena (já renderizada em "scene") é desenhada nítida,
    /// borrada em tempo real e coberta pela caixa. O fundo continua se mexendo por trás do blur.
    /// </summary>
    public void DrawLive(SpriteBatch spriteBatch, Texture2D scene)
    {
        if (!Active)
        {
            return;
        }

        _blurResult = null;

        if (scene != null && !scene.IsDisposed)
        {
            try
            {
                _blur ??= new Blur(_device);
                _blurResult = _blur.Render(spriteBatch, scene);
            }
            catch
            {
                _blurResult = null;
            }

            spriteBatch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.LinearClamp);
            spriteBatch.Draw(scene, new Rectangle(0, 0, scene.Width, scene.Height), Color.White);
            spriteBatch.End();
        }

        Draw(spriteBatch);

        _blurResult = null;
    }

    private void DrawBlurredBackground(SpriteBatch spriteBatch, float alpha)
    {
        var full = new Rectangle(0, 0, _width, _height);

        if (_blurResult != null && !_blurResult.IsDisposed)
        {
            spriteBatch.Draw(_blurResult, full, Color.White.WithAlpha(alpha));
        }

        // Escurece o fundo (com ou sem blur).
        spriteBatch.Draw(_pixel, full, Color.Black.WithAlpha(alpha * (100f / 255f)));
    }

    private void DrawBox(SpriteBatch spriteBatch, float alpha)
    {
        string prompt = GetPromptText();
        string timeText = GetTimeText();

        if (_bgTexture != null)
        {
            spriteBatch.Draw(_bgTexture, new Vector2(_bgRect.X, _bgRect.Y), Color.White.WithAlpha(alpha));
        }

        var promptSize = _promptFont.MeasureString(prompt) * _promptTextScale;

        // Com a linha do tempo, a pergunta fica no alto; sem ela, centraliza entre o topo da caixa e o campo de texto.
        float promptCenterY = timeText != null
            ? _bgRect.Y + Math.Max(8, (int)Math.Round(44f * _uiScale))
            : (_bgRect.Y + _inputRect.Y) / 2f;
        float promptY = promptCenterY - promptSize.Y / 2f;
        var promptPos = new Vector2(_width / 2f - promptSize.X / 2f, promptY);
        spriteBatch.DrawString(
            _promptFont, prompt, promptPos, TextColor.WithAlpha(alpha),
            0f, Vector2.Zero, _promptTextScale, SpriteEffects.None, 0f);

        if (timeText != null)
        {
            float timeScale = _promptTextScale * 0.85f;
            float timeWidth = _promptFont.MeasureString(timeText).X;
            float maxTimeWidth = Math.Max(1f, _bgRect.Width - Math.Max(8, (int)Math.Round(BaseBgPadding * _uiScale)) * 2f);
            timeScale = Math.Min(timeScale, maxTimeWidth / Math.Max(1f, timeWidth));

            var timeSize = _promptFont.MeasureString(timeText) * timeScale;
            float timeY = _bgRect.Y + Math.Max(8, (int)Math.Round(80f * _uiScale)) - timeSize.Y / 2f;
            spriteBatch.DrawString(
                _promptFont, timeText, new Vector2(_width / 2f - timeSize.X / 2f, timeY), TextColor.WithAlpha(alpha),
                0f, Vector2.Zero, timeScale, SpriteEffects.None, 0f);
        }

        spriteBatch.Draw(_inputTexture, _inputRect, Color.White.WithAlpha(alpha));

        float userX = _inputRect.X + 12f * _uiScale;
        float userY = _inputRect.Y + (_inputRect.Height - _font.LineSpacing * _inputTextScale) / 2f;
        float cursorX = userX;

        int cursorPos = Math.Clamp(_cursorPos, 0, _userText.Length);
        string beforeCursor = _userText.Substring(0, cursorPos);
        string afterCursor = _userText.Substring(cursorPos);

        if (beforeCursor.Length > 0)
        {
            var beforeSize = _font.MeasureString(beforeCursor) * _inputTextScale;
            spriteBatch.DrawString(
                _font, beforeCursor, new Vector2(userX, userY), TextColor.WithAlpha(alpha),
                0f, Vector2.Zero, _inputTextScale, SpriteEffects.None, 0f);
            cursorX = userX + beforeSize.X;
        }

        if (afterCursor.Length > 0)
        {
            spriteBatch.DrawString(
                _font, afterCursor, new Vector2(cursorX, userY), TextColor.WithAlpha(alpha),
                0f, Vector2.Zero, _inputTextScale, SpriteEffects.None, 0f);
        }

        bool inputFocused = !OperatingSystem.IsAndroid() || RawTouch.HardwareKeyboard || _keyboardOpen;
        bool cursorVisible = inputFocused &&
                             (_cursorForceVisibleTimer > 0f ||
                              (int)(_blinkTimer / CursorBlinkInterval) % 2 == 0);

        if (cursorVisible)
        {
            spriteBatch.Draw(
                _pixel,
                new Rectangle((int)cursorX, (int)userY, Math.Max(1, (int)Math.Round(2f * _uiScale)), Math.Max(1, (int)(_font.LineSpacing * _inputTextScale))),
                TextColor.WithAlpha(alpha));
        }
    }

    private void RebuildBgTexture()
    {
        _bgTexture?.Dispose();
        int radius = Math.Max(3, (int)Math.Round(BasePanelRadius * _uiScale));
        _bgTexture = CreateRoundedRectTexture(_bgRect.Width, _bgRect.Height, BgBoxColor, radius);
    }

    private Texture2D CreateRoundedRectTexture(
        int width, int height, Color fillColor, int radius, Color? borderColor = null, int borderThickness = 0)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);

        var data = new Color[width * height];
        float halfW = width / 2f;
        float halfH = height / 2f;
        float r = Math.Min(radius, Math.Min(halfW, halfH));

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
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