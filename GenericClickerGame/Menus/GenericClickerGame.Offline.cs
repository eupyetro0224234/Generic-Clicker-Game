using System;
using System.Globalization;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GenericClickerGame.Shapes;
using SaveStore = GenericClickerGame.Data.Save;

namespace GenericClickerGame.Menus;

/// <summary>
/// Upgrade "Ganhos Offline".
/// Depois de comprado, mostra um painel verde um pouco acima dos pontos com o tempo offline acumulado.
/// Cada clique no botão principal (com qualquer botão/toque ativo) soma +1 minuto a esse tempo.
/// Ao abrir o jogo de novo, os pontos do tempo fora (limitado ao tempo acumulado) são entregues
/// e um aviso aparece por alguns segundos.
/// </summary>
public sealed class Offline
{
    private const string SectionName = "offline";

    /// <summary>Minutos de ganhos offline que o jogador começa tendo ao comprar o upgrade.</summary>
    private const long InitialSeconds = 0;

    /// <summary>Quanto cada clique no botão principal soma.</summary>
    private const long SecondsPerClick = 60;

    /// <summary>Quanto cada "clique" de trabalhador soma (upgrade Tempo Aprimorado).</summary>
    public const long SecondsPerWorkerClick = 30;

    private const float BaseTextScale = 0.34f;

    // Verde, pra não parecer o aviso de atualização (azul) nem o de conquista (rosa).
    private static readonly Color Fill = new(208, 240, 214);
    private static readonly Color Border = new(76, 160, 104);
    private static readonly Color TextColor = new(24, 64, 38);

    private sealed class OfflineData
    {
        // "Minutes" é do formato antigo (só leitura, pra não perder o que já foi acumulado).
        public int Minutes { get; set; }
        public long Seconds { get; set; } = -1;
        public long LastSeenUtcTicks { get; set; }
    }

    private bool _loaded;
    private long _seconds = InitialSeconds;
    private long _lastSeenUtcTicks;

    private float _s = 1f;
    private float _textScale;
    private int _padX;
    private int _padY;

    public long Seconds => _seconds;

    /// <summary>Total (em segundos) que o jogo rende offline no máximo.</summary>
    public double MaxSeconds => _seconds;

    // ---------------------------------------------------------------- tempo

    /// <summary>Soma o tempo de um clique no botão principal (não grava em disco a cada clique).</summary>
    public void AddClick()
    {
        if (_seconds <= long.MaxValue / 2)
        {
            _seconds += SecondsPerClick;
        }
    }

    /// <summary>Soma segundos ao tempo offline (não grava em disco a cada chamada).</summary>
    public void AddSeconds(long seconds)
    {
        if (seconds > 0 && _seconds <= long.MaxValue / 2)
        {
            _seconds += seconds;
        }
    }

    // ---------------------------------------------------------------- persistência

    public void Load()
    {
        _loaded = true;

        try
        {
            string json = SaveStore.LoadSection(SectionName);

            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            var data = JsonSerializer.Deserialize<OfflineData>(json);

            if (data == null)
            {
                return;
            }

            _seconds = data.Seconds >= 0 ? data.Seconds : Math.Max(0, data.Minutes) * 60L;
            _lastSeenUtcTicks = data.LastSeenUtcTicks;
        }
        catch
        {
        }
    }

    /// <summary>Salva os minutos e marca "agora" como a última vez que o jogo foi visto aberto.</summary>
    public void Save()
    {
        if (!_loaded)
        {
            return;
        }

        try
        {
            _lastSeenUtcTicks = DateTime.UtcNow.Ticks;

            SaveStore.SaveSection(SectionName, JsonSerializer.Serialize(new OfflineData
            {
                Seconds = _seconds,
                LastSeenUtcTicks = _lastSeenUtcTicks
            }));
        }
        catch
        {
        }
    }

    public void ResetMinutes()
    {
        _seconds = InitialSeconds;
        Save();
    }

    // ---------------------------------------------------------------- ganhos

    /// <summary>
    /// Calcula os pontos ganhos desde a última vez que o jogo foi visto aberto.
    /// Só conta até o limite de minutos acumulado. Chame uma vez ao abrir o jogo.
    /// </summary>
    public long ConsumeEarnings(double pointsPerSecond, out double countedSeconds)
    {
        countedSeconds = 0;

        long last = _lastSeenUtcTicks;
        _lastSeenUtcTicks = 0;

        if (last <= 0 || pointsPerSecond <= 0 || _seconds <= 0)
        {
            return 0;
        }

        long nowTicks = DateTime.UtcNow.Ticks;

        if (nowTicks <= last)
        {
            return 0;
        }

        double away = TimeSpan.FromTicks(nowTicks - last).TotalSeconds;
        countedSeconds = Math.Min(away, MaxSeconds);

        double gained = Math.Floor(pointsPerSecond * countedSeconds);

        if (!double.IsFinite(gained) || gained <= 0)
        {
            countedSeconds = 0;
            return 0;
        }

        // O tempo usado é descontado: se acabar, os próximos ganhos só rendem o que sobrou.
        _seconds = Math.Max(0, _seconds - (long)Math.Ceiling(countedSeconds));

        return gained >= long.MaxValue ? long.MaxValue : (long)gained;
    }

    /// <summary>Texto do aviso de ganhos (mostrado como popup de conquista).</summary>
    public static string FormatEarnings(long points, double seconds)
    {
        return $"+{FormatNumber(points)} pontos ({FormatTime((long)Math.Round(seconds))} fora)";
    }

    // ---------------------------------------------------------------- desenho

    /// <summary>
    /// Desenha o painel centralizado em <paramref name="scoreAnchor"/>.X, logo acima do Y dos pontos.
    /// </summary>
    public void Draw(SpriteBatch sb, SpriteFont font, int width, int height, Point scoreAnchor, bool enabled, float fade)
    {
        if (!enabled || font == null || fade <= 0f)
        {
            return;
        }

        float alpha = Math.Clamp(fade, 0f, 1f);

        _s = Math.Clamp(Math.Min(width, height) / 866f * (OperatingSystem.IsAndroid() ? 1.6f : 1f), 0.6f, 2.2f);
        _padX = Math.Max(10, (int)(18f * _s));
        _padY = Math.Max(5, (int)(8f * _s));
        _textScale = BaseTextScale * _s;

        int gap = Math.Max(6, (int)(10f * _s));
        int minTop = (int)Math.Max(Math.Max(8f * _s, 4f), SafeArea.Top);

        string label = FormatTime(_seconds);
        Rectangle rect = MakePill(font, label, width, scoreAnchor.X, scoreAnchor.Y - gap, minTop, out float scale);

        DrawPill(sb, font, rect, label, scale, alpha);
    }

    /// <summary>Calcula o retângulo de uma pílula centralizada em centerX com a base em bottomY.</summary>
    private Rectangle MakePill(SpriteFont font, string text, int viewWidth, int centerX, int bottomY, int minTop, out float scale)
    {
        scale = _textScale;
        Vector2 size = font.MeasureString(text) * scale;

        int sideMargin = Math.Max(8, (int)(16f * _s));
        float maxW = Math.Max(40f, viewWidth - 2 * sideMargin - 2 * _padX);

        if (size.X > maxW)
        {
            scale *= maxW / size.X;
            size = font.MeasureString(text) * scale;
        }

        int w = (int)MathF.Ceiling(size.X) + 2 * _padX;
        int h = (int)MathF.Ceiling(size.Y) + 2 * _padY;

        int x = Math.Clamp(centerX - w / 2, sideMargin, Math.Max(sideMargin, viewWidth - sideMargin - w));
        int y = Math.Max(minTop, bottomY - h);

        return new Rectangle(x, y, w, h);
    }

    private void DrawPill(SpriteBatch sb, SpriteFont font, Rectangle rect, string text, float scale, float alpha)
    {
        if (alpha <= 0f)
        {
            return;
        }

        int radius = rect.Height / 2;
        int border = Math.Max(2, (int)MathF.Round(2f * _s));

        ShapeRenderer.DrawRoundedRectangle(sb, rect, Border.WithAlpha(alpha), radius);

        var inner = new Rectangle(
            rect.X + border,
            rect.Y + border,
            Math.Max(0, rect.Width - border * 2),
            Math.Max(0, rect.Height - border * 2));

        ShapeRenderer.DrawRoundedRectangle(sb, inner, Fill.WithAlpha(alpha), Math.Max(0, radius - border));

        sb.DrawString(font, text, new Vector2(rect.X + _padX, rect.Y + _padY), TextColor.WithAlpha(alpha), 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    // ---------------------------------------------------------------- formatação

    private static string FormatNumber(long value)
    {
        return value.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');
    }

    /// <summary>59s, 1m, 1m 5s, 2h, 2h 30m, 2d, 2d 3h...</summary>
    private static string FormatTime(long total)
    {
        total = Math.Max(0, total);

        if (total < 60)
        {
            return $"{total}s";
        }

        if (total < 3600)
        {
            long m = total / 60;
            long s = total % 60;
            return s == 0 ? $"{m}m" : $"{m}m {s}s";
        }

        if (total < 86400)
        {
            long h = total / 3600;
            long m = total % 3600 / 60;
            return m == 0 ? $"{h}h" : $"{h}h {m}m";
        }

        long d = total / 86400;
        long hours = total % 86400 / 3600;
        return hours == 0 ? $"{d}d" : $"{d}d {hours}h";
    }
}
