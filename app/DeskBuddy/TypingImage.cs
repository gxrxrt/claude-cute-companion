using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace DeskBuddy;

public sealed class TypingImage : Control
{
    private static readonly Lazy<SKImage> Work = new(() => Load("sol-work"));
    private static readonly Lazy<SKImage> Stand = new(() => Load("sol"));
    private static readonly Lazy<SKImage> Blink = new(() => Load("sol-blink"));
    public const double IdlePeriod = 5.4;
    private static readonly (double At, double X, double Y, double Strength)[] Keystrokes =
    [
        (.04, .349, .693, .86), (.22, .485, .711, .94), (.38, .389, .693, .76),
        (.51, .368, .698, .92), (.72, .463, .708, 1), (.89, .503, .714, .72),
        (1.19, .352, .694, .80), (1.35, .474, .711, .90), (1.50, .397, .697, .74),
        (1.65, .453, .706, .86), (2.05, .374, .697, 1), (2.26, .489, .713, .84),
        (2.43, .467, .708, .73), (2.67, .358, .694, .92), (3.02, .497, .712, .83),
    ];
    private double? elapsed;
    private bool standing;
    private bool blinking;

    public static readonly StyledProperty<IImage?> SourceProperty =
        AvaloniaProperty.Register<TypingImage, IImage?>(nameof(Source));

    static TypingImage() => AffectsRender<TypingImage>(SourceProperty);

    public IImage? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public void SetTypingTime(double? seconds, bool idle = false, bool blink = false)
    {
        if (elapsed == seconds && standing == idle && blinking == blink)
            return;
        elapsed = seconds;
        standing = idle;
        blinking = blink;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (Source is not { } source || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;
        var factor = Math.Min(Bounds.Width / source.Size.Width, Bounds.Height / source.Size.Height);
        var size = source.Size * factor;
        var target = new Rect((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2, size.Width, size.Height);
        if (elapsed is { } time)
            context.Custom(new MeshDraw(target, time, standing, blinking));
        else
            context.DrawImage(source, new Rect(source.Size), target);
    }

    private static SKImage Load(string name)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://DeskBuddy/Assets/{name}.png"));
        using var data = SKData.Create(stream);
        return SKImage.FromEncodedData(data) ?? throw new InvalidDataException($"Cannot decode {name}.");
    }

    private sealed class MeshDraw(Rect target, double time, bool idle, bool blink) : ICustomDrawOperation
    {
        private const int Columns = 28;
        private const int Rows = 48;
        private const int IdleColumns = 14;
        private const int IdleRows = 24;
        private static readonly ushort[] Indices = BuildIndices(Columns, Rows);
        private static readonly ushort[] IdleIndices = BuildIndices(IdleColumns, IdleRows);

        public Rect Bounds => target.Inflate(Math.Max(target.Width, target.Height) * .03);
        public bool HitTest(Point p) => target.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature is null)
                return;
            using var lease = feature.Lease();
            var image = idle ? (blink ? Blink.Value : Stand.Value) : Work.Value;
            var columns = idle ? IdleColumns : Columns;
            var rows = idle ? IdleRows : Rows;
            var positions = new SKPoint[(columns + 1) * (rows + 1)];
            var uv = new SKPoint[positions.Length];
            for (var row = 0; row <= rows; row++)
            for (var col = 0; col <= columns; col++)
            {
                var x = (double)col / columns;
                var y = (double)row / rows;
                var i = row * (columns + 1) + col;
                uv[i] = new SKPoint((float)(x * image.Width), (float)(y * image.Height));
                var (dx, dy) = Movement(x, y, time, idle);
                positions[i] = new SKPoint((float)(target.X + (x + dx) * target.Width),
                    (float)(target.Y + (y + dy) * target.Height));
            }

            using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, positions, uv, null,
                idle ? IdleIndices : Indices);
            using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp,
                new SKSamplingOptions(SKFilterMode.Linear));
            using var paint = new SKPaint { Shader = shader, IsAntialias = true };
            lease.SkCanvas.DrawVertices(vertices, SKBlendMode.Src, paint);
        }

        private static ushort[] BuildIndices(int columns, int rows)
        {
            var result = new ushort[rows * columns * 6];
            var p = 0;
            for (var y = 0; y < rows; y++)
            for (var x = 0; x < columns; x++)
            {
                var a = y * (columns + 1) + x;
                var b = a + columns + 1;
                result[p++] = (ushort)a;
                result[p++] = (ushort)(a + 1);
                result[p++] = (ushort)b;
                result[p++] = (ushort)(a + 1);
                result[p++] = (ushort)(b + 1);
                result[p++] = (ushort)b;
            }
            return result;
        }
    }

    public static (double X, double Y) Movement(double x, double y, double time, bool idle)
    {
        if (idle)
        {
            // One periodic upper-body gesture. Both the closed-eye and open-eye
            // textures use the same clock and geometry, with fixed hips and feet.
            var phase = time % IdlePeriod / IdlePeriod * Math.Tau;
            var upper = 1 - Ease((y - .37) / .23);
            var inhale = .5 - .5 * Math.Cos(phase);
            var lean = .00385 * Math.Sin(phase);
            return (upper * (.48 - y) * lean * 2.55,
                upper * ((x - .50) * lean / 2.55 - .00462 * inhale));
        }

        // The pelvis/boots and the laptop are pins. Hair follows a slower phase
        // than the head. Key strikes are brief and alternate across both hands.
        var breath = Math.Sin(time * Math.Tau / 4.2);
        var attention = Math.Sin(time * Math.Tau / 3.1 - .45);
        var torso = Falloff(y, .37, .23) * Falloff(x, .55, .40);
        var head = 1 - Ease((y - .18) / .41);
        var hair = Falloff(y, .48, .16) * (1 - Falloff(x, .53, .32));
        var dx = head * .011 * attention + hair * .013 * Math.Sin(time * Math.Tau / 3.1 - 1.25);
        var dy = head * .006 * breath + torso * .007 * breath;
        var laptop = (1 - Ease((x - .25) / .11)) * Ease((y - .55) / .07);
        var pinWork = (1 - laptop) * (1 - Ease((y - .59) / .13));
        var lift = 0d;
        if (x is > .28 and < .57 && y is > .65 and < .75)
        {
            var cadence = time % 3.65;
            foreach (var (at, cx, cy, strength) in Keystrokes)
            {
                var local = cadence - at;
                if (local is < 0 or >= .23)
                    continue;
                // Raise the fingertip gradually, then land on the key faster.
                var tap = Ease(local / .14) * (1 - Ease((local - .14) / .09));
                lift += Falloff(x, cx, .056) * Falloff(y, cy, .031) * tap * strength;
            }
        }
        return (dx * pinWork, dy * pinWork - lift * .011);
    }

    private static double Falloff(double value, double center, double radius) =>
        1 - Ease(Math.Abs(value - center) / radius);

    private static double Ease(double value)
    {
        var t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
