using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Twins.Core;

namespace Twins.App;

/// <summary>아이 하나가 보이는 작은 창.</summary>
internal sealed class TwinWindow : DragWindow
{
    public const double Size = 128.0;
    private const double FootRatio = 0.92;

    private readonly Image _image = new() { Width = Size, Height = Size, RenderTransformOrigin = new Point(0.5, FootRatio) };
    private readonly ScaleTransform _look = new(); // 보는 방향과, 집 안에서 작아지는 크기
    private readonly SpriteSheet _sheet;
    private readonly Twin _twin;

    public TwinWindow(Twin twin, SpriteSheet sheet)
    {
        _twin = twin;
        _sheet = sheet;
        Width = Height = Size;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _image.RenderTransform = _look;
        Content = _image;
    }

    protected override PxPoint Anchor => _twin.Feet;

    public void Render()
    {
        _image.Source = _sheet.FrameFor(_twin);
        _look.ScaleX = _twin.Body.FacingLeft ? -_twin.Size : _twin.Size;
        _look.ScaleY = _twin.Size;
        double size = Size * _twin.Scale;
        Visibility = _twin.Hidden ? Visibility.Hidden : Visibility.Visible;
        Place(PxRect.FromXYWH(_twin.Feet.X - (size * 0.5), _twin.Feet.Y - (size * FootRatio), size, size));
    }
}
