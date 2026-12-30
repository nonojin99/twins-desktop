using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Twins.Core;

namespace Twins.App;

/// <summary>한 아이의 그림 한 장. 한 줄이 동작 하나이고, 기본 방향은 오른쪽이다.</summary>
internal sealed class SpriteSheet
{
    private sealed record Meta(int FrameWidth, int FrameHeight, Anim[] Anims);

    private sealed record Anim(string Name, int Row, int Frames, double Fps, bool Loop);

    // 이보다 옅은 가장자리는 완전히 비워서, 아이 바깥을 누르면 뒤에 있는 창이 눌리게 한다.
    private const byte MinAlpha = 24;

    private readonly Dictionary<string, (Anim Anim, BitmapSource[] Frames)> _anims = new();

    public SpriteSheet(string name)
    {
        Meta meta;
        using (Stream json = Assets.Open(name + ".json"))
        {
            meta = JsonSerializer.Deserialize<Meta>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        }

        BitmapSource sheet = Decode(name + ".png");
        foreach (Anim anim in meta.Anims)
        {
            var frames = new BitmapSource[anim.Frames];
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = new CroppedBitmap(sheet, new Int32Rect(i * meta.FrameWidth, anim.Row * meta.FrameHeight, meta.FrameWidth, meta.FrameHeight));
                frames[i].Freeze();
            }

            _anims[anim.Name] = (anim, frames);
        }
    }

    public BitmapSource FrameFor(Twin twin)
    {
        (Anim anim, BitmapSource[] frames) = _anims[twin.Act == TwinAct.Climb ? "hang" : twin.Act.ToString().ToLowerInvariant()];
        int index = (int)(twin.AnimTime * anim.Fps);
        return frames[anim.Loop ? index % frames.Length : Math.Min(index, frames.Length - 1)];
    }

    private static BitmapSource Decode(string asset)
    {
        using Stream png = Assets.Open(asset);
        BitmapSource source = new FormatConvertedBitmap(
            BitmapFrame.Create(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0.0);
        int stride = source.PixelWidth * 4;
        var pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < MinAlpha)
            {
                pixels[i] = pixels[i + 1] = pixels[i + 2] = pixels[i + 3] = 0;
            }
        }

        return BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
    }
}

internal static class Assets
{
    public static Stream Open(string name) => typeof(Assets).Assembly.GetManifestResourceStream(name)!;
}
