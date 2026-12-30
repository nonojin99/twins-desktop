using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Twins.App.Win32;
using Twins.Core;

namespace Twins.App;

/// <summary>항상 위에 뜨는 투명 창. 나타나거나 눌러도 지금 쓰던 창의 포커스를 빼앗지 않는다.</summary>
internal abstract class OverlayWindow : Window
{
    private readonly bool _clickThrough;
    private nint _hwnd;
    private (int X, int Y, int W, int H) _placed;

    protected OverlayWindow(bool clickThrough)
    {
        _clickThrough = clickThrough;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Top = -32000;
        SourceInitialized += OnSourceInitialized;
        DpiChanged += (_, _) => _placed = default;
    }

    /// <summary>화면 픽셀 좌표로 창을 놓는다.</summary>
    public void Place(PxRect bounds)
    {
        var next = ((int)Math.Round(bounds.Left), (int)Math.Round(bounds.Top), (int)Math.Round(bounds.Width), (int)Math.Round(bounds.Height));
        if (_hwnd != 0 && next != _placed)
        {
            _placed = next;
            User32.SetWindowPos(_hwnd, 0, next.Item1, next.Item2, next.Item3, next.Item4,
                NativeConstants.SWP_NOACTIVATE | NativeConstants.SWP_NOOWNERZORDER | NativeConstants.SWP_NOZORDER);
        }
    }

    public void RaiseToTop() =>
        User32.SetWindowPos(_hwnd, NativeConstants.HWND_TOPMOST, 0, 0, 0, 0,
            NativeConstants.SWP_NOACTIVATE | NativeConstants.SWP_NOOWNERZORDER | NativeConstants.SWP_NOMOVE | NativeConstants.SWP_NOSIZE);

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)!.AddHook(WndProc);
        long style = User32.GetWindowLongPtr(_hwnd, NativeConstants.GWL_EXSTYLE).ToInt64();
        style |= NativeConstants.WS_EX_TOOLWINDOW | NativeConstants.WS_EX_NOACTIVATE;
        if (_clickThrough)
        {
            style |= NativeConstants.WS_EX_TRANSPARENT;
        }

        User32.SetWindowLongPtr(_hwnd, NativeConstants.GWL_EXSTYLE, new nint(style));
    }

    private static nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg != NativeConstants.WM_MOUSEACTIVATE)
        {
            return 0;
        }

        handled = true;
        return NativeConstants.MA_NOACTIVATE;
    }
}
