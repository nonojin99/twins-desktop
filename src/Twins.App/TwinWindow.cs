using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Twins.App.Win32;
using Twins.Core;

namespace Twins.App;

/// <summary>아이 하나가 보이는 작은 창. 끌면 들리고, 그냥 누르면 콕 누른 것이 된다.</summary>
internal sealed class TwinWindow : OverlayWindow
{
    public const double Size = 128.0;
    private const double FootRatio = 0.92;
    private const double DragStart = 4.0;

    private readonly Image _image = new() { Width = Size, Height = Size, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _flip = new();
    private readonly SpriteSheet _sheet;
    private readonly Twin _twin;

    private PxPoint _grabOffset;
    private POINT _pressedAt;
    private bool _pressed;
    private bool _dragging;

    public TwinWindow(Twin twin, SpriteSheet sheet)
        : base(clickThrough: false)
    {
        _twin = twin;
        _sheet = sheet;
        Width = Height = Size;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _image.RenderTransform = _flip;
        Content = _image;
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        LostMouseCapture += OnReleased;
    }

    public event Action<PxPoint>? DragStarted;

    public event Action<PxPoint>? DragMoved;

    public event Action? DragEnded;

    public event Action? Poked;

    public void Render()
    {
        _image.Source = _sheet.FrameFor(_twin);
        _flip.ScaleX = _twin.Body.FacingLeft ? -1.0 : 1.0;
        double size = Size * _twin.Scale;
        Place(PxRect.FromXYWH(_twin.Feet.X - (size * 0.5), _twin.Feet.Y - (size * FootRatio), size, size));
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (User32.GetCursorPos(out _pressedAt) && CaptureMouse())
        {
            _pressed = true;
            _grabOffset = _twin.Feet - new PxPoint(_pressedAt.X, _pressedAt.Y);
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
        else if (cursor.DistanceTo(new PxPoint(_pressedAt.X, _pressedAt.Y)) >= DragStart * _twin.Scale)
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
