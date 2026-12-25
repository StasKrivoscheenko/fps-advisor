using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace FpsAdvisor
{
    public class Gpu { public string Name; public double Index, Vram, RefWatts; public bool Rt; public string Norm; public bool Guess; public string Note = ""; }
    public class Cpu { public string Name; public double Index; public bool Guess; }
    public class Req { public string Cpu = "", Gpu = "", Ram = "", Disk = ""; }
    public class Game
    {
        public string Id; public string Name { get; set; } public double G, C, Vram, Low, Cap; public bool NeedRt;
        public bool Rough, Vague, NoEstimate;
        public Req Min = new Req(), Rec = new Req();
        public override string ToString() { return Name; }
    }

    public static class Db
    {
        public static List<Gpu> Gpus = new List<Gpu>();
        public static List<Cpu> Cpus = new List<Cpu>();
        public static List<Game> Games = new List<Game>();
        static Dictionary<string, Cpu> cpuKey = new Dictionary<string, Cpu>();

        public static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
        static IEnumerable<string[]> Rows(string res)
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(res), Encoding.UTF8))
            {
                string l;
                while ((l = r.ReadLine()) != null)
                    if (l.Trim() != "" && !l.StartsWith("#")) yield return l.Split('|');
            }
        }
        public static void Load()
        {
            foreach (var p in Rows("gpus.txt"))
            {
                var g = new Gpu { Name = p[0], Index = D(p[1]), Vram = D(p[2]), RefWatts = p.Length > 3 ? D(p[3]) : 0, Norm = NormGpu(p[0]) };
                g.Rt = Regex.IsMatch(p[0], @"^RTX|^RX [679]\d{3}|^Arc|\d[89]0M$|6[68]0M$");
                Gpus.Add(g);
            }
            foreach (var p in Rows("cpus.txt"))
            {
                var c = new Cpu { Name = p[0], Index = D(p[1]) };
                Cpus.Add(c); cpuKey[CpuKeys(p[0]).First()] = c;
            }
            var byId = new Dictionary<string, Game>();
            foreach (var p in Rows("games.txt"))
            {
                var g = new Game { Id = p[0], Name = p[1], G = D(p[2]), C = D(p[3]), Vram = D(p[4]), Low = D(p[5]), Cap = D(p[6]), NeedRt = p[7] == "1" };
                Games.Add(g); byId[g.Id] = g;
            }
            foreach (var p in Rows("reqs.txt"))
            {
                Game g; if (!byId.TryGetValue(p[0], out g)) continue;
                g.Min = new Req { Cpu = p[1], Gpu = p[2], Ram = p[3], Disk = p[4] };
                g.Rec = new Req { Cpu = p[5], Gpu = p[6], Ram = p[7], Disk = p[8] };
            }
        }

        // ---------- видеокарты ----------
        public static string NormGpu(string s)
        {
            s = Regex.Replace(s.ToLowerInvariant(), @"\((r|tm|c)\)|[®™©]", " ");
            s = Regex.Replace(s, @"[^a-z0-9.]+", " ");
            s = Regex.Replace(s, @"\b(rtx|gtx|gt|rx|hd|r9|r7)(\d{3})", "$1 $2");
            s = Regex.Replace(s, @"(\d{3,4}) ?(ti|super|xtx|xt|gre)\b", "$1 $2");
            s = Regex.Replace(s, @"(\d) gb\b", "$1gb");
            s = Regex.Replace(s, @"\b(?:geforce|nvidia) (\d{3,4})\b", m => (int.Parse(m.Groups[1].Value) >= 2000 && int.Parse(m.Groups[1].Value) < 6000 ? "rtx " : "gtx ") + m.Groups[1].Value);
            s = Regex.Replace(s, @"\b(gpu|geforce|nvidia|amd|intel|series|design)\b", " ");
            s = Regex.Replace(s, @"radeon (rx|r9|r7|hd)\b", "$1").Replace("uhd graphics", "uhd");
            s = Regex.Replace(s, @"\bvega (56|64)\b", "rx vega $1").Replace("rx rx", "rx");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }
        // все известные видеокарты из текста; длинные названия «съедают» короткие
        public static List<Gpu> FindGpus(string text)
        {
            var res = new List<Gpu>();
            string t = " " + NormGpu(text) + " ";
            foreach (var g in Gpus.OrderByDescending(x => x.Norm.Length))
            {
                string k = " " + g.Norm + " ";
                if (t.Contains(k)) { res.Add(g); t = t.Replace(k, " # "); }
            }
            return res;
        }
        public static Gpu ResolveGpu(string name, double vram, double watts, bool laptop)
        {
            var hit = FindGpus(name).FirstOrDefault();
            if (hit == null)
            {
                double v = vram;
                return new Gpu { Name = name, Vram = v, Guess = true, Rt = false, Index = v >= 16 ? 150 : v >= 12 ? 110 : v >= 8 ? 85 : v >= 6 ? 60 : v >= 4 ? 35 : 10, Note = "модель не найдена в базе, мощность прикинута по видеопамяти" };
            }
            var r = new Gpu { Name = name, Vram = hit.Vram > 0 && vram > 0 ? Math.Round(vram) : hit.Vram, Index = hit.Index, Rt = hit.Rt, RefWatts = hit.RefWatts };
            if (hit.RefWatts > 0 && watts > 0)
            {
                r.Index *= Math.Max(0.6, Math.Min(1.05, Math.Pow(watts / hit.RefWatts, 0.35)));
                r.Note = "лимит мощности " + watts.ToString("0") + " Вт из " + hit.RefWatts.ToString("0");
            }
            else if (laptop && hit.RefWatts == 0 && hit.Vram > 0)
                r.Index *= name.ToLower().Contains("max-q") ? 0.8 : 0.9;
            return r;
        }

        // ---------- процессоры ----------
        static List<string> CpuKeys(string s)
        {
            s = Regex.Replace(s.ToLowerInvariant(), @"\((r|tm|c)\)|[®™©]", " ");
            s = Regex.Replace(s, @"[^a-z0-9.]+", " ");
            var keys = new List<string>();
            foreach (Match m in Regex.Matches(s, @"\bi([3579]) ?(\d{3,5}[a-z]{0,2}\d?)\b")) keys.Add("i" + m.Groups[1].Value + " " + m.Groups[2].Value);
            foreach (Match m in Regex.Matches(s, @"\b(?:ryzen|r[3579]) ?(?:r?[3579] )?(?:pro )?(\d{4}(?:x3d|[a-z]{0,2}))\b( g\b)?")) keys.Add("r " + m.Groups[1].Value + m.Groups[2].Value.Trim());
            foreach (Match m in Regex.Matches(s, @"\bfx ?(\d{4})\b")) keys.Add("fx " + m.Groups[1].Value);
            foreach (Match m in Regex.Matches(s, @"\bultra [579] (\d{3}[a-z]{0,2})\b")) keys.Add("u " + m.Groups[1].Value);
            return keys;
        }
        static Cpu FromKey(string k, string name)
        {
            Cpu c;
            if (cpuKey.TryGetValue(k, out c)) return new Cpu { Name = name, Index = c.Index };
            string b = Regex.Replace(k, @"(?<=\d)(kf|ks|f|t|s|k|x|xt)$", "");
            string suf = k.Substring(b.Length);
            if (cpuKey.TryGetValue(b, out c)) return new Cpu { Name = name, Index = c.Index };
            foreach (var add in new[] { "k", "x", "f" })
                if (cpuKey.TryGetValue(b + add, out c)) return new Cpu { Name = name, Index = suf == "" && add != "f" ? c.Index * 0.95 : c.Index };
            // поколение + класс, если точной модели нет
            double idx = 0;
            var i = Regex.Match(k, @"^i([3579]) (\d+)([a-z]*)");
            var r = Regex.Match(k, @"^r (\d)(\d)\d\d([a-z0-9]*)");
            if (i.Success)
            {
                string n = i.Groups[2].Value; int gen = n.Length == 5 ? int.Parse(n.Substring(0, 2)) : n.Length == 4 && n[0] == '1' ? int.Parse(n.Substring(0, 2)) : n.Length == 4 ? n[0] - '0' : 1;
                double[] b2 = { 0, 26, 38, 43, 50, 54, 60, 66, 78, 84, 90, 95, 108, 116, 119 };
                double[] tier = { 0, 0, 0, 0.85, 0, 0.95, 0, 1.04, 0, 1.1 };
                idx = b2[Math.Min(gen, 14)] * tier[int.Parse(i.Groups[1].Value)];
                string sf = i.Groups[3].Value;
                if (sf.StartsWith("u") || sf.StartsWith("g") || sf.StartsWith("p") || (n.Length == 4 && n[0] == '1')) idx *= 0.78; else if (sf.StartsWith("h")) idx *= 0.92;
            }
            else if (r.Success)
            {
                double[] b2 = { 0, 50, 58, 74, 72, 96, 92, 118, 105, 135 };
                idx = b2[r.Groups[1].Value[0] - '0'];
                string sf = r.Groups[3].Value;
                if (sf == "x3d") idx *= 1.28; else if (sf.StartsWith("u")) idx *= 0.8; else if (sf.StartsWith("h")) idx *= 0.92;
            }
            else if (k.StartsWith("u ")) idx = 110;
            return idx > 0 ? new Cpu { Name = name, Index = idx, Guess = true } : null;
        }
        public static List<Cpu> FindCpus(string text)
        {
            return CpuKeys(text).Select(k => FromKey(k, k)).Where(c => c != null).ToList();
        }
        public static Cpu ResolveCpu(string name, int cores, double mhz)
        {
            foreach (var k in CpuKeys(name)) { var c = FromKey(k, name); if (c != null) return c; }
            if (Regex.IsMatch(name, @"Ryzen AI", RegexOptions.IgnoreCase)) return new Cpu { Name = name, Index = 108, Guess = true };
            if (Regex.IsMatch(name, @"Core.*? [357] \d{3}[UH]", RegexOptions.IgnoreCase)) return new Cpu { Name = name, Index = 95, Guess = true };
            return new Cpu { Name = name, Guess = true, Index = Math.Max(15, Math.Min(110, mhz / 1000 * 14 * Math.Min(1.3, 0.5 + cores * 0.1))) };
        }

        // первое число с единицей: «16 GB RAM», «500 MB»
        public static double Gb(string s)
        {
            var m = Regex.Match(s ?? "", @"(\d+(?:[.,]\d+)?)\+?\s*(?:SSD\s*)?(GB|MB|TB|ГБ|МБ)", RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            double v = D(m.Groups[1].Value.Replace(',', '.')); string u = m.Groups[2].Value.ToUpper();
            return u == "MB" || u == "МБ" ? v / 1024 : u == "TB" ? v * 1024 : v;
        }
    }

    public class Pc
    {
        public Cpu Cpu; public Gpu Gpu; public double RamGb; public int RamMhz, RamSticks; public string RamType = "";
        public bool Laptop, Ssd, DiskKnown; public string Disk = ""; public double FreeGb; public string FreeDrive = ""; public int ScreenW, ScreenH;
        public List<string> AllGpus = new List<string>(); public string Error = "";
        public Pc Clone() { return (Pc)MemberwiseClone(); }

        static IEnumerable<ManagementBaseObject> Q(string scope, string q)
        {
            var list = new List<ManagementBaseObject>();
            try { using (var s = new ManagementObjectSearcher(scope, q)) foreach (var o in s.Get()) list.Add(o); } catch { }
            return list;
        }
        static double N(object o) { try { return o == null ? 0 : Convert.ToDouble(o); } catch { return 0; } }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short v1, v2, size, extra; public int fields, x, y, orient, fixedOut; public short color, duplex, yres, tt, collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form;
            public short logPixels; public int bpp, w, h, flags, freq, a, b, c, d, e, f, g, i;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

        public static Pc Detect()
        {
            var pc = new Pc();
            foreach (var o in Q(null, "SELECT PCSystemType,TotalPhysicalMemory FROM Win32_ComputerSystem"))
            { pc.Laptop = N(o["PCSystemType"]) == 2; pc.RamGb = Math.Round(N(o["TotalPhysicalMemory"]) / 1073741824.0); }

            string cn = "Неизвестный процессор"; int cores = 4; double mhz = 3000;
            foreach (var o in Q(null, "SELECT Name,NumberOfCores,MaxClockSpeed FROM Win32_Processor"))
            { cn = Regex.Replace((o["Name"] + "").Replace("(R)", "").Replace("(TM)", ""), @"\s+", " ").Trim(); cores = (int)N(o["NumberOfCores"]); mhz = N(o["MaxClockSpeed"]); break; }
            pc.Cpu = Db.ResolveCpu(cn, cores, mhz);

            double sum = 0;
            foreach (var o in Q(null, "SELECT Capacity,Speed,ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory"))
            {
                sum += N(o["Capacity"]) / 1073741824.0; pc.RamSticks++;
                pc.RamMhz = (int)(N(o["ConfiguredClockSpeed"]) > 0 ? N(o["ConfiguredClockSpeed"]) : N(o["Speed"]));
                int t = (int)N(o["SMBIOSMemoryType"]);
                pc.RamType = t == 24 ? "DDR3" : t == 26 ? "DDR4" : t == 30 ? "LPDDR4" : t == 34 ? "DDR5" : t == 35 ? "LPDDR5" : "";
            }
            if (sum > 0) pc.RamGb = Math.Round(sum);

            var vram = RegistryVram();
            double watts = NvidiaWatts();
            foreach (var o in Q(null, "SELECT Name,AdapterRAM,PNPDeviceID FROM Win32_VideoController"))
            {
                string n = o["Name"] + "", pnp = o["PNPDeviceID"] + "";
                if (!pnp.StartsWith("PCI", StringComparison.OrdinalIgnoreCase)) continue; // виртуальные мониторы
                double v; if (!vram.TryGetValue(n, out v)) v = N(o["AdapterRAM"]) / 1073741824.0;
                var g = Db.ResolveGpu(n, v, n.ToLower().Contains("nvidia") ? watts : 0, pc.Laptop);
                pc.AllGpus.Add(n);
                if (pc.Gpu == null || g.Index > pc.Gpu.Index) pc.Gpu = g;
            }
            if (pc.Gpu == null) pc.Gpu = new Gpu { Name = "Видеокарта не определена", Index = 10, Vram = 1, Guess = true };
            if (pc.Gpu.Vram < 0.5) { pc.Gpu.Vram = Math.Min(4, Math.Round(pc.RamGb / 4)); pc.Gpu.Note = "встроенная, память берёт из ОЗУ"; }

            var names = new List<string>();
            foreach (var o in Q(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName,MediaType,BusType FROM MSFT_PhysicalDisk"))
            {
                int mt = (int)N(o["MediaType"]), bus = (int)N(o["BusType"]);
                if (bus == 7) continue; // USB
                bool ssd = mt == 4 || bus == 17;
                if (mt != 0 || bus == 17) pc.DiskKnown = true;
                pc.Ssd |= ssd; names.Add((ssd ? "SSD " : mt == 3 ? "HDD " : "") + (o["FriendlyName"] + "").Trim());
            }
            pc.Disk = string.Join(", ", names.ToArray());
            foreach (var d in DriveInfo.GetDrives())
                try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.AvailableFreeSpace / 1073741824.0 > pc.FreeGb) { pc.FreeGb = d.AvailableFreeSpace / 1073741824.0; pc.FreeDrive = d.Name.Substring(0, 2); } } catch { }

            var dm = new DEVMODE(); dm.size = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (EnumDisplaySettings(null, -1, ref dm)) { pc.ScreenW = dm.w; pc.ScreenH = dm.h; }
            return pc;
        }

        // Win32_VideoController врёт выше 4 ГБ, честное значение лежит в реестре драйвера
        static Dictionary<string, double> RegistryVram()
        {
            var r = new Dictionary<string, double>();
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    foreach (var s in k.GetSubKeyNames())
                        try
                        {
                            using (var x = k.OpenSubKey(s))
                            {
                                var d = x.GetValue("DriverDesc") as string; var m = x.GetValue("HardwareInformation.qwMemorySize");
                                if (d != null && m != null) r[d] = Convert.ToDouble(m) / 1073741824.0;
                            }
                        }
                        catch { }
            }
            catch { }
            return r;
        }
        static double NvidiaWatts()
        {
            try
            {
                string exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
                if (!File.Exists(exe)) return 0;
                var p = Process.Start(new ProcessStartInfo(exe, "--query-gpu=power.max_limit --format=csv,noheader,nounits") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                if (!p.WaitForExit(5000)) { p.Kill(); return 0; }
                double w; return double.TryParse(p.StandardOutput.ReadLine(), NumberStyles.Any, CultureInfo.InvariantCulture, out w) ? w : 0;
            }
            catch { return 0; }
        }
    }

    public enum St { Good, Ok, Bad, Unknown }
    public class Part { public string Title, Have, Rec, Min, Comment; public St Status; public bool Limit; public double Ratio = -1; }
    public class Result { public double Avg, Low, GpuFps, CpuFps; public bool CannotRun; public string LimitText = ""; public List<Part> Parts = new List<Part>(); }

    public static class Engine
    {
        public static readonly string[] Presets = { "Низкие", "Средние", "Высокие", "Ультра" };
        static readonly double[] PG = { 1.65, 1.28, 1.0, 0.82 }, PV = { 0.62, 0.8, 1.0, 1.2 }, PC = { 1.12, 1.06, 1.0, 0.94 };
        public static readonly int[][] Res = { new[] { 1280, 720 }, new[] { 1920, 1080 }, new[] { 2560, 1440 }, new[] { 3840, 2160 } };
        static readonly double[] RV = { 0.88, 1.0, 1.12, 1.35 };

        public static double VramNeed(Game g, int res, int preset) { return g.Vram * PV[preset] * RV[res]; }

        public static void Fps(Pc pc, Game g, int res, int preset, Result r)
        {
            double px = Res[res][0] * (double)Res[res][1] / (1920.0 * 1080);
            r.GpuFps = g.G * pc.Gpu.Index / 100 * PG[preset] * Math.Pow(px, -0.65);
            r.CpuFps = g.C * pc.Cpu.Index / 100 * PC[preset];
            if (pc.RamSticks == 1) r.CpuFps *= 0.9;
            double avg = Math.Pow(Math.Pow(r.GpuFps, -6) + Math.Pow(r.CpuFps, -6), -1 / 6.0);
            double low = g.Low;
            double lack = Math.Max(0, 1 - pc.Gpu.Vram / VramNeed(g, res, preset));
            avg *= 1 - 0.55 * lack; low *= 1 - 0.6 * lack;
            double need = Db.Gb(g.Rec.Ram), min = Db.Gb(g.Min.Ram);
            if (need > 0 && pc.RamGb < need * 0.93) low *= 0.88;
            if (min > 0 && pc.RamGb < min * 0.93) { avg *= 0.8; low *= 0.7; }
            r.Avg = avg; r.Low = avg * low;
            if (g.Cap > 0) { r.Avg = Math.Min(r.Avg, g.Cap); r.Low = Math.Min(r.Low, g.Cap); }
        }

        static string Pct(double have, double want)
        {
            double d = (have / want - 1) * 100;
            return Math.Abs(d) < 7 ? "примерно на уровне рекомендуемой модели" : d > 100 ? "намного мощнее рекомендуемой модели" : (d > 0 ? "мощнее" : "слабее") + " рекомендуемой модели на " + Math.Abs(d).ToString("0") + "%";
        }
        static string F(double v) { return v.ToString("0"); }
        static string Or(string s) { return string.IsNullOrWhiteSpace(s) ? "не указано" : s; }

        public static Result Run(Pc pc, Game g, int res, int preset, double target)
        {
            var r = new Result();
            if (!g.NoEstimate) Fps(pc, g, res, preset, r);
            if (g.Cap > 0) target = Math.Min(target, g.Cap);
            r.CannotRun = g.NeedRt && !pc.Gpu.Rt;
            var rg = Db.FindGpus(g.Rec.Gpu); var rc = Db.FindCpus(g.Rec.Cpu);
            double recG = rg.Count > 0 ? rg.Min(x => x.Index) : 0, recC = rc.Count > 0 ? rc.Min(x => x.Index) : 0;
            double needV = VramNeed(g, res, preset), lack = Math.Max(0, 1 - pc.Gpu.Vram / Math.Max(needV, 0.01));

            var gpu = new Part { Title = "Видеокарта", Have = pc.Gpu.Name, Rec = Or(g.Rec.Gpu), Min = Or(g.Min.Gpu) };
            var cpu = new Part { Title = "Процессор", Have = pc.Cpu.Name, Rec = Or(g.Rec.Cpu), Min = Or(g.Min.Cpu) };
            if (g.NoEstimate)
            {
                gpu.Status = recG > 0 ? Rel(pc.Gpu.Index / recG) : St.Unknown; cpu.Status = recC > 0 ? Rel(pc.Cpu.Index / recC) : St.Unknown;
                gpu.Comment = cpu.Comment = "В требованиях нет понятной модели, FPS оценить нельзя.";
            }
            else
            {
                gpu.Status = ByFps(r.GpuFps, target); cpu.Status = ByFps(r.CpuFps, target);
                gpu.Comment = "Потянет до " + F(r.GpuFps) + " FPS" + (recG > 0 ? "; " + Pct(pc.Gpu.Index, recG) : "") + ".";
                cpu.Comment = "Потянет до " + F(r.CpuFps) + " FPS" + (recC > 0 ? "; " + Pct(pc.Cpu.Index, recC) : "") + ".";
            }
            if (pc.Gpu.Note != "") gpu.Comment += " Учтено: " + pc.Gpu.Note + ".";
            if (pc.Cpu.Guess) cpu.Comment += " Точной модели нет в базе, скорость прикинута.";
            if (r.CannotRun) { gpu.Status = St.Bad; gpu.Comment = "Нет аппаратной трассировки лучей, а без неё эта игра не запустится."; }

            var vr = new Part { Title = "Видеопамять", Have = pc.Gpu.Vram.ToString("0.#") + " ГБ", Rec = "", Min = "" };
            if (g.NoEstimate) { vr.Status = St.Unknown; vr.Rec = "не указано"; vr.Comment = "Нет данных."; }
            else
            {
                vr.Rec = "около " + needV.ToString("0.#") + " ГБ на этих настройках";
                vr.Status = lack <= 0.02 ? St.Good : lack <= 0.3 ? St.Ok : St.Bad;
                vr.Comment = vr.Status == St.Good ? "Текстуры помещаются." : vr.Status == St.Ok ? "Немного не хватает: возможны подгрузки и просадки, снизьте текстуры." : "Сильно не хватает: будут рывки и мыльные текстуры. Качество текстур ставьте ниже.";
            }

            double rr = Db.Gb(g.Rec.Ram), rm = Db.Gb(g.Min.Ram); if (rr == 0) rr = rm;
            var ram = new Part { Title = "Оперативная память", Have = F(pc.RamGb) + " ГБ " + pc.RamType + (pc.RamMhz > 0 ? " " + pc.RamMhz + " МГц" : ""), Rec = rr > 0 ? rr.ToString("0.#") + " ГБ" : "не указано", Min = rm > 0 ? rm.ToString("0.#") + " ГБ" : "не указано" };
            ram.Status = rr == 0 ? St.Unknown : pc.RamGb >= rr * 0.93 ? St.Good : pc.RamGb >= rm * 0.93 ? St.Ok : St.Bad;
            ram.Comment = ram.Status == St.Good ? "Хватает с запасом для игры и фоновых программ." : ram.Status == St.Ok ? "Минимум есть. Закройте браузер и фоновые программы." : ram.Status == St.Bad ? "Меньше минимума: возможны вылеты и долгие зависания." : "Издатель не указал объём.";
            if (pc.RamSticks == 1) { ram.Comment += " Стоит одна планка: вторая такая же прибавит FPS."; if (ram.Status == St.Good) ram.Status = St.Ok; }

            string ds = g.Rec.Disk != "" ? g.Rec.Disk : g.Min.Disk; double dn = Math.Max(Db.Gb(g.Rec.Disk), Db.Gb(g.Min.Disk));
            var disk = new Part { Title = "Накопитель", Have = (pc.Disk == "" ? "не определён" : pc.Disk) + "; свободно до " + F(pc.FreeGb) + " ГБ (" + pc.FreeDrive + ")", Rec = dn > 0 ? dn.ToString("0.#") + " ГБ" + (ds.Contains("SSD") ? ", SSD" : "") : "не указано", Min = "" };
            if (dn > 0 && pc.FreeGb < dn) { disk.Status = St.Bad; disk.Comment = "Не хватает места: освободите ещё " + Math.Ceiling(dn - pc.FreeGb) + " ГБ."; }
            else if (pc.DiskKnown && !pc.Ssd) { disk.Status = St.Ok; disk.Comment = "Обычный жёсткий диск: долгие загрузки, в новых играх подгрузки на ходу."; }
            else { disk.Status = St.Good; disk.Comment = "Места и скорости хватает. На FPS диск почти не влияет."; }

            if (!g.NoEstimate) { gpu.Ratio = r.CannotRun ? 0 : r.GpuFps / target; cpu.Ratio = r.CpuFps / target; vr.Ratio = pc.Gpu.Vram / needV; }
            if (rr > 0) ram.Ratio = pc.RamGb / rr;
            if (dn > 0) disk.Ratio = pc.FreeGb / dn;
            r.Parts.AddRange(new[] { gpu, vr, cpu, ram, disk });
            if (!g.NoEstimate)
            {
                bool cap = g.Cap > 0 && r.Avg >= g.Cap - 0.5;
                if (r.CannotRun) { gpu.Limit = true; r.LimitText = "Игра не запустится: нужна видеокарта с трассировкой лучей."; }
                else if (cap) r.LimitText = "Железо справляется: FPS ограничен самой игрой (" + F(g.Cap) + ").";
                else
                {
                    bool gl = r.GpuFps <= r.CpuFps; (gl ? gpu : cpu).Limit = true;
                    if (lack > 0.2) vr.Limit = true;
                    string what = gl ? "видеокарту" : "процессор"; if (vr.Limit) what += " и видеопамять";
                    r.LimitText = "Игра упирается в " + what + (r.Avg >= target ? ", но цель " + F(target) + " FPS достигнута." : ".");
                }
                if (ram.Status == St.Bad) ram.Limit = true;
            }
            return r;
        }
        static St ByFps(double f, double t) { return f >= t * 0.95 ? St.Good : f >= t * 0.6 ? St.Ok : St.Bad; }
        static St Rel(double x) { return x >= 0.95 ? St.Good : x >= 0.6 ? St.Ok : St.Bad; }

        public static string Advice(Pc pc, Game g, int res, int preset, double target)
        {
            if (g.NoEstimate) return "";
            if (g.Cap > 0) target = Math.Min(target, g.Cap);
            if (g.NeedRt && !pc.Gpu.Rt) return "Настройками это не исправить, нужна другая видеокарта.";
            var r = new Result();
            for (int rs = res; rs >= 0; rs--)
                for (int p = 3; p >= 0; p--)
                {
                    Fps(pc, g, rs, p, r);
                    if (r.Avg >= target * 0.97 && VramNeed(g, rs, p) <= pc.Gpu.Vram * 1.25)
                    {
                        if (rs == res && p == preset) return "Текущие настройки оптимальны для цели " + F(target) + " FPS.";
                        return "Чтобы получить " + F(target) + " FPS: " + Res[rs][0] + "×" + Res[rs][1] + ", настройки «" + Presets[p] + "» (около " + F(r.Avg) + " FPS, минимум " + F(r.Low) + ").";
                    }
                }
            Fps(pc, g, Math.Min(res, 1), 0, r);
            return "Стабильных " + F(target) + " FPS не выйдет даже на низких настройках в " + Res[Math.Min(res, 1)][1] + "p (около " + F(r.Avg) + ")." + (r.GpuFps < r.CpuFps ? " Если игра поддерживает DLSS или FSR, включите режим «Качество» либо «Баланс»." : " Мешает процессор: снизьте дальность прорисовки, толпу и тени.");
        }
    }

    public static class Steam
    {
        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            var q = (HttpWebRequest)WebRequest.Create(url); q.Timeout = 12000; q.UserAgent = "Mozilla/5.0"; q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var a = q.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }
        static IDictionary<string, object> Json(string s) { return (IDictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 50000000 }.DeserializeObject(s); }

        public static List<Game> Search(string term)
        {
            var res = new List<Game>();
            var j = Json(Get("https://store.steampowered.com/api/storesearch/?l=russian&cc=us&term=" + Uri.EscapeDataString(term)));
            foreach (IDictionary<string, object> it in (IEnumerable)j["items"])
                if (!it.ContainsKey("type") || it["type"] + "" == "app")
                    res.Add(new Game { Id = it["id"] + "", Name = it["name"] + "", Rough = true });
            return res;
        }
        static Req ParseHtml(string h)
        {
            var r = new Req();
            foreach (Match m in Regex.Matches(h ?? "", @"<strong>([^<]*?):?\s*</strong>:?\s*(.*?)(?=<br|</li|<strong|$)", RegexOptions.Singleline))
            {
                string k = m.Groups[1].Value.Trim().TrimEnd(':'), v = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", "")), @"[®™\s]+", " ").Trim();
                if (k == "Processor") r.Cpu = v; else if (k == "Graphics") r.Gpu = v; else if (k == "Memory") r.Ram = v; else if (k == "Storage" || k == "Hard Drive") r.Disk = v;
            }
            return r;
        }
        public static void Fill(Game g)
        {
            var j = Json(Get("https://store.steampowered.com/api/appdetails?l=english&cc=us&filters=basic&appids=" + g.Id));
            var a = (IDictionary<string, object>)j[g.Id];
            if (!(bool)a["success"]) throw new Exception("Steam не отдал данные по этой игре.");
            var q = ((IDictionary<string, object>)a["data"])["pc_requirements"] as IDictionary<string, object>;
            if (q != null)
            {
                object x; if (q.TryGetValue("minimum", out x)) g.Min = ParseHtml(x as string);
                if (q.TryGetValue("recommended", out x)) g.Rec = ParseHtml(x as string);
                // старый формат: всё одной строкой
                if (g.Min.Ram == "" && g.Rec.Ram == "" && q.TryGetValue("minimum", out x))
                {
                    var m = Regex.Matches(Regex.Replace(WebUtility.HtmlDecode(x + ""), "<[^>]+>", " "), @"\d+(?:\.\d+)?\s*[MG]B(?=[^,;.]*\bRAM)", RegexOptions.IgnoreCase);
                    if (m.Count > 0) { g.Min.Ram = m[0].Value; if (m.Count > 1) g.Rec.Ram = m[m.Count - 1].Value; }
                }
            }
            Estimate(g);
        }
        // Допущение: рекомендуемое железо = 60 FPS в 1080p High, минимальное = 60 FPS на низких
        public static void Estimate(Game g)
        {
            var rg = Db.FindGpus(g.Rec.Gpu); double k = 60;
            if (rg.Count == 0) { rg = Db.FindGpus(g.Min.Gpu); k = 60 / 1.65; }
            if (rg.Count == 0)
            {
                // модель не названа: прикидываем «вес» игры по объёму ОЗУ
                double ram = Db.Gb(g.Rec.Ram); if (ram == 0) ram = Db.Gb(g.Min.Ram);
                if (ram == 0) { g.NoEstimate = true; return; }
                double idx = ram <= 2 ? 5 : ram <= 4 ? 12 : ram <= 8 ? 30 : ram <= 12 ? 45 : ram <= 16 ? 75 : 130;
                g.Vague = true; g.G = Math.Min(240, 6000 / idx); g.Vram = ram <= 2 ? 0.5 : ram <= 4 ? 1 : ram <= 8 ? 2.5 : ram <= 12 ? 4 : 6; g.Low = 0.65;
                var cv = Db.FindCpus(g.Rec.Cpu); g.C = cv.Count > 0 ? Math.Min(400, 8000 / cv.Min(x => x.Index)) : ram <= 4 ? 150 : 110;
                return;
            }
            var w = rg.OrderBy(x => x.Index).First();
            g.G = Math.Min(400, k * 100 / w.Index); g.Vram = Math.Max(1, Math.Min(8, w.Vram * 0.8)); g.Low = 0.68;
            var rc = Db.FindCpus(g.Rec.Cpu); double kc = 80;
            if (rc.Count == 0) { rc = Db.FindCpus(g.Min.Cpu); kc = 60; }
            g.C = rc.Count == 0 ? 110 : Math.Min(400, kc * 100 / rc.Min(x => x.Index));
        }
    }
}
