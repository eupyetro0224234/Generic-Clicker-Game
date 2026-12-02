using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GenericClickerGame;

public class Streak
{
    private const float CheckIntervalSeconds = 60f;
    private const float IconHeightFraction = 0.065f;
    private static readonly int MinIconHeight = OperatingSystem.IsAndroid() ? 44 : 24;
    private static readonly int MaxIconHeight = OperatingSystem.IsAndroid() ? 96 : 52;
    private const float TextScaleFactor = 0.55f;
    private const float MaxTextHeightFraction = 0.75f;

    private sealed class SaveFile
    {
        public int CurrentStreak { get; set; }
        public int MaxStreak { get; set; }
        public string LastPlayDate { get; set; }
    }

    private const string SectionName = "streak";
    private readonly string _savePath;
    private readonly SaveFile _data = new();
    private float _timer;

    public Texture2D Texture { get; set; }
    public int Current => _data.CurrentStreak;
    public int Max => _data.MaxStreak;

    public Streak()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string folder = Path.Combine(appData, "genericclickergame");
        Directory.CreateDirectory(folder);
        _savePath = Path.Combine(folder, "streak.json");

        bool loaded = Load();

        if (!loaded)
        {
            ImportFromStatistics(Path.Combine(folder, "statistics.json"));
        }

        Refresh();
        Save();
    }

    public void Update(float deltaSeconds)
    {
        _timer += deltaSeconds;

        if (_timer < CheckIntervalSeconds)
        {
            return;
        }

        _timer = 0f;

        if (Refresh())
        {
            Save();
        }
    }

    public void Draw(SpriteBatch spriteBatch, SpriteFont font, int viewportWidth, int viewportHeight, float textScale)
    {
        if (Texture == null || font == null)
        {
            return;
        }

        int iconHeight = Math.Clamp((int)(Math.Min(viewportWidth, viewportHeight) * IconHeightFraction), MinIconHeight, MaxIconHeight);
        int iconWidth = Math.Max(1, (int)Math.Round(iconHeight * (Texture.Width / (float)Texture.Height)));
        int margin = Math.Max(24, (int)Math.Round(iconHeight * 0.6f));

        string text = Current.ToString(CultureInfo.InvariantCulture);
        float scale = Math.Min(textScale * TextScaleFactor, iconHeight * MaxTextHeightFraction / font.LineSpacing);
        Vector2 textSize = font.MeasureString(text) * scale;
        int gap = Math.Max(4, iconHeight / 8);

        int totalWidth = iconWidth + gap + (int)Math.Ceiling(textSize.X);
        int x = viewportWidth - Math.Max(margin, SafeArea.Right) - totalWidth;
        int y = viewportHeight - Math.Max(margin, SafeArea.Bottom) - iconHeight;
        var textPosition = new Vector2(x + iconWidth + gap, y + (iconHeight - textSize.Y) / 2f);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied, samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(Texture, new Rectangle(x, y, iconWidth, iconHeight), Color.White);
        spriteBatch.DrawString(font, text, textPosition, Color.Black, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        spriteBatch.End();
    }

    private bool Load()
    {
        try
        {
            string json = GenericClickerGame.Data.Save.LoadSection(SectionName, _savePath);

            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            var loaded = JsonSerializer.Deserialize<SaveFile>(json);

            if (loaded == null)
            {
                return false;
            }

            _data.CurrentStreak = Math.Max(0, loaded.CurrentStreak);
            _data.MaxStreak = Math.Max(0, loaded.MaxStreak);
            _data.LastPlayDate = loaded.LastPlayDate;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void ImportFromStatistics(string statisticsPath)
    {
        try
        {
            string legacyJson = GenericClickerGame.Data.Save.LoadSection("statistics", statisticsPath);

            if (string.IsNullOrWhiteSpace(legacyJson))
            {
                return;
            }

            var legacy = JsonSerializer.Deserialize<SaveFile>(legacyJson);

            if (legacy == null)
            {
                return;
            }

            _data.CurrentStreak = Math.Max(0, legacy.CurrentStreak);
            _data.MaxStreak = Math.Max(0, legacy.MaxStreak);
            _data.LastPlayDate = legacy.LastPlayDate;
        }
        catch
        {
        }
    }

    private void Save()
    {
        try
        {
            GenericClickerGame.Data.Save.SaveSection(SectionName, JsonSerializer.Serialize(_data));
        }
        catch
        {
        }
    }

    private static DateTime NowBrasilia()
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
            return TimeZoneInfo.ConvertTime(DateTime.UtcNow, tz);
        }
        catch
        {
            return DateTime.Now;
        }
    }

    private bool Refresh()
    {
        DateTime today = NowBrasilia().Date;
        string todayText = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (_data.LastPlayDate == todayText)
        {
            return false;
        }

        bool consecutive = DateTime.TryParseExact(
                _data.LastPlayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime last)
            && last.Date == today.AddDays(-1);

        _data.CurrentStreak = consecutive ? _data.CurrentStreak + 1 : 1;
        _data.MaxStreak = Math.Max(_data.MaxStreak, _data.CurrentStreak);
        _data.LastPlayDate = todayText;
        return true;
    }
}