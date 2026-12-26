using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

class CurvePolyline
{
    public struct SubPoly
    {
        public Point[] Pts;
        public double[] CumLen;
        public double StartLen;
        public double EndLen;
    }

    public List<SubPoly> Polys = new List<SubPoly>();
    public double TotalLen;

    public static CurvePolyline FromSvg(string d)
    {
        var cp = new CurvePolyline();
        Geometry g = Geometry.Parse(d);
        PathGeometry pg = g.GetFlattenedPathGeometry(0.15, ToleranceType.Absolute);
        double accum = 0.0;

        foreach (PathFigure fig in pg.Figures)
        {
            var pts = new List<Point> { fig.StartPoint };
            foreach (PathSegment seg in fig.Segments)
            {
                PolyLineSegment pls = seg as PolyLineSegment;
                if (pls != null)
                {
                    foreach (var p in pls.Points) pts.Add(p);
                }
                else
                {
                    LineSegment ls = seg as LineSegment;
                    if (ls != null) pts.Add(ls.Point);
                }
            }
            if (fig.IsClosed && pts.Count > 1 && pts[pts.Count - 1] != pts[0])
            {
                pts.Add(pts[0]);
            }
            if (pts.Count < 2) continue;

            var cum = new double[pts.Count];
            cum[0] = 0.0;
            double subLen = 0.0;
            for (int i = 1; i < pts.Count; i++)
            {
                double dx = pts[i].X - pts[i - 1].X;
                double dy = pts[i].Y - pts[i - 1].Y;
                subLen += Math.Sqrt(dx * dx + dy * dy);
                cum[i] = subLen;
            }
            if (subLen < 1e-6) continue;

            cp.Polys.Add(new SubPoly
            {
                Pts = pts.ToArray(),
                CumLen = cum,
                StartLen = accum,
                EndLen = accum + subLen
            });
            accum += subLen;
        }
        cp.TotalLen = accum;
        return cp;
    }

    public StreamGeometry Extract(double frac0, double frac1)
    {
        if (TotalLen <= 0.0) return null;
        if (frac0 < 0) frac0 = 0;
        if (frac1 > 1) frac1 = 1;
        if (frac1 - frac0 <= 1e-5) return null;

        double len0 = frac0 * TotalLen;
        double len1 = frac1 * TotalLen;

        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            foreach (var sp in Polys)
            {
                if (sp.EndLen <= len0 || sp.StartLen >= len1) continue;
                double local0 = Math.Max(0.0, len0 - sp.StartLen);
                double local1 = Math.Min(sp.EndLen - sp.StartLen, len1 - sp.StartLen);
                if (local1 - local0 <= 1e-5) continue;

                int idx0, idx1;
                Point startPt = SampleAt(sp, local0, out idx0);
                Point endPt = SampleAt(sp, local1, out idx1);

                ctx.BeginFigure(startPt, false, false);
                var mid = new List<Point>();
                for (int i = idx0 + 1; i <= idx1; i++)
                {
                    if (sp.CumLen[i] > local0 + 1e-6 && sp.CumLen[i] < local1 - 1e-6)
                        mid.Add(sp.Pts[i]);
                }
                mid.Add(endPt);
                ctx.PolyLineTo(mid, true, true);
            }
        }
        sg.Freeze();
        return sg;
    }

    private static Point SampleAt(SubPoly sp, double d, out int segIdx)
    {
        int n = sp.Pts.Length;
        if (d <= 0) { segIdx = 0; return sp.Pts[0]; }
        if (d >= sp.CumLen[n - 1]) { segIdx = n - 2; return sp.Pts[n - 1]; }
        int lo = 0, hi = n - 1;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) >> 1;
            if (sp.CumLen[mid] <= d) lo = mid; else hi = mid;
        }
        segIdx = lo;
        double segLen = sp.CumLen[lo + 1] - sp.CumLen[lo];
        double t = segLen > 1e-9 ? (d - sp.CumLen[lo]) / segLen : 0.0;
        return new Point(
            sp.Pts[lo].X + (sp.Pts[lo + 1].X - sp.Pts[lo].X) * t,
            sp.Pts[lo].Y + (sp.Pts[lo + 1].Y - sp.Pts[lo].Y) * t
        );
    }
}

class SketchItem
{
    public CurvePolyline Curve;
    public double Delay;
    public double Dur;
}

class Snowflake
{
    public double Cx, Cy, R, Opacity, Dur, Delay;
}

class Program
{
    static double CubicBezier(double x, double x1, double y1, double x2, double y2)
    {
        if (x <= 0.0) return 0.0;
        if (x >= 1.0) return 1.0;
        double t = x;
        for (int i = 0; i < 8; i++)
        {
            double mt = 1.0 - t;
            double cx = 3.0 * mt * mt * t * x1 + 3.0 * mt * t * t * x2 + t * t * t;
            double dx = 3.0 * mt * mt * x1 + 6.0 * mt * t * (x2 - x1) + 3.0 * t * t * (1.0 - x2);
            double diff = cx - x;
            if (Math.Abs(diff) < 1e-7) break;
            if (Math.Abs(dx) > 1e-7) t -= diff / dx;
            if (t < 0.0) t = 0.0; else if (t > 1.0) t = 1.0;
        }
        double mt2 = 1.0 - t;
        return 3.0 * mt2 * mt2 * t * y1 + 3.0 * mt2 * t * t * y2 + t * t * t;
    }

    static double EaseOut(double x) { return CubicBezier(x, 0.0, 0.0, 0.58, 1.0); }
    static double EaseInOut(double x) { return CubicBezier(x, 0.42, 0.0, 0.58, 1.0); }
    static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
    static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

    static LinearGradientBrush MakeGrad(Point p1, Point p2, params Tuple<double, string>[] stops)
    {
        var b = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = p1,
            EndPoint = p2
        };
        foreach (var s in stops)
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(s.Item2), s.Item1));
        b.Freeze();
        return b;
    }

    static Pen MakePen(Brush b, double width, double opacity = 1.0)
    {
        Brush useBrush = b;
        if (opacity < 0.999)
        {
            useBrush = b.Clone();
            useBrush.Opacity = opacity;
            useBrush.Freeze();
        }
        var p = new Pen(useBrush, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        return p;
    }

    static void DrawNeonStroke(DrawingContext dc, DrawingContext bloomDc, Geometry geom, Brush rainbowBrush, double width, double whiteWidth, double whiteOpacity, double alpha)
    {
        if (geom == null || alpha <= 0.002) return;
        // Soft wide bloom layer (blurred by WPF BlurEffect for authentic optical glow)
        bloomDc.DrawGeometry(null, MakePen(rainbowBrush, width * 2.35, 0.48 * alpha), geom);
        // Core crisp rainbow + white specular filament
        dc.DrawGeometry(null, MakePen(rainbowBrush, width * 1.45, 0.22 * alpha), geom);
        dc.DrawGeometry(null, MakePen(rainbowBrush, width, alpha), geom);
        dc.DrawGeometry(null, MakePen(Brushes.White, whiteWidth, whiteOpacity * alpha), geom);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("Usage: RenderBootVideo.exe <pngPath> <tsvPath> <ffmpegPath> <outMp4> [fps=75]");
            return 1;
        }
        string pngPath = args[0];
        string tsvPath = args[1];
        string ffmpegPath = args[2];
        string outMp4 = args[3];

        const int W = 1920;
        const int H = 1080;
        int FPS = 75; if (args.Length >= 5) { int parsedFps; if (int.TryParse(args[4], out parsedFps) && parsedFps >= 24 && parsedFps <= 240) FPS = parsedFps; }
        const double TOTAL_SEC = 14.30;
        int totalFrames = (int)Math.Round(TOTAL_SEC * FPS);

        // Load crisp 1920x1080 background artwork
        var bgImg = new BitmapImage();
        bgImg.BeginInit();
        bgImg.CacheOption = BitmapCacheOption.OnLoad;
        bgImg.UriSource = new Uri(pngPath, UriKind.Absolute);
        bgImg.EndInit();
        bgImg.Freeze();

        // Load 266 artist-order white sketch curves
        var sketches = new List<SketchItem>();
        foreach (string line in File.ReadAllLines(tsvPath))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split('|');
            if (parts.Length < 4) continue;
            sketches.Add(new SketchItem
            {
                Delay = double.Parse(parts[1], CultureInfo.InvariantCulture) - 0.05,
                Dur = double.Parse(parts[2], CultureInfo.InvariantCulture),
                Curve = CurvePolyline.FromSvg(parts[3])
            });
        }

        // Exact SVG paths from home-neon-boot.svg
        var leadSArc = CurvePolyline.FromSvg("M190,378 C275,436 362,359 446,346 C474,342 500,338 526,334");
        string gemD = "M526,334 C606,322 628,300 640,220 C652,300 674,322 754,334 C674,346 652,368 640,448 C628,368 606,346 526,334 Z";
        var gemPoly = CurvePolyline.FromSvg(gemD);
        var gemFull = Geometry.Parse(gemD); gemFull.Freeze();

        string agD = "M562,412 C588,354 610,252 640,252 C670,252 692,354 718,412 C698,402 674,368 656,346 C646,334 634,334 624,346 C606,368 582,402 562,412 Z";
        var agPoly = CurvePolyline.FromSvg(agD);
        var agFull = Geometry.Parse(agD); agFull.Freeze();

        var detachArc = CurvePolyline.FromSvg("M576,330 C494,376 382,368 334,422");
        var calligMain = CurvePolyline.FromSvg("M396,422 C392,410 380,404 366,408 C346,413 338,434 344,448 C350,460 368,460 382,448 C392,438 398,422 400,408 C396,428 394,448 400,455 C406,460 418,452 428,434 C434,422 438,410 440,406 C436,424 432,444 430,456 C436,436 448,408 466,408 C480,408 482,422 478,440 C475,452 480,458 490,455 C502,450 514,432 526,404 C532,390 538,376 542,370 C534,394 524,432 524,448 C524,458 534,460 546,452 C558,444 568,424 574,408 C568,426 566,446 572,454 C578,460 592,452 606,432 C616,416 630,406 646,408 C656,410 660,418 658,424 C656,412 644,404 630,408 C612,414 604,434 610,448 C616,460 634,458 648,444 C656,434 662,418 664,408 C658,434 650,470 638,488 C628,502 612,502 608,492 C604,480 622,464 654,450 C674,442 688,426 696,406 C694,412 694,418 702,418 C712,418 720,412 724,408 C716,424 712,444 718,454 C724,460 738,452 752,432 C762,416 776,406 792,408 C802,410 806,418 804,424 C802,412 790,404 776,408 C758,414 750,434 756,448 C762,460 780,458 794,444 C802,434 808,418 810,408 C806,428 804,448 810,455 C816,460 828,450 838,428 C842,418 846,410 848,408 C844,428 846,454 856,456 C868,458 882,436 894,408 C890,418 896,424 906,420 C912,418 916,412 918,408 C912,426 910,446 916,454 C922,460 936,450 950,424 C958,406 966,382 972,370 C964,394 954,432 954,448 C954,458 964,460 976,452 C988,444 998,424 1004,408 C998,428 996,452 1008,456 C1020,460 1036,442 1046,408 C1038,438 1030,474 1018,490 C1008,504 992,502 990,490 C988,476 1014,458 1066,442");
        var calligT1 = CurvePolyline.FromSvg("M514,398 C532,394 550,392 566,393");
        var calligT2 = CurvePolyline.FromSvg("M944,398 C962,394 980,392 996,393");

        // Gradients
        var codexRainbow = MakeGrad(new Point(210, 360), new Point(1005, 360),
            Tuple.Create(0.00, "#FF5E7E"), Tuple.Create(0.20, "#FF9F5A"), Tuple.Create(0.38, "#FFE066"),
            Tuple.Create(0.56, "#6EE7B7"), Tuple.Create(0.74, "#60A5FA"), Tuple.Create(0.90, "#B794F6"), Tuple.Create(1.00, "#E879F9"));
        var logoRainbow = MakeGrad(new Point(515, 334), new Point(765, 334),
            Tuple.Create(0.00, "#FF5E7E"), Tuple.Create(0.22, "#FF9F5A"), Tuple.Create(0.44, "#FFE066"),
            Tuple.Create(0.64, "#6EE7B7"), Tuple.Create(0.82, "#60A5FA"), Tuple.Create(1.00, "#C084FC"));
        var wordRainbow = MakeGrad(new Point(340, 440), new Point(1066, 440),
            Tuple.Create(0.00, "#FF5E7E"), Tuple.Create(0.20, "#FF9F5A"), Tuple.Create(0.38, "#FFE066"),
            Tuple.Create(0.56, "#6EE7B7"), Tuple.Create(0.74, "#60A5FA"), Tuple.Create(0.90, "#B794F6"), Tuple.Create(1.00, "#E879F9"));

        var twilightGlaze = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 720)
        };
        twilightGlaze.GradientStops.Add(new GradientStop(Color.FromArgb(0, 20, 19, 38), 0.00));
        twilightGlaze.GradientStops.Add(new GradientStop(Color.FromArgb(0, 23, 22, 42), 0.58));
        twilightGlaze.GradientStops.Add(new GradientStop(Color.FromArgb(36, 18, 19, 32), 1.00));
        twilightGlaze.Freeze();

        var clipGlow = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        clipGlow.GradientStops.Add(new GradientStop(Color.FromArgb(209, 255, 255, 255), 0.00));
        clipGlow.GradientStops.Add(new GradientStop(Color.FromArgb(97, 240, 171, 252), 0.35));
        clipGlow.GradientStops.Add(new GradientStop(Color.FromArgb(36, 96, 165, 250), 0.70));
        clipGlow.GradientStops.Add(new GradientStop(Color.FromArgb(0, 21, 22, 36), 1.00));
        clipGlow.Freeze();

        var flakes = new Snowflake[]
        {
            new Snowflake{Cx=84,Cy=90,R=3,Opacity=0.46,Dur=13.5,Delay=-2.1},
            new Snowflake{Cx=176,Cy=210,R=2,Opacity=0.46,Dur=16.2,Delay=-8.4},
            new Snowflake{Cx=268,Cy=60,R=3.8,Opacity=0.66,Dur=14.8,Delay=-5.0},
            new Snowflake{Cx=352,Cy=150,R=2.4,Opacity=0.46,Dur=12.4,Delay=-10.2},
            new Snowflake{Cx=442,Cy=40,R=1.8,Opacity=0.46,Dur=15.6,Delay=-1.3},
            new Snowflake{Cx=528,Cy=120,R=3.2,Opacity=0.66,Dur=17.0,Delay=-6.7},
            new Snowflake{Cx=615,Cy=70,R=2.2,Opacity=0.46,Dur=13.8,Delay=-11.5},
            new Snowflake{Cx=702,Cy=180,R=2.8,Opacity=0.46,Dur=15.2,Delay=-3.9},
            new Snowflake{Cx=798,Cy=50,R=2,Opacity=0.46,Dur=14.0,Delay=-9.1},
            new Snowflake{Cx=892,Cy=130,R=3.8,Opacity=0.66,Dur=16.6,Delay=-4.6},
            new Snowflake{Cx=984,Cy=80,R=2.4,Opacity=0.46,Dur=13.0,Delay=-7.8},
            new Snowflake{Cx=1072,Cy=160,R=3.2,Opacity=0.66,Dur=15.8,Delay=-2.5},
            new Snowflake{Cx=1168,Cy=65,R=2.6,Opacity=0.46,Dur=14.4,Delay=-12.0},
            new Snowflake{Cx=1230,Cy=195,R=2,Opacity=0.46,Dur=16.4,Delay=-5.8},
            new Snowflake{Cx=142,Cy=340,R=3.4,Opacity=0.66,Dur=18.0,Delay=-14.2},
            new Snowflake{Cx=318,Cy=290,R=2.2,Opacity=0.46,Dur=15.0,Delay=-6.2},
            new Snowflake{Cx=496,Cy=360,R=2.6,Opacity=0.46,Dur=17.2,Delay=-9.6},
            new Snowflake{Cx=924,Cy=310,R=3,Opacity=0.46,Dur=14.6,Delay=-1.8},
            new Snowflake{Cx=1048,Cy=280,R=2,Opacity=0.46,Dur=16.0,Delay=-10.8},
            new Snowflake{Cx=1192,Cy=340,R=3.5,Opacity=0.66,Dur=13.6,Delay=-7.1},
            new Snowflake{Cx=220,Cy=460,R=2.2,Opacity=0.46,Dur=15.4,Delay=-3.2},
            new Snowflake{Cx=1110,Cy=430,R=2.4,Opacity=0.46,Dur=16.8,Delay=-11.9}
        };

        var darkBgBrush = new SolidColorBrush(Color.FromRgb(7, 7, 10));
        darkBgBrush.Freeze();

        // Start ffmpeg encoder receiving raw BGRA 1920x1080 @ 60fps
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            Arguments = string.Format("-y -f rawvideo -pixel_format bgra -video_size {0}x{1} -framerate {2} -i - -c:v libx264 -profile:v main -level 5.1 -pix_fmt yuv420p -crf 15 -preset faster -g {2} -movflags +faststart -colorspace bt709 -color_primaries bt709 -color_trc bt709 \"{3}\"", W, H, FPS, outMp4),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        var ffProc = Process.Start(psi);
        var ffErrTask = ffProc.StandardError.ReadToEndAsync();
        Stream ffIn = ffProc.StandardInput.BaseStream;

        var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        byte[] pixelBuf = new byte[W * H * 4];
        var scale15 = new ScaleTransform(1.5, 1.5);
        scale15.Freeze();

        var bloomEffect = new BlurEffect { Radius = 12.0, KernelType = KernelType.Gaussian };
        bloomEffect.Freeze();

        var sw = Stopwatch.StartNew();

        for (int frame = 0; frame < totalFrames; frame++)
        {
            double t = (double)frame / FPS;

            var rootVisual = new DrawingVisual();
            var bloomVisual = new DrawingVisual { Effect = bloomEffect };
            var mainVisual = new DrawingVisual();

            // 1. Base Layer: Winter artwork + twilight glaze + ambient snow + black veil
            using (var dc = rootVisual.RenderOpen())
            {
                dc.PushTransform(scale15);

                // Calculate veil opacity (12.30s -> 13.75s)
                double veilOpacity = 1.0;
                if (t >= 12.30)
                {
                    double u = Clamp((t - 12.30) / 1.45, 0.0, 1.0);
                    veilOpacity = 1.0 - CubicBezier(u, 0.25, 0.1, 0.25, 1.0);
                }

                if (veilOpacity < 0.999)
                {
                    // Draw full-color 1080p artwork cleanly
                    dc.DrawImage(bgImg, new Rect(0, 0, 1280, 720));
                    dc.DrawRectangle(twilightGlaze, null, new Rect(0, 0, 1280, 720));

                    // Ambient winter snowfall + star clip glow fading in smoothly at 13.10s..14.00s
                    double ambOpacity = Clamp((t - 13.10) / 0.90, 0.0, 1.0);
                    if (ambOpacity > 0.002)
                    {
                        dc.PushOpacity(ambOpacity);
                        double breathePhase = (t % 4.6) / 4.6;
                        double breatheWave = 0.5 - 0.5 * Math.Cos(breathePhase * Math.PI * 2.0);
                        double clipOp = Lerp(0.36, 0.80, breatheWave);
                        double clipSc = Lerp(0.92, 1.08, breatheWave);
                        dc.PushOpacity(clipOp);
                        dc.PushTransform(new ScaleTransform(clipSc, clipSc, 800, 136));
                        dc.DrawEllipse(clipGlow, null, new Point(800, 136), 56, 56);
                        dc.Pop();
                        dc.Pop();

                        foreach (var fl in flakes)
                        {
                            double p = ((t - fl.Delay) % fl.Dur);
                            if (p < 0) p += fl.Dur;
                            double u = p / fl.Dur;
                            double dx = Lerp(0, -42, u);
                            double dy = Lerp(-60, 520, u);
                            double fOp;
                            if (u < 0.14) fOp = Lerp(0, 0.70, u / 0.14);
                            else if (u < 0.84) fOp = Lerp(0.70, 0.46, (u - 0.14) / 0.70);
                            else fOp = Lerp(0.46, 0, (u - 0.84) / 0.16);
                            double totalOp = fl.Opacity * fOp;
                            if (totalOp > 0.01)
                            {
                                var fb = new SolidColorBrush(Color.FromArgb((byte)(Clamp(totalOp, 0, 1) * 255), 255, 255, 255));
                                dc.DrawEllipse(fb, null, new Point(fl.Cx + dx, fl.Cy + dy), fl.R, fl.R);
                            }
                        }
                        dc.Pop();
                    }
                }

                if (veilOpacity > 0.002)
                {
                    dc.PushOpacity(veilOpacity);
                    dc.DrawRectangle(darkBgBrush, null, new Rect(0, 0, 1280, 720));
                    dc.Pop();
                }

                // 2. Act 5: 266 pure white artist-order sketch curves (7.57s .. 13.77s)
                if (t >= 7.57 && t <= 13.77)
                {
                    double wrapU = Clamp((t - 7.57) / 6.20, 0.0, 1.0);
                    double wrapOp;
                    if (wrapU < 0.02) wrapOp = Lerp(0.0, 0.96, wrapU / 0.02);
                    else if (wrapU < 0.80) wrapOp = 0.96;
                    else wrapOp = Lerp(0.96, 0.0, EaseInOut((wrapU - 0.80) / 0.20));

                    if (wrapOp > 0.002)
                    {
                        dc.PushOpacity(wrapOp);
                        var glowWhitePen = MakePen(Brushes.White, 3.6, 0.18);
                        var sharpWhitePen = MakePen(Brushes.White, 1.72, 0.94);

                        foreach (var sk in sketches)
                        {
                            if (t < sk.Delay) continue;
                            double u = Clamp((t - sk.Delay) / sk.Dur, 0.0, 1.0);
                            double eased = CubicBezier(u, 0.24, 0.78, 0.28, 1.0);
                            double op = u < 0.10 ? Lerp(0.0, 0.95, u / 0.10) : Lerp(0.95, 0.92, (u - 0.10) / 0.90);
                            var geom = sk.Curve.Extract(0.0, eased);
                            if (geom != null && op > 0.01)
                            {
                                if (op < 0.90) dc.PushOpacity(op);
                                dc.DrawGeometry(null, glowWhitePen, geom);
                                dc.DrawGeometry(null, sharpWhitePen, geom);
                                if (op < 0.90) dc.Pop();
                            }
                        }
                        dc.Pop();
                    }
                }

                dc.Pop();
            }

            // 3. Acts 1-4: Ripples + Optical Bloom + Rainbow Neon Arcs (0.03s .. 8.15s)
            if (t >= 0.03 && t <= 8.15)
            {
                double stageOp = 1.0;
                double stageTy = 0.0;
                if (t >= 7.50)
                {
                    double u = Clamp((t - 7.50) / 0.62, 0.0, 1.0);
                    double e = CubicBezier(u, 0.4, 0.0, 0.2, 1.0);
                    stageOp = 1.0 - e;
                    stageTy = Lerp(0.0, -14.0, e);
                }

                using (var bdc = bloomVisual.RenderOpen())
                using (var mdc = mainVisual.RenderOpen())
                {
                    bdc.PushTransform(scale15);
                    mdc.PushTransform(scale15);
                    if (stageOp < 0.999) { bdc.PushOpacity(stageOp); mdc.PushOpacity(stageOp); }
                    if (Math.Abs(stageTy) > 0.001)
                    {
                        var st = new TranslateTransform(0, stageTy);
                        bdc.PushTransform(st); mdc.PushTransform(st);
                    }

                    // Act 1: Lead S-arc comet (0.03s -> 1.03s)
                    if (t >= 0.03 && t <= 1.03)
                    {
                        double u = Clamp((t - 0.03) / 1.00, 0.0, 1.0);
                        double offset;
                        if (u <= 0.75) offset = Lerp(340.0, -660.0, u / 0.75);
                        else offset = Lerp(-660.0, -1020.0, (u - 0.75) / 0.25);
                        double op = u < 0.08 ? Lerp(0, 1, u / 0.08) : (u < 0.75 ? 1.0 : (u < 0.96 ? Lerp(1.0, 0.9, (u - 0.75) / 0.21) : Lerp(0.9, 0.0, (u - 0.96) / 0.04)));
                        double f0 = Clamp(-offset / 1000.0, 0.0, 1.0);
                        double f1 = Clamp((340.0 - offset) / 1000.0, 0.0, 1.0);
                        var g = leadSArc.Extract(f0, f1);
                        DrawNeonStroke(mdc, bdc, g, codexRainbow, 6.8, 1.9, 0.58, op);
                    }

                    // Act 2: Gemini 4-point star + ripples (0.78s -> 3.33s)
                    if (t >= 0.78 && t <= 3.33)
                    {
                        double lifeU = Clamp((t - 0.78) / 2.55, 0.0, 1.0);
                        double gemOp = 1.0, gemScale = 1.0, gemRot = 0.0;
                        if (lifeU > 0.82 && lifeU <= 0.93)
                        {
                            double sub = CubicBezier((lifeU - 0.82) / 0.11, 0.25, 0.8, 0.25, 1.0);
                            gemOp = Lerp(1.0, 0.86, sub);
                            gemScale = Lerp(1.0, 0.70, sub);
                            gemRot = Lerp(0.0, 135.0, sub);
                        }
                        else if (lifeU > 0.93)
                        {
                            double sub = CubicBezier((lifeU - 0.93) / 0.07, 0.25, 0.8, 0.25, 1.0);
                            gemOp = Lerp(0.86, 0.0, sub);
                            gemScale = Lerp(0.70, 0.18, sub);
                            gemRot = Lerp(135.0, 225.0, sub);
                        }

                        var tg = new TransformGroup();
                        tg.Children.Add(new ScaleTransform(gemScale, gemScale, 640, 334));
                        tg.Children.Add(new RotateTransform(gemRot, 640, 334));

                        bdc.PushOpacity(gemOp); bdc.PushTransform(tg);
                        mdc.PushOpacity(gemOp); mdc.PushTransform(tg);

                        // 3 white echo ripples
                        DrawRipple(mdc, gemFull, 640, 334, t, 1.87, 1.25, 1.02, 1.20, 1.48, 0.22, 1.4);
                        DrawRipple(mdc, gemFull, 640, 334, t, 1.97, 1.35, 1.04, 1.38, 1.80, 0.14, 1.1);
                        DrawRipple(mdc, gemFull, 640, 334, t, 2.07, 1.45, 1.06, 1.58, 2.14, 0.08, 0.9);

                        double starU = Clamp((t - 0.78) / 1.12, 0.0, 1.0);
                        double starFrac = CubicBezier(starU, 0.18, 0.18, 0.28, 1.0);
                        var sg = starFrac >= 0.9995 ? gemFull : (Geometry)gemPoly.Extract(0.0, starFrac);
                        DrawNeonStroke(mdc, bdc, sg, logoRainbow, 6.8, 1.9, 0.56, 1.0);

                        bdc.Pop(); bdc.Pop();
                        mdc.Pop(); mdc.Pop();
                    }

                    // Act 3: Pure single-contour Antigravity Arch + ripples (3.23s -> 7.53s)
                    if (t >= 3.23 && t <= 7.53)
                    {
                        double lifeU = Clamp((t - 3.23) / 4.30, 0.0, 1.0);
                        double agOp = 1.0, agTy = 0.0, agSc = 1.0, agRot = 0.0;
                        if (lifeU < 0.14)
                        {
                            double sub = CubicBezier(lifeU / 0.14, 0.22, 1.0, 0.36, 1.0);
                            agOp = sub;
                            agTy = Lerp(10.0, 0.0, sub);
                            agSc = Lerp(0.55, 1.02, sub);
                            agRot = Lerp(-16.0, 0.0, sub);
                        }
                        else if (lifeU < 0.38)
                        {
                            double sub = CubicBezier((lifeU - 0.14) / 0.24, 0.22, 1.0, 0.36, 1.0);
                            agSc = Lerp(1.02, 1.0, sub);
                        }
                        else if (lifeU < 0.47)
                        {
                            double sub = CubicBezier((lifeU - 0.38) / 0.09, 0.22, 1.0, 0.36, 1.0);
                            agTy = Lerp(0.0, -68.0, sub);
                            agSc = Lerp(1.0, 0.84, sub);
                        }
                        else
                        {
                            agTy = -68.0; agSc = 0.84;
                        }

                        var tg = new TransformGroup();
                        tg.Children.Add(new RotateTransform(agRot, 640, 334));
                        tg.Children.Add(new ScaleTransform(agSc, agSc, 640, 334));
                        tg.Children.Add(new TranslateTransform(0, agTy));

                        bdc.PushOpacity(agOp); bdc.PushTransform(tg);
                        mdc.PushOpacity(agOp); mdc.PushTransform(tg);

                        DrawRipple(mdc, agFull, 640, 334, t, 4.17, 1.25, 1.02, 1.20, 1.48, 0.22, 1.4);
                        DrawRipple(mdc, agFull, 640, 334, t, 4.27, 1.35, 1.04, 1.38, 1.80, 0.14, 1.1);
                        DrawRipple(mdc, agFull, 640, 334, t, 4.37, 1.45, 1.06, 1.58, 2.14, 0.08, 0.9);

                        if (t >= 3.27)
                        {
                            double agU = Clamp((t - 3.27) / 0.96, 0.0, 1.0);
                            double agFrac = CubicBezier(agU, 0.2, 0.88, 0.26, 1.0);
                            var agG = agFrac >= 0.9995 ? agFull : (Geometry)agPoly.Extract(0.0, agFrac);
                            DrawNeonStroke(mdc, bdc, agG, logoRainbow, 6.8, 1.9, 0.56, 1.0);
                        }

                        bdc.Pop(); bdc.Pop();
                        mdc.Pop(); mdc.Pop();
                    }

                    // Act 4: Detach connector arc (4.81s -> 5.53s)
                    if (t >= 4.81 && t <= 5.53)
                    {
                        double u = Clamp((t - 4.81) / 0.72, 0.0, 1.0);
                        double offset = u <= 0.75 ? Lerp(340.0, -660.0, u / 0.75) : Lerp(-660.0, -1020.0, (u - 0.75) / 0.25);
                        double op = u < 0.08 ? Lerp(0, 1, u / 0.08) : (u < 0.75 ? 1.0 : (u < 0.96 ? Lerp(1.0, 0.9, (u - 0.75) / 0.21) : Lerp(0.9, 0.0, (u - 0.96) / 0.04)));
                        double f0 = Clamp(-offset / 1000.0, 0.0, 1.0);
                        double f1 = Clamp((340.0 - offset) / 1000.0, 0.0, 1.0);
                        var g = detachArc.Extract(f0, f1);
                        DrawNeonStroke(mdc, bdc, g, codexRainbow, 6.8, 1.9, 0.56, op);
                    }

                    // Act 4b: One-stroke calligraphic "antigravity" (5.35s+) - ZERO stray dot!
                    if (t >= 5.35)
                    {
                        var wordShift = new TranslateTransform(-62, 0);
                        bdc.PushTransform(wordShift);
                        mdc.PushTransform(wordShift);

                        double wu = Clamp((t - 5.35) / 1.75, 0.0, 1.0);
                        double wFrac = CubicBezier(wu, 0.26, 0.12, 0.24, 1.0);
                        var wg = calligMain.Extract(0.0, wFrac);
                        DrawNeonStroke(mdc, bdc, wg, wordRainbow, 6.8, 1.8, 0.52, 1.0);

                        // Crossbar t1 (5.80s)
                        if (t >= 5.80)
                        {
                            double tu = Clamp((t - 5.80) / 0.22, 0.0, 1.0);
                            double tf = EaseOut(tu);
                            double top = tu < 0.25 ? tu / 0.25 : 1.0;
                            DrawNeonStroke(mdc, bdc, calligT1.Extract(0.0, tf), wordRainbow, 6.2, 1.6, 0.52, top);
                        }
                        // Crossbar t2 (6.71s)
                        if (t >= 6.71)
                        {
                            double tu = Clamp((t - 6.71) / 0.22, 0.0, 1.0);
                            double tf = EaseOut(tu);
                            double top = tu < 0.25 ? tu / 0.25 : 1.0;
                            DrawNeonStroke(mdc, bdc, calligT2.Extract(0.0, tf), wordRainbow, 6.2, 1.6, 0.52, top);
                        }
                        // Dot 1 (5.93s) & Dot 2 (6.59s)
                        DrawDot(mdc, bdc, wordRainbow, 580, 386, t, 5.93, 0.20);
                        DrawDot(mdc, bdc, wordRainbow, 924, 386, t, 6.59, 0.20);

                        bdc.Pop();
                        mdc.Pop();
                    }

                    if (Math.Abs(stageTy) > 0.001) { bdc.Pop(); mdc.Pop(); }
                    if (stageOp < 0.999) { bdc.Pop(); mdc.Pop(); }
                    bdc.Pop();
                    mdc.Pop();
                }
            }

            rtb.Clear();
            rtb.Render(rootVisual);
            if (t >= 0.03 && t <= 8.15)
            {
                rtb.Render(bloomVisual);
                rtb.Render(mainVisual);
            }
            rtb.CopyPixels(pixelBuf, W * 4, 0);
            ffIn.Write(pixelBuf, 0, pixelBuf.Length);
        }

        ffIn.Close();
        ffProc.WaitForExit();
        string errText = ffErrTask.Result;
        Console.WriteLine(string.Format("Rendered {0} frames (1920x1080@{1}fps) in {2:F2}s, ffmpeg exit={3}", totalFrames, FPS, sw.Elapsed.TotalSeconds, ffProc.ExitCode));
        if (ffProc.ExitCode != 0)
        {
            Console.Error.WriteLine(errText);
            return ffProc.ExitCode;
        }
        return 0;
    }

    static void DrawRipple(DrawingContext dc, Geometry g, double cx, double cy, double t, double delay, double dur, double s0, double sMid, double s1, double maxOp, double strokeW)
    {
        if (t < delay || t > delay + dur) return;
        double u = (t - delay) / dur;
        double e = EaseOut(u);
        double op, sc;
        if (e < 0.28)
        {
            double k = e / 0.28;
            op = Lerp(0.0, maxOp, k);
            sc = Lerp(s0, sMid, k);
        }
        else
        {
            double k = (e - 0.28) / 0.72;
            op = Lerp(maxOp, 0.0, k);
            sc = Lerp(sMid, s1, k);
        }
        if (op <= 0.002) return;
        dc.PushOpacity(op);
        dc.PushTransform(new ScaleTransform(sc, sc, cx, cy));
        dc.DrawGeometry(null, MakePen(Brushes.White, strokeW), g);
        dc.Pop();
        dc.Pop();
    }

    static void DrawDot(DrawingContext mdc, DrawingContext bdc, Brush grad, double cx, double cy, double t, double delay, double dur)
    {
        if (t < delay) return;
        double op = EaseOut(Clamp((t - delay) / dur, 0.0, 1.0));
        if (op <= 0.005) return;
        bdc.PushOpacity(0.55 * op);
        bdc.DrawEllipse(grad, null, new Point(cx, cy), 8.0, 8.0);
        bdc.Pop();
        mdc.PushOpacity(op);
        mdc.DrawEllipse(grad, null, new Point(cx, cy), 4.0, 4.0);
        mdc.PushOpacity(0.72);
        mdc.DrawEllipse(Brushes.White, null, new Point(cx, cy), 1.4, 1.4);
        mdc.Pop();
        mdc.Pop();
    }
}
