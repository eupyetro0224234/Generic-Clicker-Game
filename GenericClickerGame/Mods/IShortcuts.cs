using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Xna.Framework.Input;

namespace GenericClickerGame.Mods;

[Flags]
public enum ShortcutModifiers
{
    None = 0,

    Ctrl = 1,

    Shift = 2,

    Alt = 4,

    LeftCtrl = 16,
    RightCtrl = 32,
    LeftShift = 64,
    RightShift = 128,
    LeftAlt = 256,
    RightAlt = 512,
}

public enum GameAction
{
    OpenUpgrades,

    PinUpgrades,

    OpenMenu,

    PinMenu,

    ToggleAutoBuy,

    OpenSettings,

    OpenControls,

    ToggleControlsPanel,

    OpenAchievements,

    OpenConsole,

    ToggleHitboxDebug,

    OpenEvents,

    OpenStatistics,

    OpenInfo,

    OpenInventory,
}

public static class IShortcuts
{
    private const int MaxEntriesPerMod = 32;
    private const int AllModifiers = 1 | 2 | 4 | 16 | 32 | 64 | 128 | 256 | 512;

    private enum Side
    {
        None,
        Any,
        Left,
        Right,
    }

    private sealed class Entry
    {
        public string Id;
        public string Owner;
        public string Description;
        public Keys Key;
        public ShortcutModifiers Modifiers;
        public Action Callback;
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

    internal static int Version => Volatile.Read(ref _version);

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

    public static string FindConflict(Keys key, ShortcutModifiers modifiers)
    {
        ValidateModifiers(modifiers);

        lock (Sync)
        {
            return FindConflictCore(key, modifiers, null, null);
        }
    }

    public static bool IsFree(Keys key, ShortcutModifiers modifiers) => FindConflict(key, modifiers) == null;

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

    internal static void SetGameActionHandler(GameAction action, Action run, Func<bool> available = null)
    {
        lock (Sync)
        {
            GameHandlers[action] = new GameHandler { Run = run, Available = available };
            Interlocked.Increment(ref _version);
        }
    }

    internal static void Dispatch(KeyboardState current, KeyboardState previous)
    {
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

    internal static string FormatCombo(Keys key, ShortcutModifiers modifiers)
    {
        var parts = new List<string>(4);

        AddPart(parts, modifiers, ShortcutModifiers.Ctrl, ShortcutModifiers.LeftCtrl, ShortcutModifiers.RightCtrl, "Ctrl");
        AddPart(parts, modifiers, ShortcutModifiers.Shift, ShortcutModifiers.LeftShift, ShortcutModifiers.RightShift, "Shift");
        AddPart(parts, modifiers, ShortcutModifiers.Alt, ShortcutModifiers.LeftAlt, ShortcutModifiers.RightAlt, "Alt");
        parts.Add(GenericClickerGame.Menus.Controls.KeyLabel(key));

        return string.Join(" + ", parts);
    }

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
