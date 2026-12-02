using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Xna.Framework.Input;

namespace GenericClickerGame.Mods;

/// <summary>
/// Teclas modificadoras que podem fazer parte de um atalho (some com |).
///
/// Ctrl, Shift e Alt aceitam o lado esquerdo OU o direito (é assim que os atalhos do jogo funcionam).
/// Para um mod separar os lados, use LeftCtrl / RightCtrl, LeftShift / RightShift, LeftAlt / RightAlt:
/// LeftShift só dispara com o Shift esquerdo (e o direito solto), e assim por diante.
/// Não dá para misturar o genérico com o lado da mesma tecla (Shift | LeftShift é erro).
/// </summary>
[Flags]
public enum ShortcutModifiers
{
    None = 0,

    /// <summary>Ctrl de qualquer lado.</summary>
    Ctrl = 1,
    /// <summary>Shift de qualquer lado.</summary>
    Shift = 2,
    /// <summary>Alt de qualquer lado.</summary>
    Alt = 4,

    LeftCtrl = 16,
    RightCtrl = 32,
    LeftShift = 64,
    RightShift = 128,
    LeftAlt = 256,
    RightAlt = 512,
}

/// <summary>
/// Ações que o próprio jogo já tem e que um mod pode ligar a uma combinação de teclas
/// extra, com <see cref="IShortcuts.AddGameAction"/>.
/// </summary>
public enum GameAction
{
    /// <summary>Abre / fecha os upgrades (igual à tecla U).</summary>
    OpenUpgrades,
    /// <summary>Abre / fixa os upgrades (igual a Ctrl + U).</summary>
    PinUpgrades,
    /// <summary>Abre / fecha o menu (igual à tecla M).</summary>
    OpenMenu,
    /// <summary>Abre / fixa o menu (igual a Ctrl + M).</summary>
    PinMenu,
    /// <summary>Ativa / desativa a auto compra (igual à tecla P). Só funciona depois de comprar o upgrade.</summary>
    ToggleAutoBuy,
    /// <summary>Abre as configurações (igual a Ctrl + C).</summary>
    OpenSettings,
    /// <summary>Abre / fecha a tela de controles (igual a Ctrl + Shift + C).</summary>
    OpenControls,
    /// <summary>Mostra / oculta o painel de controles (igual a Alt + Shift + C).</summary>
    ToggleControlsPanel,
    /// <summary>Abre as conquistas (igual a Ctrl + A).</summary>
    OpenAchievements,
    /// <summary>Abre / fecha o console (igual a Ctrl + T). Só funciona depois de desbloquear o console.</summary>
    OpenConsole,
    /// <summary>Mostra / oculta a hitbox do botão (igual a F3 + B).</summary>
    ToggleHitboxDebug,
    /// <summary>Abre os eventos (igual a Ctrl + E).</summary>
    OpenEvents,
    /// <summary>Abre as estatísticas (igual a Ctrl + S).</summary>
    OpenStatistics,
    /// <summary>Abre as informações (igual a Ctrl + I).</summary>
    OpenInfo,
    /// <summary>Abre o inventário (igual a Ctrl + Shift + I).</summary>
    OpenInventory,
}

/// <summary>
/// Atalhos de teclado para mods.
///
/// Tudo que um mod registrar aqui:
///   - funciona na tela principal do jogo (as mesmas situações em que U, M, P etc. funcionam:
///     não dispara com uma tela cheia aberta nem enquanto se digita no console);
///   - aparece sozinho na tela de Controles (teclado desenhado, em roxo, com o nome do mod)
///     e no painel de controles (Alt + Shift + C);
///   - é removido automaticamente quando o mod é descarregado.
///
/// O "dono" é o assembly que chamou, então dois mods podem usar o mesmo id sem conflito.
/// Duas ações não podem usar a mesma combinação: se a combinação já for do jogo ou de outro
/// mod, Add / AddGameAction devolvem false e escrevem o motivo no console.
///
/// A combinação é exata: Add("x", ..., Keys.K, ShortcutModifiers.Ctrl, ...) dispara só com Ctrl + K,
/// e não com Ctrl + Shift + K. Ctrl vale para os dois lados; LeftCtrl / RightCtrl (e o mesmo para
/// Shift e Alt) separam os lados, então o mesmo mod pode ter Shift esquerdo + J e Shift direito + J
/// como atalhos diferentes. Os atalhos do jogo sempre aceitam os dois lados, por isso
/// LeftCtrl + C continua conflitando com o Ctrl + C do jogo.
///
/// Exemplos (dentro de IMod.Init):
///
///     // Ação do próprio mod
///     IShortcuts.Add("boost", "Ativa o turbo", Keys.K, ShortcutModifiers.Ctrl, () => ToggleBoost());
///
///     // Só funciona depois de uma condição (senão aparece apagado, com a dica)
///     IShortcuts.Add("nuke", "Explode tudo", Keys.N, ShortcutModifiers.Alt, Nuke,
///         isAvailable: () => _unlocked, lockedHint: "Disponível depois de desbloquear a bomba");
///
///     // Outra tecla para uma ação do jogo (a tecla original continua funcionando)
///     IShortcuts.AddGameAction("quick-upgrades", GameAction.OpenUpgrades, Keys.F2, ShortcutModifiers.None);
/// </summary>
public static class IShortcuts
{
    // ------------------------------------------------------------------
    // Estado interno
    // ------------------------------------------------------------------

    private const int MaxEntriesPerMod = 32;
    private const int AllModifiers = 1 | 2 | 4 | 16 | 32 | 64 | 128 | 256 | 512;

    private enum Side
    {
        None,   // nenhum lado pode estar apertado
        Any,    // um dos lados (ou os dois)
        Left,   // só o esquerdo
        Right,  // só o direito
    }

    private sealed class Entry
    {
        public string Id;
        public string Owner;
        public string Description;   // null em ação do jogo sem descrição própria
        public Keys Key;
        public ShortcutModifiers Modifiers;
        public Action Callback;      // null em ação do jogo
        public GameAction? Game;
        public Func<bool> Available;
        public string LockedHint;
        public bool ShowInPanel;
    }

    private sealed class GameHandler
    {
        public Action Run;
        public Func<bool> Available;
    }

    /// <summary>Cópia somente-leitura de um atalho, usada pelas telas de Controles.</summary>
    internal sealed class ModBinding
    {
        public string Owner;
        public string Title;
        public string Description;
        public Keys Key;
        public ShortcutModifiers Modifiers;
        public Func<bool> Available;
        public string LockedHint;
        public bool ShowInPanel;
    }

    private static readonly Dictionary<GameAction, (string Description, string LockedHint)> GameActionInfo = new()
    {
        [GameAction.OpenUpgrades] = ("Abre / fecha os upgrades", null),
        [GameAction.PinUpgrades] = ("Abre / fixa os upgrades", null),
        [GameAction.OpenMenu] = ("Abre / fecha o menu", null),
        [GameAction.PinMenu] = ("Abre / fixa o menu", null),
        [GameAction.ToggleAutoBuy] = ("Ativa / desativa a auto compra", "Disponível depois de comprar o upgrade de auto compra"),
        [GameAction.OpenSettings] = ("Abre as configurações", null),
        [GameAction.OpenControls] = ("Abre / fecha a tela de controles", null),
        [GameAction.ToggleControlsPanel] = ("Mostra / oculta o painel de controles", null),
        [GameAction.OpenAchievements] = ("Abre as conquistas", null),
        [GameAction.OpenConsole] = ("Abre / fecha o console", "Disponível depois de desbloquear o console"),
        [GameAction.ToggleHitboxDebug] = ("Mostra / oculta a hitbox do botão", null),
        [GameAction.OpenEvents] = ("Abre os eventos", null),
        [GameAction.OpenStatistics] = ("Abre as estatísticas", null),
        [GameAction.OpenInfo] = ("Abre as informações", null),
        [GameAction.OpenInventory] = ("Abre o inventário", null),
    };

    private static readonly object Sync = new();
    private static readonly List<Entry> Entries = new();
    private static readonly Dictionary<GameAction, GameHandler> GameHandlers = new();
    private static int _version;

    /// <summary>Muda sempre que a lista de atalhos muda; as telas usam para saber quando reconstruir.</summary>
    internal static int Version => Volatile.Read(ref _version);

    // ------------------------------------------------------------------
    // API para mods
    // ------------------------------------------------------------------

    /// <summary>
    /// Registra um atalho que executa uma ação do mod. Devolve true se foi registrado
    /// e false se a combinação já está em uso (o motivo vai para o console).
    /// Registrar de novo o mesmo id atualiza o atalho existente.
    /// </summary>
    /// <param name="id">Identificador do atalho dentro do mod.</param>
    /// <param name="description">Texto mostrado na tela de Controles.</param>
    /// <param name="key">Tecla principal. Precisa existir no teclado desenhado em Controles.</param>
    /// <param name="modifiers">Ctrl, Shift e/ou Alt (some com |). A combinação é exata.</param>
    /// <param name="onPressed">Roda no momento em que o jogador aperta a combinação.</param>
    /// <param name="isAvailable">Opcional. Enquanto devolver false, o atalho não dispara e aparece apagado.</param>
    /// <param name="lockedHint">Texto mostrado no lugar da descrição quando o atalho está indisponível.</param>
    /// <param name="showInPanel">Se o atalho também aparece no painel de controles (Alt + Shift + C).</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Add(
        string id,
        string description,
        Keys key,
        ShortcutModifiers modifiers,
        Action onPressed,
        Func<bool> isAvailable = null,
        string lockedHint = null,
        bool showInPanel = true)
    {
        if (onPressed == null)
        {
            throw new ArgumentNullException(nameof(onPressed));
        }

        string owner = Assembly.GetCallingAssembly().GetName().Name;
        return Register(owner, id, description, key, modifiers, onPressed, null, isAvailable, lockedHint, showInPanel);
    }

    /// <summary>
    /// Liga uma combinação de teclas extra a uma ação que o jogo já tem. A tecla original
    /// continua funcionando. Se não passar description, usa a descrição da própria ação.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool AddGameAction(
        string id,
        GameAction action,
        Keys key,
        ShortcutModifiers modifiers,
        string description = null,
        bool showInPanel = true)
    {
        if (!GameActionInfo.ContainsKey(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action));
        }

        string owner = Assembly.GetCallingAssembly().GetName().Name;
        return Register(owner, id, description, key, modifiers, null, action, null, null, showInPanel);
    }

    /// <summary>Remove um atalho do mod que chamou. Devolve true se existia.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Remove(string id)
    {
        string owner = Assembly.GetCallingAssembly().GetName().Name;
        id = (id ?? string.Empty).Trim();

        lock (Sync)
        {
            int index = Entries.FindIndex(e => e.Owner == owner && e.Id == id);

            if (index < 0)
            {
                return false;
            }

            Entries.RemoveAt(index);
            Interlocked.Increment(ref _version);
            return true;
        }
    }

    /// <summary>
    /// Diz por que a combinação não pode ser usada (já é do jogo, de outro mod, ou a tecla
    /// não existe no teclado de Controles). Devolve null se estiver livre.
    /// </summary>
    public static string FindConflict(Keys key, ShortcutModifiers modifiers)
    {
        ValidateModifiers(modifiers);

        lock (Sync)
        {
            return FindConflictCore(key, modifiers, null, null);
        }
    }

    /// <summary>Atalho para <c>FindConflict(key, modifiers) == null</c>.</summary>
    public static bool IsFree(Keys key, ShortcutModifiers modifiers) => FindConflict(key, modifiers) == null;

    // ------------------------------------------------------------------
    // Uso do ModLoader
    // ------------------------------------------------------------------

    /// <summary>
    /// Chamado pelo ModLoader quando um mod é descarregado (ou falha ao iniciar), para que
    /// nenhum atalho fique apontando para código que não existe mais.
    /// </summary>
    public static void RemoveAllFrom(string assemblyName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName))
        {
            return;
        }

        lock (Sync)
        {
            if (Entries.RemoveAll(e => e.Owner == assemblyName) > 0)
            {
                Interlocked.Increment(ref _version);
            }
        }
    }

    // ------------------------------------------------------------------
    // Uso interno do jogo. Não visível para mods.
    // ------------------------------------------------------------------

    /// <summary>O jogo diz como executar cada GameAction (chamado pelo Shortcuts).</summary>
    internal static void SetGameActionHandler(GameAction action, Action run, Func<bool> available = null)
    {
        lock (Sync)
        {
            GameHandlers[action] = new GameHandler { Run = run, Available = available };
            Interlocked.Increment(ref _version);
        }
    }

    /// <summary>Roda os atalhos de mod que acabaram de ser apertados. Chamado todo frame pelo Shortcuts.</summary>
    internal static void Dispatch(KeyboardState current, KeyboardState previous)
    {
        // F3 é a tecla de debug do jogo (F3 + B); com ela segurada nenhum atalho de mod dispara.
        if (current.IsKeyDown(Keys.F3))
        {
            return;
        }

        List<(Entry Entry, GameHandler Handler)> due = null;

        lock (Sync)
        {
            if (Entries.Count == 0)
            {
                return;
            }

            foreach (var entry in Entries)
            {
                if (!current.IsKeyDown(entry.Key) || previous.IsKeyDown(entry.Key) || !ModifiersMatch(entry.Modifiers, current))
                {
                    continue;
                }

                GameHandler handler = null;

                if (entry.Game.HasValue && !GameHandlers.TryGetValue(entry.Game.Value, out handler))
                {
                    continue;
                }

                (due ??= new()).Add((entry, handler));
            }
        }

        if (due == null)
        {
            return;
        }

        // Fora do lock: o código do mod pode registrar / remover atalhos sem travar.
        foreach (var (entry, handler) in due)
        {
            try
            {
                if (handler != null)
                {
                    if (handler.Available == null || handler.Available())
                    {
                        handler.Run();
                    }
                }
                else if (entry.Available == null || entry.Available())
                {
                    entry.Callback();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Shortcuts] Erro no atalho '{entry.Id}' ({entry.Owner}): {ex.GetBaseException().Message}");
            }
        }
    }

    /// <summary>Lista atual de atalhos, já com descrição e disponibilidade resolvidas.</summary>
    internal static List<ModBinding> Snapshot()
    {
        var result = new List<ModBinding>();

        lock (Sync)
        {
            foreach (var entry in Entries)
            {
                string description = entry.Description;
                string hint = entry.LockedHint;
                Func<bool> available = entry.Available;

                if (entry.Game.HasValue)
                {
                    var info = GameActionInfo[entry.Game.Value];
                    description ??= info.Description;
                    hint = info.LockedHint;
                    available = GameHandlers.TryGetValue(entry.Game.Value, out var handler) ? handler.Available : null;
                }

                result.Add(new ModBinding
                {
                    Owner = entry.Owner,
                    Title = ISettings.GetModDisplayName(entry.Owner),
                    Description = description,
                    Key = entry.Key,
                    Modifiers = entry.Modifiers,
                    Available = available,
                    LockedHint = hint ?? "Indisponível no momento",
                    ShowInPanel = entry.ShowInPanel,
                });
            }
        }

        return result;
    }

    /// <summary>"Ctrl + Shift + K", no mesmo formato do painel de controles.</summary>
    internal static string FormatCombo(Keys key, ShortcutModifiers modifiers)
    {
        var parts = new List<string>(4);

        AddPart(parts, modifiers, ShortcutModifiers.Ctrl, ShortcutModifiers.LeftCtrl, ShortcutModifiers.RightCtrl, "Ctrl");
        AddPart(parts, modifiers, ShortcutModifiers.Shift, ShortcutModifiers.LeftShift, ShortcutModifiers.RightShift, "Shift");
        AddPart(parts, modifiers, ShortcutModifiers.Alt, ShortcutModifiers.LeftAlt, ShortcutModifiers.RightAlt, "Alt");
        parts.Add(GenericClickerGame.Menus.Controls.KeyLabel(key));

        return string.Join(" + ", parts);
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static bool Register(
        string owner,
        string id,
        string description,
        Keys key,
        ShortcutModifiers modifiers,
        Action callback,
        GameAction? game,
        Func<bool> available,
        string lockedHint,
        bool showInPanel)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("O id do atalho não pode ser vazio.", nameof(id));
        }

        ValidateModifiers(modifiers);
        id = id.Trim();

        // Ação do mod sempre tem texto; ação do jogo sem texto usa o da própria ação (resolvido no Snapshot).
        description = game.HasValue && string.IsNullOrWhiteSpace(description)
            ? null
            : ISettings.CleanText(description, id);

        lockedHint = string.IsNullOrWhiteSpace(lockedHint) ? null : ISettings.CleanText(lockedHint, null);

        lock (Sync)
        {
            string conflict = FindConflictCore(key, modifiers, owner, id);

            if (conflict != null)
            {
                Console.WriteLine($"[Shortcuts] Atalho '{id}' do mod '{owner}' não registrado: {conflict}");
                return false;
            }

            var entry = Entries.Find(e => e.Owner == owner && e.Id == id);

            if (entry == null)
            {
                int count = 0;
                foreach (var other in Entries)
                {
                    if (other.Owner == owner)
                    {
                        count++;
                    }
                }

                if (count >= MaxEntriesPerMod)
                {
                    throw new InvalidOperationException($"Limite de {MaxEntriesPerMod} atalhos por mod atingido.");
                }

                entry = new Entry { Id = id, Owner = owner };
                Entries.Add(entry);
            }

            entry.Description = description;
            entry.Key = key;
            entry.Modifiers = modifiers;
            entry.Callback = callback;
            entry.Game = game;
            entry.Available = available;
            entry.LockedHint = lockedHint;
            entry.ShowInPanel = showInPanel;

            Interlocked.Increment(ref _version);
            return true;
        }
    }

    // Chamar com Sync travado. ignoreOwner/ignoreId = o próprio atalho, ao registrar de novo o mesmo id.
    private static string FindConflictCore(Keys key, ShortcutModifiers modifiers, string ignoreOwner, string ignoreId)
    {
        string combo = FormatCombo(key, modifiers);

        if (key == Keys.None)
        {
            return "Keys.None não é uma tecla válida.";
        }

        if (!GenericClickerGame.Menus.Controls.IsKeyOnKeyboard(key))
        {
            return $"a tecla {GenericClickerGame.Menus.Controls.KeyLabel(key)} não existe no teclado mostrado na tela de Controles. Use letras, números, F1-F12 ou pontuação.";
        }

        // Os atalhos do jogo aceitam os dois lados; então LeftCtrl + C também dispara o Ctrl + C do jogo.
        if (GenericClickerGame.Menus.Controls.IsBuiltInReserved(key, Generic(modifiers), out string builtInDescription))
        {
            return $"{combo} já é usado pelo jogo ({builtInDescription}).";
        }

        foreach (var entry in Entries)
        {
            if (entry.Key != key || !Overlap(entry.Modifiers, modifiers))
            {
                continue;
            }

            if (entry.Owner == ignoreOwner && entry.Id == ignoreId)
            {
                continue;
            }

            string other = FormatCombo(entry.Key, entry.Modifiers);
            string detail = other == combo ? combo + " já é usado" : $"{combo} dispara junto com {other}, que já é usado";
            return $"{detail} pelo mod '{ISettings.GetModDisplayName(entry.Owner)}' ({entry.Id}).";
        }

        return null;
    }

    private static void ValidateModifiers(ShortcutModifiers modifiers)
    {
        if (((int)modifiers & ~AllModifiers) != 0)
        {
            throw new ArgumentException("Use apenas Ctrl, Shift e Alt (ou as versões Left / Right).", nameof(modifiers));
        }

        CheckFamily(modifiers, ShortcutModifiers.Ctrl, ShortcutModifiers.LeftCtrl, ShortcutModifiers.RightCtrl, "Ctrl");
        CheckFamily(modifiers, ShortcutModifiers.Shift, ShortcutModifiers.LeftShift, ShortcutModifiers.RightShift, "Shift");
        CheckFamily(modifiers, ShortcutModifiers.Alt, ShortcutModifiers.LeftAlt, ShortcutModifiers.RightAlt, "Alt");
    }

    // Em cada tecla (Ctrl, Shift, Alt) só uma opção: qualquer lado, só o esquerdo ou só o direito.
    private static void CheckFamily(ShortcutModifiers m, ShortcutModifiers any, ShortcutModifiers left, ShortcutModifiers right, string name)
    {
        int chosen = ((m & any) != 0 ? 1 : 0) + ((m & left) != 0 ? 1 : 0) + ((m & right) != 0 ? 1 : 0);

        if (chosen > 1)
        {
            throw new ArgumentException($"Escolha só uma opção para {name}: {name} (qualquer lado), Left{name} ou Right{name}.", nameof(m));
        }
    }

    private static Side SideOf(ShortcutModifiers m, ShortcutModifiers any, ShortcutModifiers left, ShortcutModifiers right) =>
        (m & left) != 0 ? Side.Left : (m & right) != 0 ? Side.Right : (m & any) != 0 ? Side.Any : Side.None;

    private static bool SideMatches(Side required, bool leftDown, bool rightDown) => required switch
    {
        Side.None => !leftDown && !rightDown,
        Side.Any => leftDown || rightDown,
        Side.Left => leftDown && !rightDown,
        _ => rightDown && !leftDown,
    };

    // Existe algum estado do teclado que satisfaz os dois lados ao mesmo tempo?
    private static bool SidesOverlap(Side a, Side b) =>
        a == Side.None || b == Side.None ? a == b : a == Side.Any || b == Side.Any || a == b;

    private static bool ModifiersMatch(ShortcutModifiers m, KeyboardState k) =>
        SideMatches(SideOf(m, ShortcutModifiers.Ctrl, ShortcutModifiers.LeftCtrl, ShortcutModifiers.RightCtrl), k.IsKeyDown(Keys.LeftControl), k.IsKeyDown(Keys.RightControl))
        && SideMatches(SideOf(m, ShortcutModifiers.Shift, ShortcutModifiers.LeftShift, ShortcutModifiers.RightShift), k.IsKeyDown(Keys.LeftShift), k.IsKeyDown(Keys.RightShift))
        && SideMatches(SideOf(m, ShortcutModifiers.Alt, ShortcutModifiers.LeftAlt, ShortcutModifiers.RightAlt), k.IsKeyDown(Keys.LeftAlt), k.IsKeyDown(Keys.RightAlt));

    private static bool Overlap(ShortcutModifiers a, ShortcutModifiers b) =>
        SidesOverlap(SideOf(a, ShortcutModifiers.Ctrl, ShortcutModifiers.LeftCtrl, ShortcutModifiers.RightCtrl), SideOf(b, ShortcutModifiers.Ctrl, ShortcutModifiers.LeftCtrl, ShortcutModifiers.RightCtrl))
        && SidesOverlap(SideOf(a, ShortcutModifiers.Shift, ShortcutModifiers.LeftShift, ShortcutModifiers.RightShift), SideOf(b, ShortcutModifiers.Shift, ShortcutModifiers.LeftShift, ShortcutModifiers.RightShift))
        && SidesOverlap(SideOf(a, ShortcutModifiers.Alt, ShortcutModifiers.LeftAlt, ShortcutModifiers.RightAlt), SideOf(b, ShortcutModifiers.Alt, ShortcutModifiers.LeftAlt, ShortcutModifiers.RightAlt));

    // Versão "qualquer lado" da combinação (LeftCtrl vira Ctrl etc.), que é como o jogo enxerga.
    private static ShortcutModifiers Generic(ShortcutModifiers m)
    {
        var result = ShortcutModifiers.None;

        if ((m & (ShortcutModifiers.Ctrl | ShortcutModifiers.LeftCtrl | ShortcutModifiers.RightCtrl)) != 0) result |= ShortcutModifiers.Ctrl;
        if ((m & (ShortcutModifiers.Shift | ShortcutModifiers.LeftShift | ShortcutModifiers.RightShift)) != 0) result |= ShortcutModifiers.Shift;
        if ((m & (ShortcutModifiers.Alt | ShortcutModifiers.LeftAlt | ShortcutModifiers.RightAlt)) != 0) result |= ShortcutModifiers.Alt;

        return result;
    }

    private static void AddPart(List<string> parts, ShortcutModifiers m, ShortcutModifiers any, ShortcutModifiers left, ShortcutModifiers right, string name)
    {
        if ((m & left) != 0) parts.Add(name + " Esq");
        else if ((m & right) != 0) parts.Add(name + " Dir");
        else if ((m & any) != 0) parts.Add(name);
    }
}
