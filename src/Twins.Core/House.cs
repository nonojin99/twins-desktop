namespace Twins.Core;

/// <summary>유리 돔 집. 바닥에 놓여 있고, 마우스로 들어 옮기면 그 자리 바닥으로 내려온다. 안에서는 아이들이 작아진다.</summary>
public sealed class House
{
    /// <summary>집 크기. 안의 길과 아이들도 같이 바뀐다.</summary>
    private const double Zoom = 2.0 / 3.0;

    // Zoom이 1일 때의 그림 크기와 그 안의 길(DIP, 왼쪽 위 기준). my/house.py layer=path 로 뽑은 값이다.
    public const double Width = 300.0 * Zoom;
    public const double Height = 401.0 * Zoom;
    public const double ChildSize = 0.42 * Zoom;

    /// <summary>안에서 문 앞까지 난 오솔길이 잔디와 만나는 자리.</summary>
    public const double Gate = 0.684;

    private const double DoorSize = 0.20 * Zoom;
    private const double BaseGap = 4.0 * Zoom; // 그림 아래 여백

    private static readonly Track Lawn = new((73.0, 328.8), (89.5, 335.7), (111.4, 339.4), (136.7, 338.1), (163.3, 332.7), (188.6, 326.1), (210.5, 321.2), (227.0, 318.8));
    private static readonly Track Path = new((178.3, 328.8), (175.1, 321.1), (173.2, 298.8), (171.3, 292.0), (168.7, 285.4), (166.0, 279.5));

    private double _fallSpeed;

    public House(PxPoint feet, double scale)
    {
        Feet = feet;
        Scale = scale;
    }

    public bool Shown { get; set; } = true;

    public bool Held { get; set; }

    /// <summary>받침 아래 가운데(화면 픽셀).</summary>
    public PxPoint Feet { get; set; }

    public double Scale { get; private set; }

    public PxRect Bounds => PxRect.FromXYWH(
        Feet.X - (Width * 0.5 * Scale), Feet.Y - ((Height - BaseGap) * Scale), Width * Scale, Height * Scale);

    public void Step(double dt, PlatformMap map)
    {
        Scale = map.GetDpiScaleAt(Feet);
        if (Held)
        {
            _fallSpeed = 0.0;
            return;
        }

        PxRect work = map.GetMonitorAt(Feet)?.WorkAreaPx ?? map.VirtualBoundsPx;
        double half = Math.Min(Width * 0.5 * Scale, work.Width * 0.5);
        _fallSpeed += CharacterBody.DefaultGravityPxPerSec2 * Scale * dt;
        double y = Math.Min(Feet.Y + (_fallSpeed * dt), work.Bottom);
        if (y >= work.Bottom)
        {
            _fallSpeed = 0.0;
        }

        Feet = new PxPoint(Math.Clamp(Feet.X, work.Left + half, work.Right - half), y);
    }

    /// <summary>안의 한 자리. at은 0(왼쪽 끝·오솔길 입구)에서 1(오른쪽 끝·오두막 문)까지다.</summary>
    public (PxPoint Feet, double Size) Spot(bool onPath, double at)
    {
        PxPoint p = (onPath ? Path : Lawn).At(at);
        return (Bounds.TopLeft + (p * Scale), onPath ? ChildSize + ((DoorSize - ChildSize) * at) : ChildSize);
    }

    /// <summary>길 전체 길이(DIP).</summary>
    public static double Length(bool onPath) => (onPath ? Path : Lawn).Length;

    private sealed class Track
    {
        private readonly PxPoint[] _points;
        private readonly double[] _along;

        public Track(params (double X, double Y)[] points)
        {
            _points = points.Select(p => new PxPoint(p.X, p.Y) * Zoom).ToArray();
            _along = new double[_points.Length];
            for (int i = 1; i < _points.Length; i++)
            {
                _along[i] = _along[i - 1] + _points[i - 1].DistanceTo(_points[i]);
            }
        }

        public double Length => _along[^1];

        public PxPoint At(double at)
        {
            double d = Math.Clamp(at, 0.0, 1.0) * Length;
            int i = 1;
            while (i < _points.Length - 1 && _along[i] < d)
            {
                i++;
            }

            return PxPoint.Lerp(_points[i - 1], _points[i], (d - _along[i - 1]) / (_along[i] - _along[i - 1]));
        }
    }
}
