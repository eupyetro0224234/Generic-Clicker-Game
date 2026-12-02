using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GenericClickerGame.Shapes;

namespace GenericClickerGame;

public sealed class MiniEvent
{
    private const float CheckIntervalSeconds = 60f;
    private const float SpawnChance = 0.5f;
    private const float LifetimeSeconds = 5f;
    private const float FadeInSeconds = 0.25f;
    private const float FadeOutSeconds = 0.6f;

    private const float GoldLifetimeSeconds = 15f;
    private const int GoldMinHits = 100;
    private const int GoldMaxHits = 200;
    private const int GoldNumberSides = 10;
    private const int GoldNumber = 5;
    private const int MaxGoldStreak = 2;
    private const int GoldCooldownMinBoxes = 2;
    private const int GoldCooldownMaxBoxes = 5;
    private const double GoldUpgradeBonusChance = 0.90;
    private const double GoldMinFraction = 0.10;
    private const double GoldMaxFraction = 0.20;

    private static readonly Color GoldDark = new Color(58, 32, 0);
    private static readonly Color GoldMid = new Color(226, 162, 16);
    private static readonly Color GoldLight = new Color(255, 238, 138);

    private static readonly float SizeFraction = OperatingSystem.IsAndroid() ? 0.12f : 0.062f;
    private static readonly int MinSize = OperatingSystem.IsAndroid() ? 96 : 32;
    private static readonly int MaxSize = OperatingSystem.IsAndroid() ? 220 : 68;
    private const float HitPadding = 0.12f;

    private const double CommonChance = 0.85;
    private const double CommonMaxFraction = 0.10;
    private const double MaxFraction = 0.50;

    private const double UpgradeBonusChance = 0.10;
    private const double RedHatChance = 0.05;
    private const double GreenHatChance = 0.01;
    private const double BowHatChance = 0.03;

    private static readonly Random Rng = new Random();

    public static bool RollUpgradeBonus() => Rng.NextDouble() < UpgradeBonusChance;

    public static bool RollGoldUpgradeBonus() => Rng.NextDouble() < GoldUpgradeBonusChance;

    public static int RollChristmasHat(Func<int, bool> isOwned = null)
    {
        double roll = Rng.NextDouble();
        double[] chances = { RedHatChance, GreenHatChance, BowHatChance };

        for (int hat = 0; hat < chances.Length; hat++)
        {
            if (roll < chances[hat])
            {
                return isOwned != null && isOwned(hat) ? -1 : hat;
            }

            roll -= chances[hat];
        }

        return -1;
    }

    private float _age;
    private float _checkTimer;
    private float _clock;
    private float _nx = 0.5f;
    private float _ny = 0.5f;
    private int _viewportWidth = 1;
    private int _viewportHeight = 1;
    private int _goldStreak;
    private int _goldCooldown;
    private int _hits;
    private int _requiredHits;
    private float _hitPulse;
    private bool _workerTouching;
    private Texture2D _goldTexture;
    private Texture2D _pixel;

    public Texture2D Texture { get; set; }

    public bool Gold { get; private set; }

    public int RemainingHits => Math.Max(0, _requiredHits - _hits);

    private float Lifetime => Gold ? GoldLifetimeSeconds : LifetimeSeconds;

    public void CreateGoldSkin(GraphicsDevice graphicsDevice)
    {
        if (Texture == null || graphicsDevice == null)
        {
            return;
        }

        int width = Texture.Width / 2;
        int height = Texture.Height;
        var all = new Color[Texture.Width * Texture.Height];
        Texture.GetData(all);

        var gold = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color c = all[y * Texture.Width + x];

                if (c.A == 0)
                {
                    continue;
                }

                float luma = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
                float t = MathHelper.Clamp((luma - 0.08f) / 0.62f, 0f, 1f);
                Color rgb = t < 0.5f
                    ? Color.Lerp(GoldDark, GoldMid, t / 0.5f)
                    : Color.Lerp(GoldMid, GoldLight, (t - 0.5f) / 0.5f);

                gold[y * width + x] = new Color(rgb.R, rgb.G, rgb.B, c.A);
            }
        }

        _goldTexture = new Texture2D(graphicsDevice, width, height);
        _goldTexture.SetData(gold);

        _pixel = new Texture2D(graphicsDevice, 1, 1);
        _pixel.SetData(new[] { Color.White });
    }

    public Func<bool> UseAlternateSprite { get; set; }

    public bool Alternate { get; private set; }

    public bool Active { get; private set; }

    public Func<IEnumerable<Rectangle>> BlockedAreas { get; set; }

    public Rectangle Bounds => BoundsAt(_nx, _ny);

    private Rectangle BoundsAt(float nx, float ny)
    {
        int size = Math.Clamp((int)(Math.Min(_viewportWidth, _viewportHeight) * SizeFraction), MinSize, MaxSize);
        int x = (int)(nx * _viewportWidth) - size / 2;
        int y = (int)(ny * _viewportHeight) - size / 2;
        return new Rectangle(x, y, size, size);
    }

    public bool Hits(Point point)
    {
        if (!Active)
        {
            return false;
        }

        var area = Bounds;
        area.Inflate((int)(area.Width * HitPadding), (int)(area.Height * HitPadding));
        return area.Contains(point);
    }

    public void Update(float deltaSeconds, bool canRun, int viewportWidth, int viewportHeight)
    {
        _viewportWidth = Math.Max(1, viewportWidth);
        _viewportHeight = Math.Max(1, viewportHeight);

        if (!canRun || deltaSeconds <= 0f)
        {
            return;
        }

        _clock += deltaSeconds;

        _checkTimer += deltaSeconds;

        if (_checkTimer >= CheckIntervalSeconds)
        {
            _checkTimer = 0f;
            Roll();
        }

        _hitPulse = Math.Max(0f, _hitPulse - deltaSeconds * 6f);

        if (Active)
        {
            _age += deltaSeconds;

            if (_age >= Lifetime)
            {
                Active = false;
                _workerTouching = false;
            }
        }
    }

    public void Collect()
    {
        Active = false;
        _workerTouching = false;
    }

    public bool RegisterHit()
    {
        if (!Active)
        {
            return false;
        }

        if (!Gold)
        {
            return true;
        }

        _hits++;
        _hitPulse = 1f;
        return _hits >= _requiredHits;
    }

    public bool RegisterWorkerContact(bool touching)
    {
        bool entered = touching && !_workerTouching;
        _workerTouching = touching;

        return entered && RegisterHit();
    }

    public void Draw(SpriteBatch spriteBatch, SpriteFont font)
    {
        if (!Active || Texture == null)
        {
            return;
        }

        float fadeIn = Math.Clamp(_age / FadeInSeconds, 0f, 1f);
        float fadeOut = Math.Clamp((Lifetime - _age) / FadeOutSeconds, 0f, 1f);
        float alpha = fadeIn * fadeOut;

        var bounds = Bounds;
        float pop = 0.85f + 0.15f * fadeIn + _hitPulse * 0.1f;
        float bob = (float)Math.Sin(_clock * 3.0) * bounds.Height * 0.03f;

        int width = (int)(bounds.Width * pop);
        int height = (int)(bounds.Height * pop);
        var dest = new Rectangle(
            bounds.Center.X - width / 2,
            bounds.Center.Y - height / 2 + (int)bob,
            width,
            height);

        int half = Texture.Width / 2;
        Texture2D texture = Texture;
        Rectangle source = new Rectangle(Alternate ? half : 0, 0, half, Texture.Height);
        Color tint = Color.White;

        if (Gold)
        {
            float shine = 0.88f + 0.12f * (float)Math.Sin(_clock * 5.0);

            if (_goldTexture != null)
            {
                texture = _goldTexture;
                source = _goldTexture.Bounds;
                tint = new Color(shine, shine, shine, 1f);
            }
            else
            {
                tint = new Color(255, 215, 90);
            }
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(texture, dest, source, tint.WithAlpha(alpha));

        if (font != null)
        {
            string text = Gold
                ? RemainingHits.ToString()
                : Math.Max(1, (int)Math.Ceiling(LifetimeSeconds - _age)).ToString();
            float scale = dest.Height * (Gold ? 0.34f : 0.42f) / font.LineSpacing;
            var size = font.MeasureString(text);
            var origin = size / 2f;
            var center = new Vector2(dest.Center.X, dest.Center.Y);
            float shadow = Math.Max(1f, dest.Height * 0.03f);

            spriteBatch.DrawString(font, text, center + new Vector2(shadow, shadow), new Color(40, 20, 5).WithAlpha(alpha * 0.8f), 0f, origin, scale, SpriteEffects.None, 0f);
            spriteBatch.DrawString(font, text, center, Color.White.WithAlpha(alpha), 0f, origin, scale, SpriteEffects.None, 0f);
        }

        if (Gold && _pixel != null)
        {
            int barWidth = (int)(dest.Width * 0.9f);
            int barHeight = Math.Max(5, (int)(dest.Height * 0.07f));
            var bar = new Rectangle(dest.Center.X - barWidth / 2, dest.Bottom + barHeight, barWidth, barHeight);
            float fraction = Math.Clamp((Lifetime - _age) / Lifetime, 0f, 1f);

            spriteBatch.Draw(_pixel, bar, new Color(40, 20, 5).WithAlpha(alpha * 0.8f));
            spriteBatch.Draw(
                _pixel,
                new Rectangle(bar.X + 1, bar.Y + 1, (int)((bar.Width - 2) * fraction), Math.Max(1, bar.Height - 2)),
                new Color(255, 200, 40).WithAlpha(alpha));
        }

        spriteBatch.End();
    }

    public static long RollGoldReward(long currentScore)
    {
        double fraction = GoldMinFraction + Rng.NextDouble() * (GoldMaxFraction - GoldMinFraction);
        return RewardFromFraction(currentScore, fraction);
    }

    public static long RollReward(long currentScore)
    {
        double fraction = Rng.NextDouble() < CommonChance
            ? Rng.NextDouble() * CommonMaxFraction
            : CommonMaxFraction + Rng.NextDouble() * (MaxFraction - CommonMaxFraction);

        return RewardFromFraction(currentScore, fraction);
    }

    private static long RewardFromFraction(long currentScore, double fraction)
    {
        if (currentScore <= 0)
        {
            return 0;
        }

        long reward = (long)Math.Floor(currentScore * fraction);
        reward = Math.Max(1, reward);

        return Math.Min(reward, long.MaxValue - currentScore);
    }

    private void Roll()
    {
        if (Active)
        {
            return;
        }

        bool gold = _goldCooldown <= 0 && Rng.Next(1, GoldNumberSides + 1) == GoldNumber;

        if (!gold && Rng.NextDouble() >= SpawnChance)
        {
            return;
        }

        if (!TrySpawn(gold))
        {
            return;
        }

        if (gold)
        {
            _goldStreak++;

            if (_goldStreak >= MaxGoldStreak)
            {
                _goldStreak = 0;
                _goldCooldown = Rng.Next(GoldCooldownMinBoxes, GoldCooldownMaxBoxes + 1);
            }
        }
        else
        {
            _goldStreak = 0;

            if (_goldCooldown > 0)
            {
                _goldCooldown--;
            }
        }
    }

    private bool TrySpawn(bool gold)
    {
        var blocked = new List<Rectangle>();

        if (BlockedAreas != null)
        {
            blocked.AddRange(BlockedAreas());
        }

        for (int attempt = 0; attempt < 40; attempt++)
        {
            float nx = 0.12f + (float)Rng.NextDouble() * 0.76f;
            float ny = 0.22f + (float)Rng.NextDouble() * 0.60f;

            var area = BoundsAt(nx, ny);
            area.Inflate(area.Width / 4, area.Height / 4);

            if (blocked.Exists(b => !b.IsEmpty && b.Intersects(area)))
            {
                continue;
            }

            _nx = nx;
            _ny = ny;
            _age = 0f;
            Gold = gold;
            Alternate = !gold && (UseAlternateSprite?.Invoke() ?? false);
            _hits = 0;
            _requiredHits = gold ? Rng.Next(GoldMinHits, GoldMaxHits + 1) : 0;
            _hitPulse = 0f;
            _workerTouching = false;
            Active = true;
            return true;
        }

        return false;
    }
}

public sealed class MiniEventBonusEffect
{
    public static readonly string[] HatNames =
    {
        "Gorro de Papai Noel",
        "Gorro de Duende",
        "Gorro com Laço",
    };

    private const float HatSeconds = 2.4f;
    private const float TextSeconds = 2.2f;
    private const int MaxPopups = 12;

    private struct Popup
    {
        public Vector2 Position;
        public float Age;
        public int Hat;
        public string Text;
    }

    private readonly List<Popup> _popups = new();

    public Texture2D Texture { get; set; }

    public void ShowHat(Vector2 position, int hat)
    {
        if (hat < 0 || hat >= HatNames.Length)
        {
            return;
        }

        Add(new Popup { Position = position, Hat = hat, Text = HatNames[hat] });
    }

    public void ShowText(Vector2 position, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        Add(new Popup { Position = position, Hat = -1, Text = text });
    }

    private void Add(Popup popup)
    {
        if (_popups.Count >= MaxPopups)
        {
            _popups.RemoveAt(0);
        }

        _popups.Add(popup);
    }

    public void Update(float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
        {
            return;
        }

        for (int i = _popups.Count - 1; i >= 0; i--)
        {
            var popup = _popups[i];
            popup.Age += deltaSeconds;

            if (popup.Age >= (popup.Hat >= 0 ? HatSeconds : TextSeconds))
            {
                _popups.RemoveAt(i);
            }
            else
            {
                _popups[i] = popup;
            }
        }
    }

    public void Draw(SpriteBatch spriteBatch, SpriteFont font, int viewportWidth, int viewportHeight)
    {
        if (_popups.Count == 0)
        {
            return;
        }

        float minSide = Math.Min(viewportWidth, viewportHeight);
        float hatSize = Math.Clamp(minSide * 0.14f, 72f, 140f);
        float textHeight = Math.Clamp(minSide * 0.034f, 18f, 30f);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);

        foreach (var popup in _popups)
        {
            bool isHat = popup.Hat >= 0 && Texture != null;
            float duration = isHat ? HatSeconds : TextSeconds;
            float t = Math.Clamp(popup.Age / duration, 0f, 1f);
            float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            float rise = (1f - (1f - t) * (1f - t)) * minSide * 0.05f;

            if (isHat)
            {
                float open = Math.Min(1f, t / 0.12f);
                float back = open - 1f;
                float pop = 1f + 2.70158f * back * back * back + 1.70158f * back * back;
                float size = hatSize * pop;

                float cx = Math.Clamp(popup.Position.X, hatSize, viewportWidth - hatSize);
                float cy = Math.Clamp(popup.Position.Y - hatSize * 0.7f - rise, hatSize * 0.6f, viewportHeight - hatSize);

                int cell = Texture.Width / 3;
                var source = new Rectangle(popup.Hat * cell, 0, cell, Texture.Height);
                var origin = new Vector2(source.Width / 2f, source.Height / 2f);
                float scale = size / source.Height;

                spriteBatch.Draw(Texture, new Vector2(cx, cy), source, Color.White.WithAlpha(alpha), 0f, origin, scale, SpriteEffects.None, 0f);

                DrawLabel(spriteBatch, font, popup.Text, new Vector2(cx, cy + hatSize * 0.5f), textHeight, alpha, new Color(255, 230, 120));
            }
            else
            {
                float cx = Math.Clamp(popup.Position.X, 40f, viewportWidth - 40f);
                float cy = Math.Clamp(popup.Position.Y + hatSize * 0.55f - rise, textHeight, viewportHeight - textHeight);
                DrawLabel(spriteBatch, font, popup.Text, new Vector2(cx, cy), textHeight, alpha, Color.White);
            }
        }

        spriteBatch.End();
    }

    private static void DrawLabel(SpriteBatch spriteBatch, SpriteFont font, string text, Vector2 center, float height, float alpha, Color color)
    {
        if (font == null || string.IsNullOrEmpty(text))
        {
            return;
        }

        float scale = height / font.LineSpacing;
        var size = font.MeasureString(text);
        var origin = size / 2f;
        float shadow = Math.Max(1f, height * 0.08f);

        spriteBatch.DrawString(font, text, center + new Vector2(shadow, shadow), new Color(40, 20, 5).WithAlpha(alpha * 0.85f), 0f, origin, scale, SpriteEffects.None, 0f);
        spriteBatch.DrawString(font, text, center, color.WithAlpha(alpha), 0f, origin, scale, SpriteEffects.None, 0f);
    }
}