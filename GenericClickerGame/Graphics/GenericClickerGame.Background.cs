using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GenericClickerGame.Mods;

namespace GenericClickerGame.Graphics;

public class Background : IBackground
{
    private static readonly int DefaultTileSize = OperatingSystem.IsAndroid() ? 96 : 56;
    private const float DefaultFreq = 0.5f;
    private const float DefaultAmplitude = 0.15f;
    private const int MinTileSize = 8;

    private static readonly Color[] DefaultPalette =
    {
        new Color(200, 230, 201),
        new Color(255, 224, 178),
        new Color(255, 205, 210),
        new Color(187, 222, 251),
        new Color(255, 249, 196),
        new Color(197, 225, 165),
    };

    private Color[] _palette = (Color[])DefaultPalette.Clone();
    private int _tileSize = DefaultTileSize;

    public float BrightnessFactor { get; set; } = 1f;
    public bool AnimationEnabled { get; set; } = true;
    public float AnimationFrequency { get; set; } = DefaultFreq;
    public float AnimationAmplitude { get; set; } = DefaultAmplitude;

    public Func<int, int, Color> TileColorProvider { get; set; }
    public Texture2D TileTexture { get; set; }
    public Func<int, int, Texture2D> TileTextureProvider { get; set; }
    public bool TintTextures { get; set; }
    public Action<SpriteBatch, Rectangle, double> CustomRenderer { get; set; }

    public int TileSize
    {
        get => _tileSize;
        set
        {
            int clamped = Math.Max(MinTileSize, value);
            if (clamped == _tileSize) return;
            _tileSize = clamped;
            InvalidateGrid();
        }
    }

    private readonly Texture2D _pixel;
    private double _elapsedSeconds;
    private double _phase;

    private Color[,] _gridColors;
    private int _tilesX;
    private int _tilesY;
    private int _lastScreenWidth = -1;
    private int _lastScreenHeight = -1;

    public Background(GraphicsDevice graphicsDevice)
    {
        _pixel = new Texture2D(graphicsDevice, 1, 1);
        _pixel.SetData(new[] { Color.White });
    }

    public void SetFixedColor(Color color)
    {
        _palette = new[] { color };
        InvalidateGrid();
    }

    public void SetPalette(params Color[] colors)
    {
        if (colors == null || colors.Length == 0)
            throw new ArgumentException("A paleta precisa ter pelo menos 1 cor.", nameof(colors));

        _palette = (Color[])colors.Clone();
        InvalidateGrid();
    }

    public void ResetColors()
    {
        _palette = (Color[])DefaultPalette.Clone();
        TileColorProvider = null;
        InvalidateGrid();
    }

    public void ResetAll()
    {
        ResetColors();
        BrightnessFactor = 1f;
        AnimationEnabled = true;
        AnimationFrequency = DefaultFreq;
        AnimationAmplitude = DefaultAmplitude;
        TileTexture = null;
        TileTextureProvider = null;
        TintTextures = false;
        CustomRenderer = null;
        TileSize = DefaultTileSize;
    }

    private void InvalidateGrid()
    {
        _gridColors = null;
    }

    public void Update(GameTime gameTime)
    {
        double delta = gameTime.ElapsedGameTime.TotalSeconds;
        _elapsedSeconds += delta;
        _phase = (_phase + 2 * Math.PI * AnimationFrequency * delta) % (2 * Math.PI);
    }

    public void Draw(SpriteBatch spriteBatch, int screenWidth, int screenHeight)
    {
        var customRenderer = CustomRenderer;
        if (customRenderer != null)
        {
            try
            {
                customRenderer(spriteBatch, new Rectangle(0, 0, screenWidth, screenHeight), _elapsedSeconds);
                return;
            }
            catch (Exception ex)
            {
                CustomRenderer = null;
                System.Console.Error.WriteLine($"[Background] CustomRenderer lançou exceção e foi removido: {ex}");
            }
        }

        try
        {
            DrawTiles(spriteBatch, screenWidth, screenHeight);
        }
        catch (Exception ex) when (TileColorProvider != null || TileTextureProvider != null)
        {
            TileColorProvider = null;
            TileTextureProvider = null;
            System.Console.Error.WriteLine($"[Background] Provider de quadrado lançou exceção e foi removido: {ex}");
        }
    }

    private void DrawTiles(SpriteBatch spriteBatch, int screenWidth, int screenHeight)
    {
        int tileSize = _tileSize;

        if (_gridColors == null || screenWidth != _lastScreenWidth || screenHeight != _lastScreenHeight)
        {
            RebuildGrid(screenWidth, screenHeight, tileSize);
        }

        int totalW = _tilesX * tileSize;
        int totalH = _tilesY * tileSize;
        int offsetX = -((totalW - screenWidth) / 2);
        int offsetY = -((totalH - screenHeight) / 2);

        var colorProvider = TileColorProvider;
        var textureProvider = TileTextureProvider;
        var defaultTexture = TileTexture;
        bool animate = AnimationEnabled;
        float amplitude = AnimationAmplitude;

        for (int y = 0; y < _tilesY; y++)
        {
            for (int x = 0; x < _tilesX; x++)
            {
                Color baseColor = colorProvider != null ? colorProvider(x, y) : _gridColors[x, y];

                float brightness = 1f;
                if (animate)
                {
                    brightness = 1f + amplitude * (float)Math.Sin(_phase + (x + y));
                }

                float finalBrightness = brightness * BrightnessFactor;

                finalBrightness = MathHelper.Clamp(finalBrightness, 0f, 1.5f);

                var rect = new Rectangle(
                    x * tileSize + offsetX,
                    y * tileSize + offsetY,
                    tileSize,
                    tileSize);

                Texture2D texture = textureProvider?.Invoke(x, y) ?? defaultTexture;

                if (texture != null)
                {
                    Color tint = TintTextures
                        ? AdjustBrightness(baseColor, finalBrightness)
                        : AdjustBrightness(Color.White, finalBrightness);
                    spriteBatch.Draw(texture, rect, tint);
                }
                else
                {
                    spriteBatch.Draw(_pixel, rect, AdjustBrightness(baseColor, finalBrightness));
                }
            }
        }
    }

    private void RebuildGrid(int screenWidth, int screenHeight, int tileSize)
    {
        _tilesX = (int)Math.Ceiling(screenWidth / (float)tileSize) + 1;
        _tilesY = (int)Math.Ceiling(screenHeight / (float)tileSize) + 1;

        _gridColors = new Color[_tilesX, _tilesY];
        var palette = _palette;

        for (int y = 0; y < _tilesY; y++)
        {
            for (int x = 0; x < _tilesX; x++)
            {
                int index = (x + y) % palette.Length;
                _gridColors[x, y] = palette[index];
            }
        }

        _lastScreenWidth = screenWidth;
        _lastScreenHeight = screenHeight;
    }

    private static Color AdjustBrightness(Color color, float factor)
    {
        int r = Math.Clamp((int)(color.R * factor), 0, 255);
        int g = Math.Clamp((int)(color.G * factor), 0, 255);
        int b = Math.Clamp((int)(color.B * factor), 0, 255);
        return new Color(r, g, b, (int)color.A);
    }
}