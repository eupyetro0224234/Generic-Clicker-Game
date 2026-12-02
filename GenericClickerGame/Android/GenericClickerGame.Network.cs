using System;

namespace GenericClickerGame;

// Decide se o jogo pode falar com o backend agora (checagem de versao, changelog, eventos).
// No Android, com "Usar dados moveis" desativado, so conversa com o servidor fora dos dados moveis (Wi-Fi etc).
public static class NetworkPolicy
{
    // Ligado pelo Game1: le a configuracao "Usar dados moveis".
    public static Func<bool> AllowMobileData { get; set; }

    // Ligado pela Activity1: diz se a conexao ativa agora e de dados moveis.
    public static Func<bool> MobileDataProbe { get; set; }

    public static bool CanUseNetwork()
    {
        if (!OperatingSystem.IsAndroid())
        {
            return true;
        }

        try
        {
            if (AllowMobileData?.Invoke() ?? true)
            {
                return true;
            }

            return !(MobileDataProbe?.Invoke() ?? false);
        }
        catch
        {
            return true;
        }
    }
}
