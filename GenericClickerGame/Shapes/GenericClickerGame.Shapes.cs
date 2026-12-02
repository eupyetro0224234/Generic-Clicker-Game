using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GenericClickerGame.Shapes;

/// <summary>Atalhos pra mexer em Color sem precisar recriar tudo na mão.</summary>
public static class ColorExtensions
{
    /// <summary>Retorna a mesma cor com outro alpha (0f = invisível, 1f = opaco). Não mexe em R/G/B.</summary>
    public static Color WithAlpha(this Color color, float alpha)
    {
        alpha = MathHelper.Clamp(alpha, 0f, 1f);
        return new Color(color.R, color.G, color.B, (byte)(alpha * 255f));
    }
}


/// <summary>
/// Sistema centralizado de desenho de formas geométricas. Usado pelo jogo
/// (upgrades, botões, UI) e pelos mods (debug, editores) para manter
/// consistência visual e reutilizar código de rendering.
/// </summary>
public static class ShapeRenderer
{
    private static Texture2D _pixel;

    /// <summary>
    /// Garante que o pixel texture de 1x1 exista. Essencial para desenhar
    /// linhas, retângulos e formas primitivas.
    /// </summary>
    internal static void EnsurePixel(GraphicsDevice device)
    {
        if (_pixel != null && !_pixel.IsDisposed && ReferenceEquals(_pixel.GraphicsDevice, device))
        {
            return;
        }

        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
    }

    /// <summary>
    /// Descarta o pixel em cache para que seja recriado no próximo desenho
    /// (necessário quando o contexto gráfico é perdido ou recriado).
    /// </summary>
    internal static void Invalidate()
    {
        _pixel = null;
    }

    // =========== LINHAS ===========
    /// <summary>Desenha uma linha entre dois pontos.</summary>
    public static void DrawLine(
        SpriteBatch spriteBatch,
        Vector2 start,
        Vector2 end,
        Color color,
        int thickness = 1)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        Vector2 edge = end - start;
        float angle = (float)Math.Atan2(edge.Y, edge.X);
        float length = edge.Length();

        spriteBatch.Draw(
            _pixel,
            start,
            null,
            color,
            angle,
            Vector2.Zero,
            new Vector2(length, thickness),
            SpriteEffects.None,
            0f);
    }

    /// <summary>Desenha uma linha tracejada entre dois pontos.</summary>
    public static void DrawDashedLine(
        SpriteBatch spriteBatch,
        Vector2 start,
        Vector2 end,
        Color color,
        int thickness = 1,
        int dashLength = 8,
        int gapLength = 4)
    {
        Vector2 direction = (end - start);
        float distance = direction.Length();
        if (distance <= 0) return;

        direction.Normalize();
        Vector2 current = start;
        int segmentCount = (int)(distance / (dashLength + gapLength));

        for (int i = 0; i <= segmentCount; i++)
        {
            Vector2 segmentEnd = current + direction * dashLength;
            if (Vector2.Distance(segmentEnd, end) > Vector2.Distance(current, end))
            {
                segmentEnd = end;
            }

            DrawLine(spriteBatch, current, segmentEnd, color, thickness);
            current = segmentEnd + direction * gapLength;

            if (Vector2.Distance(current, end) < 1f)
                break;
        }
    }

    // =========== RETÂNGULOS ===========
    /// <summary>Desenha um retângulo preenchido.</summary>
    public static void DrawFilledRectangle(
        SpriteBatch spriteBatch,
        Rectangle rect,
        Color color)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);
        spriteBatch.Draw(_pixel, rect, color);
    }

    /// <summary>Desenha um retângulo preenchido (com Vector2 e tamanho).</summary>
    public static void DrawFilledRectangle(
        SpriteBatch spriteBatch,
        Vector2 position,
        int width,
        int height,
        Color color)
    {
        DrawFilledRectangle(spriteBatch, new Rectangle((int)position.X, (int)position.Y, width, height), color);
    }

    /// <summary>Desenha a borda de um retângulo (vazio).</summary>
    public static void DrawRectangleBorder(
        SpriteBatch spriteBatch,
        Rectangle rect,
        Color color,
        int thickness = 1)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        // Top
        spriteBatch.Draw(_pixel, new Rectangle(rect.X, rect.Y, rect.Width, thickness), color);
        // Bottom
        spriteBatch.Draw(_pixel, new Rectangle(rect.X, rect.Y + rect.Height - thickness, rect.Width, thickness), color);
        // Left
        spriteBatch.Draw(_pixel, new Rectangle(rect.X, rect.Y, thickness, rect.Height), color);
        // Right
        spriteBatch.Draw(_pixel, new Rectangle(rect.X + rect.Width - thickness, rect.Y, thickness, rect.Height), color);
    }

    /// <summary>Desenha a borda de um retângulo (vazio, com Vector2).</summary>
    public static void DrawRectangleBorder(
        SpriteBatch spriteBatch,
        Vector2 position,
        int width,
        int height,
        Color color,
        int thickness = 1)
    {
        DrawRectangleBorder(spriteBatch, new Rectangle((int)position.X, (int)position.Y, width, height), color, thickness);
    }

    // =========== CÍRCULOS E PONTOS ===========
    /// <summary>Desenha um ponto/círculo (quadrado escalado).</summary>
    public static void DrawDot(
        SpriteBatch spriteBatch,
        Vector2 center,
        Color color,
        int size = 8)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        var rect = new Rectangle(
            (int)(center.X - size / 2f),
            (int)(center.Y - size / 2f),
            size,
            size);

        spriteBatch.Draw(_pixel, rect, color);
    }

    /// <summary>
    /// Desenha um círculo preenchido usando aproximação com quads.
    /// Mais eficiente para circlezinhos que ícones.
    /// </summary>
    public static void DrawCircle(
        SpriteBatch spriteBatch,
        Vector2 center,
        float radius,
        Color color,
        int segments = 32)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        float angle = 0f;
        float angleStep = MathHelper.TwoPi / segments;

        for (int i = 0; i < segments; i++)
        {
            float x1 = center.X + radius * (float)Math.Cos(angle);
            float y1 = center.Y + radius * (float)Math.Sin(angle);

            float nextAngle = angle + angleStep;
            float x2 = center.X + radius * (float)Math.Cos(nextAngle);
            float y2 = center.Y + radius * (float)Math.Sin(nextAngle);

            DrawLine(spriteBatch, new Vector2(x1, y1), new Vector2(x2, y2), color, 1);
        }
    }

    /// <summary>Desenha a borda de um círculo (anel).</summary>
    public static void DrawCircleBorder(
        SpriteBatch spriteBatch,
        Vector2 center,
        float radius,
        Color color,
        int thickness = 1,
        int segments = 32)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        float angle = 0f;
        float angleStep = MathHelper.TwoPi / segments;

        for (int i = 0; i < segments; i++)
        {
            float x1 = center.X + radius * (float)Math.Cos(angle);
            float y1 = center.Y + radius * (float)Math.Sin(angle);

            float nextAngle = angle + angleStep;
            float x2 = center.X + radius * (float)Math.Cos(nextAngle);
            float y2 = center.Y + radius * (float)Math.Sin(nextAngle);

            DrawLine(spriteBatch, new Vector2(x1, y1), new Vector2(x2, y2), color, thickness);
        }
    }

    // =========== POLÍGONOS ===========
    /// <summary>Desenha um polígono (lista de pontos conectados).</summary>
    public static void DrawPolygon(
        SpriteBatch spriteBatch,
        Vector2[] points,
        Color color,
        int thickness = 1)
    {
        if (points == null || points.Length < 2)
            return;

        for (int i = 0; i < points.Length; i++)
        {
            int nextIndex = (i + 1) % points.Length;
            DrawLine(spriteBatch, points[i], points[nextIndex], color, thickness);
        }
    }

    /// <summary>Desenha um polígono com lista genérica de pontos.</summary>
    public static void DrawPolygon(
        SpriteBatch spriteBatch,
        List<Vector2> points,
        Color color,
        int thickness = 1)
    {
        if (points == null || points.Count < 2)
            return;

        for (int i = 0; i < points.Count; i++)
        {
            int nextIndex = (i + 1) % points.Count;
            DrawLine(spriteBatch, points[i], points[nextIndex], color, thickness);
        }
    }

    /// <summary>
    /// Desenha um círculo PREENCHIDO, linha por linha (scanline). Poucos
    /// draws (2x o raio), então dá pra usar até em formas grandes sem medo.
    /// Aceita qualquer Color, incluindo alpha customizado via WithAlpha.
    /// </summary>
    public static void DrawFilledCircle(
        SpriteBatch spriteBatch,
        Vector2 center,
        float radius,
        Color color)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        int r = (int)MathF.Ceiling(radius);

        for (int y = -r; y <= r; y++)
        {
            float halfWidth = MathF.Sqrt(Math.Max(0f, radius * radius - y * y));
            if (halfWidth <= 0f) continue;

            var rowRect = new Rectangle(
                (int)(center.X - halfWidth),
                (int)(center.Y + y),
                (int)(halfWidth * 2f),
                1);

            spriteBatch.Draw(_pixel, rowRect, color);
        }
    }

    /// <summary>
    /// Desenha um polígono PREENCHIDO (convexo ou côncavo) via scanline:
    /// pra cada linha horizontal, acha onde ela cruza as arestas e pinta
    /// entre os cruzamentos. Aceita qualquer Color, incluindo alpha
    /// customizado via WithAlpha.
    /// </summary>
    public static void DrawFilledPolygon(
        SpriteBatch spriteBatch,
        Vector2[] points,
        Color color)
    {
        if (points == null || points.Length < 3) return;

        EnsurePixel(spriteBatch.GraphicsDevice);

        float minY = points[0].Y, maxY = points[0].Y;
        foreach (var p in points)
        {
            if (p.Y < minY) minY = p.Y;
            if (p.Y > maxY) maxY = p.Y;
        }

        var crossings = new List<float>();

        for (int y = (int)MathF.Floor(minY); y <= (int)MathF.Ceiling(maxY); y++)
        {
            float scanY = y + 0.5f;
            crossings.Clear();

            for (int i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];

                if (a.Y == b.Y) continue;
                if (scanY < Math.Min(a.Y, b.Y) || scanY >= Math.Max(a.Y, b.Y)) continue;

                float t = (scanY - a.Y) / (b.Y - a.Y);
                crossings.Add(a.X + t * (b.X - a.X));
            }

            crossings.Sort();

            for (int i = 0; i + 1 < crossings.Count; i += 2)
            {
                int startX = (int)MathF.Round(crossings[i]);
                int endX = (int)MathF.Round(crossings[i + 1]);
                if (endX <= startX) continue;

                spriteBatch.Draw(_pixel, new Rectangle(startX, y, endX - startX, 1), color);
            }
        }
    }

    /// <summary>
    /// Desenha um retângulo PREENCHIDO com cantos arredondados (via
    /// "degraus" seguindo a equação do círculo — sem precisar de mesh ou
    /// textura pré-gerada). Aceita qualquer Color, incluindo alpha
    /// customizado via WithAlpha.
    /// </summary>
    public static void DrawRoundedRectangle(
        SpriteBatch spriteBatch,
        Rectangle rect,
        Color color,
        int radius)
    {
        EnsurePixel(spriteBatch.GraphicsDevice);

        radius = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));

        // Corpo central: largura total, sem as `radius` linhas de topo/base.
        var middle = new Rectangle(rect.X, rect.Y + radius, rect.Width, rect.Height - 2 * radius);
        spriteBatch.Draw(_pixel, middle, color);

        for (int row = 0; row < radius; row++)
        {
            float dy = radius - row - 0.5f;
            float dx = MathF.Sqrt(Math.Max(0f, radius * radius - dy * dy));
            int inset = (int)MathF.Round(radius - dx);
            int width = Math.Max(0, rect.Width - 2 * inset);

            spriteBatch.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + row, width, 1), color);
            spriteBatch.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + rect.Height - 1 - row, width, 1), color);
        }
    }

    // =========== FORMAS ESPECIAIS ===========
    /// <summary>
    /// Desenha uma cruz centrada (símbolo + ).
    /// Útil para marcar posições especiais, pontos de interseção, etc.
    /// </summary>
    public static void DrawCross(
        SpriteBatch spriteBatch,
        Vector2 center,
        float size,
        Color color,
        int thickness = 1)
    {
        float half = size / 2f;
        DrawLine(spriteBatch, center - new Vector2(half, 0), center + new Vector2(half, 0), color, thickness);
        DrawLine(spriteBatch, center - new Vector2(0, half), center + new Vector2(0, half), color, thickness);
    }

    /// <summary>
    /// Desenha um "X" centrado (símbolo x).
    /// Útil para marcar posições inválidas, pontos remolados, etc.
    /// </summary>
    public static void DrawX(
        SpriteBatch spriteBatch,
        Vector2 center,
        float size,
        Color color,
        int thickness = 1)
    {
        float half = size / 2f;
        DrawLine(spriteBatch, center - new Vector2(half, half), center + new Vector2(half, half), color, thickness);
        DrawLine(spriteBatch, center - new Vector2(half, -half), center + new Vector2(half, -half), color, thickness);
    }

    /// <summary>Desenha uma seta simples de um ponto a outro.</summary>
    public static void DrawArrow(
        SpriteBatch spriteBatch,
        Vector2 start,
        Vector2 end,
        Color color,
        int thickness = 1,
        float arrowHeadSize = 10f)
    {
        // Linha principal
        DrawLine(spriteBatch, start, end, color, thickness);

        // Cabeça da seta
        Vector2 direction = end - start;
        if (direction.Length() > 0)
        {
            direction.Normalize();
            Vector2 perpendicular = new Vector2(-direction.Y, direction.X);

            Vector2 arrowTip = end;
            Vector2 arrowLeft = end - direction * arrowHeadSize + perpendicular * (arrowHeadSize / 2);
            Vector2 arrowRight = end - direction * arrowHeadSize - perpendicular * (arrowHeadSize / 2);

            DrawLine(spriteBatch, arrowTip, arrowLeft, color, thickness);
            DrawLine(spriteBatch, arrowTip, arrowRight, color, thickness);
        }
    }
}