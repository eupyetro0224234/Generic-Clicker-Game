using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GenericClickerGame.Shapes;

namespace GenericClickerGame;

/// <summary>
/// Efeito do evento de Ano Novo, usando a sprite sheet "Events/NewYear" (1024x512):
/// - metade esquerda: foguete, que substitui o cursor do mouse enquanto o evento esta ativo;
/// - metade direita: explosao de fogos, que aparece a cada clique no botao.
/// </summary>
public sealed class NewYearEffect
{
    private const int MaxExplosions = 24;
    private const float ExplosionSeconds = 0.75f;
    private const byte OpaqueAlpha = 16;

    // Onde fica o brilho central da explosao dentro da metade direita da sprite (0..1).
    private static readonly Vector2 BurstCenter = new(0.52f, 0.55f);

    private struct Explosion
    {
        public Vector2 Position;
        public float Age;
        public float Rotation;
    }

    private static readonly Random Rng = new Random();

    private readonly List<Explosion> _explosions = new();
    private Texture2D _texture;

    // Area do foguete dentro da sprite (sem as margens transparentes) e o ponto da "ponta",
    // que e onde o clique realmente acontece.
    private Rectangle _cursorSource;
    private Vector2 _cursorHotspot;

    /// <summary>Sprite sheet "Events/NewYear": foguete na metade esquerda, explosao na direita.</summary>
    public Texture2D Texture
    {
        get => _texture;
        set
        {
            _texture = value;
            AnalyzeCursor();
        }
    }

    /// <summary>True enquanto o evento de Ano Novo esta em andamento.</summary>
    public bool Active { get; set; }

    public void Update(float deltaSeconds)
    {
        if (deltaSeconds <= 0f || _explosions.Count == 0)
        {
            return;
        }

        for (int i = _explosions.Count - 1; i >= 0; i--)
        {
            var explosion = _explosions[i];
            explosion.Age += deltaSeconds;

            if (explosion.Age >= ExplosionSeconds)
            {
                _explosions.RemoveAt(i);
            }
            else
            {
                _explosions[i] = explosion;
            }
        }
    }

    /// <summary>Solta uma explosao de fogos na posicao do clique (so com o evento ativo).</summary>
    public void Spawn(Vector2 position)
    {
        if (!Active || _texture == null)
        {
            return;
        }

        if (_explosions.Count >= MaxExplosions)
        {
            _explosions.RemoveAt(0);
        }

        _explosions.Add(new Explosion
        {
            Position = position,
            Age = 0f,
            Rotation = ((float)Rng.NextDouble() - 0.5f) * 0.7f,
        });
    }

    public void DrawExplosions(SpriteBatch spriteBatch, int viewportWidth, int viewportHeight)
    {
        if (_texture == null || _explosions.Count == 0)
        {
            return;
        }

        int half = _texture.Width / 2;
        var source = new Rectangle(half, 0, _texture.Width - half, _texture.Height);
        var origin = new Vector2(source.Width * BurstCenter.X, source.Height * BurstCenter.Y);
        float baseSize = Math.Clamp(Math.Min(viewportWidth, viewportHeight) * 0.16f, 80f, 190f);

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);

        foreach (var explosion in _explosions)
        {
            float t = Math.Clamp(explosion.Age / ExplosionSeconds, 0f, 1f);

            // Abre rapido no comeco (ease-out) e continua crescendo devagar enquanto some.
            float open = Math.Min(1f, t / 0.35f);
            float grow = 1f - (1f - open) * (1f - open) * (1f - open);
            float scale = (0.2f + 0.8f * grow + 0.12f * t) * baseSize / source.Height;

            float alpha = t < 0.3f ? 1f : 1f - (t - 0.3f) / 0.7f;
            alpha = Math.Clamp(alpha, 0f, 1f);

            spriteBatch.Draw(
                _texture,
                explosion.Position,
                source,
                Color.White.WithAlpha(alpha),
                explosion.Rotation,
                origin,
                scale,
                SpriteEffects.None,
                0f);
        }

        spriteBatch.End();
    }

    /// <summary>Altura em pixels do foguete desenhado (0 se o cursor customizado nao esta ativo).</summary>
    public int CursorDrawHeight(int viewportWidth, int viewportHeight)
    {
        if (!Active || _texture == null || _cursorSource.IsEmpty)
        {
            return 0;
        }

        float target = Math.Clamp(Math.Min(viewportWidth, viewportHeight) * 0.07f, 44f, 80f);
        float scale = target / Math.Max(_cursorSource.Width, _cursorSource.Height);

        return (int)MathF.Ceiling((_cursorSource.Height - _cursorHotspot.Y) * scale);
    }

    /// <summary>Desenha o foguete no lugar do cursor. Deve ser chamado por ultimo, por cima de tudo.</summary>
    public void DrawCursor(SpriteBatch spriteBatch, Point mouse, bool pressed, int viewportWidth, int viewportHeight)
    {
        if (!Active || _texture == null || _cursorSource.IsEmpty)
        {
            return;
        }

        float target = Math.Clamp(Math.Min(viewportWidth, viewportHeight) * 0.07f, 44f, 80f);
        float scale = target / Math.Max(_cursorSource.Width, _cursorSource.Height);

        if (pressed)
        {
            scale *= 0.88f;
        }

        spriteBatch.Begin(blendState: BlendState.NonPremultiplied);
        spriteBatch.Draw(
            _texture,
            new Vector2(mouse.X, mouse.Y),
            _cursorSource,
            Color.White,
            0f,
            _cursorHotspot,
            scale,
            SpriteEffects.None,
            0f);
        spriteBatch.End();
    }

    /// <summary>
    /// Procura o foguete na metade esquerda da sprite: recorta as margens transparentes e acha a ponta
    /// (o pixel opaco mais perto do canto superior esquerdo), que vira o ponto de clique do cursor.
    /// </summary>
    private void AnalyzeCursor()
    {
        _cursorSource = Rectangle.Empty;
        _cursorHotspot = Vector2.Zero;

        if (_texture == null)
        {
            return;
        }

        int half = _texture.Width / 2;
        int height = _texture.Height;

        try
        {
            var pixels = new Color[_texture.Width * height];
            _texture.GetData(pixels);

            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            int tipX = 0, tipY = 0, tipScore = int.MaxValue;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < half; x++)
                {
                    if (pixels[y * _texture.Width + x].A <= OpaqueAlpha)
                    {
                        continue;
                    }

                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;

                    if (x + y < tipScore)
                    {
                        tipScore = x + y;
                        tipX = x;
                        tipY = y;
                    }
                }
            }

            if (maxX >= minX && maxY >= minY)
            {
                _cursorSource = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                _cursorHotspot = new Vector2(tipX - minX, tipY - minY);
                return;
            }
        }
        catch
        {
            // Se nao der para ler os pixels, usa a metade esquerda inteira com a ponta no canto.
        }

        _cursorSource = new Rectangle(0, 0, half, height);
    }
}
