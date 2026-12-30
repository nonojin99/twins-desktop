using Twins.Core;
using Xunit;
using Xunit.Abstractions;

namespace Twins.Tests;

public class HouseTests
{
    private const double Dt = 1.0 / 60.0;
    private readonly ITestOutputHelper _out;

    public HouseTests(ITestOutputHelper output) => _out = output;

    private static PlatformMap Desk(double k)
    {
        var monitor = MonitorInfo.Create(1, "M", new PxRect(0, 0, 1920 * k, 1080 * k), new PxRect(0, 0, 1920 * k, 1040 * k), (int)(96 * k), true);
        var window = new WindowSnapshot(10, 1, "app", "App", "t", PxRect.FromLTRB(300 * k, 350 * k, 1000 * k, 800 * k), 0, false, false, false, PxPoint.Zero, 0.0);
        return PlatformMap.Build(new DesktopSnapshot(new[] { monitor }, new[] { window }, 0, 0.0));
    }

    private static Playground New(PlatformMap map, int seed, double k = 1.0) =>
        new(Lines.Parse(Lines.BuiltInText), map, new PxPoint(960 * k, 700 * k), k, new House(new PxPoint(1700 * k, 1040 * k), k), new Random(seed));

    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(2, 1.5)]
    [InlineData(3, 1.0)]
    public void HalfAnHourWithTheHouse(int seed, double k)
    {
        PlatformMap map = Desk(k);
        Playground play = New(map, seed, k);
        var scenes = new Dictionary<string, int>();
        double inside = 0, hidden = 0, sceneTime = 0;
        string? last = null;
        Assert.True(play.Pigtails.Settled && play.Bangs.Settled);
        for (int i = 0; i < 60 * 60 * 30; i++)
        {
            var before = new[] { play.Pigtails, play.Bangs }.Select(t => (t, t.Feet, t.Size)).ToArray();
            play.Step(Dt, map, map);
            sceneTime = play.SceneName == last ? sceneTime + Dt : 0;
            if (play.SceneName is { } name && name != last)
            {
                scenes[name] = scenes.GetValueOrDefault(name) + 1;
            }

            last = play.SceneName;
            Assert.True(play.SceneName is null || sceneTime < 150, play.SceneName);
            foreach ((Twin twin, PxPoint feet, double size) in before)
            {
                Assert.True(feet.DistanceTo(twin.Feet) < 60 * k, $"{play.SceneName} {twin.Act}: {feet} -> {twin.Feet}");
                Assert.True(Math.Abs(size - twin.Size) < 0.06, $"크기가 튐: {size} -> {twin.Size}");
                Assert.InRange(twin.Feet.Y, 0, (1040 * k) + 0.01);
                Assert.True(!twin.Settled || play.House!.Bounds.Contains(twin.Feet));
                Assert.True(twin.Inside || !twin.Ready || twin.Size > 0.9 || twin.Body.IsGrounded);
                inside += twin.Inside ? Dt : 0;
                hidden += twin.Hidden ? Dt : 0;
            }
        }

        _out.WriteLine(string.Join(", ", scenes.Select(p => $"{p.Key} {p.Value}")) + $" / 집 안 {inside / 2:0}s, 숨음 {hidden:0}s");
        Assert.True(scenes["집에서 놀기"] >= 4);
        Assert.True(hidden > 5);
    }

    [Fact]
    public void StartsInsideThenJumpsOut()
    {
        PlatformMap map = Desk(1.0);
        Playground play = New(map, 4);
        string? heard = null;
        for (int i = 0; i < 60 * 14 && !(play.Pigtails.Ready && play.Bangs.Ready); i++)
        {
            heard ??= play.Pigtails.Speech ?? play.Bangs.Speech;
            play.Step(Dt, map, map);
        }

        Assert.NotNull(heard);
        Assert.True(play.Pigtails.Ready && play.Bangs.Ready);
        Assert.Equal(1.0, play.Pigtails.Size, 3);
        Assert.Equal(1040, play.Bangs.Feet.Y);
    }

    [Fact]
    public void MovingTheHouseCarriesTheChildren_AndItFallsToTheFloor()
    {
        PlatformMap map = Desk(1.0);
        Playground play = New(map, 5);
        play.Step(Dt, map, map);
        PxPoint offset = play.Pigtails.Feet - play.House!.Feet;
        play.HoldHouse();
        play.House.Feet = new PxPoint(800, 500);
        play.Step(Dt, map, map);
        Assert.Equal(offset.X, play.Pigtails.Feet.X - 800, 6);
        play.House.Held = false;
        for (int i = 0; i < 120; i++)
        {
            play.Step(Dt, map, map);
        }

        Assert.Equal(new PxPoint(800, 1040), play.House.Feet);
    }

    [Fact]
    public void DropAChildOnTheHouse_GoesIn_AndPuttingTheHouseAwayBringsThemOut()
    {
        PlatformMap map = Desk(1.0);
        Playground play = New(map, 6);
        play.BeginDrag(play.Bangs, new PxPoint(900, 500));
        Run(play, map, 1);
        Assert.Equal(1.0, play.Bangs.Size, 3);
        play.Bangs.Body.UpdateDrag(play.House!.Feet - new PxPoint(0, 150));
        play.EndDrag(play.Bangs, PxPoint.Zero);
        Run(play, map, 1);
        Assert.True(play.Bangs.Settled);
        play.ShowHouse(false);
        Run(play, map, 2);
        Assert.False(play.Pigtails.Inside || play.Bangs.Inside);
        Assert.Equal(1.0, play.Pigtails.Size, 3);
        Assert.Equal(1040, play.Pigtails.Feet.Y);
    }

    private static void Run(Playground play, PlatformMap map, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            play.Step(Dt, map, map);
        }
    }
}
