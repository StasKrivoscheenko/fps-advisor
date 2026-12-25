using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace FpsAdvisor
{
    // Панель со срезанными углами (левый верхний и правый нижний)
    public class Cut : FrameworkElement
    {
        static DependencyProperty P(string n, Type t, object d) { return DependencyProperty.Register(n, t, typeof(Cut), new FrameworkPropertyMetadata(d, FrameworkPropertyMetadataOptions.AffectsRender)); }
        public static readonly DependencyProperty FillProperty = P("Fill", typeof(Brush), null), StrokeProperty = P("Stroke", typeof(Brush), null), StrokeWProperty = P("StrokeW", typeof(double), 0.0), SizeProperty = P("Size", typeof(double), 12.0);
        public Brush Fill { get { return (Brush)GetValue(FillProperty); } set { SetValue(FillProperty, value); } }
        public Brush Stroke { get { return (Brush)GetValue(StrokeProperty); } set { SetValue(StrokeProperty, value); } }
        public double StrokeW { get { return (double)GetValue(StrokeWProperty); } set { SetValue(StrokeWProperty, value); } }
        public double Size { get { return (double)GetValue(SizeProperty); } set { SetValue(SizeProperty, value); } }
        protected override void OnRender(DrawingContext dc)
        {
            double o = StrokeW / 2, w = ActualWidth - o, h = ActualHeight - o, c = Size; if (w <= c || h <= c) return;
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                x.BeginFigure(new Point(o + c, o), true, true);
                x.PolyLineTo(new[] { new Point(w, o), new Point(w, h - c), new Point(w - c, h), new Point(o, h), new Point(o, o + c) }, true, false);
            }
            g.Freeze(); dc.DrawGeometry(Fill, Stroke == null || StrokeW <= 0 ? null : new Pen(Stroke, StrokeW), g);
        }
    }

    // Текст-счётчик: число плавно добегает до значения
    public class Num : TextBlock
    {
        public string Prefix = "", Suffix = "";
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Num), new PropertyMetadata(0.0, (d, e) => ((Num)d).Put()));
        void Put() { Text = Prefix + ((double)GetValue(ValueProperty)).ToString("0") + Suffix; }
        public void Go(double v, bool anim)
        {
            if (anim) BeginAnimation(ValueProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(650)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { BeginAnimation(ValueProperty, null); SetValue(ValueProperty, v); Put(); }
        }
    }

    // Живой фон: соты загораются вокруг курсора, город и свет смещаются вслед за ним
    public class BackFx : Grid
    {
        readonly TranslateTransform far = new TranslateTransform(), near = new TranslateTransform(), glowC = new TranslateTransform(), glowM = new TranslateTransform();
        readonly RadialGradientBrush mask; readonly Ellipse ring; readonly ScaleTransform ringS = new ScaleTransform(0, 0); readonly TranslateTransform ringT = new TranslateTransform();
        readonly Rectangle[] rain = new Rectangle[22]; readonly TranslateTransform[] rainT = new TranslateTransform[22]; readonly double[] speed = new double[22], rx = new double[22];
        readonly Stopwatch sw = Stopwatch.StartNew(); double last; Point target, a, b; bool moved, on; public bool Running { get { return on; } }

        static Brush Hex(string color, double thick)
        {
            const double s = 20; double w = Math.Sqrt(3) * s;
            var g = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture, "M {0},0 L {1},{2} L {1},{3} L {0},{4} L 0,{3} L 0,{2} Z M {0},{4} L {0},{5}", w / 2, w, s / 2, 1.5 * s, 2 * s, 3 * s));
            var br = new DrawingBrush(new GeometryDrawing(null, new Pen(B(color), thick), g)) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, w, 3 * s), ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, 3 * s) };
            br.Freeze(); return br;
        }
        static SolidColorBrush B(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
        static UIElement City(int seed, double minH, double maxH, string body, double lit, TranslateTransform t)
        {
            var r = new Random(seed); var shape = new GeometryGroup { FillRule = FillRule.Nonzero }; var c = new GeometryGroup(); var m = new GeometryGroup();
            const double H = 420; double x = 0;
            while (x < 4200)
            {
                double w = r.Next(46, 130), h = minH + r.NextDouble() * (maxH - minH);
                shape.Children.Add(new RectangleGeometry(new Rect(x, H - h, w, h)));
                if (r.Next(3) == 0) shape.Children.Add(new RectangleGeometry(new Rect(x + w * 0.3, H - h - 26, w * 0.35, 27)));
                if (r.Next(3) == 0) shape.Children.Add(new RectangleGeometry(new Rect(x + w / 2, H - h - 60, 2, 61)));
                for (double wy = H - h + 12; wy < H - 6; wy += 13) for (double wx = x + 8; wx < x + w - 10; wx += 12)
                        if (r.NextDouble() < lit) (r.Next(4) == 0 ? m : c).Children.Add(new RectangleGeometry(new Rect(wx, wy, 5, 3)));
                x += w + r.Next(0, 10);
            }
            var d = new DrawingGroup(); d.Children.Add(new GeometryDrawing(B("#01000000"), null, new RectangleGeometry(new Rect(0, 0, 4200, H))));
            d.Children.Add(new GeometryDrawing(B(body), null, shape)); d.Children.Add(new GeometryDrawing(B("#8027E1F5"), null, c)); d.Children.Add(new GeometryDrawing(B("#B0FF2A55"), null, m)); d.Freeze();
            return new Image { Source = new DrawingImage(d), Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-800, 0, -800, -30), RenderTransform = t, CacheMode = new BitmapCache() };
        }
        static Ellipse Glow(string color, double d, TranslateTransform t)
        {
            var c = (Color)ColorConverter.ConvertFromString(color); var e = Color.FromArgb(0, c.R, c.G, c.B);
            return new Ellipse { Width = d, Height = d, Margin = new Thickness(-d / 2, -d / 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Fill = new RadialGradientBrush(c, e), RenderTransform = t };
        }
        public BackFx()
        {
            ClipToBounds = true; IsHitTestVisible = false;
            Children.Add(new Rectangle { Fill = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#07090E"), (Color)ColorConverter.ConvertFromString("#111A2A"), 90) });
            Children.Add(Glow("#48FF2A55", 1100, glowM)); Children.Add(Glow("#5027E1F5", 820, glowC));
            Children.Add(City(7, 120, 330, "#0F1B2A", 0.10, far));
            for (int i = 0; i < rain.Length; i++)
            {
                rainT[i] = new TranslateTransform(-50, -300); speed[i] = 160 + (i * 73 % 260); rx[i] = (i * 0.618034) % 1;
                rain[i] = new Rectangle { Width = 1.5, Height = 70 + i * 37 % 110, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RenderTransform = rainT[i], Fill = new LinearGradientBrush(Color.FromArgb(0, 39, 225, 245), Color.FromArgb(120, 39, 225, 245), 90) };
                Children.Add(rain[i]);
            }
            Children.Add(City(21, 50, 190, "#080D14", 0.13, near));
            Children.Add(new Rectangle { Fill = Hex("#162733", 1) });
            mask = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, RadiusX = 300, RadiusY = 300 };
            mask.GradientStops.Add(new GradientStop(Colors.White, 0)); mask.GradientStops.Add(new GradientStop(Color.FromArgb(150, 255, 255, 255), 0.45)); mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            Children.Add(new Rectangle { Fill = Hex("#27E1F5", 1.4), OpacityMask = mask });
            var tg = new TransformGroup(); tg.Children.Add(ringS); tg.Children.Add(ringT);
            ring = new Ellipse { Width = 200, Height = 200, Margin = new Thickness(-100, -100, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Stroke = B("#FCEE0A"), StrokeThickness = 2, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = tg };
            Children.Add(ring);
            SizeChanged += delegate { if (!moved) { target = a = b = new Point(ActualWidth * 0.62, ActualHeight * 0.4); } Place(); };
        }
        public void MoveTo(Point p) { target = p; moved = true; }
        public void Pulse(Point p)
        {
            if (!on) return; ringT.X = p.X; ringT.Y = p.Y; var d = TimeSpan.FromMilliseconds(600); var q = new CubicEase { EasingMode = EasingMode.EaseOut };
            ringS.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1.6, d) { EasingFunction = q }); ringS.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, 1.6, d) { EasingFunction = q });
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(0.8, 0, d));
        }
        public void Run(bool v)
        {
            if (v == on) return; on = v;
            if (v) { last = sw.Elapsed.TotalSeconds; CompositionTarget.Rendering += Tick; } else CompositionTarget.Rendering -= Tick;
        }
        void Tick(object s, EventArgs e)
        {
            double t = sw.Elapsed.TotalSeconds, dt = Math.Min(0.05, t - last); if (dt <= 0) return; last = t;
            // пока мышь не двигали, свет медленно гуляет сам
            if (!moved) target = new Point(ActualWidth * (0.6 + 0.25 * Math.Sin(t * 0.5)), ActualHeight * (0.42 + 0.2 * Math.Sin(t * 0.8)));
            double ka = 1 - Math.Exp(-dt * 9), kb = 1 - Math.Exp(-dt * 2.6);
            a = new Point(a.X + (target.X - a.X) * ka, a.Y + (target.Y - a.Y) * ka); b = new Point(b.X + (target.X - b.X) * kb, b.Y + (target.Y - b.Y) * kb);
            for (int i = 0; i < rain.Length; i++) { double y = rainT[i].Y + speed[i] * dt; if (y > ActualHeight) { y = -rain[i].Height; rx[i] = (rx[i] + 0.381966) % 1; } rainT[i].Y = y; rainT[i].X = rx[i] * ActualWidth; }
            Place();
        }
        void Place()
        {
            mask.Center = mask.GradientOrigin = a; glowC.X = a.X; glowC.Y = a.Y; glowM.X = b.X; glowM.Y = b.Y;
            double dx = b.X - ActualWidth / 2, dy = b.Y - ActualHeight / 2; far.X = -dx * 0.03; far.Y = -dy * 0.015; near.X = -dx * 0.085; near.Y = -dy * 0.035;
        }
    }
}
