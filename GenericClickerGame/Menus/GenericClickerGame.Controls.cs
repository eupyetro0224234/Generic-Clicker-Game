using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Mods;
using GenericClickerGame.Shapes;
using RawTouch = GenericClickerGame.Android.Touch;

namespace GenericClickerGame.Menus;

public class Controls
{
    [Flags]
    private enum Mod
    {
        None = 0,
        Ctrl = 1,
        Shift = 2,
        Alt = 4,
        F3 = 8,

        LCtrl = 16,
        RCtrl = 32,
        LShift = 64,
        RShift = 128,
        LAlt = 256,
        RAlt = 512,
    }

    private enum MousePart
    {
        None,
        Left,
        Right,
        Middle,
        Scroll,
    }

    private sealed class Binding
    {
        public Mod Require;
        public Mod Forbid;
        public string Desc;
        public Func<bool> Available;
        public string LockedHint;
        public string Source;
    }

    private readonly record struct KeyDef(Keys Key, string Label, float X, float Y, float W);

    private readonly record struct RowItem(Binding Binding, List<(string Text, bool Chip)> Parts);

    private static readonly Color BgColor = new(255, 182, 193);
    private static readonly Color TextColor = new(47, 24, 63);
    private static readonly Color SubtitleColor = new(110, 70, 110);
    private static readonly Color CloseFallbackColor = new(255, 100, 100);
    private static readonly Color CardFill = new(255, 246, 249);
    private static readonly Color CardBorder = new(214, 140, 165);
    private static readonly Color NeutralFace = new(246, 246, 250);
    private static readonly Color NeutralText = new(130, 130, 150);
    private static readonly Color PressColor = new(255, 105, 150);
    private static readonly Color MuteColor = new(150, 140, 160);
    private static readonly Color OnColor = new(46, 160, 100);

    private static readonly Color BoundColor = new(52, 152, 219);
    private static readonly Color ModColor = new(142, 84, 200);
    private static readonly Color LockedColor = new(203, 225, 243);

    private static readonly (string Name, Color Color)[] BaseLegend =
    {
        ("Tem função", BoundColor),
        ("Ainda bloqueado", LockedColor),
        ("Sem função", NeutralFace),
    };
    private static readonly (string Name, Color Color)[] ModLegend =
    {
        ("Tem função", BoundColor),
        ("Atalho de mod", ModColor),
        ("Ainda bloqueado", LockedColor),
        ("Sem função", NeutralFace),
    };

    private const int MaxSourceChars = 14;

    private const float TitleBaseScale = 0.60f;
    private const float KeyboardUnitsWide = 18.25f;
    private const float KeyboardUnitsTall = 6.4f;

    private readonly SpriteFont _font;
    private readonly Texture2D _closeIconTexture;
    private readonly Func<string, bool> _getToggle;
    private readonly Func<bool> _autoBuyPurchased;
    private readonly Func<bool> _consoleEnabled;
    private readonly TapTracker _tap = new();

    private readonly List<KeyDef> _keys = BuildKeyboard();
    private readonly Dictionary<Keys, string> _labels = new();
    private readonly Dictionary<Keys, List<Binding>> _bindings = new();
    private (string Name, Color Color)[] _legend = BaseLegend;
    private int _modVersion = -1;

    private int _width;
    private int _height;
    private float _c = 1f;
    private int _layoutW = -1;
    private int _layoutH = -1;

    private Rectangle _closeRect;
    private Rectangle[] _keyRects = Array.Empty<Rectangle>();
    private float _unit;
    private Rectangle _mouseBody;
    private Rectangle _leftBtn;
    private Rectangle _rightBtn;
    private Rectangle _wheel;
    private Rectangle _cardRect;

    private MouseState _mouse;
    private MouseState _previousMouse;
    private KeyboardState _keyboard;
    private KeyboardState _previousKeyboard;

    private Keys? _hoverKey;
    private MousePart _hoverPart;
    private Keys? _lastPressed;
    private long _lastPressedAtMs;

    private readonly List<Keys> _heldOrder = new();
    private long _wheelFlashUntilMs;
    private int _wheelDirection;

    public bool Visible { get; private set; }

    public Controls(
        SpriteFont font,
        int width,
        int height,
        Texture2D closeIconTexture,
        Func<string, bool> getToggle,
        Func<bool> autoBuyPurchased,
        Func<bool> consoleEnabled)
    {
        _font = font;
        _width = width;
        _height = height;
        _closeIconTexture = closeIconTexture;
        _getToggle = getToggle;
        _autoBuyPurchased = autoBuyPurchased;
        _consoleEnabled = consoleEnabled;

        foreach (var def in _keys)
        {
            _labels[def.Key] = def.Label;
        }

        BuildBindings();
        Layout();
    }

    public void Show()
    {
        Visible = true;
        SyncModBindings();
        _tap.Reset();
        _hoverKey = null;
        _hoverPart = MousePart.None;
        _lastPressed = null;
        _heldOrder.Clear();
        _mouse = _previousMouse = Mouse.GetState();
        _keyboard = _previousKeyboard = Keyboard.GetState();
        _layoutW = -1;
        Layout();
    }

    public void Hide()
    {
        Visible = false;
        _tap.Reset();
    }

    public void Toggle()
    {
        if (Visible)
        {
            Hide();
        }
        else
        {
            Show();
        }
    }

    public void Resize(int width, int height)
    {
        _width = width;
        _height = height;
        _layoutW = -1;
        Layout();
    }

    private int C(float value) => (int)Math.Round(value * _c);

    private static List<KeyDef> BuildKeyboard()
    {
        var list = new List<KeyDef>();

        void Add(Keys key, string label, float x, float y, float w = 1f) => list.Add(new KeyDef(key, label, x, y, w));

        Add(Keys.Escape, "Esc", 0f, 0f);
        Keys[] functionKeys = { Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12 };
        float[] functionX = { 2f, 3f, 4f, 5f, 6.5f, 7.5f, 8.5f, 9.5f, 11f, 12f, 13f, 14f };
        for (int i = 0; i < functionKeys.Length; i++)
        {
            Add(functionKeys[i], "F" + (i + 1), functionX[i], 0f);
        }

        float y1 = 1.4f;
        Add(Keys.OemTilde, "`", 0f, y1);
        Keys[] numbers = { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0 };
        for (int i = 0; i < numbers.Length; i++)
        {
            Add(numbers[i], i < 9 ? (i + 1).ToString() : "0", 1f + i, y1);
        }

        Add(Keys.OemMinus, "-", 11f, y1);
        Add(Keys.OemPlus, "=", 12f, y1);
        Add(Keys.Back, "Back", 13f, y1, 2f);

        float y2 = 2.4f;
        Add(Keys.Tab, "Tab", 0f, y2, 1.5f);
        Keys[] row2 = { Keys.Q, Keys.W, Keys.E, Keys.R, Keys.T, Keys.Y, Keys.U, Keys.I, Keys.O, Keys.P };
        for (int i = 0; i < row2.Length; i++)
        {
            Add(row2[i], row2[i].ToString(), 1.5f + i, y2);
        }

        Add(Keys.OemOpenBrackets, "[", 11.5f, y2);
        Add(Keys.OemCloseBrackets, "]", 12.5f, y2);
        Add(Keys.OemPipe, "\\", 13.5f, y2, 1.5f);

        float y3 = 3.4f;
        Add(Keys.CapsLock, "Caps", 0f, y3, 1.75f);
        Keys[] row3 = { Keys.A, Keys.S, Keys.D, Keys.F, Keys.G, Keys.H, Keys.J, Keys.K, Keys.L };
        for (int i = 0; i < row3.Length; i++)
        {
            Add(row3[i], row3[i].ToString(), 1.75f + i, y3);
        }

        Add(Keys.OemSemicolon, ";", 10.75f, y3);
        Add(Keys.OemQuotes, "'", 11.75f, y3);
        Add(Keys.Enter, "Enter", 12.75f, y3, 2.25f);

        float y4 = 4.4f;
        Add(Keys.LeftShift, "Shift", 0f, y4, 2.25f);
        Keys[] row4 = { Keys.Z, Keys.X, Keys.C, Keys.V, Keys.B, Keys.N, Keys.M };
        for (int i = 0; i < row4.Length; i++)
        {
            Add(row4[i], row4[i].ToString(), 2.25f + i, y4);
        }

        Add(Keys.OemComma, ",", 9.25f, y4);
        Add(Keys.OemPeriod, ".", 10.25f, y4);
        Add(Keys.OemQuestion, "/", 11.25f, y4);
        Add(Keys.RightShift, "Shift", 12.25f, y4, 2.75f);

        float y5 = 5.4f;
        Add(Keys.LeftControl, "Ctrl", 0f, y5, 1.25f);
        Add(Keys.LeftWindows, "Win", 1.25f, y5, 1.25f);
        Add(Keys.LeftAlt, "Alt", 2.5f, y5, 1.25f);
        Add(Keys.Space, "", 3.75f, y5, 6.25f);
        Add(Keys.RightAlt, "Alt", 10f, y5, 1.25f);
        Add(Keys.RightWindows, "Win", 11.25f, y5, 1.25f);
        Add(Keys.Apps, "Menu", 12.5f, y5, 1.25f);
        Add(Keys.RightControl, "Ctrl", 13.75f, y5, 1.25f);

        Add(Keys.Insert, "Ins", 15.25f, y1);
        Add(Keys.Home, "Home", 16.25f, y1);
        Add(Keys.PageUp, "PgUp", 17.25f, y1);
        Add(Keys.Delete, "Del", 15.25f, y2);
        Add(Keys.End, "End", 16.25f, y2);
        Add(Keys.PageDown, "PgDn", 17.25f, y2);

        Add(Keys.Up, "", 16.25f, y4);
        Add(Keys.Left, "", 15.25f, y5);
        Add(Keys.Down, "", 16.25f, y5);
        Add(Keys.Right, "", 17.25f, y5);

        return list;
    }

    private void AddBinding(Keys key, Mod require, Mod forbid, string desc, Func<bool> available = null, string lockedHint = null, string source = null)
    {
        if (!_bindings.TryGetValue(key, out var list))
        {
            list = new List<Binding>();
            _bindings[key] = list;
        }

        list.Add(new Binding
        {
            Require = require,
            Forbid = forbid,
            Desc = desc,
            Available = available,
            LockedHint = lockedHint,
            Source = source,
        });
    }

    private enum Gate
    {
        None,
        AutoBuy,
        Console,
    }

    private readonly record struct BuiltIn(Keys Key, Mod Require, Mod Forbid, string Desc, Gate Needs, string LockedHint);

    private static readonly BuiltIn[] BuiltIns = BuildBuiltIns();

    private static readonly Dictionary<Keys, string> KeyLabelsByKey = BuildKeyLabels();

    private static BuiltIn[] BuildBuiltIns()
    {
        var list = new List<BuiltIn>();

        void Add(Keys key, Mod require, Mod forbid, string desc, Gate needs = Gate.None, string lockedHint = null) =>
            list.Add(new BuiltIn(key, require, forbid, desc, needs, lockedHint));

        Add(Keys.Escape, Mod.None, Mod.None, "Fecha menus, telas e o console (ou pergunta se quer sair)");
        Add(Keys.F4, Mod.Alt, Mod.None, "Sair do jogo");

        Add(Keys.U, Mod.None, Mod.Ctrl, "Abre / fecha os upgrades");
        Add(Keys.U, Mod.Ctrl, Mod.None, "Abre / fixa os upgrades");
        Add(Keys.M, Mod.None, Mod.Ctrl, "Abre / fecha o menu");
        Add(Keys.M, Mod.Ctrl, Mod.None, "Abre / fixa o menu");
        Add(Keys.P, Mod.None, Mod.Ctrl, "Ativa / desativa a auto compra", Gate.AutoBuy, "Disponível depois de comprar o upgrade de auto compra");

        Add(Keys.C, Mod.Ctrl, Mod.Shift, "Abre as configurações");
        Add(Keys.C, Mod.Ctrl | Mod.Shift, Mod.None, "Abre / fecha a tela de controles");
        Add(Keys.C, Mod.Alt | Mod.Shift, Mod.Ctrl, "Mostra / oculta o painel de controles");
        Add(Keys.A, Mod.Ctrl, Mod.None, "Abre as conquistas");
        Add(Keys.E, Mod.Ctrl, Mod.None, "Abre os eventos");
        Add(Keys.S, Mod.Ctrl, Mod.None, "Abre as estatísticas");
        Add(Keys.I, Mod.Ctrl, Mod.Shift, "Abre as informações");
        Add(Keys.I, Mod.Ctrl | Mod.Shift, Mod.None, "Abre o inventário");
        Add(Keys.T, Mod.Ctrl, Mod.None, "Abre / fecha o console", Gate.Console, "Disponível depois de desbloquear o console");
        Add(Keys.L, Mod.Ctrl, Mod.None, "Volta para a tela inicial");

        Add(Keys.Tab, Mod.None, Mod.None, "Troca de filtro / aba dentro das telas");
        Add(Keys.Enter, Mod.None, Mod.None, "Seleciona a opção na tela inicial (Cima / Baixo escolhem)");
        Add(Keys.Left, Mod.None, Mod.None, "Página anterior (conquistas) / evento anterior (eventos)");
        Add(Keys.Right, Mod.None, Mod.None, "Próxima página (conquistas) / próximo evento (eventos)");
        Add(Keys.Up, Mod.None, Mod.None, "Sobe a seleção na tela inicial / rola para cima (estatísticas e configurações)");
        Add(Keys.Down, Mod.None, Mod.None, "Desce a seleção na tela inicial / rola para baixo (estatísticas e configurações)");
        Add(Keys.Home, Mod.None, Mod.None, "Primeiro evento (eventos) / volta ao topo (estatísticas e configurações)");
        Add(Keys.End, Mod.None, Mod.None, "Último evento (eventos) / vai ao fim (estatísticas e configurações)");
        Add(Keys.PageUp, Mod.None, Mod.None, "Rola meia tela para cima (estatísticas e configurações)");
        Add(Keys.PageDown, Mod.None, Mod.None, "Rola meia tela para baixo (estatísticas e configurações)");

        Add(Keys.Enter, Mod.None, Mod.None, "Executa o comando digitado (console)", Gate.Console, "Disponível depois de desbloquear o console");
        Add(Keys.Up, Mod.None, Mod.None, "Comando anterior do histórico (console)", Gate.Console, "Disponível depois de desbloquear o console");
        Add(Keys.Down, Mod.None, Mod.None, "Próximo comando do histórico (console)", Gate.Console, "Disponível depois de desbloquear o console");
        Add(Keys.PageUp, Mod.None, Mod.None, "Rola o texto do console para cima", Gate.Console, "Disponível depois de desbloquear o console");
        Add(Keys.PageDown, Mod.None, Mod.None, "Rola o texto do console para baixo", Gate.Console, "Disponível depois de desbloquear o console");

        Add(Keys.F3, Mod.None, Mod.None, "Segure e aperte B para mostrar a hitbox do botão");
        Add(Keys.B, Mod.F3, Mod.None, "Mostra / oculta a hitbox do botão (com F3 pressionado)");

        foreach (var key in new[] { Keys.LeftControl, Keys.RightControl })
        {
            Add(key, Mod.None, Mod.None, "Segure para ver os atalhos com Ctrl");
        }

        foreach (var key in new[] { Keys.LeftShift, Keys.RightShift })
        {
            Add(key, Mod.None, Mod.None, "Segure junto com Ctrl ou Alt para ver Ctrl + Shift + C e Alt + Shift + C");
        }

        foreach (var key in new[] { Keys.LeftAlt, Keys.RightAlt })
        {
            Add(key, Mod.None, Mod.None, "Segure para ver os atalhos com Alt");
        }

        return list.ToArray();
    }

    private static Dictionary<Keys, string> BuildKeyLabels()
    {
        var labels = new Dictionary<Keys, string>();

        foreach (var def in BuildKeyboard())
        {
            labels[def.Key] = def.Label;
        }

        return labels;
    }

    internal static bool IsKeyOnKeyboard(Keys key) => KeyLabelsByKey.ContainsKey(key);

    internal static string KeyLabel(Keys key)
    {
        switch (key)
        {
            case Keys.Up: return "Seta Cima";
            case Keys.Down: return "Seta Baixo";
            case Keys.Left: return "Seta Esquerda";
            case Keys.Right: return "Seta Direita";
            case Keys.Space: return "Espaço";
        }

        return KeyLabelsByKey.TryGetValue(key, out var label) && !string.IsNullOrEmpty(label) ? label : key.ToString();
    }

    internal static bool IsBuiltInReserved(Keys key, ShortcutModifiers modifiers, out string description)
    {
        Mod held = (Mod)((int)modifiers & 7);

        foreach (var builtIn in BuiltIns)
        {
            if (builtIn.Key == key && MatchesFlags(builtIn.Require, builtIn.Forbid, held))
            {
                description = builtIn.Desc;
                return true;
            }
        }

        description = null;
        return false;
    }

    private void BuildBindings()
    {
        _bindings.Clear();

        foreach (var builtIn in BuiltIns)
        {
            Func<bool> available = builtIn.Needs switch
            {
                Gate.AutoBuy => _autoBuyPurchased,
                Gate.Console => _consoleEnabled,
                _ => null,
            };

            AddBinding(builtIn.Key, builtIn.Require, builtIn.Forbid, builtIn.Desc, available, builtIn.LockedHint);
        }

        AddModBindings();
    }

    private void AddModBindings()
    {
        _modVersion = IShortcuts.Version;

        var mods = IShortcuts.Snapshot();
        _legend = mods.Count > 0 ? ModLegend : BaseLegend;

        foreach (var mod in mods)
        {
            ModRequirement(mod.Modifiers, out Mod require, out Mod forbid);

            Func<bool> available = mod.Available;
            Func<bool> safeAvailable = available == null ? null : () =>
            {
                try
                {
                    return available();
                }
                catch
                {
                    return false;
                }
            };

            string title = mod.Title ?? mod.Owner ?? string.Empty;
            string source = title.Length > MaxSourceChars ? title.Substring(0, MaxSourceChars - 2) + ".." : title;

            AddBinding(
                mod.Key,
                require,
                forbid,
                FontText.Safe(_font, mod.Description),
                safeAvailable,
                FontText.Safe(_font, mod.LockedHint),
                FontText.Safe(_font, source));
        }
    }

    private static void ModRequirement(ShortcutModifiers modifiers, out Mod require, out Mod forbid)
    {
        require = (Mod)(int)modifiers;
        forbid = Mod.F3;

        RequireFamily(ref require, ref forbid, Mod.Ctrl, Mod.LCtrl, Mod.RCtrl);
        RequireFamily(ref require, ref forbid, Mod.Shift, Mod.LShift, Mod.RShift);
        RequireFamily(ref require, ref forbid, Mod.Alt, Mod.LAlt, Mod.RAlt);
    }

    private static void RequireFamily(ref Mod require, ref Mod forbid, Mod any, Mod left, Mod right)
    {
        if ((require & left) != 0)
        {
            require |= any;
            forbid |= right;
        }
        else if ((require & right) != 0)
        {
            require |= any;
            forbid |= left;
        }
        else if ((require & any) == 0)
        {
            forbid |= any;
        }
    }

    private static string SideText(Mod require, Mod any, Mod left, Mod right, string name) =>
        (require & left) != 0 ? name + " Esq"
        : (require & right) != 0 ? name + " Dir"
        : (require & any) != 0 ? name
        : null;

    private void SyncModBindings()
    {
        if (_modVersion != IShortcuts.Version)
        {
            BuildBindings();
        }
    }

    private static Mod HeldMods(KeyboardState keyboard)
    {
        Mod held = Mod.None;

        if (keyboard.IsKeyDown(Keys.LeftControl)) held |= Mod.Ctrl | Mod.LCtrl;
        if (keyboard.IsKeyDown(Keys.RightControl)) held |= Mod.Ctrl | Mod.RCtrl;
        if (keyboard.IsKeyDown(Keys.LeftShift)) held |= Mod.Shift | Mod.LShift;
        if (keyboard.IsKeyDown(Keys.RightShift)) held |= Mod.Shift | Mod.RShift;
        if (keyboard.IsKeyDown(Keys.LeftAlt)) held |= Mod.Alt | Mod.LAlt;
        if (keyboard.IsKeyDown(Keys.RightAlt)) held |= Mod.Alt | Mod.RAlt;
        if (keyboard.IsKeyDown(Keys.F3)) held |= Mod.F3;

        return held;
    }

    private static bool MatchesFlags(Mod require, Mod forbid, Mod held) =>
        (held & require) == require && (held & forbid) == 0;

    private static bool Matches(Binding binding, Mod held) => MatchesFlags(binding.Require, binding.Forbid, held);

    private Binding ActiveBinding(Keys key, Mod held)
    {
        if (!_bindings.TryGetValue(key, out var list))
        {
            return null;
        }

        foreach (var binding in list)
        {
            if (Matches(binding, held))
            {
                return binding;
            }
        }

        return null;
    }

    private bool HasAnyBinding(Keys key) => _bindings.TryGetValue(key, out var list) && list.Count > 0;

    private static bool IsUsable(Binding binding)
    {
        if (binding.Available == null)
        {
            return true;
        }

        try
        {
            return binding.Available();
        }
        catch
        {
            return false;
        }
    }

    private int ChipWidth(string text, int height)
    {
        float scale = FitScale(text, height * 0.52f, 0f);
        return (int)Math.Ceiling(_font.MeasureString(text).X * scale + height * 0.8f);
    }

    private static List<(string Text, bool Chip)> RowParts(Binding binding, string keyLabel, bool hasBase)
    {
        var mods = new List<string>();

        string ctrl = SideText(binding.Require, Mod.Ctrl, Mod.LCtrl, Mod.RCtrl, "Ctrl");
        string shift = SideText(binding.Require, Mod.Shift, Mod.LShift, Mod.RShift, "Shift");
        string alt = SideText(binding.Require, Mod.Alt, Mod.LAlt, Mod.RAlt, "Alt");

        if (ctrl != null) mods.Add(ctrl);
        if (shift != null) mods.Add(shift);
        if (alt != null) mods.Add(alt);
        if ((binding.Require & Mod.F3) != 0) mods.Add("F3");

        var parts = new List<(string Text, bool Chip)>();

        if (mods.Count == 0)
        {
            parts.Add((keyLabel, true));
            return parts;
        }

        if (hasBase)
        {
            foreach (var mod in mods)
            {
                parts.Add(("+", false));
                parts.Add((mod, true));
            }
        }
        else
        {
            foreach (var mod in mods)
            {
                parts.Add((mod, true));
                parts.Add(("+", false));
            }

            parts.Add((keyLabel, true));
        }

        return parts;
    }

    private static bool IsArrow(Keys key) => key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right;

    private void Layout()
    {
        if (_layoutW == _width && _layoutH == _height)
        {
            return;
        }

        _layoutW = _width;
        _layoutH = _height;
        _c = CloseButtonLayout.Scale(_width, _height);
        _closeRect = CloseButtonLayout.Right(_width, _height);

        int margin = Math.Max(C(50), Math.Max(SafeArea.Left, SafeArea.Right));
        int areaTop = Math.Max(C(140), SafeArea.Top + C(110));
        int areaBottom = _height - Math.Max(C(30), SafeArea.Bottom);
        int areaH = Math.Max(1, areaBottom - areaTop);
        int bottomGap = C(26);
        int bottomH = C(190);

        float unitByWidth = (_width - margin * 2) / KeyboardUnitsWide;
        float unitByHeight = (areaH - bottomGap - bottomH) / KeyboardUnitsTall;
        _unit = Math.Max(10f, Math.Min(unitByWidth, unitByHeight));

        float kbWidth = KeyboardUnitsWide * _unit;
        float kbLeft = (_width - kbWidth) / 2f;
        float gap = Math.Max(1f, _unit * 0.06f);

        float contentH = KeyboardUnitsTall * _unit + bottomGap + bottomH;
        int top = (int)Math.Round(areaTop + Math.Max(0f, (areaH - contentH) / 2f));

        _keyRects = new Rectangle[_keys.Count];
        for (int i = 0; i < _keys.Count; i++)
        {
            var def = _keys[i];
            _keyRects[i] = new Rectangle(
                (int)Math.Round(kbLeft + def.X * _unit + gap),
                (int)Math.Round(top + def.Y * _unit + gap),
                Math.Max(4, (int)Math.Round(def.W * _unit - gap * 2f)),
                Math.Max(4, (int)Math.Round(_unit - gap * 2f)));
        }

        int bottomTop = (int)Math.Round(top + KeyboardUnitsTall * _unit + bottomGap);

        int mouseH = bottomH;
        int mouseW = (int)(mouseH * 0.60f);
        _mouseBody = new Rectangle((int)Math.Round(kbLeft), bottomTop, mouseW, mouseH);

        int pad = Math.Max(2, mouseW / 16);
        int buttonW = (mouseW - pad * 3) / 2;
        int buttonH = (int)(mouseH * 0.44f);
        _leftBtn = new Rectangle(_mouseBody.X + pad, _mouseBody.Y + pad, buttonW, buttonH);
        _rightBtn = new Rectangle(_mouseBody.X + pad * 2 + buttonW, _mouseBody.Y + pad, buttonW, buttonH);

        int wheelW = Math.Max(4, mouseW / 8);
        int wheelH = Math.Max(8, (int)(mouseH * 0.20f));
        _wheel = new Rectangle(_mouseBody.Center.X - wheelW / 2, _mouseBody.Y + pad + (buttonH - wheelH) / 2, wheelW, wheelH);

        int cardX = _mouseBody.Right + C(26);
        int cardRight = (int)Math.Round(kbLeft + kbWidth);
        _cardRect = new Rectangle(cardX, bottomTop, Math.Max(C(200), cardRight - cardX), bottomH);
    }

    private bool JustPressed(Keys key) => _keyboard.IsKeyDown(key) && !_previousKeyboard.IsKeyDown(key);

    public void Update(MouseState mouseState, KeyboardState keyboardState)
    {
        if (!Visible)
        {
            _mouse = _previousMouse = mouseState;
            _keyboard = _previousKeyboard = keyboardState;
            return;
        }

        _previousMouse = _mouse;
        _previousKeyboard = _keyboard;
        _mouse = mouseState;
        _keyboard = keyboardState;

        SyncModBindings();
        Layout();

        bool altHeld = _keyboard.IsKeyDown(Keys.LeftAlt) || _keyboard.IsKeyDown(Keys.RightAlt);

        bool ctrlHeld = _keyboard.IsKeyDown(Keys.LeftControl) || _keyboard.IsKeyDown(Keys.RightControl);
        bool shiftHeld = _keyboard.IsKeyDown(Keys.LeftShift) || _keyboard.IsKeyDown(Keys.RightShift);

        if (JustPressed(Keys.Escape) || (altHeld && JustPressed(Keys.F4)) || (ctrlHeld && shiftHeld && JustPressed(Keys.C)))
        {
            Hide();
            return;
        }

        long now = Environment.TickCount64;

        if (!OperatingSystem.IsAndroid())
        {
            foreach (var def in _keys)
            {
                if (JustPressed(def.Key))
                {
                    _lastPressed = def.Key;
                    _lastPressedAtMs = now;
                    _heldOrder.Remove(def.Key);
                    _heldOrder.Add(def.Key);
                }
            }

            int heldBefore = _heldOrder.Count;
            _heldOrder.RemoveAll(held => !_keyboard.IsKeyDown(held));

            if (_heldOrder.Count < heldBefore && _heldOrder.Count > 0)
            {
                _lastPressed = _heldOrder[_heldOrder.Count - 1];
                _lastPressedAtMs = now;
            }

            int wheelDelta = _mouse.ScrollWheelValue - _previousMouse.ScrollWheelValue;
            if (wheelDelta != 0)
            {
                _wheelDirection = Math.Sign(wheelDelta);
                _wheelFlashUntilMs = now + 350;
            }

            var point = new Point(_mouse.X, _mouse.Y);

            _hoverKey = null;
            for (int i = 0; i < _keys.Count; i++)
            {
                if (_keyRects[i].Contains(point))
                {
                    _hoverKey = _keys[i].Key;
                    break;
                }
            }

            _hoverPart = MousePart.None;
            if (_wheel.Contains(point)) _hoverPart = MousePart.Middle;
            else if (_leftBtn.Contains(point)) _hoverPart = MousePart.Left;
            else if (_rightBtn.Contains(point)) _hoverPart = MousePart.Right;
            else if (_mouseBody.Contains(point)) _hoverPart = MousePart.Scroll;
        }

        bool pressed = _mouse.LeftButton == ButtonState.Pressed;
        bool justClicked = pressed && _previousMouse.LeftButton == ButtonState.Released;
        bool justReleased = !pressed && _previousMouse.LeftButton == ButtonState.Pressed;

        int hit = _tap.Update(pressed, justClicked, justReleased, new Point(_mouse.X, _mouse.Y), p => _closeRect.Contains(p) ? 0 : -1);

        if (hit == 0)
        {
            Hide();
        }
    }

    private void DrawText(SpriteBatch sb, string text, Vector2 position, Color color, float scale)
    {
        sb.DrawString(_font, text, position, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    private void DrawBoldText(SpriteBatch sb, string text, Vector2 position, Color color, float scale)
    {
        DrawText(sb, text, position + new Vector2(1f, 0f), color, scale);
        DrawText(sb, text, position, color, scale);
    }

    private void DrawCenteredText(SpriteBatch sb, string text, float centerX, float y, Color color, float scale)
    {
        float w = _font.MeasureString(text).X * scale;
        DrawText(sb, text, new Vector2(centerX - w / 2f, y), color, scale);
    }

    private float FitScale(string text, float height, float maxWidth)
    {
        float scale = height / Math.Max(1, _font.LineSpacing);
        float width = _font.MeasureString(text).X * scale;

        if (maxWidth > 0f && width > maxWidth)
        {
            scale *= maxWidth / width;
        }

        return scale;
    }

    private static void DrawRoundedRectWithBorder(SpriteBatch sb, Rectangle rect, Color fill, Color border, int radius, int thickness)
    {
        ShapeRenderer.DrawRoundedRectangle(sb, rect, border, radius);

        var inner = new Rectangle(
            rect.X + thickness,
            rect.Y + thickness,
            Math.Max(0, rect.Width - thickness * 2),
            Math.Max(0, rect.Height - thickness * 2));

        ShapeRenderer.DrawRoundedRectangle(sb, inner, fill, Math.Max(0, radius - thickness));
    }

    private static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, MathHelper.Clamp(t, 0f, 1f));

    private int DrawChip(SpriteBatch sb, string text, int x, int y, int height, Color color, bool dimmed)
    {
        float scale = FitScale(text, height * 0.52f, 0f);
        float textW = _font.MeasureString(text).X * scale;
        int width = (int)Math.Ceiling(textW + height * 0.8f);

        Color border = dimmed ? Mix(color, Color.White, 0.55f) : color;
        Color face = dimmed ? new Color(240, 240, 244) : Color.White;
        Color textColor = dimmed ? MuteColor : Mix(color, Color.Black, 0.25f);

        var rect = new Rectangle(x, y, width, height);
        DrawRoundedRectWithBorder(sb, rect, face, border, height / 3, Math.Max(1, height / 14));
        DrawText(sb, text, new Vector2(x + (width - textW) / 2f, y + (height - _font.LineSpacing * scale) / 2f), textColor, scale);

        return width;
    }

    public void Draw(SpriteBatch sb, MouseState mouseState)
    {
        if (!Visible)
        {
            return;
        }

        var viewport = sb.GraphicsDevice.Viewport;
        if (viewport.Width > 0 && viewport.Height > 0 && (viewport.Width != _width || viewport.Height != _height))
        {
            Resize(viewport.Width, viewport.Height);
        }

        SyncModBindings();
        Layout();

        ShapeRenderer.DrawFilledRectangle(sb, new Rectangle(0, 0, _width, _height), BgColor);

        if (OperatingSystem.IsAndroid())
        {
            DrawTouchCards(sb);
        }
        else
        {
            DrawKeyboard(sb);
            DrawMouse(sb);
            DrawCard(sb);
        }

        DrawHeader(sb);
    }

    private void DrawHeader(SpriteBatch sb)
    {
        float titleScale = TitleBaseScale * _c;
        float titleY = CloseButtonLayout.HeaderCenterY(_width, _height) - _font.LineSpacing * titleScale / 2f;
        DrawCenteredText(sb, "Controles", _width / 2f, titleY, TextColor, titleScale);

        string subtitle = OperatingSystem.IsAndroid()
            ? "Como jogar no celular"
            : "Aperte teclas, clique ou passe o mouse. Segure Ctrl, Shift, Alt ou F3 para ver as combinações.";

        float subtitleScale = FitScale(subtitle, C(22), _width - C(240));
        DrawCenteredText(sb, subtitle, _width / 2f, titleY + _font.LineSpacing * titleScale + C(4), SubtitleColor, subtitleScale);

        if (_closeIconTexture != null)
        {
            sb.Draw(_closeIconTexture, _closeRect, Color.White);
            return;
        }

        ShapeRenderer.DrawRoundedRectangle(sb, _closeRect, CloseFallbackColor, C(8));
        ShapeRenderer.DrawX(sb, _closeRect.Center.ToVector2(), 22f * _c, Color.White, Math.Max(1, C(2)));
    }

    private void DrawKeyboard(SpriteBatch sb)
    {
        Mod held = HeldMods(_keyboard);
        bool anyHeld = held != Mod.None;

        var heldKeys = new List<Keys>();

        foreach (var def in _keys)
        {
            if (!IsModifierKey(def.Key) && _keyboard.IsKeyDown(def.Key))
            {
                heldKeys.Add(def.Key);
            }
        }
        int depth = Math.Max(2, (int)Math.Round(_unit * 0.07f));
        int radius = Math.Max(3, (int)Math.Round(_unit * 0.16f));

        for (int i = 0; i < _keys.Count; i++)
        {
            var def = _keys[i];
            Rectangle rect = _keyRects[i];

            bool down = _keyboard.IsKeyDown(def.Key);
            bool hover = _hoverKey == def.Key;

            Binding active = ActiveBinding(def.Key, held);
            bool current = active != null && IsUsable(active);

            Binding shown = null;
            bool locked = false;

            if (_bindings.TryGetValue(def.Key, out var keyList) && keyList.Count > 0)
            {
                shown = current ? active : keyList.Find(IsUsable);

                if (shown == null)
                {
                    locked = true;
                    shown = keyList[0];
                }
            }

            Color face;
            Color textColor;

            if (shown == null)
            {
                face = NeutralFace;
                textColor = NeutralText;
            }
            else
            {
                Color baseColor = shown.Source != null ? ModColor : BoundColor;

                if (locked)
                {
                    face = Mix(NeutralFace, baseColor, 0.22f);
                    textColor = baseColor;
                }
                else
                {
                    face = baseColor;
                    textColor = Color.White;
                }
            }

            if (down)
            {
                face = Mix(face, Color.White, 0.35f);
            }

            Color side = Mix(face, Color.Black, 0.28f);

            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(rect.X, rect.Y + depth, rect.Width, rect.Height), side, radius);

            var top = new Rectangle(rect.X, rect.Y + (down ? depth : 0), rect.Width, rect.Height);

            bool isModKey = IsModifierKey(def.Key);
            bool completes = isModKey && heldKeys.Count > 0 && CompletesCombo(def.Key, heldKeys, held);
            bool glow = hover || (current && anyHeld && !isModKey) || completes;
            if (glow)
            {
                var outline = new Rectangle(top.X - 2, top.Y - 2, top.Width + 4, top.Height + 4);
                ShapeRenderer.DrawRoundedRectangle(sb, outline, Color.White, radius + 2);
            }

            ShapeRenderer.DrawRoundedRectangle(sb, top, face, radius);

            if (IsArrow(def.Key))
            {
                DrawArrowGlyph(sb, def.Key, top, textColor);
            }
            else if (!string.IsNullOrEmpty(def.Label))
            {
                float scale = FitScale(def.Label, _unit * 0.30f, top.Width * 0.84f);
                Vector2 size = _font.MeasureString(def.Label) * scale;
                DrawText(sb, def.Label, new Vector2(top.X + (top.Width - size.X) / 2f, top.Y + (top.Height - size.Y) / 2f), textColor, scale);
            }
        }
    }

    private static void DrawArrowGlyph(SpriteBatch sb, Keys key, Rectangle rect, Color color)
    {
        Vector2 c = rect.Center.ToVector2();
        float s = Math.Min(rect.Width, rect.Height) * 0.22f;

        Vector2[] points = key switch
        {
            Keys.Up => new[] { new Vector2(c.X, c.Y - s), new Vector2(c.X - s, c.Y + s * 0.8f), new Vector2(c.X + s, c.Y + s * 0.8f) },
            Keys.Down => new[] { new Vector2(c.X, c.Y + s), new Vector2(c.X - s, c.Y - s * 0.8f), new Vector2(c.X + s, c.Y - s * 0.8f) },
            Keys.Left => new[] { new Vector2(c.X - s, c.Y), new Vector2(c.X + s * 0.8f, c.Y - s), new Vector2(c.X + s * 0.8f, c.Y + s) },
            _ => new[] { new Vector2(c.X + s, c.Y), new Vector2(c.X - s * 0.8f, c.Y - s), new Vector2(c.X - s * 0.8f, c.Y + s) },
        };

        ShapeRenderer.DrawFilledPolygon(sb, points, color);
    }

    private bool PartEnabled(MousePart part) => part switch
    {
        MousePart.Left => _getToggle("Clique Esquerdo"),
        MousePart.Right => _getToggle("Clique Direito"),
        MousePart.Middle => _getToggle("Clique Botão do Meio"),
        MousePart.Scroll => _getToggle("Rolagem do Mouse"),
        _ => true,
    };

    private void DrawMouse(SpriteBatch sb)
    {
        long now = Environment.TickCount64;
        bool leftDown = _mouse.LeftButton == ButtonState.Pressed;
        bool rightDown = _mouse.RightButton == ButtonState.Pressed;
        bool middleDown = _mouse.MiddleButton == ButtonState.Pressed;
        bool scrolling = now < _wheelFlashUntilMs;

        int pad = Math.Max(2, _mouseBody.Width / 16);
        int press = Math.Max(1, C(2));

        Color disabled = new(206, 206, 216);
        Color wheelBase = new(196, 196, 212);

        Color ButtonTint(bool down, MousePart part)
        {
            if (!PartEnabled(part)) return disabled;
            if (down) return PressColor;
            return _hoverPart == part ? Mix(Color.White, PressColor, 0.30f) : Color.White;
        }

        MouseArt.Draw(sb, MouseArt.Body, _mouseBody, Color.White, _mouseBody, pad);

        var left = _leftBtn;
        var right = _rightBtn;

        if (leftDown && PartEnabled(MousePart.Left)) left.Y += press;
        if (rightDown && PartEnabled(MousePart.Right)) right.Y += press;

        MouseArt.Draw(sb, MouseArt.LeftButton, left, ButtonTint(leftDown, MousePart.Left), _mouseBody, pad);
        MouseArt.Draw(sb, MouseArt.RightButton, right, ButtonTint(rightDown, MousePart.Right), _mouseBody, pad);

        Color wheelTint;

        if (!PartEnabled(MousePart.Middle) && !PartEnabled(MousePart.Scroll))
        {
            wheelTint = new Color(214, 214, 224);
        }
        else if (middleDown || scrolling)
        {
            wheelTint = PressColor;
        }
        else
        {
            wheelTint = _hoverPart == MousePart.Middle ? Mix(wheelBase, PressColor, 0.45f) : wheelBase;
        }

        MouseArt.Draw(sb, MouseArt.Wheel, _wheel, wheelTint, _mouseBody, pad);

        if (scrolling)
        {
            float s = _wheel.Width * 0.9f;
            float cx = _wheel.Center.X;
            Vector2[] arrow = _wheelDirection > 0
                ? new[] { new Vector2(cx, _wheel.Y - s * 1.5f), new Vector2(cx - s, _wheel.Y - s * 0.4f), new Vector2(cx + s, _wheel.Y - s * 0.4f) }
                : new[] { new Vector2(cx, _wheel.Bottom + s * 1.5f), new Vector2(cx - s, _wheel.Bottom + s * 0.4f), new Vector2(cx + s, _wheel.Bottom + s * 0.4f) };
            ShapeRenderer.DrawFilledPolygon(sb, arrow, PressColor);
        }
    }

    private enum InfoKind
    {
        Idle,
        Key,
        Modifier,
        Mouse,
    }

    private static Mod ModifierOf(Keys key) => key switch
    {
        Keys.LeftControl or Keys.RightControl => Mod.Ctrl,
        Keys.LeftShift or Keys.RightShift => Mod.Shift,
        Keys.LeftAlt or Keys.RightAlt => Mod.Alt,
        Keys.F3 => Mod.F3,
        _ => Mod.None,
    };

    private List<(Keys Key, Binding Binding)> ModifierBindings(Mod flag)
    {
        var result = new List<(Keys Key, Binding Binding)>();

        if (flag == Mod.None)
        {
            return result;
        }

        foreach (var def in _keys)
        {
            if (!_bindings.TryGetValue(def.Key, out var list))
            {
                continue;
            }

            foreach (var binding in list)
            {
                if ((binding.Require & flag) != 0)
                {
                    result.Add((def.Key, binding));
                }
            }
        }

        return result;
    }

    private int ModifierRowsPerColumn(int rowH) => Math.Max(1, (_cardRect.Height - C(18) * 2 + 2) / rowH);

    private InfoKind ResolveInfo(out Keys key, out MousePart part)
    {
        InfoKind kind = ResolveInfoCore(out key, out part);

        if (kind == InfoKind.Key && ModifierOf(key) != Mod.None)
        {
            return InfoKind.Modifier;
        }

        return kind;
    }

    private InfoKind ResolveInfoCore(out Keys key, out MousePart part)
    {
        long now = Environment.TickCount64;

        Keys? shownKey = null;

        for (int i = _heldOrder.Count - 1; i >= 0; i--)
        {
            if (HasAnyBinding(_heldOrder[i]))
            {
                shownKey = _heldOrder[i];
                break;
            }
        }

        if (!shownKey.HasValue
            && _lastPressed.HasValue
            && HasAnyBinding(_lastPressed.Value)
            && now - _lastPressedAtMs < 1800)
        {
            shownKey = _lastPressed;
        }

        bool recentKey = shownKey.HasValue;

        key = Keys.None;
        part = MousePart.None;

        Mod held = HeldMods(_keyboard);

        if (_hoverKey.HasValue && HasAnyBinding(_hoverKey.Value))
        {
            key = _hoverKey.Value;
            return InfoKind.Key;
        }

        if (_hoverPart != MousePart.None)
        {
            part = _hoverPart;
            return InfoKind.Mouse;
        }

        if (recentKey)
        {
            key = shownKey.Value;
            return InfoKind.Key;
        }

        if (_mouse.LeftButton == ButtonState.Pressed || _mouse.RightButton == ButtonState.Pressed || _mouse.MiddleButton == ButtonState.Pressed)
        {
            part = _mouse.LeftButton == ButtonState.Pressed ? MousePart.Left
                : _mouse.RightButton == ButtonState.Pressed ? MousePart.Right
                : MousePart.Middle;
            return InfoKind.Mouse;
        }

        if (now < _wheelFlashUntilMs)
        {
            part = MousePart.Scroll;
            return InfoKind.Mouse;
        }

        return InfoKind.Idle;
    }

    private static string MouseDesc(MousePart part) =>
        part == MousePart.Scroll ? "Role a rodinha sobre o botão para ganhar pontos" : "Clique no botão para ganhar pontos";

    private int ContentHeight(Rectangle area)
    {
        InfoKind kind = ResolveInfo(out Keys key, out MousePart part);

        if (kind == InfoKind.Key)
        {
            int chipH = Math.Max(14, C(30));
            int rowH = Math.Max(chipH + 6, C(38));
            int rows = Math.Min(_bindings[key].Count, Math.Max(0, (area.Height + 2) / rowH));
            return rows * rowH;
        }

        if (kind == InfoKind.Modifier)
        {
            int chipH = Math.Max(14, C(30));
            int rowH = Math.Max(chipH + 6, C(38));
            int total = ModifierBindings(ModifierOf(key)).Count;
            SplitColumns(total, ModifierRowsPerColumn(rowH), out _, out int perCol);
            return perCol * rowH;
        }

        if (kind == InfoKind.Mouse)
        {
            int chipH = Math.Max(14, C(30));
            string desc = MouseDesc(part);
            float descScale = FitScale(desc, chipH * 0.66f, area.Width);
            return chipH + C(16) + (int)Math.Ceiling(_font.LineSpacing * descScale);
        }

        return IdleHeight(area);
    }

    private int IdleHeight(Rectangle area)
    {
        int chipH = Math.Max(14, C(28));
        int dot = Math.Max(8, C(18));

        int rows = 1;
        int x = 0;

        foreach (var (name, _) in _legend)
        {
            float scale = FitScale(name, chipH * 0.60f, 0f);
            float textW = _font.MeasureString(name).X * scale;
            int itemW = (int)(dot + C(8) + textW + C(22));

            if (x + itemW - C(22) > area.Width && x > 0)
            {
                x = 0;
                rows++;
            }

            x += itemW;
        }

        return rows * chipH + (rows - 1) * C(8);
    }

    private static bool IsModifierKey(Keys key) => ModifierOf(key) != Mod.None;

    private bool CompletesCombo(Keys modKey, List<Keys> heldKeys, Mod held)
    {
        Mod flag = ModifierOf(modKey);

        if (flag == Mod.None)
        {
            return false;
        }

        Mod side = modKey switch
        {
            Keys.LeftControl => Mod.LCtrl,
            Keys.RightControl => Mod.RCtrl,
            Keys.LeftShift => Mod.LShift,
            Keys.RightShift => Mod.RShift,
            Keys.LeftAlt => Mod.LAlt,
            Keys.RightAlt => Mod.RAlt,
            _ => Mod.None,
        };

        Mod other = modKey switch
        {
            Keys.LeftControl => Mod.RCtrl,
            Keys.RightControl => Mod.LCtrl,
            Keys.LeftShift => Mod.RShift,
            Keys.RightShift => Mod.LShift,
            Keys.LeftAlt => Mod.RAlt,
            Keys.RightAlt => Mod.LAlt,
            _ => Mod.None,
        };

        foreach (var heldKey in heldKeys)
        {
            if (!_bindings.TryGetValue(heldKey, out var list))
            {
                continue;
            }

            foreach (var binding in list)
            {
                if ((binding.Require & flag) == 0 || (binding.Forbid & held) != 0 || !IsUsable(binding))
                {
                    continue;
                }

                if ((binding.Require & other) != 0 && (binding.Require & side) == 0)
                {
                    continue;
                }

                return true;
            }
        }

        return false;
    }

    private static void SplitColumns(int total, int maxPerColumn, out int cols, out int perColumn)
    {
        maxPerColumn = Math.Max(1, maxPerColumn);
        cols = Math.Max(1, (total + maxPerColumn - 1) / maxPerColumn);
        perColumn = Math.Max(1, (total + cols - 1) / cols);
    }

    private void DrawCard(SpriteBatch sb)
    {
        int radius = C(18);
        int pad = C(18);

        var fullInner = new Rectangle(_cardRect.X + pad, _cardRect.Y + pad, _cardRect.Width - pad * 2, _cardRect.Height - pad * 2);

        InfoKind kind = ResolveInfo(out Keys key, out MousePart part);
        int contentH = ContentHeight(fullInner);
        int contentW = Math.Clamp(ContentWidth(fullInner, kind, key, part), 1, Math.Max(1, fullInner.Width));

        int cardH = Math.Clamp(contentH + pad * 2, Math.Min(C(80), _cardRect.Height), _cardRect.Height);
        int cardW = Math.Clamp(contentW + pad * 2, Math.Min(C(240), _cardRect.Width), _cardRect.Width);
        var card = new Rectangle(_cardRect.X, _cardRect.Y + (_cardRect.Height - cardH) / 2, cardW, cardH);

        int spareX = Math.Max(0, (cardW - pad * 2 - contentW) / 2);
        int spareY = Math.Max(0, (cardH - pad * 2 - contentH) / 2);
        int yOff = (kind == InfoKind.Key || kind == InfoKind.Modifier) ? C(3) : 0;
        var inner = new Rectangle(card.X + pad + spareX, card.Y + pad + spareY + yOff, contentW, contentH);

        DrawRoundedRectWithBorder(sb, card, CardFill, CardBorder, radius, Math.Max(2, C(2)));

        if (kind == InfoKind.Key)
        {
            DrawKeyInfo(sb, inner, key);
        }
        else if (kind == InfoKind.Modifier)
        {
            DrawModifierInfo(sb, inner, key);
        }
        else if (kind == InfoKind.Mouse)
        {
            DrawMouseInfo(sb, inner, part);
        }
        else
        {
            DrawIdleInfo(sb, inner);
        }
    }

    private static string MouseName(MousePart part) => part switch
    {
        MousePart.Left => "Clique Esquerdo",
        MousePart.Right => "Clique Direito",
        MousePart.Middle => "Clique da rodinha",
        _ => "Rolagem da rodinha",
    };

    private int ContentWidth(Rectangle area, InfoKind kind, Keys key, MousePart part)
    {
        int chipH = Math.Max(14, C(30));
        int rowH = Math.Max(chipH + 6, C(38));

        switch (kind)
        {
            case InfoKind.Key:
                return ColumnWidths(BuildKeyColumns(key, Math.Max(0, (area.Height + 2) / rowH)), area.Width, out _);

            case InfoKind.Modifier:
                return ColumnWidths(BuildModifierColumns(key, rowH), area.Width, out _);

            case InfoKind.Mouse:
            {
                bool enabled = PartEnabled(part);
                string status = enabled ? "Ativado" : "Desativado nas configurações";
                float statusScale = FitScale(status, chipH * 0.55f, 0f);
                int top = ChipWidth(MouseName(part), chipH) + C(20) + (int)Math.Ceiling(_font.MeasureString(status).X * statusScale);

                string desc = MouseDesc(part);
                float descScale = FitScale(desc, chipH * 0.66f, 0f);
                int bottom = (int)Math.Ceiling(_font.MeasureString(desc).X * descScale) + 2;

                return Math.Min(area.Width, Math.Max(top, bottom));
            }

            default:
            {
                int idleChipH = Math.Max(14, C(28));
                int dot = Math.Max(8, C(18));
                int total = 0;

                foreach (var (name, _) in _legend)
                {
                    float scale = FitScale(name, idleChipH * 0.60f, 0f);
                    float textW = _font.MeasureString(name).X * scale;
                    total += (int)(dot + C(8) + textW + C(22));
                }

                return Math.Min(area.Width, total - C(22) + 2);
            }
        }
    }

    private int PrefixWidth(List<(string Text, bool Chip)> parts, int chipH)
    {
        float sepScale = FitScale("+", chipH * 0.70f, 0f);
        int gap = C(6);
        int w = 0;

        foreach (var (text, chip) in parts)
        {
            w += (chip ? ChipWidth(text, chipH) : (int)Math.Ceiling(_font.MeasureString(text).X * sepScale)) + gap;
        }

        return w - gap;
    }

    private static string RowDesc(Binding binding) =>
        IsUsable(binding) || string.IsNullOrEmpty(binding.LockedHint) ? binding.Desc : binding.LockedHint;

    private int RowWidth(RowItem item, int chipH)
    {
        float sepScale = FitScale("+", chipH * 0.70f, 0f);
        int colonW = (int)Math.Ceiling(_font.MeasureString(":").X * sepScale);
        int w = PrefixWidth(item.Parts, chipH) + C(3) + colonW + C(12);

        if (item.Binding.Source != null)
        {
            w += ChipWidth(item.Binding.Source, chipH) + C(10);
        }

        string desc = RowDesc(item.Binding);
        float scale = FitScale(desc, chipH * 0.62f, 0f);
        return w + (int)Math.Ceiling(_font.MeasureString(desc).X * scale);
    }

    private void DrawBindingRow(SpriteBatch sb, RowItem item, Rectangle row, bool highlight)
    {
        var binding = item.Binding;
        Color accent = BoundColor;
        int chipH = Math.Max(14, C(30));
        int gap = C(6);
        float sepScale = FitScale("+", chipH * 0.70f, 0f);
        float sepH = _font.LineSpacing * sepScale;
        int colonW = (int)Math.Ceiling(_font.MeasureString(":").X * sepScale);

        bool usable = IsUsable(binding);

        if (highlight && usable)
        {
            ShapeRenderer.DrawRoundedRectangle(sb, new Rectangle(row.X - C(6), row.Y - C(3), row.Width + C(12), row.Height), Mix(accent, Color.White, 0.86f), C(10));
        }

        int cx = row.X;
        int chipY = row.Y + (row.Height - chipH) / 2 - C(3);
        Color sepColor = usable ? TextColor : MuteColor;

        foreach (var (text, chip) in item.Parts)
        {
            if (chip)
            {
                cx += DrawChip(sb, text, cx, chipY, chipH, accent, !usable) + gap;
            }
            else
            {
                DrawText(sb, text, new Vector2(cx, chipY + (chipH - sepH) / 2f), sepColor, sepScale);
                cx += (int)Math.Ceiling(_font.MeasureString(text).X * sepScale) + gap;
            }
        }

        int colonX = cx - gap + C(3);
        DrawText(sb, ":", new Vector2(colonX, chipY + (chipH - sepH) / 2f), sepColor, sepScale);

        int dx = colonX + colonW + C(12);

        if (binding.Source != null)
        {
            dx += DrawChip(sb, binding.Source, dx, chipY, chipH, ModColor, !usable) + C(10);
        }

        string desc = RowDesc(binding);
        float scale = FitScale(desc, chipH * 0.62f, row.Right - dx);
        DrawText(sb, desc, new Vector2(dx, chipY + (chipH - _font.LineSpacing * scale) / 2f), usable ? TextColor : MuteColor, scale);
    }

    private int ColumnWidths(List<List<RowItem>> columns, int maxWidth, out int[] widths)
    {
        int chipH = Math.Max(14, C(30));
        int colGap = C(64);

        widths = new int[columns.Count];
        int total = colGap * Math.Max(0, columns.Count - 1);

        for (int c = 0; c < columns.Count; c++)
        {
            foreach (var item in columns[c])
            {
                widths[c] = Math.Max(widths[c], RowWidth(item, chipH));
            }

            total += widths[c];
        }

        if (maxWidth > 0 && total > maxWidth && columns.Count > 0)
        {
            int equal = Math.Max(1, (maxWidth - colGap * (columns.Count - 1)) / columns.Count);

            for (int c = 0; c < widths.Length; c++)
            {
                widths[c] = equal;
            }

            total = equal * columns.Count + colGap * (columns.Count - 1);
        }

        return total;
    }

    private void DrawColumns(SpriteBatch sb, Rectangle area, List<List<RowItem>> columns, Mod held, bool highlightCurrent)
    {
        int chipH = Math.Max(14, C(30));
        int rowH = Math.Max(chipH + 6, C(38));
        int colGap = C(64);

        int total = ColumnWidths(columns, area.Width, out int[] widths);
        int x = area.X + Math.Max(0, (area.Width - total) / 2);

        for (int c = 0; c < columns.Count; c++)
        {
            int y = area.Y;

            foreach (var item in columns[c])
            {
                DrawBindingRow(sb, item, new Rectangle(x, y, widths[c], rowH), highlightCurrent && Matches(item.Binding, held));
                y += rowH;
            }

            x += widths[c] + colGap;
        }
    }

    private List<List<RowItem>> BuildKeyColumns(Keys key, int maxRows)
    {
        var list = _bindings[key];
        string keyLabel = KeyLabel(key);
        bool hasBase = list.Exists(b => b.Require == Mod.None);
        int count = Math.Min(list.Count, Math.Max(0, maxRows));

        var column = new List<RowItem>(count);

        for (int i = 0; i < count; i++)
        {
            column.Add(new RowItem(list[i], RowParts(list[i], keyLabel, hasBase)));
        }

        return new List<List<RowItem>> { column };
    }

    private List<List<RowItem>> BuildModifierColumns(Keys key, int rowH)
    {
        var items = ModifierBindings(ModifierOf(key));
        var columns = new List<List<RowItem>>();

        if (items.Count == 0)
        {
            return columns;
        }

        SplitColumns(items.Count, ModifierRowsPerColumn(rowH), out int cols, out int perCol);

        for (int c = 0; c < cols; c++)
        {
            int start = c * perCol;
            int n = Math.Min(perCol, items.Count - start);

            if (n <= 0)
            {
                break;
            }

            var column = new List<RowItem>(n);

            for (int i = 0; i < n; i++)
            {
                var (itemKey, binding) = items[start + i];
                column.Add(new RowItem(binding, RowParts(binding, KeyLabel(itemKey), false)));
            }

            columns.Add(column);
        }

        return columns;
    }

    private void DrawKeyInfo(SpriteBatch sb, Rectangle area, Keys key)
    {
        int chipH = Math.Max(14, C(30));
        int rowH = Math.Max(chipH + 6, C(38));

        DrawColumns(sb, area, BuildKeyColumns(key, (area.Height + 2) / rowH), HeldMods(_keyboard), true);
    }

    private void DrawModifierInfo(SpriteBatch sb, Rectangle area, Keys key)
    {
        int chipH = Math.Max(14, C(30));
        int rowH = Math.Max(chipH + 6, C(38));

        DrawColumns(sb, area, BuildModifierColumns(key, rowH), Mod.None, false);
    }

    private void DrawMouseInfo(SpriteBatch sb, Rectangle area, MousePart part)
    {
        Color accent = PressColor;
        int chipH = Math.Max(14, C(30));

        string name = MouseName(part);

        string desc = MouseDesc(part);
        bool enabled = PartEnabled(part);

        int w = DrawChip(sb, name, area.X, area.Y, chipH, accent, !enabled);

        string status = enabled ? "Ativado" : "Desativado nas configurações";
        float statusScale = FitScale(status, chipH * 0.55f, area.Width - w - C(20));
        DrawBoldText(sb, status, new Vector2(area.X + w + C(12), area.Y + (chipH - _font.LineSpacing * statusScale) / 2f), enabled ? OnColor : MuteColor, statusScale);

        float descScale = FitScale(desc, chipH * 0.66f, area.Width);
        DrawText(sb, desc, new Vector2(area.X, area.Y + chipH + C(16)), enabled ? TextColor : MuteColor, descScale);
    }

    private void DrawIdleInfo(SpriteBatch sb, Rectangle area)
    {
        int chipH = Math.Max(14, C(28));

        int y = area.Y;
        int x = area.X;
        int dot = Math.Max(8, C(18));

        foreach (var (name, color) in _legend)
        {
            float scale = FitScale(name, chipH * 0.60f, 0f);
            float textW = _font.MeasureString(name).X * scale;
            int itemW = (int)(dot + C(8) + textW + C(22));

            if (x + itemW - C(22) > area.Right && x > area.X)
            {
                x = area.X;
                y += chipH + C(8);
            }

            DrawRoundedRectWithBorder(sb, new Rectangle(x, y + (chipH - dot) / 2, dot, dot), color, NeutralText, dot / 3, Math.Max(1, dot / 9));
            DrawText(sb, name, new Vector2(x + dot + C(8), y + (chipH - _font.LineSpacing * scale) / 2f), TextColor, scale);
            x += itemW;
        }
    }

    private void DrawTouchCards(SpriteBatch sb)
    {
        bool mouseSeen = RawTouch.MouseActive;
        bool touchSeen = !mouseSeen;

        var cards = new List<(string Title, string Desc, int Icon)>();

        if (touchSeen)
        {
            cards.Add(("Toque", "Toque no botão para ganhar pontos.", 0));

            if (_getToggle("Multitoque"))
            {
                cards.Add(("Vários dedos", "Use mais de um dedo ao mesmo tempo: todos contam.", 1));
            }
        }

        if (mouseSeen)
        {
            if (_getToggle("Clique Esquerdo"))
            {
                cards.Add(("Clique esquerdo", "Clique no botão com o mouse para ganhar pontos.", 4));
            }

            if (_getToggle("Clique Direito"))
            {
                cards.Add(("Clique direito", "Clique com o botão direito do mouse no botão para ganhar pontos.", 4));
            }

            if (_getToggle("Clique Botão do Meio"))
            {
                cards.Add(("Clique da rodinha", "Aperte a rodinha do mouse sobre o botão para ganhar pontos.", 4));
            }

            if (_getToggle("Rolagem do Mouse"))
            {
                cards.Add(("Rolagem da rodinha", "Role a rodinha sobre o botão para ganhar pontos.", 4));
            }
        }

        cards.Add(("Segurar o ícone", "Segure o ícone de upgrades ou do menu por um instante para deixar o menu fixo.", 2));
        cards.Add(("Botão voltar", "Fecha menus e telas.", 3));

        int margin = Math.Max(C(50), Math.Max(SafeArea.Left, SafeArea.Right));
        int top = Math.Max(C(140), SafeArea.Top + C(110));
        int bottom = _height - Math.Max(C(30), SafeArea.Bottom);
        int gap = C(14);
        int cardW = Math.Min(_width - margin * 2, C(1000));
        int cardH = Math.Min(C(120), (bottom - top - gap * (cards.Count - 1)) / cards.Count);
        int x = (_width - cardW) / 2;
        int blockH = cards.Count * cardH + gap * (cards.Count - 1);
        int y = top + Math.Max(0, (bottom - top - blockH) / 2);

        foreach (var (title, desc, icon) in cards)
        {
            var rect = new Rectangle(x, y, cardW, cardH);
            DrawRoundedRectWithBorder(sb, rect, CardFill, CardBorder, C(18), Math.Max(2, C(2)));

            int iconSize = Math.Max(24, (int)Math.Round(cardH * 0.86f));
            Vector2 center = new(rect.X + cardH * 0.54f, rect.Center.Y);
            TouchIcons.Draw(sb, center, iconSize, icon);

            int textX = rect.X + (int)(cardH * 1.1f);
            float titleScale = FitScale(title, cardH * 0.26f, rect.Right - textX - C(16));
            float descScale = FitScale(desc, cardH * 0.19f, rect.Right - textX - C(16));
            float totalH = _font.LineSpacing * titleScale + C(6) + _font.LineSpacing * descScale;
            float ty = rect.Center.Y - totalH / 2f;

            DrawBoldText(sb, title, new Vector2(textX, ty), TextColor, titleScale);
            DrawText(sb, desc, new Vector2(textX, ty + _font.LineSpacing * titleScale + C(6)), SubtitleColor, descScale);

            y += cardH + gap;
        }
    }
}

public class ControlsPanel
{
    private static readonly Color BgColor = new(180, 210, 255, 180);
    private static readonly Color OptionColor = new(255, 255, 255, 220);
    private static readonly Color OptionBorder = new(150, 180, 230, 160);
    private static readonly Color TextColor = new(40, 40, 60);

    private const string AutoBuyKey = "AUTO_COMPRA_TRABALHADOR";

    private const float BaseTextScale = 0.32f;
    private const int BaseOptionHeight = 34;
    private const int BaseOptionRadius = 14;
    private const int BasePanelRadius = 20;
    private const int BasePaddingX = 12;
    private const int BasePaddingY = 8;
    private const int BaseSpacing = 6;
    private const int BaseColonSpace = 8;
    private const int BaseTextSpace = 8;
    private const int BaseKeyBoxPadding = 14;
    private const int BaseMarginX = 16;
    private const int BaseMarginY = 24;
    private const int BaseGap = 8;
    private static readonly float MaxScale = OperatingSystem.IsAndroid() ? 2.2f : 1.0f;

    private readonly record struct Entry(string Key, string Desc, string ConfigKey);

    private static readonly Entry[] PcControls =
    {
        new("Clique Esquerdo", "Aumenta pontos", "Clique Esquerdo"),
        new("Clique Direito", "Aumenta pontos", "Clique Direito"),
        new("Clique da rodinha do mouse", "Aumenta pontos", "Clique Botão do Meio"),
        new("Rolagem do botão mouse", "Aumenta pontos", "Rolagem do Mouse"),
        new("P", "Ativar / Desativar auto compra", AutoBuyKey),
        new("Alt + Shift + C", "Mostrar / Ocultar este painel", null),
        new("Ctrl + Shift + C", "Abrir a tela de controles", null),
        new("ESC", "Fecha menus", null),
    };

    private static readonly Entry[] AndroidControls =
    {
        new("Toque", "Aumenta pontos", null),
        new("Vários dedos", "Aumentam pontos", "Multitoque"),
        new("Clique Esquerdo", "Aumenta pontos", "Clique Esquerdo"),
        new("Clique Direito", "Aumenta pontos", "Clique Direito"),
        new("Clique da rodinha do mouse", "Aumenta pontos", "Clique Botão do Meio"),
        new("Rolagem do botão mouse", "Aumenta pontos", "Rolagem do Mouse"),
        new("Segurar o ícone", "Fixa o menu aberto", null),
        new("Botão voltar", "Fecha menus", null),
    };

    private readonly GraphicsDevice _device;
    private readonly SpriteFont _font;
    private readonly Func<string, bool> _getToggle;
    private readonly Func<bool> _autoBuyPurchased;
    private readonly Func<bool> _autoBuyActive;

    private const int MaxModItemsInPanel = 6;

    private readonly List<(string Key, string Desc)> _items = new();
    private ulong _lastState = ulong.MaxValue;
    private ulong _lastModMask = ulong.MaxValue;
    private int _modVersion = -1;
    private List<IShortcuts.ModBinding> _modBindings = new();

    private int _layoutW = -1;
    private int _layoutH = -1;
    private int _layoutSafe = -1;
    private int _layoutItemsVersion = -1;
    private int _itemsVersion;
    private Texture2D _panelTexture;
    private Texture2D _keyTexture;
    private string _texturesKey;
    private float _scale = 1f;
    private float _textScale;
    private int _panelW;
    private int _panelH;
    private int _keyBoxW;
    private int _optionH;
    private int _padX;
    private int _padY;
    private int _spacing;
    private int _colonSpace;
    private int _textSpace;
    private float _colonW;
    private int _marginX;
    private int _marginY;
    private int _gap;

    public bool Visible { get; private set; }

    public ControlsPanel(
        GraphicsDevice device,
        SpriteFont font,
        Func<string, bool> getToggle,
        Func<bool> autoBuyPurchased,
        Func<bool> autoBuyActive)
    {
        _device = device;
        _font = font;
        _getToggle = getToggle;
        _autoBuyPurchased = autoBuyPurchased;
        _autoBuyActive = autoBuyActive;
    }

    public void Toggle()
    {
        if (Visible)
        {
            Hide();
        }
        else
        {
            Show();
        }
    }

    public void Show()
    {
        UpdateList();
        Visible = true;
    }

    public void Hide() => Visible = false;

    public void Refresh() => _lastState = ulong.MaxValue;

    private static bool EntryVisible(Entry entry)
    {
        if (!OperatingSystem.IsAndroid())
        {
            return true;
        }

        bool mouse = RawTouch.MouseActive;
        bool touch = !mouse;

        if (entry.Key == "Toque" || entry.ConfigKey == "Multitoque")
        {
            return touch;
        }

        if (entry.ConfigKey == "Clique Esquerdo" || entry.ConfigKey == "Clique Direito"
            || entry.ConfigKey == "Clique Botão do Meio" || entry.ConfigKey == "Rolagem do Mouse")
        {
            return mouse;
        }

        return true;
    }

    private ulong GetState()
    {
        ulong state = 0;
        int bit = 0;

        if (OperatingSystem.IsAndroid())
        {
            if (RawTouch.MouseActive) state |= 1UL << 61;
        }

        foreach (var entry in OperatingSystem.IsAndroid() ? AndroidControls : PcControls)
        {
            if (!EntryVisible(entry))
            {
                continue;
            }

            if (entry.ConfigKey == null)
            {
                continue;
            }

            if (entry.ConfigKey == AutoBuyKey)
            {
                bool purchased = _autoBuyPurchased();
                bool active = purchased && _autoBuyActive();
                if (purchased) state |= 1UL << bit;
                if (active) state |= 1UL << (bit + 1);
                bit += 2;
            }
            else
            {
                if (_getToggle(entry.ConfigKey)) state |= 1UL << bit;
                bit++;
            }
        }

        return state;
    }

    private void UpdateList()
    {
        ulong state = GetState();
        ulong modMask = RefreshModBindings();

        if (state == _lastState && modMask == _lastModMask)
        {
            return;
        }

        _lastState = state;
        _lastModMask = modMask;
        _items.Clear();

        foreach (var entry in OperatingSystem.IsAndroid() ? AndroidControls : PcControls)
        {
            if (!EntryVisible(entry))
            {
                continue;
            }

            if (entry.ConfigKey == null)
            {
                _items.Add((entry.Key, entry.Desc));
                continue;
            }

            if (entry.ConfigKey == AutoBuyKey)
            {
                if (_autoBuyPurchased())
                {
                    _items.Add(("P", _autoBuyActive() ? "Desativar auto-compra" : "Ativar auto-compra"));
                }

                continue;
            }

            if (_getToggle(entry.ConfigKey))
            {
                _items.Add((entry.Key, entry.Desc));
            }
        }

        AppendModItems();

        _itemsVersion++;
    }

    private static bool IsAvailable(IShortcuts.ModBinding binding)
    {
        if (binding.Available == null)
        {
            return true;
        }

        try
        {
            return binding.Available();
        }
        catch
        {
            return false;
        }
    }

    private ulong RefreshModBindings()
    {
        if (OperatingSystem.IsAndroid())
        {
            return 0UL;
        }

        int version = IShortcuts.Version;

        if (version != _modVersion)
        {
            _modVersion = version;
            _modBindings = IShortcuts.Snapshot().FindAll(binding => binding.ShowInPanel);
        }

        ulong available = 0UL;

        for (int i = 0; i < _modBindings.Count && i < 32; i++)
        {
            if (IsAvailable(_modBindings[i]))
            {
                available |= 1UL << i;
            }
        }

        return ((ulong)(uint)version << 32) | available;
    }

    private void AppendModItems()
    {
        if (OperatingSystem.IsAndroid())
        {
            return;
        }

        int added = 0;

        foreach (var binding in _modBindings)
        {
            if (added >= MaxModItemsInPanel)
            {
                break;
            }

            if (!IsAvailable(binding))
            {
                continue;
            }

            _items.Add((
                FontText.Safe(_font, IShortcuts.FormatCombo(binding.Key, binding.Modifiers)),
                FontText.Safe(_font, binding.Description)));
            added++;
        }
    }

    private void Layout(int width, int height, float scale)
    {
        _scale = scale;
        _textScale = BaseTextScale * scale;
        _optionH = Math.Max(14, (int)Math.Round(BaseOptionHeight * scale));
        _padX = Math.Max(4, (int)Math.Round(BasePaddingX * scale));
        _padY = Math.Max(3, (int)Math.Round(BasePaddingY * scale));
        _spacing = Math.Max(2, (int)Math.Round(BaseSpacing * scale));
        _colonSpace = Math.Max(3, (int)Math.Round(BaseColonSpace * scale));
        _textSpace = Math.Max(3, (int)Math.Round(BaseTextSpace * scale));
        _marginX = Math.Max((int)Math.Round(BaseMarginX * scale), (int)SafeArea.Left);
        _marginY = Math.Max((int)Math.Round(BaseMarginY * scale), (int)SafeArea.Bottom);
        _gap = Math.Max(4, (int)Math.Round(BaseGap * scale));

        float maxKeyW = 0f;
        float maxDescW = 0f;
        foreach (var (key, desc) in _items)
        {
            maxKeyW = Math.Max(maxKeyW, _font.MeasureString(key).X * _textScale);
            maxDescW = Math.Max(maxDescW, _font.MeasureString(desc).X * _textScale);
        }

        _colonW = _font.MeasureString(":").X * _textScale;

        _keyBoxW = (int)Math.Ceiling(maxKeyW) + 2 * Math.Max(6, (int)Math.Round(BaseKeyBoxPadding * scale));

        _panelW = (int)Math.Ceiling(_padX * 2 + _keyBoxW + _colonSpace + _colonW + _textSpace + maxDescW);
        _panelH = _items.Count * _optionH + Math.Max(0, _items.Count - 1) * _spacing + 2 * _padY;
    }

    private void EnsureLayout(int width, int height)
    {
        int safeKey = (int)(SafeArea.Left * 31 + SafeArea.Right * 17 + SafeArea.Bottom * 7);

        if (_layoutW == width && _layoutH == height && _layoutSafe == safeKey && _layoutItemsVersion == _itemsVersion && _panelTexture != null)
        {
            return;
        }

        float unit = Math.Min(width / 1280f, height / 720f);
        float scale = Math.Clamp(unit, 0.5f, MaxScale);

        Layout(width, height, scale);

        int availW = Math.Max(100, width - _marginX * 2);
        if (_panelW > availW)
        {
            Layout(width, height, Math.Max(0.3f, scale * availW / _panelW));
        }

        _layoutW = width;
        _layoutH = height;
        _layoutSafe = safeKey;
        _layoutItemsVersion = _itemsVersion;

        string texturesKey = $"{_panelW}|{_panelH}|{_keyBoxW}|{_optionH}|{_scale}";

        if (texturesKey == _texturesKey && _panelTexture != null && _keyTexture != null)
        {
            return;
        }

        _texturesKey = texturesKey;

        _panelTexture?.Dispose();
        _keyTexture?.Dispose();

        int panelRadius = Math.Max(6, (int)Math.Round(BasePanelRadius * _scale));
        int optionRadius = Math.Max(4, (int)Math.Round(BaseOptionRadius * _scale));

        _panelTexture = CreateGlassTexture(_panelW, _panelH, BgColor, panelRadius, OptionBorder, Math.Max(1, (int)Math.Round(2 * _scale)), 50, 0.6f);
        _keyTexture = CreateGlassTexture(_keyBoxW, _optionH, OptionColor, optionRadius, OptionBorder, 1, 40, 0.7f);
    }

    public void Draw(SpriteBatch sb, int width, int height, int obstructedTop)
    {
        if (!Visible || _font == null)
        {
            return;
        }

        UpdateList();

        if (_items.Count == 0)
        {
            return;
        }

        EnsureLayout(width, height);

        int x = _marginX;
        int bottom = height - _marginY;

        if (obstructedTop != int.MaxValue)
        {
            bottom = Math.Min(bottom, obstructedTop - _gap);
        }

        int y = Math.Max(0, bottom - _panelH);

        sb.Begin(blendState: BlendState.NonPremultiplied);

        sb.Draw(_panelTexture, new Vector2(x, y), Color.White);

        for (int i = 0; i < _items.Count; i++)
        {
            var (key, desc) = _items[i];
            int oy = y + _padY + i * (_optionH + _spacing);
            int ox = x + _padX;

            sb.Draw(_keyTexture, new Vector2(ox, oy), Color.White);

            Vector2 keySize = _font.MeasureString(key) * _textScale;
            var keyPos = new Vector2(ox + (_keyBoxW - keySize.X) / 2f, oy + (_optionH - keySize.Y) / 2f);
            DrawText(sb, key, keyPos);

            float colonX = ox + _keyBoxW + _colonSpace;
            Vector2 colonSize = _font.MeasureString(":") * _textScale;
            DrawText(sb, ":", new Vector2(colonX, oy + (_optionH - colonSize.Y) / 2f));

            Vector2 descSize = _font.MeasureString(desc) * _textScale;
            DrawText(sb, desc, new Vector2(colonX + _colonW + _textSpace, oy + (_optionH - descSize.Y) / 2f));
        }

        sb.End();
    }

    private void DrawText(SpriteBatch sb, string text, Vector2 position)
    {
        sb.DrawString(_font, text, position, TextColor, 0f, Vector2.Zero, _textScale, SpriteEffects.None, 0f);
    }

    private Texture2D CreateGlassTexture(int width, int height, Color fill, int radius, Color border, int borderThickness, int highlightAlpha, float highlightFalloff)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);

        var data = new Color[width * height];
        float halfW = width / 2f;
        float halfH = height / 2f;
        float r = Math.Min(radius, Math.Min(halfW, halfH));

        float fillA = fill.A / 255f;
        float borderA = border.A / 255f;
        int cornerSize = (int)MathF.Ceiling(r) + 1;
        float deepInside = borderThickness + 1.5f;

        for (int y = 0; y < height; y++)
        {
            float highlight = highlightAlpha / 255f * (1f - y / (float)height * highlightFalloff);
            bool cornerY = y < cornerSize || y >= height - cornerSize;
            Color rowInterior = default;
            bool rowInteriorSet = false;

            for (int x = 0; x < width; x++)
            {
                bool deep = false;

                if (!((x < cornerSize || x >= width - cornerSize) && cornerY))
                {
                    float edge = Math.Min(Math.Min(x + 0.5f, width - x - 0.5f), Math.Min(y + 0.5f, height - y - 0.5f));
                    deep = edge > deepInside;

                    if (deep && rowInteriorSet)
                    {
                        data[y * width + x] = rowInterior;
                        continue;
                    }
                }

                float dist = RoundedBoxSdf(x + 0.5f - halfW, y + 0.5f - halfH, halfW, halfH, r);
                float coverage = MathHelper.Clamp(0.5f - dist, 0f, 1f);

                if (coverage <= 0f)
                {
                    data[y * width + x] = Color.Transparent;
                    continue;
                }

                float a = fillA * coverage;
                float cr = fill.R / 255f;
                float cg = fill.G / 255f;
                float cb = fill.B / 255f;

                float ha = highlight * coverage;
                float outA = ha + a * (1f - ha);
                if (outA > 0f)
                {
                    cr = (1f * ha + cr * a * (1f - ha)) / outA;
                    cg = (1f * ha + cg * a * (1f - ha)) / outA;
                    cb = (1f * ha + cb * a * (1f - ha)) / outA;
                }

                a = outA;

                float inset = MathHelper.Clamp(0.5f - (dist + borderThickness), 0f, 1f);
                float ring = MathHelper.Clamp(coverage - inset, 0f, 1f) * borderA;

                if (ring > 0f)
                {
                    float finalA = ring + a * (1f - ring);
                    cr = (border.R / 255f * ring + cr * a * (1f - ring)) / finalA;
                    cg = (border.G / 255f * ring + cg * a * (1f - ring)) / finalA;
                    cb = (border.B / 255f * ring + cb * a * (1f - ring)) / finalA;
                    a = finalA;
                }

                data[y * width + x] = new Color(
                    (byte)(MathHelper.Clamp(cr, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(cg, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(cb, 0f, 1f) * 255f),
                    (byte)(MathHelper.Clamp(a, 0f, 1f) * 255f));

                if (deep)
                {
                    rowInterior = data[y * width + x];
                    rowInteriorSet = true;
                }
            }
        }

        var texture = new Texture2D(_device, width, height);
        texture.SetData(data);
        return texture;
    }

    private static float RoundedBoxSdf(float px, float py, float halfW, float halfH, float r)
    {
        float qx = Math.Abs(px) - halfW + r;
        float qy = Math.Abs(py) - halfH + r;
        float outside = new Vector2(Math.Max(qx, 0f), Math.Max(qy, 0f)).Length();
        float inside = Math.Min(Math.Max(qx, qy), 0f);
        return outside + inside - r;
    }
}

internal static class FontText
{
    private static readonly Dictionary<SpriteFont, HashSet<char>> Supported = new();

    public static string Safe(SpriteFont font, string text)
    {
        if (string.IsNullOrEmpty(text) || font == null)
        {
            return text ?? string.Empty;
        }

        if (!Supported.TryGetValue(font, out var chars))
        {
            chars = new HashSet<char>(font.Characters);
            Supported[font] = chars;
        }

        char[] fixedText = null;

        for (int i = 0; i < text.Length; i++)
        {
            if (!chars.Contains(text[i]))
            {
                fixedText ??= text.ToCharArray();
                fixedText[i] = chars.Contains('?') ? '?' : ' ';
            }
        }

        return fixedText == null ? text : new string(fixedText);
    }
}

internal static class MouseArt
{
    public const int Body = MouseArtPainter.Body;
    public const int LeftButton = MouseArtPainter.LeftButton;
    public const int RightButton = MouseArtPainter.RightButton;
    public const int Wheel = MouseArtPainter.Wheel;

    private const int MaxCached = 32;

    private static readonly Dictionary<(int Part, int W, int H, int BodyW, int BodyH, int Pad), Texture2D> Cache = new();
    private static GraphicsDevice _device;

    public static int BodyMargin(int bodyWidth) => Math.Max(4, bodyWidth / 8);

    public static void Draw(SpriteBatch sb, int part, Rectangle rect, Color tint, Rectangle body, int pad)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var device = sb.GraphicsDevice;

        if (!ReferenceEquals(device, _device))
        {
            Invalidate();
            _device = device;
        }

        int margin = part == Body ? BodyMargin(body.Width) : 0;
        var dest = new Rectangle(rect.X - margin, rect.Y - margin, rect.Width + margin * 2, rect.Height + margin * 2);

        var key = (part, dest.Width, dest.Height, body.Width, body.Height, pad);

        if (!Cache.TryGetValue(key, out var texture) || texture == null || texture.IsDisposed)
        {
            if (Cache.Count >= MaxCached)
            {
                Invalidate();
                _device = device;
            }

            texture = Create(device, part, dest.Width, dest.Height, body.Width, body.Height, pad);
            Cache[key] = texture;
        }

        sb.Draw(texture, dest, tint);
    }

    public static void Invalidate()
    {
        foreach (var texture in Cache.Values)
        {
            try
            {
                texture?.Dispose();
            }
            catch
            {
            }
        }

        Cache.Clear();
        _device = null;
    }

    private static Texture2D Create(GraphicsDevice device, int part, int width, int height, int bodyW, int bodyH, int pad)
    {
        byte[] rgba = MouseArtPainter.Paint(part, width, height, bodyW, bodyH, pad);
        var pixels = new Color[width * height];

        for (int i = 0; i < pixels.Length; i++)
        {
            int o = i * 4;
            pixels[i] = new Color(rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
        }

        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return texture;
    }
}

internal static class MouseArtPainter
{
    public const int Body = 0;
    public const int LeftButton = 1;
    public const int RightButton = 2;
    public const int Wheel = 3;

    private static readonly (float R, float G, float B) ShadowColor = (140f, 70f, 100f);

    public static byte[] Paint(int part, int texW, int texH, int bodyW, int bodyH, int pad)
    {
        texW = Math.Max(4, texW);
        texH = Math.Max(4, texH);

        var data = new byte[texW * texH * 4];

        for (int j = 0; j < texH; j++)
        {
            float y = j + 0.5f - texH / 2f;

            for (int i = 0; i < texW; i++)
            {
                float x = i + 0.5f - texW / 2f;

                float r = 0f, g = 0f, b = 0f, a = 0f;

                switch (part)
                {
                    case Body:
                        PaintBody(x, y, texW, bodyW, bodyH, pad, ref r, ref g, ref b, ref a);
                        break;
                    case Wheel:
                        PaintWheel(x, y, texW, texH, ref r, ref g, ref b, ref a);
                        break;
                    default:
                        PaintButton(part == LeftButton, x, y, texW, texH, bodyW, bodyH, pad, ref r, ref g, ref b, ref a);
                        break;
                }

                int o = (j * texW + i) * 4;
                data[o] = ToByte(r);
                data[o + 1] = ToByte(g);
                data[o + 2] = ToByte(b);
                data[o + 3] = ToByte(a * 255f);
            }
        }

        return data;
    }

    private static void PaintBody(float x, float y, int texW, int bodyW, int bodyH, int pad, ref float r, ref float g, ref float b, ref float a)
    {
        float hw = bodyW / 2f;
        float hh = bodyH / 2f;
        float margin = (texW - bodyW) / 2f;
        float topRadius = hw;
        float bottomRadius = hw * 0.8f;

        float d = RoundBox(x, y, hw, hh, topRadius, bottomRadius);

        float shadowDist = RoundBox(x, y - margin * 0.4f, hw, hh, topRadius, bottomRadius);
        float shadow = 1f - Smooth(-margin * 0.4f, margin * 0.6f, shadowDist);
        Over(ref r, ref g, ref b, ref a, ShadowColor, shadow * 0.30f);

        float cover = Cover(d);

        if (cover <= 0f)
        {
            return;
        }

        float t = Math.Clamp((y + hh) / (2f * hh), 0f, 1f);
        var color = Lerp((251f, 251f, 255f), (222f, 222f, 237f), t);

        float edge = Math.Clamp(MathF.Abs(x) / hw, 0f, 1f);
        float shade = 1f - 0.05f * edge * edge;
        color = (color.R * shade, color.G * shade, color.B * shade);

        float ex = (x + hw * 0.28f) / (hw * 0.55f);
        float ey = (y - hh * 0.40f) / (hh * 0.22f);
        float highlight = (1f - Smooth(0.2f, 1f, Length(ex, ey))) * 0.45f;
        color = Lerp(color, (255f, 255f, 255f), highlight);

        int buttonH = (int)(bodyH * 0.44f);
        float grooveY = -hh + pad + buttonH + pad * 0.9f;
        float grooveWidth = MathF.Max(0.7f, pad * 0.12f);
        float groove = Cover(SegmentDist(x, y, -hw * 0.62f, grooveY, hw * 0.62f, grooveY) - grooveWidth);
        color = Lerp(color, (170f, 170f, 194f), groove * 0.55f);

        float logo = Cover(Length(x, y - hh * 0.52f) - hw * 0.13f);
        color = Lerp(color, (203f, 203f, 221f), logo * 0.9f);
        float logoCore = Cover(Length(x, y - hh * 0.52f) - hw * 0.06f);
        color = Lerp(color, (240f, 240f, 248f), logoCore);

        float borderThickness = MathF.Max(2f, bodyW / 40f);
        float inner = Cover(d + borderThickness);
        var borderColor = Lerp((180f, 180f, 202f), (148f, 148f, 175f), t);
        color = Lerp(color, borderColor, 1f - inner);

        Over(ref r, ref g, ref b, ref a, color, cover);
    }

    private static void PaintButton(bool left, float x, float y, int texW, int texH, int bodyW, int bodyH, int pad, ref float r, ref float g, ref float b, ref float a)
    {
        float hw = texW / 2f;
        float hh = texH / 2f;

        int buttonW = (bodyW - pad * 3) / 2;
        float centerX = left
            ? -bodyW / 2f + pad + buttonW / 2f
            : -bodyW / 2f + pad * 2 + buttonW + buttonW / 2f;
        float centerY = -bodyH / 2f + pad + texH / 2f;

        float bodyHalfW = bodyW / 2f - pad;
        float bodyHalfH = bodyH / 2f - pad;
        float bodyTop = bodyW / 2f - pad;
        float bodyBottom = bodyW / 2f * 0.8f - pad;

        float dBody = RoundBox(x + centerX, y + centerY, bodyHalfW, bodyHalfH, bodyTop, bodyBottom);
        float dBox = RoundBox(x, y, hw, hh, texW * 0.12f, texW * 0.30f);
        float d = MathF.Max(dBox, dBody);

        float cover = Cover(d);

        if (cover <= 0f)
        {
            return;
        }

        float t = Math.Clamp((y + hh) / (2f * hh), 0f, 1f);
        var color = Lerp((250f, 250f, 255f), (224f, 224f, 238f), t);

        float lip = Smooth(0.82f, 1f, t);
        color = (color.R * (1f - 0.06f * lip), color.G * (1f - 0.06f * lip), color.B * (1f - 0.05f * lip));

        float gx = x / (texW * 0.38f);
        float gy = (y + texH * 0.30f) / (texH * 0.15f);
        float gloss = (1f - Smooth(0.3f, 1f, Length(gx, gy))) * 0.7f;
        color = Lerp(color, (255f, 255f, 255f), gloss);

        float borderThickness = MathF.Max(1.5f, bodyW / 55f);
        float inner = Cover(d + borderThickness);
        float bevel = Math.Max(0f, inner - Cover(d + borderThickness + 1.3f));
        color = Lerp(color, (255f, 255f, 255f), bevel * 0.55f);

        var borderColor = Lerp((178f, 178f, 200f), (152f, 152f, 178f), t);
        color = Lerp(color, borderColor, 1f - inner);

        Over(ref r, ref g, ref b, ref a, color, cover);
    }

    private static void PaintWheel(float x, float y, int texW, int texH, ref float r, ref float g, ref float b, ref float a)
    {
        float hw = texW / 2f;
        float hh = texH / 2f;

        float d = RoundBox(x, y, hw, hh, hw, hw);
        float cover = Cover(d);

        if (cover <= 0f)
        {
            return;
        }

        float u = Math.Clamp(x / hw, -1f, 1f);
        float shade = 1f - 0.22f * u * u;

        float period = MathF.Max(3f, texH / 6f);
        float stripe = 0.5f + 0.5f * MathF.Cos(y * MathF.PI * 2f / period);
        shade *= 1f - 0.20f * stripe;

        float v = 255f * shade;
        var color = (v, v, v);

        float borderThickness = MathF.Max(1.2f, texW / 6f);
        float inner = Cover(d + borderThickness);
        color = Lerp(color, (150f, 150f, 172f), 1f - inner);

        Over(ref r, ref g, ref b, ref a, color, cover);
    }

    private static float RoundBox(float x, float y, float hw, float hh, float topRadius, float bottomRadius)
    {
        float radius = y < 0f ? topRadius : bottomRadius;
        radius = MathF.Max(0f, MathF.Min(radius, MathF.Min(hw, hh)));

        float qx = MathF.Abs(x) - hw + radius;
        float qy = MathF.Abs(y) - hh + radius;

        return MathF.Min(MathF.Max(qx, qy), 0f) + Length(MathF.Max(qx, 0f), MathF.Max(qy, 0f)) - radius;
    }

    private static float Length(float x, float y) => MathF.Sqrt(x * x + y * y);

    private static float SegmentDist(float x, float y, float ax, float ay, float bx, float by)
    {
        float abx = bx - ax;
        float aby = by - ay;
        float t = ((x - ax) * abx + (y - ay) * aby) / (abx * abx + aby * aby);
        t = Math.Clamp(t, 0f, 1f);
        return Length(x - (ax + abx * t), y - (ay + aby * t));
    }

    private static float Cover(float signedDistance) => Math.Clamp(0.5f - signedDistance, 0f, 1f);

    private static float Smooth(float edge0, float edge1, float value)
    {
        float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static (float R, float G, float B) Lerp((float R, float G, float B) a, (float R, float G, float B) b, float t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    private static void Over(ref float r, ref float g, ref float b, ref float a, (float R, float G, float B) color, float alpha)
    {
        if (alpha <= 0f)
        {
            return;
        }

        float outA = alpha + a * (1f - alpha);

        if (outA <= 0f)
        {
            return;
        }

        r = (color.R * alpha + r * a * (1f - alpha)) / outA;
        g = (color.G * alpha + g * a * (1f - alpha)) / outA;
        b = (color.B * alpha + b * a * (1f - alpha)) / outA;
        a = outA;
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
}

internal static class TouchIcons
{
    private const int MaxCached = 24;

    private static readonly Dictionary<(int Icon, int Size), Texture2D> Cache = new();
    private static GraphicsDevice _device;

    public static void Draw(SpriteBatch sb, Vector2 center, int size, int icon)
    {
        size = Math.Max(8, size);

        var device = sb.GraphicsDevice;
        if (!ReferenceEquals(device, _device))
        {
            Invalidate();
            _device = device;
        }

        var key = (icon, size);
        if (!Cache.TryGetValue(key, out var texture) || texture == null || texture.IsDisposed)
        {
            if (Cache.Count >= MaxCached)
            {
                Invalidate();
                _device = device;
            }

            texture = Create(device, icon, size);
            Cache[key] = texture;
        }

        var dest = new Rectangle(
            (int)MathF.Round(center.X - size / 2f),
            (int)MathF.Round(center.Y - size / 2f),
            size,
            size);

        sb.Draw(texture, dest, Color.White);
    }

    public static void Invalidate()
    {
        foreach (var texture in Cache.Values)
        {
            try
            {
                texture?.Dispose();
            }
            catch
            {
            }
        }

        Cache.Clear();
        _device = null;
    }

    private static Texture2D Create(GraphicsDevice device, int icon, int size)
    {
        byte[] rgba = TouchIconPainter.Paint(icon, size);
        var pixels = new Color[size * size];

        for (int i = 0; i < pixels.Length; i++)
        {
            int o = i * 4;
            pixels[i] = new Color(rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
        }

        var texture = new Texture2D(device, size, size);
        texture.SetData(pixels);
        return texture;
    }
}

internal static class TouchIconPainter
{
    public const int Tap = 0;
    public const int MultiTouch = 1;
    public const int Hold = 2;
    public const int Back = 3;
    public const int Mouse = 4;

    private const float BadgeRadius = 0.84f;

    private static readonly (float R, float G, float B) GradientTop = (255f, 150f, 188f);
    private static readonly (float R, float G, float B) GradientBottom = (255f, 88f, 138f);
    private static readonly (float R, float G, float B) ShadowColor = (190f, 60f, 105f);
    private static readonly (float R, float G, float B) GlyphShadowColor = (190f, 40f, 95f);

    public static byte[] Paint(int icon, int size)
    {
        size = Math.Max(8, size);

        var data = new byte[size * size * 4];
        float px = 2f / size;

        for (int j = 0; j < size; j++)
        {
            float y = ((j + 0.5f) / size) * 2f - 1f;

            for (int i = 0; i < size; i++)
            {
                float x = ((i + 0.5f) / size) * 2f - 1f;

                float r = 0f, g = 0f, b = 0f, a = 0f;

                float shadowDist = Length(x, y - 0.07f) - BadgeRadius;
                float shadow = 1f - Smooth(-0.07f, 0.07f, shadowDist);
                Over(ref r, ref g, ref b, ref a, ShadowColor, shadow * 0.30f);

                float badge = Cover(Length(x, y) - BadgeRadius, px);

                if (badge > 0f)
                {
                    float t = Math.Clamp((y + BadgeRadius) / (BadgeRadius * 2f), 0f, 1f);
                    var fill = Lerp(GradientTop, GradientBottom, t);
                    Over(ref r, ref g, ref b, ref a, fill, badge);

                    float lower = Cover(Length(x, y - 0.045f) - BadgeRadius, px);
                    float rim = Math.Max(0f, badge - lower);
                    Over(ref r, ref g, ref b, ref a, (255f, 255f, 255f), rim * 0.55f);
                }

                float glyphShadow = Glyph(icon, x, y - 0.035f, px);
                Over(ref r, ref g, ref b, ref a, GlyphShadowColor, glyphShadow * 0.35f * badge);

                float glyph = Glyph(icon, x, y, px);
                Over(ref r, ref g, ref b, ref a, (255f, 255f, 255f), glyph * badge);

                int o = (j * size + i) * 4;
                data[o] = ToByte(r);
                data[o + 1] = ToByte(g);
                data[o + 2] = ToByte(b);
                data[o + 3] = ToByte(a * 255f);
            }
        }

        return data;
    }

    private static float Glyph(int icon, float x, float y, float px)
    {
        switch (icon)
        {
            case Tap:
                return GlyphTap(x, y, px);
            case MultiTouch:
                return GlyphMultiTouch(x, y, px);
            case Hold:
                return GlyphHold(x, y, px);
            case Mouse:
                return GlyphMouse(x, y, px);
            default:
                return GlyphBack(x, y, px);
        }
    }

    private static float GlyphTap(float x, float y, float px)
    {
        float dot = Cover(Length(x, y) - 0.17f, px);
        float ring1 = Cover(Math.Abs(Length(x, y) - 0.38f) - 0.035f, px);
        float ring2 = Cover(Math.Abs(Length(x, y) - 0.58f) - 0.030f, px) * 0.55f;
        return Math.Max(dot, Math.Max(ring1, ring2));
    }

    private static float GlyphMultiTouch(float x, float y, float px)
    {
        float result = 0f;
        (float X, float Y)[] points = { (-0.37f, 0.22f), (0.37f, 0.22f), (0f, -0.33f) };

        foreach (var p in points)
        {
            float d = Length(x - p.X, y - p.Y);
            float dot = Cover(d - 0.13f, px);
            float ring = Cover(Math.Abs(d - 0.255f) - 0.026f, px) * 0.65f;
            result = Math.Max(result, Math.Max(dot, ring));
        }

        return result;
    }

    private static float GlyphHold(float x, float y, float px)
    {
        const float ringRadius = 0.47f;
        const float ringWidth = 0.10f;
        const float sweep = MathF.PI * 1.5f;

        float d = Length(x, y);
        float dot = Cover(d - 0.19f, px);
        float track = Cover(Math.Abs(d - ringRadius) - ringWidth / 2f, px) * 0.35f;

        float angle = MathF.Atan2(y, x) + MathF.PI / 2f;
        if (angle < 0f) angle += MathF.PI * 2f;

        float arc = 0f;
        if (angle <= sweep)
        {
            arc = Cover(Math.Abs(d - ringRadius) - ringWidth / 2f, px);
        }

        float startX = 0f;
        float startY = -ringRadius;
        float endAngle = sweep - MathF.PI / 2f;
        float endX = ringRadius * MathF.Cos(endAngle);
        float endY = ringRadius * MathF.Sin(endAngle);
        float capStart = Cover(Length(x - startX, y - startY) - ringWidth / 2f, px);
        float capEnd = Cover(Length(x - endX, y - endY) - ringWidth / 2f, px);

        return Math.Max(dot, Math.Max(track, Math.Max(arc, Math.Max(capStart, capEnd))));
    }

    private static float GlyphMouse(float x, float y, float px)
    {
        const float halfW = 0.30f;
        const float halfH = 0.50f;
        const float radius = 0.24f;
        const float w = 0.045f;

        float qx = Math.Abs(x) - (halfW - radius);
        float qy = Math.Abs(y) - (halfH - radius);
        float body = Length(Math.Max(qx, 0f), Math.Max(qy, 0f)) + Math.Min(Math.Max(qx, qy), 0f) - radius;
        float outline = Cover(Math.Abs(body) - w, px);

        float split = Cover(SegmentDist(x, y, 0f, -halfH + 0.04f, 0f, -0.06f) - w * 0.7f, px);
        float bar = Cover(SegmentDist(x, y, -halfW + 0.03f, -0.06f, halfW - 0.03f, -0.06f) - w * 0.7f, px);
        float wheel = Cover(SegmentDist(x, y, 0f, -0.36f, 0f, -0.20f) - 0.05f, px);

        return Math.Max(outline, Math.Max(split, Math.Max(bar, wheel)));
    }

    private static float GlyphBack(float x, float y, float px)
    {
        const float w = 0.062f;

        float shaft = Cover(SegmentDist(x, y, -0.40f, 0f, 0.42f, 0f) - w, px);
        float upper = Cover(SegmentDist(x, y, -0.40f, 0f, -0.06f, -0.34f) - w, px);
        float lower = Cover(SegmentDist(x, y, -0.40f, 0f, -0.06f, 0.34f) - w, px);

        return Math.Max(shaft, Math.Max(upper, lower));
    }

    private static float Length(float x, float y) => MathF.Sqrt(x * x + y * y);

    private static float SegmentDist(float x, float y, float ax, float ay, float bx, float by)
    {
        float abx = bx - ax;
        float aby = by - ay;
        float t = ((x - ax) * abx + (y - ay) * aby) / (abx * abx + aby * aby);
        t = Math.Clamp(t, 0f, 1f);
        return Length(x - (ax + abx * t), y - (ay + aby * t));
    }

    private static float Cover(float signedDistance, float px) => Math.Clamp(0.5f - signedDistance / px, 0f, 1f);

    private static float Smooth(float edge0, float edge1, float value)
    {
        float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static (float R, float G, float B) Lerp((float R, float G, float B) a, (float R, float G, float B) b, float t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    private static void Over(ref float r, ref float g, ref float b, ref float a, (float R, float G, float B) color, float alpha)
    {
        if (alpha <= 0f)
        {
            return;
        }

        float outA = alpha + a * (1f - alpha);

        if (outA <= 0f)
        {
            return;
        }

        r = (color.R * alpha + r * a * (1f - alpha)) / outA;
        g = (color.G * alpha + g * a * (1f - alpha)) / outA;
        b = (color.B * alpha + b * a * (1f - alpha)) / outA;
        a = outA;
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
}