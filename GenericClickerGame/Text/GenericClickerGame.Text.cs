using System;
using Microsoft.Xna.Framework;
using GenericClickerGame.Mods;

namespace GenericClickerGame.Text;

/// <summary>
/// Onde o texto é ancorado em relação à posição informada.
/// Ex: TopLeft desenha crescendo pra baixo/direita a partir da posição;
/// MiddleCenter centraliza o texto exatamente na posição.
/// </summary>
public enum TextAnchor
{
    TopLeft, TopCenter, TopRight,
    MiddleLeft, MiddleCenter, MiddleRight,
    BottomLeft, BottomCenter, BottomRight
}

// Este método só fica disponível pra quem der "using GenericClickerGame.Text;".
// Sem esse using, "context.ShowText(...)" não compila, mesmo usando var.
public static class GameContextTextExtensions
{
    /// <summary>
    /// Mostra um texto na tela do jogo por um tempo determinado (ou permanentemente).
    /// </summary>
    /// <param name="text">Texto a exibir.</param>
    /// <param name="position">Posição na tela (em pixels).</param>
    /// <param name="color">Cor do texto.</param>
    /// <param name="durationSeconds">Por quantos segundos o texto fica visível (ignorado se persistent = true).</param>
    /// <param name="scale">Escala do texto (1 = tamanho normal da fonte).</param>
    /// <param name="fontKey">
    /// Qual fonte usar, entre as registradas em Game1 (veja _fonts).
    /// "default" sempre existe; outras dependem do que for carregado no jogo.
    /// </param>
    /// <param name="anchor">Como o texto se posiciona em relação a "position".</param>
    /// <param name="key">
    /// Identificador opcional. Se outro ShowText usar a mesma key, o texto
    /// anterior com essa key é substituído em vez de empilhar um novo.
    /// Útil pra textos que se atualizam (placar, timers, etc).
    /// </param>
    /// <param name="persistent">Se true, o texto nunca expira sozinho (ignora durationSeconds).</param>
    public static void ShowText(
        this IGameContext context,
        string text,
        Vector2 position,
        Color color,
        float durationSeconds = 3f,
        float scale = 1f,
        string fontKey = "default",
        TextAnchor anchor = TextAnchor.TopLeft,
        string key = null,
        bool persistent = false)
    {
        if (context is Game1 game)
        {
            game.AddPendingText(text, position, color, durationSeconds, scale, fontKey, anchor, key, persistent);
        }
        else
        {
            throw new InvalidOperationException(
                "O IGameContext fornecido não expõe desenho de texto.");
        }
    }

    /// <summary>
    /// Mostra um retângulo sólido (ou semi-transparente, usando o alpha da
    /// Color) na tela do jogo — útil como fundo atrás de texto pra melhorar
    /// a legibilidade. Mesmo sistema de "key"/"persistent" do ShowText.
    /// </summary>
    /// <param name="rect">Área do retângulo, em pixels.</param>
    /// <param name="color">Cor de preenchimento (use o alpha pra transparência).</param>
    /// <param name="durationSeconds">Por quantos segundos o retângulo fica visível (ignorado se persistent = true).</param>
    /// <param name="key">Identificador opcional; outro ShowRect com a mesma key substitui em vez de empilhar.</param>
    /// <param name="persistent">Se true, o retângulo nunca expira sozinho.</param>
    public static void ShowRect(
        this IGameContext context,
        Rectangle rect,
        Color color,
        float durationSeconds = 3f,
        string key = null,
        bool persistent = false)
    {
        if (context is Game1 game)
        {
            game.AddPendingRect(rect, color, durationSeconds, key, persistent);
        }
        else
        {
            throw new InvalidOperationException(
                "O IGameContext fornecido não expõe desenho de retângulos.");
        }
    }
}