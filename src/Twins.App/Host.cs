using System.Diagnostics;
using System.Windows;
using Twins.App.Shell;
using Twins.App.Win32;
using Twins.Core;
using Forms = System.Windows.Forms;

namespace Twins.App;

/// <summary>화면·창 정보, 둘의 놀이, 창들(아이 둘, 말풍선, 유리 돔 집), 작업표시줄 아이콘을 한데 묶어 돌린다.</summary>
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
    private readonly House _house;
    private readonly HouseWindow _houseWindow;
    private readonly GlassWindow _glass;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.NotifyIcon _tray;

    private DesktopSnapshot _snapshot;
    private PlatformMap _map;
    private double _nextSlowCheck;
    private bool _hidden;
    private int _stacked = -1;

    public Host(Application app)
    {
        _app = app;
        _loop = new FrameLoop(app.Dispatcher);
        _tracker = new WindowTracker(_display, _hooks, new UiDispatcher(app.Dispatcher), () => _loop.CurrentTimeSec);
        _hooks.Start();
        _tracker.ForceRefresh(_loop.CurrentTimeSec);
        _snapshot = _tracker.Current;
        _map = BuildMap(_snapshot);

        Settings settings = Settings.Load();
        MonitorInfo screen = _display.PrimaryMonitor;
        _house = new House(new PxPoint(
            settings.HouseX ?? screen.WorkAreaPx.Right - (((House.Width * 0.5) + 50.0) * screen.Scale), settings.HouseY ?? screen.WorkAreaPx.Bottom), screen.Scale)
        {
            Shown = settings.House
        };
        _house.Step(0.0, _map);
        _play = new Playground(Lines.Parse(Lines.BuiltInText), _map, StartPoint, screen.Scale, _house) { TalkEnabled = settings.Talk };
        _houseWindow = new HouseWindow(_house);
        _houseWindow.DragStarted += feet =>
        {
            _play.HoldHouse();
            _house.Feet = feet;
        };
        _houseWindow.DragMoved += feet => _house.Feet = feet;
        _houseWindow.DragEnded += () =>
        {
            _house.Held = false;
            SaveSettings();
        };
        _houseWindow.MouseRightButtonUp += (_, _) => OpenMenu();
        _glass = new GlassWindow(_house);
        _houseWindow.Show();
        _glass.Show();
        ShowHouseWindows();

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

        _houseWindow.Render();
        _glass.Render();
        Restack(force: false);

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
            foreach (Window window in _twins.Select(t => (Window)t.Window).Append(_bubble))
            {
                window.Visibility = hide ? Visibility.Hidden : Visibility.Visible;
            }

            ShowHouseWindows();
        }

        if (!_hidden && !_menu.Visible)
        {
            Restack(force: true);
        }
    }

    private void ShowHouseWindows()
    {
        Visibility visibility = _house.Shown && !_hidden ? Visibility.Visible : Visibility.Hidden;
        _houseWindow.Visibility = _glass.Visibility = visibility;
    }

    /// <summary>앞에서부터 말풍선, 밖에 있는 아이, 유리, 집 안에 있는 아이, 집 풍경 순서로 겹친다.</summary>
    private void Restack(bool force)
    {
        int behind = (_play.Pigtails.BehindGlass ? 1 : 0) + (_play.Bangs.BehindGlass ? 2 : 0);
        if (behind == _stacked && !force)
        {
            return;
        }

        _stacked = behind;
        ILookup<bool, OverlayWindow> twins = _twins.ToLookup(t => t.Twin.BehindGlass, t => (OverlayWindow)t.Window);
        OverlayWindow.Stack(new OverlayWindow[] { _bubble }.Concat(twins[false]).Append(_glass).Concat(twins[true]).Append(_houseWindow));
    }

    private void SaveSettings() =>
        new Settings(_house.Feet.X, _house.Feet.Y, _house.Shown, _play.TalkEnabled).Save();

    /// <summary>영상, 게임, 발표처럼 화면을 꽉 채운 창이 아이들이나 집이 있는 모니터에 떠 있는지.</summary>
    private bool CoveredByFullscreen(double now)
    {
        if (_tracker.QueryForegroundSnapshot(now) is not { IsFullscreen: true } front)
        {
            return false;
        }

        // 작업표시줄을 자동으로 숨기면 최대화한 보통 창도 화면을 꽉 채운다. 제목 줄이 있으면 전체 화면이 아니다.
        long style = User32.GetWindowLongPtr(front.Hwnd, NativeConstants.GWL_STYLE).ToInt64();
        return (style & NativeConstants.WS_CAPTION) != NativeConstants.WS_CAPTION &&
            _twins.Select(t => t.Twin.Feet).Append(_house.Shown ? _house.Feet : _twins[0].Twin.Feet)
                .Any(feet => _display.GetMonitorAt(feet).Handle == front.MonitorHandle);
    }

    private Forms.ContextMenuStrip BuildMenu()
    {
        var talk = new Forms.ToolStripMenuItem("말하기", null, (_, _) =>
        {
            _play.TalkEnabled = !_play.TalkEnabled;
            SaveSettings();
        });
        var house = new Forms.ToolStripMenuItem("유리 돔 집 놓기", null, (_, _) =>
        {
            _play.ShowHouse(!_house.Shown);
            ShowHouseWindows();
            SaveSettings();
        });
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) =>
        {
            talk.Checked = _play.TalkEnabled;
            house.Checked = _house.Shown;
        };
        menu.Items.Add("지금 놀기", null, (_, _) => _play.PlayNow());
        menu.Items.Add("화면 가운데로 부르기", null, (_, _) => _play.BringTo(StartPoint, _display.PrimaryMonitor.Scale));
        menu.Items.Add(house);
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
