using System;
using System.Collections.Generic;

namespace GenericClickerGame.Android;

// Toques crus vindos do MotionEvent do Android (alimentado pela Activity1).
// Nao passa pelo TouchPanel do MonoGame: sem limite artificial de dedos e sem
// perder toques rapidos (o TouchPanel "envelhece" o estado a cada GetState()).
// Tambem guarda o estado de um mouse fisico (Bluetooth / USB-OTG): posicao, botoes e roda.
public static class Touch
{
    public readonly struct Pointer
    {
        public readonly int Id;
        public readonly int X;
        public readonly int Y;

        // True quando o ponteiro e o botao esquerdo de um mouse fisico (e nao um dedo).
        public readonly bool Mouse;

        public Pointer(int id, int x, int y, bool mouse = false)
        {
            Id = id;
            X = x;
            Y = y;
            Mouse = mouse;
        }
    }

    private struct Entry
    {
        public int Id;
        public float X;
        public float Y;
        public long Time;
        public bool Mouse;
    }

    private const long MaxPressAgeMs = 250;
    private const long RightDedupeMs = 200;
    private const int MaxQueued = 64;

    private static readonly object Gate = new();
    private static readonly Dictionary<int, (float X, float Y, bool Mouse)> Down = new();
    private static readonly List<Entry> PendingPresses = new();
    private static float _viewWidth;
    private static float _viewHeight;

    private static readonly List<Pointer> _framePressed = new();
    private static readonly List<Pointer> _frameDown = new();

    public static volatile bool Enabled;

    // ---- Mouse fisico ----
    private static float _mouseX;
    private static float _mouseY;
    private static bool _mouseLeft;
    private static bool _mouseRight;
    private static bool _mouseMiddle;
    private static int _pendingWheel;
    private static int _pendingRight;
    private static int _pendingMiddle;
    private static long _lastRightTick;

    // True enquanto o ultimo input foi de um mouse (volta a false no primeiro toque de dedo).
    public static volatile bool MouseActive;

    // Ficam true na sessao inteira assim que o aparelho "mostra" que tem toque / mouse.
    // As configuracoes e a tela de controles usam isso pra decidir o que mostrar.
    public static volatile bool TouchSeen;
    public static volatile bool MouseSeen;

    // Teclado fisico (Bluetooth / USB-OTG / "Vincular ao celular" do Windows).
    // Quando true, o console e a tela de sair funcionam como no PC: sem teclado virtual, sem subir a tela.
    // Duas fontes: a varredura de dispositivos (Scanned) e o aprendizado por tecla digitada (Learned).
    private static volatile bool _keyboardScanned;
    private static volatile bool _keyboardLearned;

    public static bool HardwareKeyboard => _keyboardScanned || _keyboardLearned;

    // Chamado pela Activity quando muda a lista de dispositivos de entrada.
    public static void SetKeyboardScanned(bool present) => _keyboardScanned = present;

    // Chamado pela Activity ao receber uma tecla de letra vinda de um dispositivo que nao e o teclado virtual.
    public static void SetKeyboardLearned(bool learned) => _keyboardLearned = learned;

    // O jogo liga isso quando quer esconder o ponteiro do sistema (intro do nome, evento de Ano Novo).
    private static volatile bool _hidePointer;

    // A Activity se registra aqui pra aplicar a mudanca na hora (sem esperar o mouse mexer).
    public static Action PointerChanged;

    public static bool HidePointer
    {
        get => _hidePointer;
        set
        {
            if (_hidePointer == value)
            {
                return;
            }

            _hidePointer = value;
            PointerChanged?.Invoke();
        }
    }

    public static int FrameMouseX { get; private set; }

    public static int FrameMouseY { get; private set; }

    public static bool FrameMouseDown { get; private set; }

    // Quantos "tiques" de roda, cliques direitos e cliques do meio chegaram desde o frame anterior.
    public static int FrameWheel { get; private set; }

    public static int FrameRightPress { get; private set; }

    public static int FrameMiddlePress { get; private set; }

    // Toques novos desde o frame anterior (inclui toques rapidos que ja soltaram).
    public static IReadOnlyList<Pointer> FramePressed => _framePressed;

    // Todos os dedos que estao encostados agora.
    public static IReadOnlyList<Pointer> FrameDown => _frameDown;

    public static void SetViewSize(float width, float height)
    {
        _viewWidth = width;
        _viewHeight = height;
    }

    public static void Press(int id, float x, float y, bool mouse = false)
    {
        lock (Gate)
        {
            Down[id] = (x, y, mouse);

            if (PendingPresses.Count >= MaxQueued)
            {
                PendingPresses.RemoveAt(0);
            }

            PendingPresses.Add(new Entry { Id = id, X = x, Y = y, Time = Environment.TickCount64, Mouse = mouse });
        }
    }

    public static void Move(int id, float x, float y, bool mouse = false)
    {
        lock (Gate)
        {
            Down[id] = (x, y, mouse);
        }
    }

    public static void Release(int id)
    {
        lock (Gate)
        {
            Down.Remove(id);
        }
    }

    // Novo gesto (primeiro dedo): nenhum outro dedo pode estar encostado.
    public static void ReleaseAllDown()
    {
        lock (Gate)
        {
            Down.Clear();
        }
    }

    public static void MouseMove(float x, float y)
    {
        lock (Gate)
        {
            _mouseX = x;
            _mouseY = y;
            MouseActive = true;
            MouseSeen = true;
        }
    }

    // Estado atual dos botoes do mouse. Cliques direito/do meio contam na subida (false -> true).
    public static void MouseButtons(bool left, bool right, bool middle)
    {
        lock (Gate)
        {
            long now = Environment.TickCount64;

            if (right && !_mouseRight && now - _lastRightTick > RightDedupeMs)
            {
                _pendingRight++;
                _lastRightTick = now;
            }

            if (middle && !_mouseMiddle)
            {
                _pendingMiddle++;
            }

            _mouseLeft = left;
            _mouseRight = right;
            _mouseMiddle = middle;
            MouseActive = true;
            MouseSeen = true;
        }
    }

    // O Android transforma o botao direito do mouse em "Voltar"; a Activity repassa pra ca.
    public static void MouseRightFromBack()
    {
        lock (Gate)
        {
            long now = Environment.TickCount64;

            if (now - _lastRightTick > RightDedupeMs)
            {
                _pendingRight++;
                _lastRightTick = now;
            }

            MouseActive = true;
            MouseSeen = true;
        }
    }

    public static void MouseScroll()
    {
        lock (Gate)
        {
            if (_pendingWheel < MaxQueued)
            {
                _pendingWheel++;
            }

            MouseActive = true;
            MouseSeen = true;
        }
    }

    public static void FingerSeen()
    {
        lock (Gate)
        {
            MouseActive = false;
            TouchSeen = true;
            _mouseLeft = false;
            _mouseRight = false;
            _mouseMiddle = false;
            _pendingWheel = 0;
            _pendingRight = 0;
            _pendingMiddle = 0;
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            Down.Clear();
            PendingPresses.Clear();
            _pendingWheel = 0;
            _pendingRight = 0;
            _pendingMiddle = 0;
            _mouseLeft = false;
            _mouseRight = false;
            _mouseMiddle = false;
        }

        _framePressed.Clear();
        _frameDown.Clear();
        FrameWheel = 0;
        FrameRightPress = 0;
        FrameMiddlePress = 0;
        FrameMouseDown = false;
    }

    // Chamado uma vez por Update. Converte para as coordenadas da viewport do jogo.
    public static void BeginFrame(int targetWidth, int targetHeight)
    {
        _framePressed.Clear();
        _frameDown.Clear();

        float scaleX = _viewWidth > 0f ? targetWidth / _viewWidth : 1f;
        float scaleY = _viewHeight > 0f ? targetHeight / _viewHeight : 1f;
        long now = Environment.TickCount64;

        lock (Gate)
        {
            foreach (var entry in PendingPresses)
            {
                if (now - entry.Time <= MaxPressAgeMs)
                {
                    _framePressed.Add(new Pointer(entry.Id, (int)(entry.X * scaleX), (int)(entry.Y * scaleY), entry.Mouse));
                }
            }

            PendingPresses.Clear();

            FrameMouseX = (int)(_mouseX * scaleX);
            FrameMouseY = (int)(_mouseY * scaleY);
            FrameMouseDown = _mouseLeft;
            FrameWheel = _pendingWheel;
            FrameRightPress = _pendingRight;
            FrameMiddlePress = _pendingMiddle;
            _pendingWheel = 0;
            _pendingRight = 0;
            _pendingMiddle = 0;

            foreach (var pair in Down)
            {
                _frameDown.Add(new Pointer(pair.Key, (int)(pair.Value.X * scaleX), (int)(pair.Value.Y * scaleY), pair.Value.Mouse));
            }
        }
    }
}
