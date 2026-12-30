using System.Diagnostics;
using System.Windows;
using Twins.App.Shell;
using Twins.App.Win32;
using Twins.Core;
using Forms = System.Windows.Forms;

namespace Twins.App;

/// <summary>화면·창 정보, 둘의 놀이, 창 세 개(아이 둘과 말풍선), 작업표시줄 아이콘을 한데 묶어 돌린다.</summary>
internal sealed class Host : IDisposable
{
    private const string Title = "둥이 놀이터";

    private readonly Application _app;
    private readonly DisplayManager _display = new();
    private readonly WinEventHookThread _hooks = new();
    private readonly WindowTracker _tracker;
    private readonly FrameLoop _loop;
    private readonly LinesFile _file = new();
    private readonly Playground _play;
    private readonly (Twin Twin, TwinWindow Window, ThrowEstimator Throw)[] _twins;
    private readonly BubbleWindow _bubble = new();
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.NotifyIcon _tray;

    private DesktopSnapshot _snapshot;
    private PlatformMap _map;
    private double _nextSlowCheck;
    private bool _hidden;

    public Host(Application app)
    {
        _app = app;
        _loop = new FrameLoop(app.Dispatcher);
        _tracker = new WindowTracker(_display, _hooks, new UiDispatcher(app.Dispatcher), () => _loop.CurrentTimeSec);
        _hooks.Start();
        _tracker.ForceRefresh(_loop.CurrentTimeSec);
        _snapshot = _tracker.Current;
        _map = BuildMap(_snapshot);

        _play = new Playground(Lines.Parse(Lines.BuiltInText), _map, StartPoint, _display.PrimaryMonitor.Scale);
        _twins = new[] { (_play.Pigtails, "twin_pigtail"), (_play.Bangs, "twin_bangs") }
            .Select(t => (t.Item1, new TwinWindow(t.Item1, new SpriteSheet(t.Item2)), new ThrowEstimator()))
            .ToArray();
        foreach ((Twin twin, TwinWindow window, ThrowEstimator thrown) in _twins)
        {
            window.DragStarted += feet =>
            {
                thrown.Reset();
                thrown.AddSample(feet, _loop.CurrentTimeSec);
                _play.BeginDrag(twin, feet);
            };
            window.DragMoved += feet =>
            {
                thrown.AddSample(feet, _loop.CurrentTimeSec);
                twin.Body.UpdateDrag(feet);
            };
            window.DragEnded += () => _play.EndDrag(twin, thrown.EstimateVelocity(_loop.CurrentTimeSec, twin.Scale));
            window.Poked += () => _play.Poke(twin);
            window.MouseRightButtonUp += (_, _) => OpenMenu();
            window.Show();
        }

        _bubble.Show();
        _menu = BuildMenu();
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(Assets.Open("app.ico"), Forms.SystemInformation.SmallIconSize),
            Text = Title,
            ContextMenuStrip = _menu,
            Visible = true
        };

        _loop.Tick += OnTick;
        _loop.SetTier(FrameLoopTier.Full);
    }

    private PxPoint StartPoint
    {
        get
        {
            PxRect work = _display.PrimaryMonitor.WorkAreaPx;
            return new PxPoint(work.Center.X, work.Top + (work.Height * 0.6));
        }
    }

    private void OnTick(double dt, double now)
    {
        _tracker.Tick(now);
        PlatformMap previous = _map;
        if (!ReferenceEquals(_snapshot, _tracker.Current))
        {
            _snapshot = _tracker.Current;
            _map = BuildMap(_snapshot);
        }

        if (now >= _nextSlowCheck)
        {
            _nextSlowCheck = now + 1.0;
            SlowCheck(now);
        }

        if (_hidden)
        {
            return;
        }

        nint before = Attached(_twins[0].Twin), before2 = Attached(_twins[1].Twin);
        _play.Step(dt, _map, previous);
        Rewatch(before, Attached(_twins[0].Twin));
        Rewatch(before2, Attached(_twins[1].Twin));

        foreach ((_, TwinWindow window, _) in _twins)
        {
            window.Render();
        }

        Twin? speaker = _twins.Select(t => t.Twin).FirstOrDefault(t => t.Speech is not null);
        _bubble.Render(speaker, _display.GetMonitorAt((speaker ?? _play.Pigtails).Feet).WorkAreaPx);
    }

    private static nint Attached(Twin twin) => twin.Body.AttachedHwnd;

    /// <summary>아이가 올라탄 창은 매 프레임 위치를 확인해서, 창을 끌면 같이 움직이게 한다.</summary>
    private void Rewatch(nint before, nint after)
    {
        if (before != after)
        {
            _tracker.Unwatch(before);
            _tracker.Watch(after);
        }
    }

    private static PlatformMap BuildMap(DesktopSnapshot snapshot) => PlatformMap.Build(snapshot, minSegmentLengthPx: 60.0, headroomPx: 60.0);

    private void SlowCheck(double now)
    {
        if (_file.ReadIfChanged() is { } lines)
        {
            _play.Lines = lines;
            if (lines.Problems.Count > 0)
            {
                _tray.ShowBalloonTip(8000, "대사 파일에서 못 읽은 곳이 있어요", string.Join("\n", lines.Problems.Take(4)), Forms.ToolTipIcon.Info);
            }
        }

        bool hide = CoveredByFullscreen(now);
        if (hide != _hidden)
        {
            _hidden = hide;
            foreach ((_, TwinWindow window, _) in _twins)
            {
                if (hide)
                {
                    window.Hide();
                }
                else
                {
                    window.Show();
                }
            }

            if (hide)
            {
                _bubble.Hide();
            }
            else
            {
                _bubble.Show();
            }
        }

        if (!_hidden && !_menu.Visible)
        {
            foreach ((_, TwinWindow window, _) in _twins)
            {
                window.RaiseToTop();
            }

            _bubble.RaiseToTop();
        }
    }

    /// <summary>영상, 게임, 발표처럼 화면을 꽉 채운 창이 아이들이 있는 모니터에 떠 있는지.</summary>
    private bool CoveredByFullscreen(double now)
    {
        if (_tracker.QueryForegroundSnapshot(now) is not { IsFullscreen: true } front)
        {
            return false;
        }

        // 작업표시줄을 자동으로 숨기면 최대화한 보통 창도 화면을 꽉 채운다. 제목 줄이 있으면 전체 화면이 아니다.
        long style = User32.GetWindowLongPtr(front.Hwnd, NativeConstants.GWL_STYLE).ToInt64();
        return (style & NativeConstants.WS_CAPTION) != NativeConstants.WS_CAPTION &&
            _twins.Any(t => _display.GetMonitorAt(t.Twin.Feet).Handle == front.MonitorHandle);
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var talk = new Forms.ToolStripMenuItem("말하기", null, (_, _) => _play.TalkEnabled = !_play.TalkEnabled);
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) => talk.Checked = _play.TalkEnabled;
        menu.Items.Add("지금 놀기", null, (_, _) => _play.PlayNow());
        menu.Items.Add("화면 가운데로 부르기", null, (_, _) => _play.BringTo(StartPoint, _display.PrimaryMonitor.Scale));
        menu.Items.Add(talk);
        menu.Items.Add("대사 고치기", null, (_, _) => Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_file.Path}\"")));
        menu.Items.Add("끝내기", null, (_, _) => _app.Shutdown());
        return menu;
    }

    /// <summary>아이를 오른쪽 클릭하면 작업표시줄 아이콘과 같은 메뉴를 연다. 앞으로 가져와야 바깥을 눌렀을 때 닫힌다.</summary>
    private void OpenMenu()
    {
        _menu.Show(Forms.Cursor.Position);
        User32.SetForegroundWindow(_menu.Handle);
    }

    public void Dispose()
    {
        _tray.Visible = false;
        _tray.Dispose();
        _menu.Dispose();
        _loop.Dispose();
        _tracker.Dispose();
        _hooks.Dispose();
        _display.Dispose();
    }
}
