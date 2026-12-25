using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace FpsAdvisor
{
    public class App
    {
        Window w; BackFx fx; TextBox find; ListBox list; ComboBox resBox, target, gpuBox, cpuBox, ramBox; Button steamBtn; TextBlock msg;
        Pc real; Game game, shown; int preset = 2; bool ready, anim = SystemParameters.ClientAreaAnimation;
        readonly PresetCard[] cards = new PresetCard[4]; readonly double[] lastBar = new double[5];
        class PresetCard { public Button B; public TextBlock Name; public Num Avg, Low; }

        T E<T>(string n) where T : class { return w.FindName(n) as T; }
        static Brush B(string c) { var b = (Brush)new BrushConverter().ConvertFromString(c); b.Freeze(); return b; }
        static string Color(St s) { return s == St.Good ? "#3DF2A0" : s == St.Ok ? "#FFA62B" : s == St.Bad ? "#FF5C7A" : "#9DB2BC"; }
        static string Tint(St s) { return s == St.Good ? "#DC0B1C1A" : s == St.Ok ? "#E0241A0C" : s == St.Bad ? "#E0290C16" : "#DC0C141C"; }
        static string Word(St s) { return s == St.Good ? "✓ Хватает" : s == St.Ok ? "! Терпимо" : s == St.Bad ? "✕ Не хватает" : "? Нет данных"; }
        static TextBlock T(string s, double size, string color, bool bold)
        { return new TextBlock { Text = s, FontSize = size, Foreground = B(color), FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap }; }
        static string Short(string s) { return Regex.Replace(s.Replace("NVIDIA GeForce ", "").Replace("AMD ", "").Replace("Intel ", "").Replace("Core ", "").Replace(" GPU", ""), @"\d+th Gen |\s+@.*$| \d+-Core Processor", "").Trim(); }
        static DoubleAnimation Da(double from, double to, int ms, int delay)
        { return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; }

        public Window Build()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) w = (Window)XamlReader.Load(s);
            fx = E<BackFx>("Fx"); find = E<TextBox>("Find"); list = E<ListBox>("List"); resBox = E<ComboBox>("ResBox"); target = E<ComboBox>("Target");
            gpuBox = E<ComboBox>("GpuBox"); cpuBox = E<ComboBox>("CpuBox"); ramBox = E<ComboBox>("RamBox"); steamBtn = E<Button>("SteamBtn"); msg = E<TextBlock>("FindMsg");
            w.PreviewMouseMove += (s, e) => fx.MoveTo(e.GetPosition(fx));
            w.PreviewMouseLeftButtonDown += (s, e) => fx.Pulse(e.GetPosition(fx));
            // в фоне и свёрнутом виде анимация стоит, чтобы не отнимать ресурсы у игры
            Action sync = () => fx.Run(anim && w.IsActive && w.WindowState != WindowState.Minimized);
            w.Activated += delegate { sync(); }; w.Deactivated += delegate { sync(); };
            w.StateChanged += delegate { E<Grid>("Root").Margin = new Thickness(w.WindowState == WindowState.Maximized ? 7 : 0); sync(); };
            E<Button>("CloseBtn").Click += delegate { w.Close(); };
            E<Button>("MinBtn").Click += delegate { w.WindowState = WindowState.Minimized; };
            E<Button>("MaxBtn").Click += delegate { w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            var fb = E<Button>("FxBtn"); Action lab = () => fb.Content = "Анимации: " + (anim ? "вкл" : "выкл"); lab();
            fb.Click += delegate { anim = !anim; lab(); sync(); };
            w.Closed += delegate { fx.Run(false); };

            for (int i = 0; i < 4; i++)
            {
                int k = i; var c = cards[i] = new PresetCard { Name = T("", 15, "#E8F3F7", false), Avg = new Num { Suffix = " FPS", FontSize = 36, FontWeight = FontWeights.Bold }, Low = new Num { Prefix = "минимальный: ", FontSize = 15, Foreground = B("#E8F3F7") } };
                var sp = new StackPanel(); sp.Children.Add(c.Name); sp.Children.Add(c.Avg); sp.Children.Add(T("средний", 13, "#9DB2BC", false)); sp.Children.Add(c.Low);
                c.B = new Button { Content = sp, Style = (Style)w.Resources["Card"], Margin = new Thickness(5), HorizontalContentAlignment = HorizontalAlignment.Left, Tag = 1.0 };
                c.B.Click += delegate { preset = k; Show(); }; E<System.Windows.Controls.Primitives.UniformGrid>("PresetRow").Children.Add(c.B);
            }
            Pc pc = null; string err = null; var start = DateTime.Now;
            if (anim) E<Rectangle>("BootBar").RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, Da(0, 0.8, 1500, 0));
            ThreadPool.QueueUserWorkItem(delegate { try { pc = Pc.Detect(); } catch (Exception ex) { err = ex.Message; } w.Dispatcher.BeginInvoke((Action)delegate { if (pc == null) { MessageBox.Show("Не удалось прочитать характеристики: " + err); w.Close(); } else Boot(pc); }); });
            return w;
        }

        void Boot(Pc pc)
        {
            var lines = E<StackPanel>("BootLines"); int n = 0;
            foreach (var s in new[] { "Видеокарта: " + Short(pc.Gpu.Name) + ", " + pc.Gpu.Vram.ToString("0.#") + " ГБ", "Процессор: " + Short(pc.Cpu.Name), "Память: " + pc.RamGb + " ГБ " + pc.RamType, "Накопитель: " + pc.Disk, "Экран: " + pc.ScreenW + "×" + pc.ScreenH })
            {
                var t = T(s, 17, "#E8F3F7", false); t.Margin = new Thickness(0, 3, 0, 3); lines.Children.Add(t);
                if (anim) { t.Opacity = 0; t.RenderTransform = new TranslateTransform(); t.BeginAnimation(UIElement.OpacityProperty, Da(0, 1, 180, n * 130)); t.RenderTransform.BeginAnimation(TranslateTransform.XProperty, Da(-24, 0, 220, n * 130)); }
                n++;
            }
            if (anim) E<Rectangle>("BootBar").RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(600)));
            var tm = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(anim ? 1250 : 1) };
            tm.Tick += delegate
            {
                tm.Stop(); var app = E<Grid>("App"); var boot = E<StackPanel>("Boot");
                Init(pc);
                if (anim) { app.BeginAnimation(UIElement.OpacityProperty, Da(0, 1, 350, 100)); boot.BeginAnimation(UIElement.OpacityProperty, Da(1, 0, 200, 0)); } else { app.Opacity = 1; boot.Visibility = Visibility.Collapsed; }
                if (Started != null) Started();
            };
            tm.Start();
        }
        public Action Started;

        void Init(Pc pc)
        {
            real = pc; int best = 1; double bd = 1e9;
            for (int i = 0; i < Engine.Res.Length; i++)
            {
                double d = Math.Abs(Math.Log(Math.Max(1, pc.ScreenW * (double)pc.ScreenH) / (Engine.Res[i][0] * (double)Engine.Res[i][1])));
                if (pc.ScreenW > 0 && d < bd) { bd = d; best = i; }
            }
            for (int i = 0; i < Engine.Res.Length; i++) resBox.Items.Add(Engine.Res[i][0] + "×" + Engine.Res[i][1] + (i == best && pc.ScreenW > 0 ? " (экран)" : ""));
            resBox.SelectedIndex = best;
            foreach (var t in new[] { "30", "60", "90", "120", "144" }) target.Items.Add(t); target.SelectedIndex = 1;
            gpuBox.Items.Add("Моя: " + Short(pc.Gpu.Name)); foreach (var g in Db.Gpus) gpuBox.Items.Add(g.Name); gpuBox.SelectedIndex = 0;
            cpuBox.Items.Add("Мой: " + Short(pc.Cpu.Name)); foreach (var c in Db.Cpus) cpuBox.Items.Add(c.Name); cpuBox.SelectedIndex = 0;
            gpuBox.ToolTip = pc.Gpu.Name; cpuBox.ToolTip = pc.Cpu.Name;
            ramBox.Items.Add("Моя: " + pc.RamGb + " ГБ"); foreach (var r in new[] { 8, 16, 32, 64 }) ramBox.Items.Add(r + " ГБ"); ramBox.SelectedIndex = 0;
            foreach (var c in new[] { resBox, target, gpuBox, cpuBox, ramBox }) c.SelectionChanged += delegate { Show(); };
            find.TextChanged += delegate { E<TextBlock>("FindHint").Visibility = find.Text == "" ? Visibility.Visible : Visibility.Hidden; Filter(); };
            find.KeyDown += (s, e) => { if (e.Key == Key.Enter) SteamSearch(); };
            steamBtn.Click += delegate { SteamSearch(); };
            E<Button>("OwnBtn").Click += delegate { Own(); };
            list.SelectionChanged += delegate { if (list.SelectedItem != null) Pick((Game)list.SelectedItem); };
            ready = true; Filter();
            list.SelectedItem = Db.Games.FirstOrDefault(g => g.Id == "1091500"); list.UpdateLayout(); list.ScrollIntoView(list.SelectedItem);
        }

        void Filter()
        {
            string q = find.Text.Trim().ToLower();
            var l = Db.Games.Where(g => g.Name.ToLower().Contains(q)).OrderBy(g => g.Name).ToList();
            list.ItemsSource = l;
            msg.Text = l.Count > 0 ? "Игр в списке: " + l.Count + ". Нужной нет? Ищите в Steam." : "В базе нет. Нажмите «Найти в Steam».";
        }
        void Work(Action job, Action done)
        {
            steamBtn.IsEnabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null; try { job(); } catch (Exception ex) { err = ex.Message; }
                w.Dispatcher.BeginInvoke((Action)delegate { steamBtn.IsEnabled = true; if (err != null) msg.Text = "Не получилось загрузить данные из Steam: " + err; else done(); });
            });
        }
        void SteamSearch()
        {
            string q = find.Text.Trim(); if (q == "") { msg.Text = "Сначала введите название игры."; return; }
            if (!steamBtn.IsEnabled) return;
            msg.Text = "Ищу в Steam…"; List<Game> res = null;
            Work(() => res = Steam.Search(q), () =>
            {
                // игры, которые уже есть в базе, показываем с точными данными
                list.ItemsSource = res.Select(g => Db.Games.FirstOrDefault(x => x.Id == g.Id) ?? g).ToList();
                msg.Text = res.Count == 0 ? "В Steam ничего не нашлось. Попробуйте английское название или введите требования вручную." : "Найдено в Steam: " + res.Count;
            });
        }
        void Pick(Game g)
        {
            if (g.Rough && g.G == 0 && !g.NoEstimate)
            {
                msg.Text = "Загружаю требования…";
                Work(() => Steam.Fill(g), () => { msg.Text = "Требования загружены из Steam."; if (!Db.Games.Contains(g)) Db.Games.Add(g); if (list.SelectedItem == g) { game = g; Show(); } });
                return;
            }
            game = g; Show();
        }
        void Own()
        {
            var d = new Window { Title = "Игра вручную", Width = 460, SizeToContent = SizeToContent.Height, Owner = w, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.None, FontSize = 15, FontFamily = w.FontFamily, Foreground = w.Foreground, Background = B("#0A1018"), BorderBrush = B("#27E1F5"), BorderThickness = new Thickness(1), Resources = w.Resources };
            d.MouseLeftButtonDown += delegate { try { d.DragMove(); } catch { } };
            var p = new StackPanel { Margin = new Thickness(24, 18, 24, 22) }; var box = new List<TextBox>();
            p.Children.Add(T("Игра вручную", 26, "#FCEE0A", true)); p.Children.Add(T("Возьмите рекомендуемые требования с сайта игры.", 14, "#9DB2BC", false));
            foreach (var t in new[] { "Название", "Видеокарта, например RTX 2060", "Процессор, например i5-8400", "Оперативная память, ГБ", "Место на диске, ГБ" })
            { var l = T(t, 14, "#E8F3F7", false); l.Margin = new Thickness(0, 11, 0, 4); p.Children.Add(l); var x = new TextBox(); box.Add(x); p.Children.Add(x); }
            var err = T("", 14, "#FF5C7A", false); err.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(err);
            var ok = new Button { Content = "Оценить FPS", Margin = new Thickness(0, 10, 0, 0), IsDefault = true }; p.Children.Add(ok);
            p.Children.Add(new Button { Content = "Отмена", Margin = new Thickness(0, 8, 0, 0), IsCancel = true });
            box[0].Text = find.Text;
            ok.Click += delegate
            {
                if (Db.FindGpus(box[1].Text).Count == 0) { err.Text = "Не узнал видеокарту. Напишите модель целиком, например GTX 1060 или RX 6600."; return; }
                var g = new Game { Id = "own" + DateTime.Now.Ticks, Name = box[0].Text.Trim() == "" ? "Моя игра" : box[0].Text.Trim(), Rough = true };
                g.Rec = new Req { Gpu = box[1].Text, Cpu = box[2].Text, Ram = box[3].Text.Trim() == "" ? "" : box[3].Text + " GB", Disk = box[4].Text.Trim() == "" ? "" : box[4].Text + " GB" };
                Steam.Estimate(g); Db.Games.Add(g); d.Close(); find.Text = ""; Filter(); list.SelectedItem = g; list.ScrollIntoView(g);
            };
            d.Content = p; d.Loaded += delegate { box[0].Focus(); }; d.ShowDialog();
        }

        Pc Current()
        {
            var pc = real.Clone();
            if (gpuBox.SelectedIndex > 0) { var g = Db.Gpus[gpuBox.SelectedIndex - 1]; pc.Gpu = new Gpu { Name = g.Name, Index = g.Index, Rt = g.Rt, Vram = g.Vram > 0 ? g.Vram : Math.Min(4, pc.RamGb / 4) }; }
            if (cpuBox.SelectedIndex > 0) pc.Cpu = Db.Cpus[cpuBox.SelectedIndex - 1];
            if (ramBox.SelectedIndex > 0) { pc.RamGb = new[] { 8, 16, 32, 64 }[ramBox.SelectedIndex - 1]; pc.RamMhz = 0; pc.RamType = ""; pc.RamSticks = 2; }
            return pc;
        }

        // короткий сбой с расслоением цвета при смене игры
        void Glitch()
        {
            var rnd = new Random();
            foreach (var n in new[] { "HeadR", "HeadC", "Head" })
            {
                var t = E<TextBlock>(n); double k = n == "Head" ? 3 : 12; if (n == "HeadR") k = -k;
                var x = new DoubleAnimationUsingKeyFrames(); var o = new DoubleAnimationUsingKeyFrames();
                for (int i = 0; i < 7; i++) { var at = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i * 45)); x.KeyFrames.Add(new DiscreteDoubleKeyFrame(i == 6 ? 0 : k * (0.3 + rnd.NextDouble()) * (i % 2 == 0 ? 1 : -0.6), at)); o.KeyFrames.Add(new DiscreteDoubleKeyFrame(i == 6 ? 0 : 0.85, at)); }
                t.RenderTransform.BeginAnimation(TranslateTransform.XProperty, x); if (n != "Head") t.BeginAnimation(UIElement.OpacityProperty, o);
            }
        }

        void Show()
        {
            if (!ready || game == null) return;
            var pc = Current(); int res = resBox.SelectedIndex; double tg = Db.D((string)target.SelectedItem); bool fresh = shown != game; shown = game;
            var r = Engine.Run(pc, game, res, preset, tg); double goal = game.Cap > 0 ? Math.Min(tg, game.Cap) : tg;
            foreach (var n in new[] { "Head", "HeadR", "HeadC" }) E<TextBlock>(n).Text = game.Name;
            E<TextBlock>("Limit").Text = game.NoEstimate ? "FPS оценить нельзя: издатель почти ничего не указал в требованиях." : r.LimitText;
            E<TextBlock>("Tip").Text = Engine.Advice(pc, game, res, preset, tg);
            if (fresh) { E<ScrollViewer>("Scroll").ScrollToTop(); if (anim) Glitch(); }

            var row = E<System.Windows.Controls.Primitives.UniformGrid>("PresetRow");
            row.Visibility = game.NoEstimate || r.CannotRun ? Visibility.Collapsed : Visibility.Visible;
            if (row.Visibility == Visibility.Visible)
                for (int i = 0; i < 4; i++)
                {
                    var c = cards[i]; var x = new Result(); Engine.Fps(pc, game, res, i, x); bool cur = i == preset;
                    St s = x.Avg >= goal * 0.95 ? St.Good : x.Avg >= goal * 0.6 ? St.Ok : St.Bad;
                    c.Name.Text = Engine.Presets[i] + (cur ? " (выбраны)" : ""); c.Name.FontWeight = cur ? FontWeights.Bold : FontWeights.Normal;
                    c.Avg.Foreground = B(Color(s)); c.Avg.Go(x.Avg, anim); c.Low.Go(x.Low, anim);
                    c.B.Background = B(cur ? Tint(s) : "#D00C141C"); c.B.BorderBrush = B(cur ? Color(s) : "#3A5664"); c.B.Tag = cur ? 2.5 : 1.0;
                    if (fresh && anim) c.B.BeginAnimation(UIElement.OpacityProperty, Da(0, 1, 260, i * 60));
                }
            E<TextBlock>("Legend").Text = "Оценка комплектующих для настроек «" + Engine.Presets[preset] + "». Яркой рамкой выделено то, во что упирается игра.";
            var box = E<StackPanel>("Parts"); box.Children.Clear(); int q = 0;
            foreach (var p in r.Parts) { box.Children.Add(PartView(p, q, fresh)); q++; }
            E<TextBlock>("Foot").Text = (game.Vague ? "Очень приблизительно: издатель не назвал модель видеокарты, нагрузка прикинута по объёму ОЗУ. " : game.Rough ? "Грубая оценка: считаем, что рекомендуемое железо даёт 60 FPS в 1080p на высоких. Ошибка может быть в полтора раза и больше. " : "Это расчёт, а не замер: реальный FPS нередко отличается на 20–30%. ")
                + "Без трассировки лучей (если она не обязательна), DLSS, FSR и генерации кадров. Минимальный FPS: уровень самых медленных 1% кадров.";
        }

        UIElement PartView(Part p, int i, bool fresh)
        {
            string col = Color(p.Status);
            var g = new Grid { Margin = new Thickness(20, 13, 18, 14) };
            foreach (var cw in new[] { 1.0, 1.3, 1.7 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cw, GridUnitType.Star) });
            for (int k = 0; k < 3; k++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var a = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            a.Children.Add(T(p.Title, 17, "#E8F3F7", true)); a.Children.Add(T(Word(p.Status), 15, col, true));
            if (p.Limit) a.Children.Add(T("Игра упирается сюда", 13.5, col, false));
            var h = new StackPanel { Margin = new Thickness(0, 0, 14, 0) }; h.Children.Add(T("Есть", 13, "#9DB2BC", false)); h.Children.Add(T(p.Have, 15, "#E8F3F7", false));
            var n = new StackPanel(); n.Children.Add(T("Рекомендуется", 13, "#9DB2BC", false)); n.Children.Add(T(p.Rec, 15, "#E8F3F7", false));
            if (p.Min != "") n.Children.Add(T("Минимум: " + p.Min, 13, "#9DB2BC", false));
            Grid.SetColumn(h, 1); Grid.SetColumn(n, 2); g.Children.Add(a); g.Children.Add(h); g.Children.Add(n);
            if (p.Ratio >= 0)
            {
                double v = Math.Min(1, p.Ratio); var st = new ScaleTransform(v, 1);
                var bar = new Grid { Height = 5, Margin = new Thickness(0, 11, 0, 0), ToolTip = (p.Ratio * 100).ToString("0") + "% от нужного" };
                bar.Children.Add(new Rectangle { Fill = B("#2A3E49") }); bar.Children.Add(new Rectangle { Fill = B(col), RenderTransform = st });
                if (anim) st.BeginAnimation(ScaleTransform.ScaleXProperty, Da(fresh ? 0 : lastBar[i], v, 700, fresh ? 120 + i * 70 : 0));
                lastBar[i] = v; Grid.SetRow(bar, 1); Grid.SetColumnSpan(bar, 3); g.Children.Add(bar);
            }
            var c = T(p.Comment, 15, "#E8F3F7", false); c.Margin = new Thickness(0, 9, 0, 0); Grid.SetRow(c, 2); Grid.SetColumnSpan(c, 3); g.Children.Add(c);

            var cut = new Cut { Fill = B(Tint(p.Status)), Stroke = B(p.Limit ? col : "#2E4A57"), StrokeW = p.Limit ? 2.5 : 1, Size = 16 };
            var hover = new Cut { Fill = B("#1427E1F5"), Stroke = B("#27E1F5"), StrokeW = 1.2, Size = 16, Opacity = 0 };
            var all = new Grid { Margin = new Thickness(0, 0, 0, 10), Background = Brushes.Transparent }; all.Children.Add(cut);
            if (p.Limit && anim)
            {
                var glow = new Cut { Fill = B(col), Size = 16, Opacity = 0 }; all.Children.Add(glow);
                glow.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 0.2, TimeSpan.FromMilliseconds(450)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), BeginTime = TimeSpan.FromMilliseconds(500) });
            }
            all.Children.Add(hover); all.Children.Add(g);
            var tr = new TranslateTransform(); all.RenderTransform = tr;
            all.MouseEnter += delegate { hover.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(anim ? 130 : 0))); if (anim) tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(5, TimeSpan.FromMilliseconds(150))); };
            all.MouseLeave += delegate { hover.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(anim ? 260 : 0))); if (anim) tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220))); };
            if (fresh && anim) { all.Opacity = 0; all.BeginAnimation(UIElement.OpacityProperty, Da(0, 1, 260, 80 + i * 70)); tr.BeginAnimation(TranslateTransform.XProperty, Da(40, 0, 340, 80 + i * 70)); }
            return all;
        }

        static void Shot(Window v, string file)
        {
            var root = (FrameworkElement)v.Content; v.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { var rc = new Rect(0, 0, root.ActualWidth, root.ActualHeight); dc.DrawRectangle(v.Background, null, rc); dc.DrawRectangle(new VisualBrush(root), null, rc); }
            bmp.Render(dv); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using (var f = System.IO.File.Create(file)) enc.Save(f);
        }

        // для проверки: --shot <папка> проходит основные сценарии и сохраняет снимки окна
        void Tour(string dir)
        {
            var steps = new List<KeyValuePair<int, Action>>(); Action<int, Action> at = (ms, a) => steps.Add(new KeyValuePair<int, Action>(ms, a));
            var log = new StringBuilder(); int frames = 0; EventHandler cnt = delegate { frames++; }; var sw = new System.Diagnostics.Stopwatch();
            at(200, () => { anim = true; fx.Run(true); fx.MoveTo(new Point(1100, 90)); });
            at(1500, () => Shot(w, dir + "/1.png"));
            at(50, () => { CompositionTarget.Rendering += cnt; sw.Start(); });
            for (int i = 0; i < 40; i++) { int k = i; at(50, () => fx.MoveTo(new Point(100 + k * 28, 700 - k * 10))); }
            at(50, () => { CompositionTarget.Rendering -= cnt; log.AppendLine("кадров/с: " + (frames / sw.Elapsed.TotalSeconds).ToString("0")); });
            at(50, () => { list.SelectedItem = Db.Games.First(g => g.Name.StartsWith("DOOM: The")); resBox.SelectedIndex = 1; fx.MoveTo(new Point(330, 780)); });
            at(130, () => Shot(w, dir + "/2.png"));
            at(1500, () => { cards[0].B.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
            at(1500, () => { E<ScrollViewer>("Scroll").ScrollToEnd(); }); at(300, () => Shot(w, dir + "/3.png"));
            at(100, () => { find.Text = "Hogwarts"; SteamSearch(); }); at(5000, () => { log.AppendLine("Steam: " + msg.Text); find.Text = ""; });
            at(100, () => w.Dispatcher.BeginInvoke((Action)Own));
            at(700, () =>
            {
                var d = w.OwnedWindows[0]; var bx = ((StackPanel)d.Content).Children.OfType<TextBox>().ToList(); var ok = ((StackPanel)d.Content).Children.OfType<Button>().First();
                bx[0].Text = "Тест"; bx[1].Text = "абв"; ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Shot(d, dir + "/4.png");
                bx[1].Text = "RTX 2060"; bx[2].Text = "i5-8400"; bx[3].Text = "16"; bx[4].Text = "50"; ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            at(1800, () => { log.AppendLine("Вручную: " + game.Name + " " + cards[2].Avg.Text); Shot(w, dir + "/5.png"); });
            at(50, () => { w.Width = 1040; w.Height = 640; }); at(500, () => { Shot(w, dir + "/6.png"); System.IO.File.WriteAllText(dir + "/log.txt", log.ToString()); w.Close(); });
            int s = 0; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(steps[0].Key) };
            t.Tick += delegate { t.Stop(); var a = steps[s++].Value; if (s < steps.Count) { t.Interval = TimeSpan.FromMilliseconds(steps[s].Key); t.Start(); } a(); }; t.Start();
        }

        static void SelfTest(string file)
        {
            var o = new StringBuilder(); var pc = Pc.Detect();
            o.AppendLine(string.Format("{0} idx {1:0} | {2} idx {3:0} vram {4} ({5}) | RAM {6} {7} {8}x | {9} free {10:0} | {11}x{12} laptop {13}", pc.Cpu.Name, pc.Cpu.Index, pc.Gpu.Name, pc.Gpu.Index, pc.Gpu.Vram, pc.Gpu.Note, pc.RamGb, pc.RamType, pc.RamSticks, pc.Disk, pc.FreeGb, pc.ScreenW, pc.ScreenH, pc.Laptop));
            foreach (var n in new[] { "NVIDIA GeForce GTX 1650", "NVIDIA GeForce RTX 4060 Laptop GPU", "NVIDIA GeForce GTX 1660 Ti with Max-Q Design", "AMD Radeon RX 6700 XT", "AMD Radeon(TM) Graphics", "AMD Radeon 780M Graphics", "Intel(R) UHD Graphics 630", "Intel(R) Iris(R) Xe Graphics", "Intel(R) Arc(TM) B580 Graphics", "AMD Radeon RX 7900 XTX", "Radeon RX 580 Series", "NVIDIA GeForce GTX 1060 3GB", "NVIDIA GeForce RTX 3050 6GB Laptop GPU", "NVIDIA Quadro P2000" })
            { var g = Db.ResolveGpu(n, 0, 0, false); var h = Db.FindGpus(n).FirstOrDefault(); o.AppendLine("GPU " + n + " -> " + (h == null ? "-" : h.Name) + " " + g.Index.ToString("0") + " rt=" + g.Rt); }
            foreach (var n in new[] { "AMD Ryzen 5 5600X 6-Core Processor", "Intel(R) Core(TM) i5-10400F CPU @ 2.90GHz", "AMD Ryzen 7 5800X3D 8-Core Processor", "AMD Ryzen 7 PRO 4750U with Radeon Graphics", "Intel(R) Core(TM) i7-1165G7 @ 2.80GHz", "Intel(R) Core(TM) i7-1255U", "Intel(R) Core(TM) Ultra 7 155H", "Intel(R) Core(TM) i5-3210M CPU", "AMD Ryzen 9 9950X3D 16-Core Processor", "Intel(R) Pentium(R) Gold G5400", "AMD Ryzen AI 9 HX 370 w/ Radeon 890M" })
            { var c = Db.ResolveCpu(n, 4, 3000); o.AppendLine("CPU " + n + " -> " + c.Index.ToString("0") + (c.Guess ? " guess" : "")); }
            foreach (var g in Db.Games)
            {
                var rg = Db.FindGpus(g.Rec.Gpu); var rc = Db.FindCpus(g.Rec.Cpu); o.AppendLine();
                o.Append(g.Name.PadRight(42) + " rec G:" + (rg.Count == 0 ? "-" : rg.OrderBy(x => x.Index).First().Name) + " C:" + (rc.Count == 0 ? "-" : rc.OrderBy(x => x.Index).First().Name));
                for (int p = 0; p < 4; p++) { var r = Engine.Run(pc, g, 1, p, 60); if (double.IsNaN(r.Avg) || r.Low > r.Avg || r.Avg <= 0) o.Append(" ОШИБКА"); o.Append(string.Format(" | {0:0}/{1:0}", r.Avg, r.Low)); }
                o.Append(" | " + Engine.Run(pc, g, 1, 2, 60).LimitText);
            }
            o.AppendLine(); o.AppendLine("--- Steam");
            foreach (var q in new[] { "Lies of P", "Half-Life 2", "Ready or Not", "Portal 2", "Portal", "Garry's Mod", "Brawlhalla", "Don't Starve", "Grand Theft Auto IV" })
                try { var l = Steam.Search(q); var g = l.First(); Steam.Fill(g); var r = Engine.Run(pc, g, 1, 2, 60); o.AppendLine(q + " -> " + l.Count + " " + g.Name + " | " + g.Rec.Cpu + " | " + g.Rec.Gpu + " | noest=" + g.NoEstimate + " " + r.Avg.ToString("0") + "/" + r.Low.ToString("0")); } catch (Exception ex) { o.AppendLine(q + " FAIL " + ex.Message); }
            System.IO.File.WriteAllText(file, o.ToString(), Encoding.UTF8);
        }

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                Db.Load();
                if (args.Length == 2 && args[0] == "--selftest") { SelfTest(args[1]); return; }
                var ui = new App(); var win = ui.Build();
                if (args.Length == 2 && args[0] == "--shot") ui.Started = () => ui.Tour(args[1]);
                new Application().Run(win);
            }
            catch (Exception ex) { if (args.Length > 0) { System.IO.File.WriteAllText("error.txt", ex.ToString()); return; } MessageBox.Show(ex.Message, "Потянет ли игра", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
    }
}
