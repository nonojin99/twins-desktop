using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Twins.Core;

namespace Twins.App;

/// <summary>유리 돔 집의 안쪽 풍경. 받침이나 오두막, 나무를 잡고 끌면 집이 옮겨진다.</summary>
internal sealed class HouseWindow : DragWindow
{
    private readonly House _house;

    public HouseWindow(House house)
    {
        _house = house;
        Width = House.Width;
        Height = House.Height;
        Content = HouseImage.Load("house_back.png");
    }

    protected override PxPoint Anchor => _house.Feet;

    public void Render() => Place(_house.Bounds);
}

/// <summary>집 앞을 덮는 유리. 안에 있는 아이보다 앞에 그려지고, 마우스는 그대로 통과한다.</summary>
internal sealed class GlassWindow : OverlayWindow
{
    private readonly House _house;

    public GlassWindow(House house)
        : base(clickThrough: true)
    {
        _house = house;
        Width = House.Width;
        Height = House.Height;
        Content = HouseImage.Load("house_glass.png");
    }

    public void Render() => Place(_house.Bounds);
}

internal static class HouseImage
{
    public static Image Load(string asset)
    {
        using System.IO.Stream png = Assets.Open(asset);
        var image = new Image
        {
            Source = BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
            Stretch = Stretch.Fill
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }
}
