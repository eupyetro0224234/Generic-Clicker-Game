using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GenericClickerGame.Menus;
using GenericClickerGame.Shapes;

namespace GenericClickerGame.UI;

public class Worker
{
    private const int FrameCount = 3;
    private const float AnimFps = 8f;
    private static readonly int[] WalkCycle = { 0, 1, 2, 1 };

    private const float HeightRatio = 0.08f;
    private static readonly float MinHeight = OperatingSystem.IsAndroid() ? 56f : 32f;
    private static readonly float MaxHeight = OperatingSystem.IsAndroid() ? 200f : 112f;
    private const float FrameAspect = 413f / 679f;
    private const float MinSpeed = 2.5f;
    private const float MaxSpeed = 4.0f;
    private const float ReferenceSpeed = 2.0f;
    private const float CollisionRadiusRatio = 0.28f;
    private const float MinHorizontal = 0.6f;
    private const float BarHeightRatio = 0.07f;
    private const int BarGap = 3;
    private const double PopupIntervalSeconds = 1.0;

    // Gorros de Natal: a sprite sheet tem a linha 0 (capacete normal) e, abaixo, uma linha por gorro
    // (linha 1 = Papai Noel, 2 = Duende, 3 = Laco). Cada linha tem a mesma altura (679 px).
    private const float FrameHeightPx = 679f;
    private const double HatChance = 0.30;   // chance de um trabalhador novo vir com gorro (se o jogador tiver algum)

    public static bool LifeEnabled { get; set; } = true;

    private static readonly Random Rng = new Random();
    private static readonly List<Worker> DrawBuffer = new List<Worker>();

    private bool _placed;
    private float _x;
    private float _y;
    private float _dirX = 1f;
    private float _dirY;
    private bool _facingRight = true;
    private float _speed = MinSpeed;
    private float _animTime;
    private bool _leaving;
    private bool _gone;
    private double _popupPoints;
    private double _popupTimer;
    private long _readyPopupPoints;

    /// <summary>Gorro deste trabalhador: -1 = capacete normal; 0..2 = gorro de Natal.</summary>
    public int Hat { get; }

    /// <summary>
    /// hasHat diz se o jogador tem cada gorro (0..2). Se ele tiver algum, o trabalhador tem chance de vir com um
    /// deles (sorteado entre os que o jogador tem). Vale mesmo depois que o evento de Natal acabou.
    /// </summary>
    public Worker(Action<string> achievementUnlocker = null, Func<int, bool> hasHat = null)
    {
        Hat = RollHat(hasHat);
        TotalPoints = GenerateTotalPoints();
        PointsPerSecond = TotalPoints / UpgradeCatalog.WorkerLifetimeSeconds;

        if (TotalPoints < UpgradeCatalog.WorkerLowRewardExclusive)
        {
            achievementUnlocker?.Invoke(UpgradeCatalog.WorkerLowLuckAchievement);
        }
        else if (TotalPoints >= UpgradeCatalog.WorkerHighRewardThreshold)
        {
            achievementUnlocker?.Invoke(UpgradeCatalog.WorkerHighLuckAchievement);
        }
    }

    private static int RollHat(Func<int, bool> hasHat)
    {
        if (hasHat == null)
        {
            return -1;
        }

        var owned = new List<int>(3);
        for (int hat = 0; hat < 3; hat++)
        {
            if (hasHat(hat))
            {
                owned.Add(hat);
            }
        }

        if (owned.Count == 0 || Rng.NextDouble() >= HatChance)
        {
            return -1;
        }

        return owned[Rng.Next(owned.Count)];
    }

    public double TotalPoints { get; }

    public double PointsPerSecond { get; }

    public double Remaining { get; private set; } = UpgradeCatalog.WorkerLifetimeSeconds;

    public bool Expired => _gone;

    public double Update(float deltaSeconds, int viewportWidth, int viewportHeight)
    {
        Move(deltaSeconds, viewportWidth, viewportHeight);

        if (Remaining <= 0 || deltaSeconds <= 0)
        {
            return 0;
        }

        double elapsed = LifeEnabled ? Math.Min(deltaSeconds, Remaining) : deltaSeconds;
        double points = PointsPerSecond * elapsed;

        if (LifeEnabled)
        {
            Remaining = Math.Max(0.0, Remaining - elapsed);

            if (Remaining <= 0)
            {
                BeginLeaving(viewportWidth);
            }
        }

        _popupPoints += points;
        _popupTimer += elapsed;

        if (_popupTimer >= PopupIntervalSeconds || Remaining <= 0)
        {
            _readyPopupPoints += (long)Math.Round(_popupPoints);
            _popupPoints = 0;
            _popupTimer = 0;
        }

        return points;
    }

    public bool TryTakePopup(out long points)
    {
        points = _readyPopupPoints;

        if (points <= 0)
        {
            return false;
        }

        _readyPopupPoints = 0;
        return true;
    }

    /// <summary>True se o corpo do trabalhador (retangulo dos pes ate a cabeca) encosta no retangulo informado.</summary>
    public bool Overlaps(Rectangle area, int viewportHeight)
    {
        if (!_placed)
        {
            return false;
        }

        float height = GetDrawHeight(viewportHeight);
        float width = height * FrameAspect;

        var body = new Rectangle(
            (int)(_x - width / 2f),
            (int)(_y - height),
            Math.Max(1, (int)width),
            Math.Max(1, (int)height));

        return body.Intersects(area);
    }

    public Vector2 GetPopupPosition(int viewportHeight)
    {
        float drawHeight = GetDrawHeight(viewportHeight);
        return new Vector2(_x, _y - drawHeight + 8f);
    }

    private static double GenerateTotalPoints()
    {
        double rarityRoll = Rng.NextDouble();

        if (rarityRoll < UpgradeCatalog.WorkerRareRewardChance)
        {
            return ToWholePerSecond(Rng.Next(1, UpgradeCatalog.WorkerLowRewardExclusive));
        }

        if (rarityRoll < UpgradeCatalog.WorkerRareRewardChance * 2.0)
        {
            return ToWholePerSecond(Rng.Next(UpgradeCatalog.WorkerHighRewardThreshold, UpgradeCatalog.WorkerHighRewardMaximum + 1));
        }

        double u1 = 1.0 - Rng.NextDouble();
        double u2 = Rng.NextDouble();
        double normal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        double sigma = UpgradeCatalog.WorkerRewardLogStandardDeviation;
        double mu = Math.Log(UpgradeCatalog.WorkerAverageTotalPoints) - sigma * sigma / 2.0;
        double value = Math.Exp(mu + sigma * normal);

        return ToWholePerSecond(value);
    }

    private static double ToWholePerSecond(double total)
    {
        double lifetime = UpgradeCatalog.WorkerLifetimeSeconds;
        return Math.Max(lifetime, Math.Round(total / lifetime) * lifetime);
    }

    private void Move(float dt, int viewportWidth, int viewportHeight)
    {
        float height = GetDrawHeight(viewportHeight);
        float width = height * FrameAspect;

        float minX = width / 2f;
        float maxX = viewportWidth - width / 2f;
        float minY = height + GetBarSpace(height);
        float maxY = viewportHeight - Math.Max(2f, height * 0.1f);

        if (!_placed)
        {
            bool fromLeft = Rng.Next(2) == 0;
            float angle = ((float)Rng.NextDouble() * 2f - 1f) * (MathF.PI / 4f);

            _placed = true;
            _x = (fromLeft) ? (-width / 2f) : (viewportWidth + width / 2f);
            _y = minY + (float)Rng.NextDouble() * Math.Max(0f, maxY - minY);
            _dirX = MathF.Cos(angle) * ((fromLeft) ? 1f : -1f);
            _dirY = MathF.Sin(angle);
            _speed = MinSpeed + (float)Rng.NextDouble() * (MaxSpeed - MinSpeed);
            _facingRight = _dirX >= 0f;
        }

        if (Remaining <= 0)
        {
            BeginLeaving(viewportWidth);
        }

        dt = Math.Min(dt, 0.25f);
        _animTime += dt * (_speed / ReferenceSpeed);

        float step = _speed * height * dt;
        _x += _dirX * step;
        _y += _dirY * step;

        if (_leaving)
        {
            if (_x < -width / 2f || _x > viewportWidth + width / 2f)
            {
                _gone = true;
            }
        }
        else if (_x < minX && _dirX < 0f)
        {
            _dirX = -_dirX;
        }
        else if (_x > maxX && _dirX > 0f)
        {
            _dirX = -_dirX;
        }

        if (_y < minY && _dirY < 0f)
        {
            _dirY = -_dirY;
        }
        else if (_y > maxY && _dirY > 0f)
        {
            _dirY = -_dirY;
        }

        EnforceHorizontalBias();
        _facingRight = _dirX > 0f;
    }

    private void BeginLeaving(int viewportWidth)
    {
        if (_leaving)
        {
            return;
        }

        _leaving = true;
        _dirX = _x < viewportWidth / 2f ? -1f : 1f;
        EnforceHorizontalBias();
        _facingRight = _dirX > 0f;
    }

    private void EnforceHorizontalBias()
    {
        float length = MathF.Sqrt(_dirX * _dirX + _dirY * _dirY);

        if (length < 0.0001f)
        {
            _dirX = _facingRight ? 1f : -1f;
            _dirY = 0f;
            return;
        }

        _dirX /= length;
        _dirY /= length;

        if (Math.Abs(_dirX) < MinHorizontal)
        {
            float signX = _dirX < 0f ? -1f : (_dirX > 0f ? 1f : (_facingRight ? 1f : -1f));
            float signY = _dirY < 0f ? -1f : 1f;

            _dirX = signX * MinHorizontal;
            _dirY = signY * MathF.Sqrt(1f - MinHorizontal * MinHorizontal);
        }
    }

    public static void ResolveCollisions(IReadOnlyList<Worker> workers, int viewportHeight)
    {
        if (workers == null || workers.Count < 2)
        {
            return;
        }

        float height = GetDrawHeight(viewportHeight);
        float radius = height * CollisionRadiusRatio;
        float minDistance = radius * 2f;

        for (int i = 0; i < workers.Count; i++)
        {
            var a = workers[i];
            if (!a._placed || a._leaving)
            {
                continue;
            }

            for (int j = i + 1; j < workers.Count; j++)
            {
                var b = workers[j];
                if (!b._placed || b._leaving)
                {
                    continue;
                }

                float dx = b._x - a._x;
                float dy = b._y - a._y;
                float distance = MathF.Sqrt(dx * dx + dy * dy);

                if (distance >= minDistance)
                {
                    continue;
                }

                float nx;
                float ny;
                if (distance < 0.001f)
                {
                    float angle = (float)Rng.NextDouble() * MathF.PI * 2f;
                    nx = MathF.Cos(angle);
                    ny = MathF.Sin(angle);
                }
                else
                {
                    nx = dx / distance;
                    ny = dy / distance;
                }

                float push = (minDistance - distance) / 2f;
                a._x -= nx * push;
                a._y -= ny * push;
                b._x += nx * push;
                b._y += ny * push;

                float aDot = a._dirX * nx + a._dirY * ny;
                if (aDot > 0f)
                {
                    a._dirX -= 2f * aDot * nx;
                    a._dirY -= 2f * aDot * ny;
                }

                float bDot = b._dirX * nx + b._dirY * ny;
                if (bDot < 0f)
                {
                    b._dirX -= 2f * bDot * nx;
                    b._dirY -= 2f * bDot * ny;
                }

                a.EnforceHorizontalBias();
                b.EnforceHorizontalBias();
                a._facingRight = a._dirX > 0f;
                b._facingRight = b._dirX > 0f;
            }
        }
    }

    public static float GetDrawHeight(int viewportHeight)
    {
        return Math.Clamp(viewportHeight * HeightRatio, MinHeight, MaxHeight);
    }

    private static int GetBarHeight(float drawHeight)
    {
        return Math.Max(4, (int)Math.Round(drawHeight * BarHeightRatio));
    }

    private static float GetBarSpace(float drawHeight)
    {
        return GetBarHeight(drawHeight) + BarGap;
    }

    public static void DrawAll(
        SpriteBatch spriteBatch,
        Texture2D spriteSheet,
        IReadOnlyList<Worker> workers,
        int viewportWidth,
        int viewportHeight)
    {
        if (spriteSheet == null || workers == null || workers.Count == 0)
        {
            return;
        }

        DrawBuffer.Clear();
        foreach (var worker in workers)
        {
            if (worker._placed)
            {
                DrawBuffer.Add(worker);
            }
        }

        if (DrawBuffer.Count == 0)
        {
            return;
        }

        DrawBuffer.Sort((a, b) => a._y.CompareTo(b._y));

        int frameWidth = spriteSheet.Width / FrameCount;
        // Altura de UMA linha da sheet (a sheet pode ter varias linhas: capacete + gorros).
        int frameHeight = (int)Math.Round(frameWidth / FrameAspect);
        int rows = Math.Max(1, spriteSheet.Height / frameHeight);
        frameHeight = spriteSheet.Height / rows;
        float scale = GetDrawHeight(viewportHeight) / frameHeight;
        var origin = new Vector2(frameWidth / 2f, frameHeight);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);

        foreach (var worker in DrawBuffer)
        {
            int frame = WalkCycle[(int)(worker._animTime * AnimFps) % WalkCycle.Length];
            int row = (worker.Hat >= 0 && worker.Hat + 1 < rows) ? worker.Hat + 1 : 0;
            var source = new Rectangle(frame * frameWidth, row * frameHeight, frameWidth, frameHeight);

            SpriteEffects effects = (worker._facingRight) ? SpriteEffects.None : SpriteEffects.FlipHorizontally;

            spriteBatch.Draw(
                spriteSheet,
                new Vector2(worker._x, worker._y),
                source,
                Color.White,
                0f,
                origin,
                scale,
                effects,
                0f);
        }

        float drawHeight = GetDrawHeight(viewportHeight);
        float drawWidth = frameWidth * scale;
        int barHeight = GetBarHeight(drawHeight);
        int barWidth = Math.Max(10, (int)drawWidth);
        float barSpace = GetBarSpace(drawHeight);

        foreach (var worker in DrawBuffer)
        {
            if (worker.Remaining <= 0 || !LifeEnabled)
            {
                continue;
            }

            float fraction = (float)Math.Clamp(worker.Remaining / UpgradeCatalog.WorkerLifetimeSeconds, 0.0, 1.0);

            int barX = (int)(worker._x - barWidth / 2f);
            int barY = (int)(worker._y - drawHeight - barSpace);

            Color fillColor = (fraction > 0.5f)
                ? Color.Lerp(Color.Yellow, Color.LimeGreen, (fraction - 0.5f) * 2f)
                : Color.Lerp(Color.Red, Color.Yellow, fraction * 2f);

            ShapeRenderer.DrawFilledRectangle(
                spriteBatch,
                new Rectangle(barX, barY, barWidth, barHeight),
                Color.Black.WithAlpha(0.65f));

            int fillWidth = (int)((barWidth - 2) * fraction);

            if (fillWidth > 0)
            {
                ShapeRenderer.DrawFilledRectangle(
                    spriteBatch,
                    new Rectangle(barX + 1, barY + 1, fillWidth, barHeight - 2),
                    fillColor);
            }
        }

        if (Hitbox.DebugVisible)
        {
            float radius = drawHeight * CollisionRadiusRatio;

            foreach (var worker in DrawBuffer)
            {
                var box = new Rectangle(
                    (int)(worker._x - drawWidth / 2f),
                    (int)(worker._y - drawHeight),
                    (int)drawWidth,
                    (int)drawHeight);

                var feet = new Vector2(worker._x, worker._y);

                ShapeRenderer.DrawRectangleBorder(spriteBatch, box, Color.Yellow, 2);
                ShapeRenderer.DrawCircleBorder(spriteBatch, feet, radius, Color.Red, 2);
                ShapeRenderer.DrawDot(spriteBatch, feet, Color.Lime, 6);
            }
        }

        spriteBatch.End();
    }
}