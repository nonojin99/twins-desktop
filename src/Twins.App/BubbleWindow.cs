using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Twins.Core;

namespace Twins.App;

/// <summary>
/// 말풍선. 마우스가 그대로 통과하고, 말하는 아이의 머리 위를 따라다닌다.
/// 창 크기는 늘 같고 그 안에 풍선만 크기를 바꿔 그린다. 말이 없을 때는 빈 채로 떠 있다.
/// </summary>
internal sealed class BubbleWindow : OverlayWindow
{
    private const double MaxTextWidth = 210.0;
    private const double MaxTextHeight = 84.0;
    private const double PadX = 14.0;
    private const double PadY = 9.0;
    private const double Tail = 9.0;
    private const double Edge = 2.0;

    private readonly Balloon _balloon = new();

    public BubbleWindow()
        : base(clickThrough: true)
    {
        Content = _balloon;
        Width = _balloon.Width = MaxTextWidth + (PadX * 2.0) + Edge;
        Height = _balloon.Height = MaxTextHeight + (PadY * 2.0) + Tail;
    }

    public void Render(Twin? speaker, PxRect workArea)
    {
        _balloon.SetText(speaker?.Speech, speaker?.Pigtails ?? false);
        if (speaker is null)
        {
            return;
        }

        double k = speaker.Scale;
        double head = speaker.Size * speaker.Act switch { TwinAct.Sit => 82.0, TwinAct.Cheer => 112.0, _ => 104.0 };
        Size size = _balloon.BodySize;
        BubblePlacement place = BubbleLayout.Place(speaker.Feet - new PxPoint(0.0, head * k), size.Width * k, size.Height * k, workArea, 1.0 * k, 4.0 * k, 26.0 * k);
        bool below = place.TailSide == BubbleTailSide.Top;
        _balloon.SetTail(place.TailOffsetPx / k, down: !below);
        Place(PxRect.FromXYWH(
            place.BoundsPx.Left - ((Width - size.Width) * 0.5 * k),
            below ? place.BoundsPx.Top : place.BoundsPx.Bottom - (Height * k),
            Width * k,
            Height * k));
    }

    private sealed class Balloon : FrameworkElement
    {
        private static readonly Typeface Face = new(
            new FontFamily("Malgun Gothic, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        private static readonly Brush Ink = Frozen(0x4A, 0x33, 0x28);
        private static readonly Brush Paper = Frozen(0xFF, 0xFC, 0xF4);
        private static readonly Pen PigtailsEdge = EdgePen(0xE0, 0x98, 0x2C);
        private static readonly Pen BangsEdge = EdgePen(0x3F, 0x8F, 0x78);

        private string? _speech;
        private FormattedText? _text;
        private bool _pigtails;
        private double _tailX;
        private bool _tailDown = true;

        /// <summary>꼬리까지 포함한 풍선 크기.</summary>
        public Size BodySize { get; private set; }

        public void SetText(string? speech, bool pigtails)
        {
            if (speech == _speech && pigtails == _pigtails)
            {
                return;
            }

            _speech = speech;
            _pigtails = pigtails;
            _text = null;
            if (speech is not null)
            {
                _text = new FormattedText(speech, CultureInfo.GetCultureInfo("ko-KR"), FlowDirection.LeftToRight, Face, 15.0, Ink, 1.25)
                {
                    MaxTextWidth = MaxTextWidth,
                    MaxTextHeight = MaxTextHeight,
                    Trimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center
                };
                _text.MaxTextWidth = Math.Min(MaxTextWidth, Math.Ceiling(_text.Width) + 1.0);
                BodySize = new Size(
                    Math.Max(64.0, _text.MaxTextWidth + (PadX * 2.0)),
                    Math.Ceiling(_text.Height) + (PadY * 2.0) + Tail);
            }

            InvalidateVisual();
        }

        public void SetTail(double x, bool down)
        {
            if (Math.Abs(x - _tailX) > 0.5 || down != _tailDown)
            {
                _tailX = x;
                _tailDown = down;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_text is null)
            {
                return;
            }

            double bodyWidth = BodySize.Width;
            double bodyHeight = BodySize.Height;
            dc.PushTransform(new TranslateTransform((Width - bodyWidth) * 0.5, _tailDown ? Height - bodyHeight : 0.0));
            double top = _tailDown ? Edge * 0.5 : Tail;
            double height = bodyHeight - Tail - (Edge * 0.5);
            var body = new RectangleGeometry(new Rect(Edge * 0.5, top, bodyWidth - Edge, height), 16.0, 16.0);
            double foot = _tailDown ? top + height - 1.0 : top + 1.0;
            double tip = _tailDown ? bodyHeight - 1.0 : 1.0;
            var tail = new StreamGeometry();
            using (StreamGeometryContext g = tail.Open())
            {
                g.BeginFigure(new Point(_tailX - 7.0, foot), isFilled: true, isClosed: true);
                g.LineTo(new Point(_tailX, tip), isStroked: true, isSmoothJoin: true);
                g.LineTo(new Point(_tailX + 7.0, foot), isStroked: true, isSmoothJoin: true);
            }

            dc.DrawGeometry(Paper, _pigtails ? PigtailsEdge : BangsEdge, Geometry.Combine(body, tail, GeometryCombineMode.Union, null));
            dc.DrawText(_text, new Point((bodyWidth - _text.MaxTextWidth) * 0.5, top + ((height - _text.Height) * 0.5)));
            dc.Pop();
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Pen EdgePen(byte r, byte g, byte b)
        {
            var pen = new Pen(Frozen(r, g, b), Edge) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }
    }
}
