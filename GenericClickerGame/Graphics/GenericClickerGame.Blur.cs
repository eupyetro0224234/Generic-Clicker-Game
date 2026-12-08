using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GenericClickerGame.Menus;

internal sealed class Blur : IDisposable
{
    private const int Levels = 4;

    private static readonly (int Dx, int Dy, int W)[] DownTaps =
    {
        (0, 0, 127),
        (-1, -1, 32), (1, -1, 32), (-1, 1, 32), (1, 1, 32),
    };

    private static readonly (int Dx, int Dy, int W)[] UpTaps =
    {
        (0, 0, 95),
        (-1, -1, 40), (1, -1, 40), (-1, 1, 40), (1, 1, 40),
    };

    private readonly GraphicsDevice _device;
    private readonly BlendState _add;
    private readonly RenderTarget2D[] _down = new RenderTarget2D[Levels];
    private readonly RenderTarget2D[] _up = new RenderTarget2D[Levels - 1];

    private int _width;
    private int _height;

    public Blur(GraphicsDevice device)
    {
        _device = device;

        _add = new BlendState
        {
            ColorSourceBlend = Blend.One,
            ColorDestinationBlend = Blend.One,
            AlphaSourceBlend = Blend.One,
            AlphaDestinationBlend = Blend.One,
            ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue,
        };
    }

    public Texture2D Render(SpriteBatch spriteBatch, Texture2D scene)
    {
        EnsureTargets(scene.Width, scene.Height);

        var previousTargets = _device.GetRenderTargets();

        try
        {
            Texture2D source = scene;

            for (int i = 0; i < Levels; i++)
            {
                Pass(spriteBatch, source, _down[i], DownTaps);
                source = _down[i];
            }

            for (int i = 0; i < Levels - 1; i++)
            {
                Pass(spriteBatch, source, _up[i], UpTaps);
                source = _up[i];
            }

            return source;
        }
        finally
        {
            _device.SetRenderTargets(previousTargets);
        }
    }

    private void Pass(SpriteBatch spriteBatch, Texture2D source, RenderTarget2D target, (int Dx, int Dy, int W)[] taps)
    {
        _device.SetRenderTarget(target);
        _device.Clear(Color.Black);

        spriteBatch.Begin(SpriteSortMode.Deferred, _add, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);

        var destination = new Rectangle(0, 0, target.Width, target.Height);

        foreach (var (dx, dy, w) in taps)
        {
            spriteBatch.Draw(
                source,
                destination,
                new Rectangle(dx, dy, source.Width, source.Height),
                new Color(w, w, w, w));
        }

        spriteBatch.End();
    }

    private void EnsureTargets(int width, int height)
    {
        if (_down[0] != null && !_down[0].IsDisposed && _width == width && _height == height)
        {
            return;
        }

        ReleaseTargets();

        _width = width;
        _height = height;

        for (int i = 0; i < Levels; i++)
        {
            _down[i] = new RenderTarget2D(_device, Math.Max(1, width >> (i + 1)), Math.Max(1, height >> (i + 1)));
        }

        for (int i = 0; i < Levels - 1; i++)
        {
            var size = _down[Levels - 2 - i];
            _up[i] = new RenderTarget2D(_device, size.Width, size.Height);
        }
    }

    private void ReleaseTargets()
    {
        for (int i = 0; i < _down.Length; i++)
        {
            _down[i]?.Dispose();
            _down[i] = null;
        }

        for (int i = 0; i < _up.Length; i++)
        {
            _up[i]?.Dispose();
            _up[i] = null;
        }
    }

    public void Dispose()
    {
        ReleaseTargets();
        _add.Dispose();
    }
}