using System.Windows.Input;
using Twins.App.Win32;
using Twins.Core;

namespace Twins.App;

/// <summary>마우스로 끌 수 있는 창. 끌면 들리고, 그냥 누르면 콕 누른 것이 된다.</summary>
internal abstract class DragWindow : OverlayWindow
{
    private const double DragStart = 5.0;

    private PxPoint _grabOffset;
    private POINT _pressedAt;
    private bool _pressed;
    private bool _dragging;

    protected DragWindow()
        : base(clickThrough: false)
    {
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        LostMouseCapture += OnReleased;
    }

    public event Action<PxPoint>? DragStarted;

    public event Action<PxPoint>? DragMoved;

    public event Action? DragEnded;

    public event Action? Poked;

    /// <summary>끌 때 기준이 되는 화면 좌표(발 또는 받침).</summary>
    protected abstract PxPoint Anchor { get; }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (User32.GetCursorPos(out _pressedAt) && CaptureMouse())
        {
            _pressed = true;
            _grabOffset = Anchor - new PxPoint(_pressedAt.X, _pressedAt.Y);
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_pressed || !User32.GetCursorPos(out POINT now))
        {
            return;
        }

        var cursor = new PxPoint(now.X, now.Y);
        if (_dragging)
        {
            DragMoved?.Invoke(cursor + _grabOffset);
        }
        else if (cursor.DistanceTo(new PxPoint(_pressedAt.X, _pressedAt.Y)) >= DragStart)
        {
            _dragging = true;
            DragStarted?.Invoke(cursor + _grabOffset);
        }
    }

    private void OnReleased(object sender, MouseEventArgs e)
    {
        bool dragged = _dragging;
        bool pressed = _pressed;
        _dragging = _pressed = false;
        if (dragged)
        {
            DragEnded?.Invoke();
        }
        else if (pressed)
        {
            Poked?.Invoke();
        }
    }
}
