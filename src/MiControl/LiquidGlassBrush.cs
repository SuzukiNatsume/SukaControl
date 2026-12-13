using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace SukaControl;

internal sealed record AuroraStop(double CenterX, double CenterY, double WidthRatio, double HeightRatio, Color Color);

internal sealed record LiquidGlassPalette(
    string Name,
    bool IsDark,
    Color Fill,
    Color FillStrong,
    Color FillSubtle,
    Color FillHover,
    Color SidebarFill,
    Color Ink,
    Color Muted,
    Color Edge,
    Color EdgeSoft,
    Color Divider,
    Color Glint,
    Color Rim,
    Color PillTop,
    Color PillBottom,
    Color PillGlow,
    Color PillInk,
    Color AccentText,
    Color WallStart,
    Color WallMid,
    Color WallEnd,
    AuroraStop[] Aurora)
{
    static Color C(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);
    static Color Hex(string hex)
    {
        hex = hex.TrimStart('#');
        byte r = Convert.ToByte(hex[..2], 16);
        byte g = Convert.ToByte(hex[2..4], 16);
        byte b = Convert.ToByte(hex[4..6], 16);
        return Color.FromArgb(255, r, g, b);
    }

    public static LiquidGlassPalette ForSystem(bool dark)
    {
        string theme = DetectAccentFamily();
        return Create(theme, dark);
    }

    static string DetectAccentFamily()
    {
        try
        {
            var accent = new UISettings().GetColorValue(UIColorType.Accent);
            (string Name, Color Ref)[] presets =
            [
                ("purple", Hex("#983ebd")),
                ("blue", Hex("#007aff")),
                ("pink", Hex("#f74f9e")),
                ("red", Hex("#ff5257")),
                ("orange", Hex("#f7821b")),
                ("yellow", Hex("#e5ac00")),
                ("green", Hex("#34b54a")),
                ("graphite", Hex("#7c808a"))
            ];
            int min = Math.Min(accent.R, Math.Min(accent.G, accent.B));
            int max = Math.Max(accent.R, Math.Max(accent.G, accent.B));
            if (max - min < 22) return "graphite";

            string best = "purple";
            double bestDist = double.MaxValue;
            foreach (var (name, reference) in presets)
            {
                if (name == "graphite") continue;
                double dr = accent.R - reference.R;
                double dg = accent.G - reference.G;
                double db = accent.B - reference.B;
                double dist = dr * dr + dg * dg + db * db;
                if (dist < bestDist) { bestDist = dist; best = name; }
            }
            return best;
        }
        catch
        {
            return "purple";
        }
    }

    public static LiquidGlassPalette Create(string family, bool dark)
    {
        var fill = dark ? C(148, 24, 26, 38) : C(143, 246, 248, 255);
        var fillStrong = dark ? C(236, 24, 27, 40) : C(242, 248, 250, 255);
        var fillSubtle = dark ? C(16, 255, 255, 255) : C(92, 255, 255, 255);
        var fillHover = dark ? C(24, 255, 255, 255) : C(16, 20, 25, 35);
        var sidebarFill = dark ? C(174, 26, 28, 42) : C(168, 242, 245, 252);
        var ink = dark ? Hex("#f5f7fb") : Hex("#141923");
        var muted = dark ? Hex("#b6c0d4") : Hex("#475267");
        var edge = dark ? C(41, 255, 255, 255) : C(199, 255, 255, 255);
        var edgeSoft = dark ? C(28, 255, 255, 255) : C(26, 20, 25, 35);
        var divider = dark ? C(23, 255, 255, 255) : C(21, 20, 25, 35);
        var glint = dark ? C(36, 255, 255, 255) : C(122, 255, 255, 255);
        var rim = dark ? C(82, 255, 255, 255) : C(224, 255, 255, 255);
        var pillInk = family == "yellow" ? Hex("#1f1600") : Colors.White;

        return (family, dark) switch
        {
            ("blue", false) => new("blue", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#1e8dff"), Hex("#0066e0"), C(92, 0, 122, 255), pillInk, Hex("#005ec4"),
                Hex("#cfe3fb"), Hex("#d4ecfa"), Hex("#c7dcf5"),
                [new(0.15, 0.18, 0.68, 0.58, C(143, 72, 168, 255)), new(0.86, 0.22, 0.62, 0.56, C(122, 86, 214, 240)), new(0.74, 0.84, 0.58, 0.52, C(117, 108, 146, 250)), new(0.20, 0.82, 0.64, 0.58, C(112, 120, 196, 255))]),
            ("blue", true) => new("blue", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#2494ff"), Hex("#0a6fe8"), C(107, 10, 132, 255), pillInk, Hex("#7ec4ff"),
                Hex("#0b1322"), Hex("#0f1b2e"), Hex("#0c1526"),
                [new(0.15, 0.18, 0.68, 0.58, C(112, 16, 118, 232)), new(0.86, 0.22, 0.60, 0.54, C(92, 28, 168, 214)), new(0.74, 0.84, 0.56, 0.52, C(92, 58, 92, 206)), new(0.22, 0.82, 0.64, 0.58, C(97, 24, 96, 184))]),
            ("pink", false) => new("pink", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#fb5ca8"), Hex("#db2e83"), C(92, 247, 79, 158), pillInk, Hex("#b81d6a"),
                Hex("#f8d8ea"), Hex("#f5d6e4"), Hex("#ebd2ec"),
                [new(0.15, 0.18, 0.68, 0.58, C(143, 255, 134, 194)), new(0.86, 0.22, 0.62, 0.56, C(122, 255, 174, 188)), new(0.74, 0.84, 0.58, 0.52, C(117, 214, 136, 242)), new(0.20, 0.82, 0.64, 0.58, C(112, 246, 148, 204))]),
            ("pink", true) => new("pink", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#ff66b0"), Hex("#e03589"), C(107, 247, 79, 158), pillInk, Hex("#ff9ed0"),
                Hex("#1c0f1b"), Hex("#241322"), Hex("#1a101e"),
                [new(0.15, 0.18, 0.68, 0.58, C(107, 224, 58, 138)), new(0.86, 0.22, 0.60, 0.54, C(87, 176, 62, 168)), new(0.74, 0.84, 0.56, 0.52, C(87, 214, 88, 128)), new(0.22, 0.82, 0.64, 0.58, C(92, 142, 48, 118))]),
            ("red", false) => new("red", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#ff5d62"), Hex("#d93038"), C(92, 255, 82, 87), pillInk, Hex("#be1e28"),
                Hex("#f8d8da"), Hex("#f5dcd6"), Hex("#f0d2dc"),
                [new(0.15, 0.18, 0.68, 0.58, C(138, 255, 126, 130)), new(0.86, 0.22, 0.62, 0.56, C(122, 255, 168, 132)), new(0.74, 0.84, 0.58, 0.52, C(112, 242, 122, 156)), new(0.20, 0.82, 0.64, 0.58, C(107, 252, 146, 138))]),
            ("red", true) => new("red", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#ff666b"), Hex("#df363e"), C(107, 255, 82, 87), pillInk, Hex("#ff969a"),
                Hex("#1d0f13"), Hex("#241316"), Hex("#1b1015"),
                [new(0.15, 0.18, 0.68, 0.58, C(107, 218, 52, 60)), new(0.86, 0.22, 0.60, 0.54, C(87, 196, 78, 58)), new(0.74, 0.84, 0.56, 0.52, C(87, 178, 42, 86)), new(0.22, 0.82, 0.64, 0.58, C(92, 146, 38, 48))]),
            ("orange", false) => new("orange", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#ff922b"), Hex("#df650c"), C(92, 247, 130, 27), pillInk, Hex("#b84a00"),
                Hex("#f8e4d0"), Hex("#f6e0cc"), Hex("#f2d9ce"),
                [new(0.15, 0.18, 0.68, 0.58, C(143, 255, 174, 96)), new(0.86, 0.22, 0.62, 0.56, C(122, 255, 206, 128)), new(0.74, 0.84, 0.58, 0.52, C(112, 248, 146, 126)), new(0.20, 0.82, 0.64, 0.58, C(112, 252, 186, 120))]),
            ("orange", true) => new("orange", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#ff9c3b"), Hex("#e66c12"), C(107, 247, 130, 27), pillInk, Hex("#ffbe78"),
                Hex("#1c130c"), Hex("#24180f"), Hex("#1b120e"),
                [new(0.15, 0.18, 0.68, 0.58, C(107, 224, 112, 22)), new(0.86, 0.22, 0.60, 0.54, C(87, 204, 142, 36)), new(0.74, 0.84, 0.56, 0.52, C(87, 188, 72, 46)), new(0.22, 0.82, 0.64, 0.58, C(92, 154, 78, 28))]),
            ("yellow", false) => new("yellow", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#f7c600"), Hex("#d99b00"), C(92, 245, 190, 0), pillInk, Hex("#946600"),
                Hex("#f6eed2"), Hex("#f5e9cb"), Hex("#eee4cc"),
                [new(0.15, 0.18, 0.68, 0.58, C(143, 255, 218, 92)), new(0.86, 0.22, 0.62, 0.56, C(117, 255, 198, 118)), new(0.74, 0.84, 0.58, 0.52, C(117, 238, 222, 126)), new(0.20, 0.82, 0.64, 0.58, C(112, 250, 210, 126))]),
            ("yellow", true) => new("yellow", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#ffd01a"), Hex("#dea200"), C(102, 245, 190, 0), pillInk, Hex("#ffe169"),
                Hex("#1a160b"), Hex("#221c0e"), Hex("#19160d"),
                [new(0.15, 0.18, 0.68, 0.58, C(97, 214, 164, 18)), new(0.86, 0.22, 0.60, 0.54, C(82, 188, 128, 28)), new(0.74, 0.84, 0.56, 0.52, C(77, 164, 146, 36)), new(0.22, 0.82, 0.64, 0.58, C(87, 146, 108, 24))]),
            ("green", false) => new("green", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#48c759"), Hex("#249e38"), C(89, 72, 199, 89), pillInk, Hex("#16792b"),
                Hex("#d2f0dc"), Hex("#d2eee6"), Hex("#cfead8"),
                [new(0.15, 0.18, 0.68, 0.58, C(138, 102, 218, 134)), new(0.86, 0.22, 0.62, 0.56, C(122, 92, 216, 196)), new(0.74, 0.84, 0.58, 0.52, C(112, 138, 218, 118)), new(0.20, 0.82, 0.64, 0.58, C(112, 96, 198, 164))]),
            ("green", true) => new("green", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#52d163"), Hex("#2aa83f"), C(102, 72, 199, 89), pillInk, Hex("#7ef091"),
                Hex("#0c1a13"), Hex("#102119"), Hex("#0c1915"),
                [new(0.15, 0.18, 0.68, 0.58, C(102, 42, 178, 76)), new(0.86, 0.22, 0.60, 0.54, C(87, 28, 168, 148)), new(0.74, 0.84, 0.56, 0.52, C(82, 68, 158, 72)), new(0.22, 0.82, 0.64, 0.58, C(92, 26, 128, 92))]),
            ("graphite", false) => new("graphite", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#8b8e96"), Hex("#666972"), C(82, 120, 124, 134), pillInk, Hex("#474b54"),
                Hex("#dde1e8"), Hex("#e4e7ee"), Hex("#d8dde6"),
                [new(0.15, 0.18, 0.68, 0.58, C(138, 164, 174, 192)), new(0.86, 0.22, 0.62, 0.56, C(122, 188, 194, 208)), new(0.74, 0.84, 0.58, 0.52, C(117, 152, 162, 180)), new(0.20, 0.82, 0.64, 0.58, C(112, 176, 182, 196))]),
            ("graphite", true) => new("graphite", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#9498a2"), Hex("#6f737d"), C(92, 140, 144, 154), pillInk, Hex("#d4d7de"),
                Hex("#111318"), Hex("#191c22"), Hex("#13161b"),
                [new(0.15, 0.18, 0.68, 0.58, C(87, 116, 124, 140)), new(0.86, 0.22, 0.60, 0.54, C(77, 92, 102, 120)), new(0.74, 0.84, 0.56, 0.52, C(71, 108, 114, 128)), new(0.22, 0.82, 0.64, 0.58, C(82, 84, 92, 108))]),
            (_, false) => new("purple", false, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#aa4dd4"), Hex("#8a2eb8"), C(87, 154, 62, 204), pillInk, Hex("#7100a8"),
                Hex("#d7e0f6"), Hex("#e4d8f2"), Hex("#d9cbe6"),
                [new(0.14, 0.18, 0.68, 0.58, C(128, 168, 126, 255)), new(0.86, 0.22, 0.62, 0.56, C(117, 114, 186, 255)), new(0.72, 0.84, 0.58, 0.52, C(112, 235, 146, 198)), new(0.22, 0.82, 0.64, 0.58, C(107, 126, 152, 232))]),
            (_, true) => new("purple", true, fill, fillStrong, fillSubtle, fillHover, sidebarFill, ink, muted, edge, edgeSoft, divider, glint, rim,
                Hex("#b359d4"), Hex("#983ebd"), C(107, 176, 86, 212), pillInk, Hex("#e7baff"),
                Hex("#10121b"), Hex("#171526"), Hex("#121624"),
                [new(0.14, 0.18, 0.68, 0.58, C(112, 132, 68, 214)), new(0.86, 0.22, 0.60, 0.54, C(97, 52, 126, 206)), new(0.74, 0.84, 0.56, 0.52, C(87, 172, 68, 138)), new(0.22, 0.82, 0.64, 0.58, C(97, 48, 76, 154))])
        };
    }
}

internal sealed class LiquidGlassBrush : XamlCompositionBrushBase
{
    static readonly object SurfaceLock = new();
    static CompositionDrawingSurface? sharedNormalSurface;
    static Compositor? sharedCompositor;

    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    public static readonly DependencyProperty TintColorProperty =
        DependencyProperty.Register(nameof(TintColor), typeof(Color), typeof(LiquidGlassBrush),
            new PropertyMetadata(Color.FromArgb(148, 24, 26, 38), OnVisualPropertyChanged));

    public float BlurAmount
    {
        get => (float)GetValue(BlurAmountProperty);
        set => SetValue(BlurAmountProperty, value);
    }

    public static readonly DependencyProperty BlurAmountProperty =
        DependencyProperty.Register(nameof(BlurAmount), typeof(float), typeof(LiquidGlassBrush),
            new PropertyMetadata(28f, OnVisualPropertyChanged));

    public float Saturation
    {
        get => (float)GetValue(SaturationProperty);
        set => SetValue(SaturationProperty, value);
    }

    public static readonly DependencyProperty SaturationProperty =
        DependencyProperty.Register(nameof(Saturation), typeof(float), typeof(LiquidGlassBrush),
            new PropertyMetadata(1.75f, OnVisualPropertyChanged));

    public float RefractionAmount
    {
        get => (float)GetValue(RefractionAmountProperty);
        set => SetValue(RefractionAmountProperty, value);
    }

    public static readonly DependencyProperty RefractionAmountProperty =
        DependencyProperty.Register(nameof(RefractionAmount), typeof(float), typeof(LiquidGlassBrush),
            new PropertyMetadata(18f, OnVisualPropertyChanged));

    bool connected;

    static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LiquidGlassBrush brush && brush.connected)
            brush.RebuildBrush();
    }

    protected override void OnConnected()
    {
        base.OnConnected();
        connected = true;
        RebuildBrush();
    }

    protected override void OnDisconnected()
    {
        connected = false;
        if (CompositionBrush != null)
        {
            CompositionBrush.Dispose();
            CompositionBrush = null;
        }
        base.OnDisconnected();
    }

    void RebuildBrush()
    {
        var previous = CompositionBrush;
        FallbackColor = Color.FromArgb(228, TintColor.R, TintColor.G, TintColor.B);

        try
        {
            var compositor = CompositionTarget.GetCompositorForCurrentThread();
            CompositionEffectBrush? brush = RefractionAmount > 0.5f
                ? TryCreateRefractingGlass(compositor) ?? TryCreateFrostedGlass(compositor)
                : TryCreateFrostedGlass(compositor);
            CompositionBrush = brush;
        }
        catch (Exception ex)
        {
            Store.Log("LiquidGlassBrush fallback: " + ex.Message);
            CompositionBrush = null;
        }
        finally
        {
            previous?.Dispose();
        }
    }

    CompositionEffectBrush? TryCreateRefractingGlass(Compositor compositor)
    {
        try
        {
            var normalSurface = GetOrCreateNormalSurface(compositor);
            if (normalSurface == null) return null;

            var graph = new CompositeEffect
            {
                Mode = CanvasComposite.SourceOver,
                Sources =
                {
                    new DisplacementMapEffect
                    {
                        Amount = RefractionAmount,
                        XChannelSelect = EffectChannelSelect.Red,
                        YChannelSelect = EffectChannelSelect.Green,
                        Source = new SaturationEffect
                        {
                            Saturation = Saturation,
                            Source = new GaussianBlurEffect
                            {
                                BlurAmount = BlurAmount,
                                BorderMode = EffectBorderMode.Hard,
                                Optimization = EffectOptimization.Balanced,
                                Source = new CompositionEffectSourceParameter("Backdrop")
                            }
                        },
                        Displacement = new CompositionEffectSourceParameter("NormalMap")
                    },
                    new ColorSourceEffect { Color = TintColor }
                }
            };

            using var factory = compositor.CreateEffectFactory(graph);
            var effectBrush = factory.CreateBrush();
            effectBrush.SetSourceParameter("Backdrop", compositor.CreateBackdropBrush());

            var mapBrush = compositor.CreateSurfaceBrush(normalSurface);
            mapBrush.Stretch = CompositionStretch.Fill;
            effectBrush.SetSourceParameter("NormalMap", mapBrush);
            return effectBrush;
        }
        catch
        {
            return null;
        }
    }

    CompositionEffectBrush? TryCreateFrostedGlass(Compositor compositor)
    {
        try
        {
            var graph = new CompositeEffect
            {
                Mode = CanvasComposite.SourceOver,
                Sources =
                {
                    new SaturationEffect
                    {
                        Saturation = Saturation,
                        Source = new GaussianBlurEffect
                        {
                            BlurAmount = BlurAmount,
                            BorderMode = EffectBorderMode.Hard,
                            Optimization = EffectOptimization.Balanced,
                            Source = new CompositionEffectSourceParameter("Backdrop")
                        }
                    },
                    new ColorSourceEffect { Color = TintColor }
                }
            };

            using var factory = compositor.CreateEffectFactory(graph);
            var effectBrush = factory.CreateBrush();
            effectBrush.SetSourceParameter("Backdrop", compositor.CreateBackdropBrush());
            return effectBrush;
        }
        catch
        {
            return null;
        }
    }

    static CompositionDrawingSurface? GetOrCreateNormalSurface(Compositor compositor)
    {
        lock (SurfaceLock)
        {
            if (sharedNormalSurface != null && ReferenceEquals(sharedCompositor, compositor))
                return sharedNormalSurface;

            const int size = 256;
            var pixels = GenerateRoundedBevelNormalMap(size);
            var canvasDevice = CanvasDevice.GetSharedDevice();
            using var graphicsDevice = CanvasComposition.CreateCompositionGraphicsDevice(compositor, canvasDevice);
            var surface = graphicsDevice.CreateDrawingSurface(
                new Size(size, size),
                Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
                Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied);

            using (var session = CanvasComposition.CreateDrawingSession(surface))
            using (var bitmap = CanvasBitmap.CreateFromBytes(session, pixels, size, size, Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized))
            {
                session.Clear(Colors.Transparent);
                session.DrawImage(bitmap);
            }

            sharedCompositor = compositor;
            sharedNormalSurface = surface;
            return sharedNormalSurface;
        }
    }

    static byte[] GenerateRoundedBevelNormalMap(int size)
    {
        var pixels = new byte[size * size * 4];
        const double corner = 0.18;
        const double half = 1.0 - corner;
        const double rim = 0.16;

        for (int y = 0; y < size; y++)
        {
            double ny = (y + 0.5) / size * 2.0 - 1.0;
            for (int x = 0; x < size; x++)
            {
                double nx = (x + 0.5) / size * 2.0 - 1.0;
                double qx = Math.Abs(nx) - half;
                double qy = Math.Abs(ny) - half;
                double outX = Math.Max(qx, 0.0);
                double outY = Math.Max(qy, 0.0);
                double distOutside = Math.Sqrt(outX * outX + outY * outY);
                double distInside = Math.Min(Math.Max(qx, qy), 0.0);
                double sdf = distOutside + distInside - corner;

                double depth = Math.Max(0.0, -sdf);
                double dx = 0.0, dy = 0.0;

                if (depth < rim)
                {
                    double t = 1.0 - depth / rim;
                    double strength = t * t * (3.0 - 2.0 * t);
                    double gx, gy;
                    if (outX > 0.0 || outY > 0.0)
                    {
                        double len = Math.Max(1e-6, distOutside);
                        gx = Math.Sign(nx) * (outX / len);
                        gy = Math.Sign(ny) * (outY / len);
                    }
                    else if (qx > qy) { gx = Math.Sign(nx); gy = 0.0; }
                    else { gx = 0.0; gy = Math.Sign(ny); }
                    dx = gx * strength;
                    dy = gy * strength;
                }

                byte r = (byte)Math.Clamp((int)Math.Round(128.0 + dx * 124.0), 0, 255);
                byte g = (byte)Math.Clamp((int)Math.Round(128.0 + dy * 124.0), 0, 255);
                int idx = (y * size + x) * 4;
                pixels[idx + 0] = 128;
                pixels[idx + 1] = g;
                pixels[idx + 2] = r;
                pixels[idx + 3] = 255;
            }
        }
        return pixels;
    }
}

internal static class LiquidGlassVisuals
{
    // Matches CSS --lg-reflection: linear-gradient(115deg, white 8%/23%, transparent 38%..72%, white 4%/12%)
    public static LinearGradientBrush CreateReflection(bool dark) => new()
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(0.91, 0.42),
        GradientStops =
        {
            new GradientStop { Offset = 0.00, Color = Color.FromArgb(dark ? (byte)22 : (byte)59, 255, 255, 255) },
            new GradientStop { Offset = 0.38, Color = Color.FromArgb(0, 255, 255, 255) },
            new GradientStop { Offset = 0.72, Color = Color.FromArgb(0, 255, 255, 255) },
            new GradientStop { Offset = 1.00, Color = Color.FromArgb(dark ? (byte)11 : (byte)31, 255, 255, 255) }
        }
    };

    // Matches CSS --lg-selection gradient
    public static LinearGradientBrush CreateSelectionPill(LiquidGlassPalette p) => new()
    {
        StartPoint = new Point(0.5, 0),
        EndPoint = new Point(0.5, 1),
        GradientStops =
        {
            new GradientStop { Offset = 0.00, Color = p.PillTop },
            new GradientStop { Offset = 1.00, Color = p.PillBottom }
        }
    };

    public static LinearGradientBrush CreateWallBase(LiquidGlassPalette p) => new()
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(0.82, 0.57),
        GradientStops =
        {
            new GradientStop { Offset = 0.00, Color = p.WallStart },
            new GradientStop { Offset = 0.49, Color = p.WallMid },
            new GradientStop { Offset = 1.00, Color = p.WallEnd }
        }
    };

    // Chromatic dispersion rim matching CSS --lg-lens-shadow (cyan left + pink right)
    public static LinearGradientBrush CreateChromaticEdge(bool dark) => new()
    {
        StartPoint = new Point(0, 0.5),
        EndPoint = new Point(1, 0.5),
        GradientStops =
        {
            new GradientStop { Offset = 0.00, Color = Color.FromArgb(dark ? (byte)64 : (byte)68, 106, 233, 255) },
            new GradientStop { Offset = 0.14, Color = Color.FromArgb(dark ? (byte)48 : (byte)190, 255, 255, 255) },
            new GradientStop { Offset = 0.86, Color = Color.FromArgb(dark ? (byte)42 : (byte)180, 255, 255, 255) },
            new GradientStop { Offset = 1.00, Color = Color.FromArgb(dark ? (byte)54 : (byte)58, 255, 144, 191) }
        }
    };

    public static void RenderAurora(Canvas canvas, LiquidGlassPalette p)
    {
        canvas.Children.Clear();
        double w = canvas.ActualWidth, h = canvas.ActualHeight;
        if (w <= 1 || h <= 1) return;
        canvas.Clip = new RectangleGeometry { Rect = new Rect(0, 0, w, h) };

        foreach (var stop in p.Aurora)
        {
            double ew = w * stop.WidthRatio * 1.45;
            double eh = h * stop.HeightRatio * 1.45;
            var ellipse = new Ellipse
            {
                Width = ew,
                Height = eh,
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop { Offset = 0.0, Color = stop.Color },
                        new GradientStop { Offset = 0.62, Color = Color.FromArgb(0, stop.Color.R, stop.Color.G, stop.Color.B) }
                    }
                }
            };
            Canvas.SetLeft(ellipse, w * stop.CenterX - ew / 2.0);
            Canvas.SetTop(ellipse, h * stop.CenterY - eh / 2.0);
            canvas.Children.Add(ellipse);
        }
    }

    public static void AttachElasticHover(UIElement target, float hoverScale = 1.02f, float pressScale = 0.98f)
    {
        void AnimateScale(float scale, int durationMs)
        {
            var visual = ElementCompositionPreview.GetElementVisual(target);
            if (target is FrameworkElement fe)
                visual.CenterPoint = new Vector3((float)(fe.ActualWidth / 2.0), (float)(fe.ActualHeight / 2.0), 0f);
            var compositor = visual.Compositor;
            var anim = compositor.CreateVector3KeyFrameAnimation();
            anim.InsertKeyFrame(1f, new Vector3(scale, scale, 1f));
            anim.Duration = TimeSpan.FromMilliseconds(durationMs);
            visual.StartAnimation("Scale", anim);
        }

        target.PointerEntered += (_, _) => AnimateScale(hoverScale, 160);
        target.PointerExited += (_, _) => AnimateScale(1f, 160);
        target.PointerPressed += (_, _) => AnimateScale(pressScale, 90);
        target.PointerReleased += (_, _) => AnimateScale(hoverScale, 140);
    }

    public static Border CreateCard(UIElement content, double padding, LiquidGlassPalette p, List<LiquidGlassCardHandle> handles)
    {
        var glassBrush = new LiquidGlassBrush
        {
            TintColor = p.Fill,
            BlurAmount = 28f,
            Saturation = 1.75f,
            RefractionAmount = 16f
        };

        var reflectionOverlay = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = CreateReflection(p.IsDark),
            IsHitTestVisible = false
        };

        var insetRim = new Border
        {
            CornerRadius = new CornerRadius(17),
            BorderThickness = new Thickness(1, 1, 0, 0),
            BorderBrush = new SolidColorBrush(p.Glint),
            IsHitTestVisible = false
        };

        var glareBrush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            RadiusX = 95,
            RadiusY = 95,
            Opacity = 0,
            GradientStops =
            {
                new GradientStop { Offset = 0.0, Color = p.IsDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(88, 255, 255, 255) },
                new GradientStop { Offset = 0.55, Color = p.IsDark ? Color.FromArgb(10, 255, 255, 255) : Color.FromArgb(26, 255, 255, 255) },
                new GradientStop { Offset = 1.0, Color = Color.FromArgb(0, 255, 255, 255) }
            }
        };
        var glareOverlay = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = glareBrush,
            IsHitTestVisible = false
        };

        var contentHost = new Border
        {
            Padding = new Thickness(padding),
            Child = content
        };

        var stack = new Grid();
        stack.Children.Add(reflectionOverlay);
        stack.Children.Add(insetRim);
        stack.Children.Add(glareOverlay);
        stack.Children.Add(contentHost);

        var card = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 10),
            Background = glassBrush,
            BorderBrush = new SolidColorBrush(p.Edge),
            Child = stack
        };

        var handle = new LiquidGlassCardHandle(card, glassBrush, reflectionOverlay, insetRim, glareOverlay, glareBrush);
        card.PointerEntered += (_, _) => { if (!handle.IsNative) glareBrush.Opacity = 1; };
        card.PointerExited += (_, _) => glareBrush.Opacity = 0;
        card.PointerMoved += (_, e) =>
        {
            if (handle.IsNative) return;
            var pt = e.GetCurrentPoint(card).Position;
            glareBrush.Center = pt;
            glareBrush.GradientOrigin = pt;
        };

        handles.Add(handle);
        return card;
    }
}

internal sealed record LiquidGlassCardHandle(Border Card, LiquidGlassBrush Glass, Border Reflection, Border InsetRim, Border GlareOverlay, RadialGradientBrush Glare)
{
    public bool IsNative { get; private set; }

    public void ApplyAppearance(bool native, LiquidGlassPalette p)
    {
        IsNative = native;
        if (native)
        {
            Card.CornerRadius = new CornerRadius(8);
            Card.Margin = new Thickness(0, 0, 0, 6);
            Card.Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"];
            Card.BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
            Reflection.Visibility = Visibility.Collapsed;
            InsetRim.Visibility = Visibility.Collapsed;
            GlareOverlay.Visibility = Visibility.Collapsed;
            Glare.Opacity = 0;
        }
        else
        {
            Card.CornerRadius = new CornerRadius(18);
            Card.Margin = new Thickness(0, 0, 0, 10);
            Glass.TintColor = p.Fill;
            Card.Background = Glass;
            Card.BorderBrush = new SolidColorBrush(p.Edge);
            Reflection.Background = LiquidGlassVisuals.CreateReflection(p.IsDark);
            Reflection.Visibility = Visibility.Visible;
            InsetRim.BorderBrush = new SolidColorBrush(p.Glint);
            InsetRim.Visibility = Visibility.Visible;
            GlareOverlay.Visibility = Visibility.Visible;
            Glare.GradientStops[0].Color = p.IsDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(88, 255, 255, 255);
            Glare.GradientStops[1].Color = p.IsDark ? Color.FromArgb(10, 255, 255, 255) : Color.FromArgb(26, 255, 255, 255);
        }
    }
}
