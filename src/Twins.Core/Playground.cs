namespace Twins.Core;

/// <summary>
/// 둘이 노는 순서를 정한다. 평소에는 각자 돌아다니다가 가끔 만나서 술래잡기, 달리기, 수다, 앉아서 쉬기를 한다.
/// 놀이 하나는 한 프레임에 한 걸음씩 진행하는 반복자(IEnumerator)이고, 아이를 마우스로 잡으면 그 자리에서 끝난다.
/// </summary>
public sealed class Playground
{
    private const double TalkDistance = 72.0;
    private const double CatchDistance = 34.0;

    private readonly Random _rng;
    private readonly Queue<(Twin Who, string Text)> _script = new();
    private readonly Dictionary<Twin, double> _nextWander = new();

    private PlatformMap _map = PlatformMap.Build(DesktopSnapshot.Empty);
    private IEnumerator<int>? _scene;
    private double _now;
    private double _nextScene;
    private double _speechEnd;
    private Twin? _speaker;
    private int _lastGame = -1;

    public Playground(Lines lines, PlatformMap map, PxPoint start, double scale, Random? rng = null)
    {
        Lines = lines;
        _map = map;
        _rng = rng ?? new Random();
        Pigtails = new Twin(true, start + new PxPoint(-150.0 * scale, 0.0));
        Bangs = new Twin(false, start + new PxPoint(150.0 * scale, 0.0));
        _nextWander[Pigtails] = _nextWander[Bangs] = 0.0;
        _scene = Greeting().GetEnumerator();
    }

    public Twin Pigtails { get; }

    public Twin Bangs { get; }

    public Lines Lines { get; set; }

    public bool TalkEnabled { get; set; } = true;

    /// <summary>지금 하는 놀이 이름. 놀이 중이 아니면 null.</summary>
    public string? SceneName { get; private set; }

    public Twin Other(Twin twin) => twin == Pigtails ? Bangs : Pigtails;

    public void Step(double dt, PlatformMap map, PlatformMap? previousMap)
    {
        _now += dt;
        _map = map;
        Pigtails.Step(dt, map, previousMap);
        Bangs.Step(dt, map, previousMap);
        StepSpeech();

        foreach (Twin twin in new[] { Pigtails, Bangs })
        {
            if (twin.JustLandedFromThrow)
            {
                Say("쿵", twin);
            }
        }

        if (_scene is not null)
        {
            if (!_scene.MoveNext())
            {
                EndScene();
            }

            return;
        }

        Wander(Pigtails);
        Wander(Bangs);
        if (_now >= _nextScene && Pigtails.Ready && Bangs.Ready && !Talking)
        {
            PlayNow();
        }
    }

    /// <summary>바로 놀이 하나를 시작한다.</summary>
    public void PlayNow()
    {
        if (!Pigtails.Ready || !Bangs.Ready)
        {
            _nextScene = _now;
            return;
        }

        int game;
        do
        {
            game = _rng.Next(5);
        }
        while (game == _lastGame);
        _lastGame = game;
        Start(game switch { 0 => Tag(), 1 => Race(), 2 => Chat(), 3 => SitTogether(), _ => CheerTogether() });
    }

    /// <summary>둘을 주어진 자리 위에서 떨어뜨린다.</summary>
    public void BringTo(PxPoint point, double scale)
    {
        EndScene();
        Hush();
        Pigtails.Body.TeleportTo(point + new PxPoint(-60.0 * scale, 0.0));
        Bangs.Body.TeleportTo(point + new PxPoint(60.0 * scale, 0.0));
        Start(Greeting());
    }

    public void BeginDrag(Twin twin, PxPoint feet)
    {
        EndScene();
        twin.BeginDrag(feet);
        if (Other(twin).Moving)
        {
            Other(twin).Stop();
        }

        Other(twin).Face(twin.Feet.X);
        Say("번쩍", twin);
    }

    public void EndDrag(Twin twin, PxPoint velocity)
    {
        twin.EndDrag(velocity);
        Rest(3.0);
    }

    public void Poke(Twin twin)
    {
        EndScene();
        Rest(3.0);
        if (twin.Ready)
        {
            twin.Cheer(1.4);
        }

        Say("콕", twin);
    }

    // ── 말하기 ────────────────────────────────

    private bool Talking => _speaker is not null || _script.Count > 0;

    private void Say(string section, Twin first)
    {
        Hush();
        if (!TalkEnabled)
        {
            return;
        }

        foreach (Line line in Lines.Pick(section, NameOf(first), _rng))
        {
            _script.Enqueue((line.Who == Lines.PigtailsName ? Pigtails : Bangs, line.Text));
        }

        StepSpeech();
    }

    private string NameOf(Twin twin) => twin.Pigtails ? Lines.PigtailsName : Lines.BangsName;

    private void Hush()
    {
        _script.Clear();
        _speaker = null;
        Pigtails.Speech = Bangs.Speech = null;
    }

    private void StepSpeech()
    {
        if (!TalkEnabled)
        {
            Hush();
            return;
        }

        if (_speaker is not null && _now >= _speechEnd)
        {
            _speaker.Speech = null;
            _speaker = null;
        }

        if (_speaker is null && _script.TryDequeue(out (Twin Who, string Text) next))
        {
            _speaker = next.Who;
            _speaker.Speech = next.Text;
            _speechEnd = _now + Math.Clamp(1.1 + (next.Text.Length * 0.09), 1.6, 4.5);
            foreach (Twin twin in new[] { Pigtails, Bangs })
            {
                if (twin.Act is TwinAct.Idle or TwinAct.Cheer)
                {
                    twin.Face(Other(twin).Feet.X);
                }
            }
        }
    }

    // ── 혼자 돌아다니기 ───────────────────────

    private void Wander(Twin twin)
    {
        if (twin.Act != TwinAct.Idle || _now < _nextWander[twin] || Talking || twin.Body.CurrentSegment is not { } here)
        {
            return;
        }

        _nextWander[twin] = _now + Between(1.5, 4.0);
        double roll = _rng.NextDouble();
        if (roll < 0.22)
        {
            twin.Sit(Between(3.0, 6.0));
        }
        else if (roll < 0.32 && FindWindowToClimb(twin) is { } climb)
        {
            double nextScene = _nextScene;
            Start(GoUp(twin, climb));
            _nextScene = nextScene;
        }
        else if (roll < 0.45 && !here.IsTaskbar)
        {
            twin.DropDown();
        }
        else
        {
            bool run = roll > 0.85;
            double reach = (run ? 420.0 : 180.0) * twin.Scale;
            double x = twin.Feet.X + Between(-reach, reach);
            double gap = x - Other(twin).Feet.X;
            if (Math.Abs(gap) < 60.0 * twin.Scale)
            {
                x += ((gap < 0.0 ? -60.0 : 60.0) * twin.Scale) - gap; // 둘이 겹쳐 서지 않게
            }

            twin.GoTo(Inside(here, x, 40.0 * twin.Scale), run);
        }
    }

    private WindowSnapshot? FindWindowToClimb(Twin twin)
    {
        if (twin.Body.CurrentSegment is not { IsTaskbar: true } floor)
        {
            return null;
        }

        var found = new List<WindowSnapshot>();
        foreach (PxSegment ledge in _map.WindowLedges)
        {
            WindowSnapshot window = _map.WindowsByHwnd[ledge.Hwnd];
            double head = 125.0 * twin.Scale;
            if (ledge.Length < 120.0 * twin.Scale || ledge.Y > floor.Y - head || ledge.Y < FloorTop(floor) + head)
            {
                continue;
            }

            // 왼쪽 모서리로만 올라간다. 오른쪽에 매달리면 창 닫기 단추를 가린다.
            if (Math.Abs(ledge.X0 - window.BoundsPx.Left) < 1.0 && ledge.X0 > floor.X0 + (40.0 * twin.Scale) && ledge.X0 < floor.X1)
            {
                found.Add(window);
            }
        }

        return found.Count > 0 ? found[_rng.Next(found.Count)] : null;

        double FloorTop(PxSegment seg) => _map.GetMonitorAt(new PxPoint(seg.MidX, seg.Y - 1.0))?.WorkAreaPx.Top ?? 0.0;
    }

    // ── 놀이 ──────────────────────────────────

    private void Start(IEnumerable<int> scene)
    {
        EndScene();
        _scene = scene.GetEnumerator();
    }

    private void EndScene()
    {
        bool alone = SceneName == "창문 오르기";
        double nextScene = _nextScene;
        _scene = null;
        SceneName = null;
        foreach (Twin twin in new[] { Pigtails, Bangs })
        {
            if (twin.Moving)
            {
                twin.Stop();
            }
        }

        Rest(Between(7.0, 15.0));
        if (alone)
        {
            _nextScene = Math.Max(nextScene, _now + 4.0); // 혼자 논 것은 같이 놀 차례를 미루지 않는다
        }
    }

    private void Rest(double seconds)
    {
        _nextScene = _now + seconds;
        _nextWander[Pigtails] = _now + Between(0.8, 2.0);
        _nextWander[Bangs] = _now + Between(0.8, 2.0);
    }

    private IEnumerable<int> Greeting()
    {
        SceneName = "인사";
        foreach (int _ in WaitUntil(() => Pigtails.Ready && Bangs.Ready, 5.0))
        {
            yield return 0;
        }

        foreach (int _ in Meet())
        {
            yield return 0;
        }

        Say("처음 인사", Either());
        foreach (int _ in WaitTalk())
        {
            yield return 0;
        }
    }

    private IEnumerable<int> Tag()
    {
        SceneName = "술래잡기";
        foreach (int _ in Meet())
        {
            yield return 0;
        }

        if (!Together)
        {
            yield break;
        }

        Twin runner = Either();
        Twin chaser = Other(runner);
        Say("술래잡기 시작", runner);
        foreach (int _ in Wait(1.0))
        {
            yield return 0;
        }

        double giveUp = _now + Between(9.0, 16.0);
        double chaseSpeed = Between(1.05, 1.2);
        int away = Math.Sign(runner.Feet.X - chaser.Feet.X);
        away = away == 0 ? 1 : away;
        double started = _now;
        while (Together || runner.Act == TwinAct.Jump)
        {
            PxSegment ground = chaser.Body.CurrentSegment ?? default;
            double edge = away > 0 ? ground.X1 : ground.X0;
            double scale = runner.Scale;
            if (runner.Ready)
            {
                if (Math.Abs(edge - runner.Feet.X) < 70.0 * scale)
                {
                    // 벽에 몰리면 술래 머리 위를 폴짝 뛰어넘어 반대쪽으로 도망간다.
                    away = -away;
                    if (Math.Abs(chaser.Feet.X - runner.Feet.X) < 160.0 * scale)
                    {
                        runner.TryJumpTo(new PxPoint(Inside(ground, chaser.Feet.X + (away * 130.0 * scale), 50.0 * scale), ground.Y));
                    }
                }

                if (runner.Ready)
                {
                    runner.GoTo(away > 0 ? ground.X1 : ground.X0, run: true);
                }
            }

            if (_now - started > 0.7 && chaser.Ready)
            {
                chaser.GoTo(runner.Feet.X, run: true, chaseSpeed);
                if (runner.Ready && Math.Abs(runner.Feet.X - chaser.Feet.X) < CatchDistance * scale)
                {
                    foreach (int _ in Finish("잡았다", chaser))
                    {
                        yield return 0;
                    }

                    yield break;
                }
            }

            if (_now > giveUp && runner.Ready)
            {
                foreach (int _ in Finish("못 잡았다", runner))
                {
                    yield return 0;
                }

                yield break;
            }

            yield return 0;
        }
    }

    private IEnumerable<int> Race()
    {
        SceneName = "달리기";
        foreach (int _ in Meet())
        {
            yield return 0;
        }

        if (!Together || Pigtails.Body.CurrentSegment is not { } ground)
        {
            yield break;
        }

        Say("달리기 시작", Either());
        foreach (int _ in WaitTalk())
        {
            yield return 0;
        }

        double scale = Pigtails.Scale;
        double middle = (Pigtails.Feet.X + Bangs.Feet.X) * 0.5;
        double distance = Math.Min(900.0 * scale, Math.Max(middle - ground.X0, ground.X1 - middle) - (60.0 * scale));
        double goal = middle + (ground.X1 - middle > middle - ground.X0 ? distance : -distance);
        Twin winner = Either();
        Twin second = Other(winner);
        winner.GoTo(goal, run: true, Between(1.08, 1.2));
        second.GoTo(goal - (Math.Sign(goal - middle) * TalkDistance * scale), run: true, 0.95);
        foreach (int _ in WaitUntil(() => !winner.Moving && !second.Moving, 20.0))
        {
            yield return 0;
        }

        if (Together)
        {
            foreach (int _ in Finish("달리기 끝", winner))
            {
                yield return 0;
            }
        }
    }

    private IEnumerable<int> Chat()
    {
        SceneName = "수다";
        foreach (int _ in Meet())
        {
            yield return 0;
        }

        if (Together)
        {
            Say("수다", Either());
            foreach (int _ in WaitTalk())
            {
                yield return 0;
            }
        }
    }

    private IEnumerable<int> SitTogether()
    {
        foreach (int _ in Meet())
        {
            yield return 0;
        }

        if (!Together)
        {
            yield break;
        }

        SceneName = "나란히 앉기";
        Pigtails.Sit(12.0);
        Bangs.Sit(12.0);
        Pigtails.Body.FacingLeft = Bangs.Body.FacingLeft = false;
        Say("나란히 앉기", Either());
        foreach (int _ in Wait(9.0))
        {
            yield return 0;
        }
    }

    private IEnumerable<int> CheerTogether()
    {
        SceneName = "신난다";
        foreach (int _ in Meet())
        {
            yield return 0;
        }

        if (Together)
        {
            foreach (int _ in Finish("신난다", Either()))
            {
                yield return 0;
            }
        }
    }

    private IEnumerable<int> GoUp(Twin twin, WindowSnapshot window)
    {
        SceneName = "창문 오르기";
        double x = window.BoundsPx.Left;
        twin.GoTo(x, run: Math.Abs(twin.Feet.X - x) > 200.0 * twin.Scale);
        Other(twin).Face(x);
        foreach (int _ in WaitUntil(() => !twin.Moving, 20.0))
        {
            yield return 0;
        }

        if (!twin.Ready || Math.Abs(twin.Feet.X - x) > 6.0 * twin.Scale ||
            !_map.WindowsByHwnd.TryGetValue(window.Hwnd, out WindowSnapshot? now) || now.BoundsPx != window.BoundsPx)
        {
            yield break;
        }

        twin.ClimbWindow(now);
        foreach (int _ in WaitUntil(() => twin.Ready, 25.0))
        {
            yield return 0;
        }

        if (twin.Body.CurrentSegment is { IsTaskbar: false })
        {
            Say("높은 곳", twin);
            foreach (int _ in WaitTalk())
            {
                yield return 0;
            }
        }
    }

    /// <summary>같은 바닥에서 말하기 좋은 거리까지 만난다. 창문 위에 있는 아이는 내려온다.</summary>
    private IEnumerable<int> Meet()
    {
        double limit = _now + 45.0;
        if (!Together)
        {
            Say("이리 와", Pigtails.Feet.Y > Bangs.Feet.Y ? Pigtails : Bangs);
        }

        while (!Together && _now < limit)
        {
            foreach (Twin twin in new[] { Pigtails, Bangs })
            {
                if (twin.Ready && !twin.Moving && twin.Body.CurrentSegment is { } here)
                {
                    if (!here.IsTaskbar)
                    {
                        twin.DropDown();
                    }
                    else if (twin == Bangs && Pigtails.Body.CurrentSegment is { IsTaskbar: true } there && there != here)
                    {
                        twin.GoTo(Pigtails.Feet.X, run: true);
                    }
                }
            }

            yield return 0;
        }

        if (!Together)
        {
            yield break;
        }

        // 가운데에서 만난다. 바닥 끝에 붙어 있으면 자리를 안쪽으로 옮긴다.
        PxSegment ground = Pigtails.Body.CurrentSegment!.Value;
        double half = TalkDistance * 0.5 * Pigtails.Scale;
        double middle = Inside(ground, (Pigtails.Feet.X + Bangs.Feet.X) * 0.5, half + (45.0 * Pigtails.Scale));
        Twin left = Pigtails.Feet.X <= Bangs.Feet.X ? Pigtails : Bangs;
        bool far = Math.Abs(Pigtails.Feet.X - Bangs.Feet.X) > 320.0 * Pigtails.Scale;
        left.GoTo(middle - half, far);
        Other(left).GoTo(middle + half, far);
        foreach (int _ in WaitUntil(() => !Pigtails.Moving && !Bangs.Moving, 30.0))
        {
            yield return 0;
        }

        Pigtails.Face(Bangs.Feet.X);
        Bangs.Face(Pigtails.Feet.X);
        foreach (int _ in WaitTalk())
        {
            yield return 0;
        }
    }

    private IEnumerable<int> Finish(string section, Twin winner)
    {
        Other(winner).Stop();
        winner.Cheer(2.6);
        Say(section, winner);
        foreach (int _ in Wait(1.6))
        {
            yield return 0;
        }

        if (section is "잡았다" or "신난다" && Other(winner).Ready)
        {
            Other(winner).Cheer(1.8);
        }

        foreach (int _ in WaitTalk())
        {
            yield return 0;
        }
    }

    private bool Together =>
        Pigtails.Ready && Bangs.Ready &&
        Pigtails.Body.CurrentSegment is { } a && Bangs.Body.CurrentSegment is { } b && a == b;

    private Twin Either() => _rng.Next(2) == 0 ? Pigtails : Bangs;

    private double Between(double min, double max) => min + (_rng.NextDouble() * (max - min));

    private static double Inside(PxSegment segment, double x, double pad)
    {
        double p = Math.Min(pad, segment.Length * 0.5);
        return Math.Clamp(x, segment.X0 + p, segment.X1 - p);
    }

    private IEnumerable<int> Wait(double seconds)
    {
        double end = _now + seconds;
        return WaitUntil(() => _now >= end, seconds + 1.0);
    }

    private IEnumerable<int> WaitTalk() => WaitUntil(() => !Talking, 20.0);

    private IEnumerable<int> WaitUntil(Func<bool> done, double limit)
    {
        double end = _now + limit;
        while (!done() && _now < end)
        {
            yield return 0;
        }
    }
}
