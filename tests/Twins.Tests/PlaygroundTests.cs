using Twins.Core;
using Xunit;
using Xunit.Abstractions;

namespace Twins.Tests;

public class PlaygroundTests
{
    private readonly ITestOutputHelper _out;

    public PlaygroundTests(ITestOutputHelper output) => _out = output;

    private static WindowSnapshot Window(nint hwnd, PxRect bounds, int z = 0) =>
        new(hwnd, 1, "app", "App", "t", bounds, z, false, false, false, PxPoint.Zero, 0.0);

    private static PlatformMap Desk(double scale = 1.0, params WindowSnapshot[] windows)
    {
        var monitor = MonitorInfo.Create(1, "M", new PxRect(0, 0, 1920 * scale, 1080 * scale), new PxRect(0, 0, 1920 * scale, 1040 * scale), (int)(96 * scale), true);
        return PlatformMap.Build(new DesktopSnapshot(new[] { monitor }, windows, 0, 0.0));
    }

    private static Playground New(PlatformMap map, int seed, double scale = 1.0) =>
        new(Lines.Parse(Lines.BuiltInText), map, new PxPoint(960 * scale, 700 * scale), scale, rng: new Random(seed));

    /// <summary>30분을 돌려도 화면 밖으로 나가거나, 굳거나, 순간이동하지 않는다.</summary>
    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(2, 1.5)]
    [InlineData(3, 1.0)]
    [InlineData(4, 2.0)]
    public void HalfAnHourOfPlay(int seed, double k)
    {
        PlatformMap map = Desk(k,
            Window(10, PxRect.FromLTRB(300 * k, 250 * k, 1000 * k, 800 * k), 0),
            Window(11, PxRect.FromLTRB(800 * k, 500 * k, 1600 * k, 980 * k), 1),
            Window(12, PxRect.FromLTRB(0, 60 * k, 960 * k, 1040 * k), 2));
        Playground play = New(map, seed, k);
        var scenes = new Dictionary<string, int>();
        var acts = new Dictionary<TwinAct, double>();
        var said = new HashSet<string>();
        string? last = null;
        double sceneTime = 0;
        const double dt = 1.0 / 60.0;
        for (int i = 0; i < 60 * 60 * 30; i++)
        {
            PxPoint a = play.Pigtails.Feet;
            PxPoint b = play.Bangs.Feet;
            play.Step(dt, map, map);
            if (play.SceneName is { } name && name != last)
            {
                scenes[name] = scenes.GetValueOrDefault(name) + 1;
                sceneTime = 0;
            }

            last = play.SceneName;
            sceneTime += dt;
            Assert.True(play.SceneName is null || sceneTime < 120, $"{play.SceneName} 놀이가 끝나지 않음");
            foreach ((Twin twin, PxPoint before) in new[] { (play.Pigtails, a), (play.Bangs, b) })
            {
                Assert.InRange(twin.Feet.X, 0, 1920 * k);
                Assert.InRange(twin.Feet.Y, 0, (1040 * k) + 0.01);
                Assert.True(before.DistanceTo(twin.Feet) < 60 * k, $"{twin.Act} {play.SceneName}: {before} -> {twin.Feet}");
                acts[twin.Act] = acts.GetValueOrDefault(twin.Act) + dt;
                if (twin.Speech is { } s)
                {
                    said.Add(s);
                }
            }

            Assert.False(play.Pigtails.Speech is not null && play.Bangs.Speech is not null);
        }

        _out.WriteLine(string.Join(", ", scenes.Select(p => $"{p.Key} {p.Value}")));
        _out.WriteLine(string.Join(", ", acts.Select(p => $"{p.Key} {p.Value:0}s")));
        _out.WriteLine($"서로 다른 말 {said.Count}가지");
        foreach (string scene in new[] { "인사", "술래잡기", "달리기", "수다", "나란히 앉기", "신난다", "창문 오르기" })
        {
            Assert.True(scenes.ContainsKey(scene), scene);
        }

        foreach (TwinAct act in Enum.GetValues<TwinAct>().Where(x => x != TwinAct.Drag))
        {
            Assert.True(acts.ContainsKey(act), act.ToString());
        }
    }

    [Fact]
    public void TagEndsBothWays_AndTheCatcherSpeaksFirst()
    {
        PlatformMap map = Desk();
        var ends = new HashSet<string>();
        for (int seed = 0; seed < 40; seed++)
        {
            Playground play = New(map, seed);
            bool tag = false;
            for (int i = 0; i < 60 * 240; i++)
            {
                play.Step(1.0 / 60.0, map, map);
                tag |= play.SceneName == "술래잡기";
                if (tag && play.SceneName == "술래잡기" && (play.Pigtails.Act == TwinAct.Cheer || play.Bangs.Act == TwinAct.Cheer))
                {
                    Twin winner = play.Pigtails.Act == TwinAct.Cheer ? play.Pigtails : play.Bangs;
                    Assert.NotNull(winner.Speech);
                    double gap = Math.Abs(play.Pigtails.Feet.X - play.Bangs.Feet.X);
                    ends.Add(gap < 40 ? "잡힘" : "못 잡음");
                    _out.WriteLine($"{seed}: {gap:0} {winner.Speech}");
                    break;
                }
            }
        }

        Assert.Equal(2, ends.Count);
    }

    [Fact]
    public void PickUpThrowAndLand_WithTalk()
    {
        PlatformMap map = Desk();
        Playground play = New(map, 5);
        Run(play, map, 8);
        play.BeginDrag(play.Bangs, new PxPoint(500, 400));
        Assert.NotNull(play.Bangs.Speech);
        play.Bangs.Body.UpdateDrag(new PxPoint(600, 300));
        Run(play, map, 3);
        Assert.Equal(TwinAct.Drag, play.Bangs.Act);
        Assert.Equal(new PxPoint(600, 300), play.Bangs.Feet);
        play.EndDrag(play.Bangs, new PxPoint(900, -900));
        string? heard = null;
        for (int i = 0; i < 60 * 6; i++)
        {
            play.Step(1.0 / 60.0, map, map);
            heard ??= play.Bangs.Speech is { } s && play.Bangs.Body.IsGrounded ? s : null;
        }

        Assert.True(play.Bangs.Ready);
        Assert.NotNull(heard);
    }

    [Fact]
    public void TalkOff_IsSilentButPlayGoesOn()
    {
        PlatformMap map = Desk();
        Playground play = New(map, 6);
        play.TalkEnabled = false;
        int scenes = 0;
        string? last = null;
        for (int i = 0; i < 60 * 300; i++)
        {
            play.Step(1.0 / 60.0, map, map);
            Assert.Null(play.Pigtails.Speech);
            Assert.Null(play.Bangs.Speech);
            scenes += play.SceneName is not null && play.SceneName != last ? 1 : 0;
            last = play.SceneName;
        }

        Assert.True(scenes > 4);
    }

    [Fact]
    public void WindowMovedOrClosedUnderneath_TheyRideOrFall()
    {
        PxRect r = PxRect.FromLTRB(400, 600, 1400, 900);
        PlatformMap map = Desk(1.0, Window(7, r));
        Playground play = New(map, 9);
        play.Pigtails.Body.TeleportTo(new PxPoint(900, 600), map);
        play.Pigtails.Stop();
        PlatformMap moved = Desk(1.0, Window(7, PxRect.FromLTRB(450, 580, 1450, 880)));
        play.Pigtails.Step(1.0 / 60.0, moved, map);
        Assert.Equal(new PxPoint(950, 580), play.Pigtails.Feet);
        PlatformMap closed = Desk();
        for (int i = 0; i < 120; i++)
        {
            play.Pigtails.Step(1.0 / 60.0, closed, i == 0 ? moved : closed);
        }

        Assert.Equal(1040, play.Pigtails.Feet.Y);
    }

    private static void Run(Playground play, PlatformMap map, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            play.Step(1.0 / 60.0, map, map);
        }
    }
}
