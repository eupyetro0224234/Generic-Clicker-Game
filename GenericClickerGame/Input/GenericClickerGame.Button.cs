using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using GenericClickerGame.Mods;
using GenericClickerGame.Shapes;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame.UI;

public class Button
{
    private readonly Texture2D _spriteSheet;
    private readonly int _frameWidth;
    private readonly int _frameHeight;
    private readonly int _frameCount;
    private readonly int _columns;
    private readonly int _padding;
    private readonly float _fps;

    private float _elapsed;
    private int _currentFrame;
    private int _direction = 1;

    private float _scale = 1f;
    private float _scaleVelocity = 0f;
    private const float SpringStiffness = 500f;
    private const float SpringDamping = 46f;
    private const float ClickScale = 0.85f;
    private const float TouchSlopRatio = 0.035f;

    private const float WheelClickDelay = 0.05f;
    private float _wheelClickTimer;
    private int _previousScrollValue;
    private const float ResumeGapSeconds = 0.25f;
    private TimeSpan _lastUpdateTime = TimeSpan.MinValue;

    private float _holdClickTimer;
    private float _holdDelayElapsed;
    private const float HoldClickStartDelay = 1f;

    private MouseState _previousMouseState;
    private KeyboardState _previousKeyboardState;

    private readonly HashSet<int> _previousTouchIds = new();
    private readonly HashSet<int> _currentTouchIds = new();

    private int? _activeTouchId;

    private const int MaxSimultaneousFingers = 4;
    private readonly HashSet<int> _buttonFingerIds = new();

    public float HoldClickInterval { get; set; }

    public Func<bool> LeftClickAllowed { get; set; }
    public Func<bool> RightClickAllowed { get; set; }
    public Func<bool> MiddleClickAllowed { get; set; }
    public Func<bool> MouseScrollAllowed { get; set; }
    public Func<bool> MultiTouchAllowed { get; set; }

    private static bool Allowed(Func<bool> provider) => provider?.Invoke() ?? true;

    public Func<Point, bool> TouchBlocked { get; set; }

    public bool TouchHitsButton(Point point)
    {
        if (TouchBlocked != null && TouchBlocked(point))
        {
            return false;
        }

        return ContainsHitbox(new Vector2(point.X, point.Y), false);
    }

    public Point ClickPosition { get; private set; }

    // Android: true no quadro em que um 2º dedo tocou o botão (com outro já nele) com o Multitoque desativado.
    public bool MultiTouchAttempted { get; private set; }

    private readonly List<Point> _clickPositions = new();
    private readonly List<Point> _frameClicks = new();

    public IReadOnlyList<Point> ClickPositions => _clickPositions;

    public bool ShowHitboxDebug { get; set; } = false;

    public int? SelectedHitboxPointIndex { get; set; }

    public int? DraggingHitboxPointIndex { get; set; }

    public int? PendingConnectionFromIndex { get; set; }
    public Vector2? PendingConnectionCursor { get; set; }

    public Rectangle Rect { get; set; }

    public Hitbox Hitbox { get; set; } = new(new List<Vector2>
    {
        new Vector2(0, 170), new Vector2(67, 171), new Vector2(67, 134), new Vector2(135, 136),
        new Vector2(135, 101), new Vector2(205, 102), new Vector2(202, 66), new Vector2(275, 67),
        new Vector2(274, 34), new Vector2(380, 34), new Vector2(380, 66), new Vector2(412, 68),
        new Vector2(413, 101), new Vector2(449, 101), new Vector2(449, 135), new Vector2(483, 135),
        new Vector2(483, 171), new Vector2(517, 171), new Vector2(517, 205), new Vector2(551, 205),
        new Vector2(552, 243), new Vector2(516, 242), new Vector2(518, 308), new Vector2(553, 308),
        new Vector2(552, 381), new Vector2(481, 380), new Vector2(483, 414), new Vector2(414, 415),
        new Vector2(415, 448), new Vector2(346, 448), new Vector2(347, 483), new Vector2(277, 482),
        new Vector2(276, 516), new Vector2(170, 515), new Vector2(171, 484), new Vector2(137, 484),
        new Vector2(135, 450), new Vector2(101, 449), new Vector2(102, 414), new Vector2(67, 413),
        new Vector2(67, 380), new Vector2(33, 381), new Vector2(32, 345), new Vector2(-2, 345)
    });

    public Button(Texture2D spriteSheet, int frameWidth, int frameHeight, int frameCount, int columns, int padding, float fps, Rectangle rect)
    {
        _spriteSheet = spriteSheet;
        _frameWidth = frameWidth;
        _frameHeight = frameHeight;
        _frameCount = frameCount;
        _columns = columns;
        _padding = padding;
        _fps = fps;
        Rect = rect;
    }

    public bool Update(GameTime gameTime, MouseState mouseState, KeyboardState keyboardState)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

        MultiTouchAttempted = false;

        UpdateAnimation(gameTime);

        bool resumed = _lastUpdateTime != TimeSpan.MinValue &&
                       (gameTime.TotalGameTime - _lastUpdateTime).TotalSeconds > ResumeGapSeconds;
        _lastUpdateTime = gameTime.TotalGameTime;

        if (resumed)
        {
            _previousScrollValue = mouseState.ScrollWheelValue;
        }

        bool clicked;

        _clickPositions.Clear();

        if (OperatingSystem.IsAndroid())
        {
            ReadTouches(out bool touchPressed, out bool touchHeld, out Point pressPoint, out Point holdPoint);

            bool heldClick = DetectHoldClick(HoldClickInterval > 0f && touchHeld, dt);

            // Roda, botao direito e botao do meio de um mouse fisico conectado ao celular (cada um respeita sua configuracao).
            bool wheelClick = DetectAndroidMouseExtraClick(dt, out Point wheelPoint);

            clicked = touchPressed || heldClick || wheelClick;

            if (touchPressed)
            {
                ClickPosition = pressPoint;
            }
            else if (heldClick)
            {
                ClickPosition = holdPoint;
            }
            else if (wheelClick)
            {
                ClickPosition = wheelPoint;
            }

            if (_frameClicks.Count > 0)
            {
                _clickPositions.AddRange(_frameClicks);
            }
            else if (heldClick)
            {
                _clickPositions.Add(holdPoint);
            }

            if (wheelClick)
            {
                _clickPositions.Add(wheelPoint);
            }
        }
        else
        {
            var mousePos = new Vector2(mouseState.Position.X, mouseState.Position.Y);
            bool mouseOverButton = ContainsHitbox(mousePos);

            UpdatePressOrigin(mouseState, mouseOverButton);

            bool wheelScrolled = DetectWheelClick(mouseState, dt) && Allowed(MouseScrollAllowed);
            bool holding = HoldClickInterval > 0f &&
                           mouseOverButton &&
                           IsHoldButtonDown(mouseState);
            bool heldClick = DetectHoldClick(holding, dt);
            clicked = mouseOverButton && (DetectClick(mouseState, wheelScrolled) || heldClick);
            ClickPosition = mouseState.Position;

            if (clicked)
            {
                _clickPositions.Add(mouseState.Position);
            }
        }

        if (clicked)
        {
            _scale = ClickScale;
            _scaleVelocity = 0f;
        }

        UpdateSpringScale(dt);

        _previousMouseState = mouseState;
        _previousKeyboardState = keyboardState;

        return clicked;
    }

    private bool _leftPressStartedOnButton;
    private bool _rightPressStartedOnButton;
    private bool _middlePressStartedOnButton;

    // Guarda se o clique atual começou em cima do botão. Segurar fora e arrastar
    // pra dentro não deve iniciar o click ao segurar.
    private void UpdatePressOrigin(MouseState mouseState, bool mouseOverButton)
    {
        if (mouseState.LeftButton == ButtonState.Pressed)
        {
            if (_previousMouseState.LeftButton == ButtonState.Released)
            {
                _leftPressStartedOnButton = mouseOverButton;
            }
        }
        else
        {
            _leftPressStartedOnButton = false;
        }

        if (mouseState.RightButton == ButtonState.Pressed)
        {
            if (_previousMouseState.RightButton == ButtonState.Released)
            {
                _rightPressStartedOnButton = mouseOverButton;
            }
        }
        else
        {
            _rightPressStartedOnButton = false;
        }

        if (mouseState.MiddleButton == ButtonState.Pressed)
        {
            if (_previousMouseState.MiddleButton == ButtonState.Released)
            {
                _middlePressStartedOnButton = mouseOverButton;
            }
        }
        else
        {
            _middlePressStartedOnButton = false;
        }
    }

    private bool IsHoldButtonDown(MouseState mouseState)
    {
        if (Allowed(LeftClickAllowed))
        {
            return _leftPressStartedOnButton &&
                   mouseState.LeftButton == ButtonState.Pressed &&
                   _previousMouseState.LeftButton == ButtonState.Pressed;
        }

        if (Allowed(RightClickAllowed))
        {
            return _rightPressStartedOnButton &&
                   mouseState.RightButton == ButtonState.Pressed &&
                   _previousMouseState.RightButton == ButtonState.Pressed;
        }

        if (Allowed(MiddleClickAllowed))
        {
            return _middlePressStartedOnButton &&
                   mouseState.MiddleButton == ButtonState.Pressed &&
                   _previousMouseState.MiddleButton == ButtonState.Pressed;
        }

        return false;
    }

    private bool DetectClick(MouseState mouseState, bool justClickedWheel)
    {
        bool justClickedLeft = Allowed(LeftClickAllowed) &&
                                mouseState.LeftButton == ButtonState.Pressed &&
                                _previousMouseState.LeftButton == ButtonState.Released;

        bool justClickedRight = Allowed(RightClickAllowed) &&
                                 mouseState.RightButton == ButtonState.Pressed &&
                                 _previousMouseState.RightButton == ButtonState.Released;

        bool justClickedMiddle = Allowed(MiddleClickAllowed) &&
                                  mouseState.MiddleButton == ButtonState.Pressed &&
                                  _previousMouseState.MiddleButton == ButtonState.Released;

        return justClickedLeft || justClickedRight || justClickedMiddle || justClickedWheel;
    }

    private void ReadTouches(out bool pressed, out bool held, out Point pressPoint, out Point holdPoint)
    {
        if (RawTouch.Enabled)
        {
            ReadRawTouches(out pressed, out held, out pressPoint, out holdPoint);
            return;
        }

        _frameClicks.Clear();
        ReadTouchPanel(out pressed, out held, out pressPoint, out holdPoint);

        if (pressed)
        {
            _frameClicks.Add(pressPoint);
        }
    }

    private void ReadRawTouches(out bool pressed, out bool held, out Point pressPoint, out Point holdPoint)
    {
        pressed = false;
        held = false;
        pressPoint = Point.Zero;
        holdPoint = Point.Zero;

        _frameClicks.Clear();
        _currentTouchIds.Clear();

        var down = RawTouch.FrameDown;
        var fresh = RawTouch.FramePressed;
        bool multiTouch = Allowed(MultiTouchAllowed);

        foreach (var pointer in down)
        {
            _currentTouchIds.Add(pointer.Id);
        }

        if (_activeTouchId.HasValue && !_currentTouchIds.Contains(_activeTouchId.Value))
        {
            _activeTouchId = null;
        }

        _buttonFingerIds.RemoveWhere(id => !_currentTouchIds.Contains(id));

        foreach (var pointer in fresh)
        {
            var point = new Point(pointer.X, pointer.Y);

            if (pointer.Mouse && !Allowed(LeftClickAllowed))
            {
                continue;
            }

            if (TouchBlocked != null && TouchBlocked(point))
            {
                continue;
            }

            if (!ContainsHitbox(new Vector2(point.X, point.Y), false))
            {
                continue;
            }

            if (!multiTouch)
            {
                if (_activeTouchId.HasValue || _frameClicks.Count > 0)
                {
                    // Já tem um dedo no botão e outro tentou clicar: tentativa de multitoque.
                    MultiTouchAttempted = true;
                    continue;
                }

                if (AnotherFingerAlreadyDown(pointer.Id))
                {
                    continue;
                }

                _activeTouchId = pointer.Id;
            }
            else if (!_buttonFingerIds.Contains(pointer.Id) && _buttonFingerIds.Count >= MaxSimultaneousFingers)
            {
                continue;
            }

            _buttonFingerIds.Add(pointer.Id);
            _frameClicks.Add(point);
        }

        foreach (var pointer in down)
        {
            if (!_previousTouchIds.Contains(pointer.Id))
            {
                continue;
            }

            // Só segura se o dedo começou o toque em cima do botão.
            // Dedo que começou fora e foi arrastado pra dentro não inicia.
            if (!_buttonFingerIds.Contains(pointer.Id))
            {
                continue;
            }

            var point = new Point(pointer.X, pointer.Y);

            if (pointer.Mouse && !Allowed(LeftClickAllowed))
            {
                continue;
            }

            if (TouchBlocked != null && TouchBlocked(point))
            {
                continue;
            }

            if (!ContainsHitbox(new Vector2(point.X, point.Y), false))
            {
                continue;
            }

            if (!multiTouch && _activeTouchId.HasValue && _activeTouchId.Value != pointer.Id)
            {
                continue;
            }

            held = true;
            holdPoint = point;

            if (!multiTouch && !_activeTouchId.HasValue)
            {
                _activeTouchId = pointer.Id;
            }
        }

        if (_frameClicks.Count > 0)
        {
            pressed = true;
            pressPoint = _frameClicks[0];
        }

        _previousTouchIds.Clear();

        foreach (int id in _currentTouchIds)
        {
            _previousTouchIds.Add(id);
        }
    }

    private void ReadTouchPanel(out bool pressed, out bool held, out Point pressPoint, out Point holdPoint)
    {
        pressed = false;
        held = false;
        pressPoint = Point.Zero;
        holdPoint = Point.Zero;

        _currentTouchIds.Clear();

        var touches = TouchPanel.GetState();
        bool multiTouch = Allowed(MultiTouchAllowed);

        if (_activeTouchId.HasValue)
        {
            bool activeStillDown = false;

            foreach (var candidate in touches)
            {
                if (candidate.Id == _activeTouchId.Value &&
                    (candidate.State == TouchLocationState.Pressed || candidate.State == TouchLocationState.Moved))
                {
                    activeStillDown = true;
                    break;
                }
            }

            if (!activeStillDown)
            {
                _activeTouchId = null;
            }
        }

        foreach (var touch in touches)
        {
            if (touch.State == TouchLocationState.Pressed || touch.State == TouchLocationState.Moved)
            {
                _currentTouchIds.Add(touch.Id);
            }
        }

        _buttonFingerIds.RemoveWhere(id => !_currentTouchIds.Contains(id));

        foreach (var touch in touches)
        {
            if (touch.State != TouchLocationState.Pressed && touch.State != TouchLocationState.Moved)
            {
                continue;
            }

            var point = new Point((int)touch.Position.X, (int)touch.Position.Y);

            if (TouchBlocked != null && TouchBlocked(point))
            {
                continue;
            }

            if (!ContainsHitbox(new Vector2(point.X, point.Y)))
            {
                continue;
            }

            if (!multiTouch && _activeTouchId.HasValue && _activeTouchId.Value != touch.Id)
            {
                if (!_previousTouchIds.Contains(touch.Id))
                {
                    MultiTouchAttempted = true;
                }

                continue;
            }

            if (!multiTouch && !_previousTouchIds.Contains(touch.Id) && AnotherFingerAlreadyDown(touch.Id))
            {
                continue;
            }

            if (_previousTouchIds.Contains(touch.Id))
            {
                // Só segura se o dedo começou o toque em cima do botão.
                if (!_buttonFingerIds.Contains(touch.Id))
                {
                    continue;
                }

                held = true;
                holdPoint = point;

                if (!multiTouch && !_activeTouchId.HasValue)
                {
                    _activeTouchId = touch.Id;
                }
            }
            else if (!pressed)
            {
                pressed = true;
                pressPoint = point;
                _buttonFingerIds.Add(touch.Id);

                if (!multiTouch)
                {
                    _activeTouchId = touch.Id;
                }
            }
        }

        _previousTouchIds.Clear();

        foreach (int id in _currentTouchIds)
        {
            _previousTouchIds.Add(id);
        }
    }

    private bool AnotherFingerAlreadyDown(int touchId)
    {
        foreach (int id in _previousTouchIds)
        {
            if (id != touchId && _currentTouchIds.Contains(id))
            {
                return true;
            }
        }

        return false;
    }

    private bool DetectHoldClick(bool holding, float dt)
    {
        if (!holding)
        {
            _holdClickTimer = 0f;
            _holdDelayElapsed = 0f;
            return false;
        }

        if (_holdDelayElapsed < HoldClickStartDelay)
        {
            _holdDelayElapsed += dt;
            return false;
        }

        _holdClickTimer += dt;

        if (_holdClickTimer < HoldClickInterval)
        {
            return false;
        }

        _holdClickTimer = 0f;
        return true;
    }

    private bool DetectAndroidMouseExtraClick(float dt, out Point point)
    {
        point = Point.Zero;

        if (_wheelClickTimer > 0f)
        {
            _wheelClickTimer -= dt;
        }

        if (!RawTouch.Enabled || !RawTouch.MouseActive)
        {
            return false;
        }

        bool right = RawTouch.FrameRightPress > 0 && Allowed(RightClickAllowed);
        bool middle = RawTouch.FrameMiddlePress > 0 && Allowed(MiddleClickAllowed);
        bool wheel = RawTouch.FrameWheel > 0 && Allowed(MouseScrollAllowed) && _wheelClickTimer <= 0f;

        if (!right && !middle && !wheel)
        {
            return false;
        }

        var position = new Point(RawTouch.FrameMouseX, RawTouch.FrameMouseY);

        if (TouchBlocked != null && TouchBlocked(position))
        {
            return false;
        }

        if (!ContainsHitbox(new Vector2(position.X, position.Y), false))
        {
            return false;
        }

        if (wheel)
        {
            _wheelClickTimer = WheelClickDelay;
        }

        point = position;
        return true;
    }

    private bool DetectWheelClick(MouseState mouseState, float dt)
    {
        if (_wheelClickTimer > 0f)
        {
            _wheelClickTimer -= dt;
        }

        int scrollDelta = mouseState.ScrollWheelValue - _previousScrollValue;
        _previousScrollValue = mouseState.ScrollWheelValue;

        bool scrolled = scrollDelta != 0;

        if (!scrolled || _wheelClickTimer > 0f)
        {
            return false;
        }

        _wheelClickTimer = WheelClickDelay;
        return true;
    }

    private void UpdateSpringScale(float dt)
    {
        float displacement = 1f - _scale;
        float acceleration = displacement * SpringStiffness - _scaleVelocity * SpringDamping;
        _scaleVelocity += acceleration * dt;
        _scale += _scaleVelocity * dt;

        if (MathF.Abs(1f - _scale) < 0.0005f && MathF.Abs(_scaleVelocity) < 0.0005f)
        {
            _scale = 1f;
            _scaleVelocity = 0f;
        }
    }

    private void UpdateAnimation(GameTime gameTime)
    {
        _elapsed += (float)gameTime.ElapsedGameTime.TotalSeconds;

        float frameDuration = 1f / _fps;

        while (_elapsed >= frameDuration)
        {
            _elapsed -= frameDuration;
            _currentFrame += _direction;

            if (_currentFrame >= _frameCount - 1)
            {
                _currentFrame = _frameCount - 1;
                _direction = -1;
            }
            else if (_currentFrame <= 0)
            {
                _currentFrame = 0;
                _direction = 1;
            }
        }
    }

    public void Draw(SpriteBatch spriteBatch)
    {
        int scaledWidth = (int)(Rect.Width * _scale);
        int scaledHeight = (int)(Rect.Height * _scale);

        var scaledRect = new Rectangle(
            Rect.X + (Rect.Width - scaledWidth) / 2,
            Rect.Y + (Rect.Height - scaledHeight) / 2,
            scaledWidth,
            scaledHeight);

        int column = _currentFrame % _columns;
        int row = _currentFrame / _columns;
        int cellSize = _frameWidth + _padding * 2;

        var sourceRect = new Rectangle(
            column * cellSize + _padding,
            row * cellSize + _padding,
            _frameWidth,
            _frameHeight);

        spriteBatch.Draw(_spriteSheet, scaledRect, sourceRect, Color.White);

        if (ShowHitboxDebug)
        {
            DrawHitboxDebug(spriteBatch);
        }
    }

    private Vector2[] GetHitboxPoints(bool applyScale = true)
    {
        float geometryScale = Rect.Width / 550f;
        var pivot = new Vector2(Rect.X + Rect.Width / 2f, Rect.Y + Rect.Height / 2f);
        var points = new Vector2[Hitbox.Offsets.Count];

        for (int i = 0; i < Hitbox.Offsets.Count; i++)
        {
            Vector2 point = new Vector2(Rect.X, Rect.Y) + Hitbox.Offsets[i] * geometryScale;
            points[i] = applyScale ? pivot + (point - pivot) * _scale : point;
        }

        return points;
    }

    private bool ContainsHitbox(Vector2 position, bool applyScale = true)
    {
        var points = GetHitboxPoints(applyScale);
        bool inside = false;

        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
        {
            var a = points[i];
            var b = points[j];
            bool intersects = ((a.Y > position.Y) != (b.Y > position.Y)) &&
                (position.X < (b.X - a.X) * (position.Y - a.Y) / (b.Y - a.Y) + a.X);

            if (intersects)
            {
                inside = !inside;
            }
        }

        if (!inside && OperatingSystem.IsAndroid())
        {
            float slop = Rect.Width * TouchSlopRatio;
            float slopSquared = slop * slop;

            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
            {
                if (DistanceSquaredToSegment(position, points[j], points[i]) <= slopSquared)
                {
                    return true;
                }
            }
        }

        return inside;
    }

    private static float DistanceSquaredToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared();
        float t = lengthSquared <= 0f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / lengthSquared, 0f, 1f);
        return Vector2.DistanceSquared(p, a + ab * t);
    }

    private void DrawHitboxDebug(SpriteBatch spriteBatch)
    {
        var points = GetHitboxPoints();
        float geometryScale = Rect.Width / 550f;
        int lineThickness = Math.Max(1, (int)Math.Round(2f * geometryScale));
        int normalDotSize = Math.Max(3, (int)Math.Round(8f * geometryScale));
        int highlightedDotSize = Math.Max(4, (int)Math.Round(10f * geometryScale));

        foreach (var (a, b) in Hitbox.Edges)
        {
            if (a >= 0 && b >= 0 && a < points.Length && b < points.Length)
            {
                ShapeRenderer.DrawLine(spriteBatch, points[a], points[b], Color.Red, lineThickness);
            }
        }

        if (PendingConnectionFromIndex.HasValue && PendingConnectionCursor.HasValue
            && PendingConnectionFromIndex.Value >= 0 && PendingConnectionFromIndex.Value < points.Length)
        {
            ShapeRenderer.DrawLine(spriteBatch, points[PendingConnectionFromIndex.Value], PendingConnectionCursor.Value, Color.Cyan, lineThickness);
        }

        for (int i = 0; i < points.Length; i++)
        {
            bool isHighlighted = SelectedHitboxPointIndex == i || DraggingHitboxPointIndex == i;
            ShapeRenderer.DrawDot(spriteBatch, points[i], isHighlighted ? Color.Lime : Color.Yellow, isHighlighted ? highlightedDotSize : normalDotSize);
        }
    }
}

public static class ButtonExtensions
{
    public static Button GetMainButton(this IGameContext context)
    {
        if (context is Game1 game)
        {
            return game.MainButton;
        }

        throw new InvalidOperationException(
            "O IGameContext fornecido não expõe um botão principal.");
    }
}