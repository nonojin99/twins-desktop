namespace Twins.Core;

public enum TwinAct
{
    Idle, Walk, Run, Sit, Hang, Climb, Jump, Fall, Drag, Cheer
}

/// <summary>한 아이의 몸과 동작. 무엇을 할지는 Playground가 정하고, 여기서는 그 동작을 물리에 맞춰 해낸다.</summary>
public sealed class Twin
{
    // 걷기·뛰기 그림이 만들어질 때의 속도. 실제 속도가 다르면 그림 재생 속도를 맞춰 발이 미끄러지지 않게 한다.
    public const double WalkSpeed = 36.1;
    public const double RunSpeed = 110.0;

    private const double ClimbSpeed = 80.0;
    private const double HandHeight = 62.0;
    private const double MaxClimbJump = 260.0;

    private double _targetX;
    private double _speed;
    private double _duration;
    private nint _climbHwnd;

    public Twin(bool pigtails, PxPoint feet)
    {
        Pigtails = pigtails;
        Body = new CharacterBody(feet);
    }

    public bool Pigtails { get; }

    public CharacterBody Body { get; }

    public TwinAct Act { get; private set; } = TwinAct.Fall;

    /// <summary>이번 동작이 시작된 뒤 지난 그림 시간(초). 걷기·뛰기는 실제 속도에 비례해 흐른다.</summary>
    public double AnimTime { get; private set; }

    public double ActTime { get; private set; }

    /// <summary>지금 말풍선에 띄울 말. 없으면 null.</summary>
    public string? Speech { get; internal set; }

    public PxPoint Feet => Body.PositionPx;

    public double Scale => Body.MonitorScale;

    /// <summary>발을 딛고 있고 새 동작을 시킬 수 있는 상태.</summary>
    public bool Ready => Body.IsGrounded && Act is TwinAct.Idle or TwinAct.Walk or TwinAct.Run or TwinAct.Sit or TwinAct.Cheer;

    public bool Moving => Act is TwinAct.Walk or TwinAct.Run;

    /// <summary>던져졌다가 이번 프레임에 땅에 멈춰 섰는지.</summary>
    public bool JustLandedFromThrow { get; private set; }

    private bool _thrown;

    public void GoTo(double x, bool run, double speedFactor = 1.0)
    {
        _targetX = x;
        _speed = (run ? RunSpeed : WalkSpeed) * speedFactor;
        Set(run ? TwinAct.Run : TwinAct.Walk);
    }

    public void Stop() => Set(TwinAct.Idle);

    public void Sit(double seconds) => Set(TwinAct.Sit, seconds);

    public void Cheer(double seconds) => Set(TwinAct.Cheer, seconds);

    public void Face(double x)
    {
        if (Math.Abs(x - Feet.X) > 1.0)
        {
            Body.FacingLeft = x < Feet.X;
        }
    }

    public bool TryJumpTo(PxPoint target)
    {
        if (!Ballistics.TrySolveJumpArc(Feet, target, Body.GravityPxPerSec2, out BallisticSolution jump, Scale))
        {
            return false;
        }

        Launch(jump.LaunchVelocityPxPerSec);
        return true;
    }

    /// <summary>딛고 있는 창문 앞으로 살짝 뛰어내린다.</summary>
    public void DropDown()
    {
        Body.PositionPx = new PxPoint(Feet.X, Feet.Y + (2.0 * Scale));
        Launch(new PxPoint(0.0, 20.0 * Scale));
    }

    /// <summary>창문 왼쪽 옆에서 뛰어올라 모서리를 잡고 위로 올라간다. 창문 바로 옆에 서 있을 때 부른다.</summary>
    public void ClimbWindow(WindowSnapshot window)
    {
        double rise = Math.Clamp(Feet.Y - (window.BoundsPx.Top + (HandHeight * Scale)), 0.0, MaxClimbJump * Scale);
        Launch(new PxPoint(0.0, -Math.Sqrt(2.0 * Body.GravityPxPerSec2 * Scale * rise)));
        Body.PositionPx = new PxPoint(window.BoundsPx.Left, Feet.Y);
        Body.FacingLeft = false;
        _climbHwnd = window.Hwnd;
    }

    public void BeginDrag(PxPoint feet)
    {
        _climbHwnd = 0;
        _thrown = false;
        Body.BeginDrag(feet);
        Set(TwinAct.Drag);
    }

    public void EndDrag(PxPoint velocity)
    {
        Body.ReleaseDrag(velocity, Scale);
        _thrown = Body.IsThrown;
        Set(TwinAct.Fall);
    }

    public void Step(double dt, PlatformMap map, PlatformMap? previousMap)
    {
        JustLandedFromThrow = false;
        ActTime += dt;
        AnimTime += dt * (Act switch
        {
            TwinAct.Walk => _speed / WalkSpeed,
            TwinAct.Run => _speed / RunSpeed,
            _ => 1.0
        });

        switch (Act)
        {
            case TwinAct.Walk or TwinAct.Run:
                StepMove(dt, map, previousMap);
                break;

            case TwinAct.Hang:
                Body.Step(dt, map, previousMap);
                if (!Body.IsEdgeHanging)
                {
                    Set(TwinAct.Fall);
                }
                else if (ActTime >= _duration)
                {
                    Set(TwinAct.Climb);
                }

                break;

            case TwinAct.Climb:
                StepClimb(dt, map, previousMap);
                break;

            case TwinAct.Jump or TwinAct.Fall:
                StepAir(dt, map, previousMap);
                break;

            default:
                Body.ApplyGroundFriction = true;
                Body.Step(dt, map, previousMap);
                if (Act != TwinAct.Drag && !Body.IsGrounded)
                {
                    Set(TwinAct.Fall);
                }
                else if (Act is TwinAct.Sit or TwinAct.Cheer && ActTime >= _duration)
                {
                    Set(TwinAct.Idle);
                }

                break;
        }
    }

    private void StepMove(double dt, PlatformMap map, PlatformMap? previousMap)
    {
        double left = _targetX - Feet.X;
        double speed = _speed * Scale;
        Body.FacingLeft = left < 0.0;
        Body.ApplyGroundFriction = false;
        Body.VelocityPxPerSec = new PxPoint(Math.Sign(left) * speed, 0.0);
        Body.Step(dt, map, previousMap);

        if (!Body.IsGrounded)
        {
            Set(TwinAct.Fall);
        }
        else if (Math.Abs(left) <= Math.Max(2.0, speed * dt) || Body.HitWallThisStep)
        {
            Body.VelocityPxPerSec = PxPoint.Zero;
            Set(TwinAct.Idle);
        }
    }

    private void StepAir(double dt, PlatformMap map, PlatformMap? previousMap)
    {
        Body.Step(dt, map, previousMap);

        if (_climbHwnd != 0 && Body.VelocityPxPerSec.Y >= 0.0)
        {
            nint hwnd = _climbHwnd;
            _climbHwnd = 0;
            if (Climbable(map, hwnd) is { } window)
            {
                Body.AttachToEdgeHang(hwnd, side: -1, new PxPoint(window.BoundsPx.Left, Feet.Y));
                Set(TwinAct.Hang, 1.8);
                return;
            }
        }

        if (Body.IsGrounded)
        {
            JustLandedFromThrow = _thrown;
            _thrown = false;
            _climbHwnd = 0;
            Body.VelocityPxPerSec = PxPoint.Zero;
            Set(TwinAct.Idle);
        }
        else if (Act == TwinAct.Jump && Body.VelocityPxPerSec.Y > 250.0 * Scale)
        {
            Set(TwinAct.Fall);
        }
    }

    private void StepClimb(double dt, PlatformMap map, PlatformMap? previousMap)
    {
        nint hwnd = Body.AttachedHwnd;
        Body.Step(dt, map, previousMap);
        if (!Body.IsEdgeHanging || Climbable(map, hwnd) is not { } window)
        {
            Body.DetachEdgeHang();
            Set(TwinAct.Fall);
            return;
        }

        double top = window.BoundsPx.Top;
        double y = Feet.Y - (ClimbSpeed * Scale * dt);
        Body.PositionPx = new PxPoint(Feet.X, y);
        if (y <= top)
        {
            double inward = Math.Min(24.0 * Scale, window.BoundsPx.Width * 0.5);
            Body.TeleportTo(new PxPoint(Feet.X + inward, top), map);
            Set(TwinAct.Idle);
        }
    }

    private static WindowSnapshot? Climbable(PlatformMap map, nint hwnd) =>
        map.WindowsByHwnd.TryGetValue(hwnd, out WindowSnapshot? w) &&
        !w.IsMinimized && !w.IsMaximized && !w.IsFullscreen && !w.IsCloaked ? w : null;

    private void Launch(PxPoint velocity)
    {
        _climbHwnd = 0;
        Body.Launch(velocity);
        Set(TwinAct.Jump);
    }

    private void Set(TwinAct act, double duration = 0.0)
    {
        _duration = duration;
        ActTime = 0.0;
        if (Act != act)
        {
            Act = act;
            AnimTime = 0.0;
        }
    }
}
