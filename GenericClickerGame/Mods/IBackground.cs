using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GenericClickerGame.Mods;

public interface IBackground
{
    void SetFixedColor(Color color);

    void SetPalette(params Color[] colors);

    void ResetColors();

    Func<int, int, Color> TileColorProvider { get; set; }

    bool AnimationEnabled { get; set; }

    float AnimationFrequency { get; set; }

    float AnimationAmplitude { get; set; }

    float BrightnessFactor { get; set; }

    int TileSize { get; set; }

    Texture2D TileTexture { get; set; }

    Func<int, int, Texture2D> TileTextureProvider { get; set; }

    bool TintTextures { get; set; }

    Action<SpriteBatch, Rectangle, double> CustomRenderer { get; set; }

    void ResetAll();
}