using System.Drawing.Imaging;
using System.Globalization;

namespace GreenScreenApp;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length > 0 && args[0] == "--verify")
        {
            string outDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "verify_out");
            return RunVerificationAndBenchmarks(outDir);
        }

        if (args.Length > 0 && args[0] == "--capture-gui")
        {
            string outDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "verify_out");
            return CaptureGuiScreenshots(outDir);
        }

        Application.Run(new MainForm());
        return 0;
    }

    private static int RunVerificationAndBenchmarks(string outDir)
    {
        Directory.CreateDirectory(outDir);

        // 1. Bit-exact verification for widths divisible and NOT divisible by 4 (1920x1080 and 1001x703)
        //    including edge cases for threshold/tolerance (0, 100/35, 255)
        (int w, int h, string tag)[] verifyCases =
        [
            (1920, 1080, "1920x1080"),
            (1001, 703, "1001x703")
        ];

        foreach (var (w, h, tag) in verifyCases)
        {
            using Bitmap fgBmp = GenerateSyntheticGreenScreen(w, h);
            using Bitmap bgBmp = GenerateSyntheticBackground(w, h);

            if (tag == "1920x1080")
            {
                fgBmp.Save(Path.Combine(outDir, "sample_fg_1920x1080.bmp"), ImageFormat.Bmp);
                bgBmp.Save(Path.Combine(outDir, "sample_bg_1920x1080.bmp"), ImageFormat.Bmp);
            }

            RawBgrImage fg = RawBgrImage.FromBitmap(fgBmp);
            RawBgrImage bg = RawBgrImage.FromBitmap(bgBmp);

            var outCpp = new RawBgrImage(w, h);
            var outAsm = new RawBgrImage(w, h);

            ImageProcessor.Process(fg, bg, outCpp, LibraryMode.Cpp, 100, 35, Environment.ProcessorCount);
            ImageProcessor.Process(fg, bg, outAsm, LibraryMode.Asm, 100, 35, Environment.ProcessorCount);

            using Bitmap bmpCpp = outCpp.ToBitmap();
            using Bitmap bmpAsm = outAsm.ToBitmap();

            bmpCpp.Save(Path.Combine(outDir, $"out_cpp_{tag}.bmp"), ImageFormat.Bmp);
            bmpAsm.Save(Path.Combine(outDir, $"out_asm_{tag}.bmp"), ImageFormat.Bmp);

            // Also verify edge-case parameter combinations and thread counts
            (int th, int tol, int thr)[] edgeTests =
            [
                (100, 35, 1),
                (100, 35, 7),
                (100, 35, 64),
                (0, 0, 8),
                (255, 255, 8),
                (128, 0, 16)
            ];

            foreach (var (th, tol, thr) in edgeTests)
            {
                var cmp = ImageProcessor.CompareBitExact(fg, bg, th, tol, thr);
                if (!cmp.IsIdentical)
                {
                    File.WriteAllText(Path.Combine(outDir, "verify_error.txt"),
                        $"MISMATCH {tag} th={th} tol={tol} thr={thr}: diffBytes={cmp.DiffBytes}, firstDiff={cmp.FirstDiffIndex}");
                    return 2;
                }
            }
        }

        // 2. Full S, M, L benchmark suite (1, 2, 4, 8, 16, 32, 64 threads; 1 warm-up + 5 measured runs)
        (int w, int h, string label)[] benchSizes =
        [
            (1280, 720, "S_1280x720"),
            (1920, 1080, "M_1920x1080"),
            (3840, 2160, "L_3840x2160")
        ];

        foreach (var (w, h, label) in benchSizes)
        {
            using Bitmap fgBmp = GenerateSyntheticGreenScreen(w, h);
            using Bitmap bgBmp = GenerateSyntheticBackground(w, h);
            RawBgrImage fg = RawBgrImage.FromBitmap(fgBmp);
            RawBgrImage bg = RawBgrImage.FromBitmap(bgBmp);

            var rows = BenchmarkRunner.RunFullBenchmark(fg, bg, 100, 35);
            BenchmarkRunner.ExportToCsv(Path.Combine(outDir, $"benchmark_{label}.csv"), rows, w, h);
        }

        File.WriteAllText(Path.Combine(outDir, "verify_ok.txt"),
            $"OK | CPU={Environment.ProcessorCount} | Time={DateTime.Now.ToString("O", CultureInfo.InvariantCulture)}");
        return 0;
    }

    private static int CaptureGuiScreenshots(string outDir)
    {
        Directory.CreateDirectory(outDir);
        string fgPath = Path.Combine(outDir, "sample_fg_1920x1080.bmp");
        string bgPath = Path.Combine(outDir, "sample_bg_1920x1080.bmp");
        if (!File.Exists(fgPath) || !File.Exists(bgPath))
            return 3;

        using var form = new MainForm();
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(40, 40);
        form.Size = new Size(1280, 800);
        form.LoadImagesFromPaths(fgPath, bgPath);
        form.RunProcessingNow(); // warm-up
        form.RunProcessingNow(); // steady-state measurement for screenshot

        form.Show();
        Application.DoEvents();
        Thread.Sleep(250);
        Application.DoEvents();

        using (var bmpMain = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bmpMain, new Rectangle(0, 0, form.Width, form.Height));
            bmpMain.Save(Path.Combine(outDir, "gui_main.png"), ImageFormat.Png);
        }

        // Also populate benchmark tab with real M_1920x1080 data and capture screenshot
        string csvPath = Path.Combine(outDir, "benchmark_M_1920x1080.csv");
        if (File.Exists(csvPath))
        {
            var rows = ParseCsv(csvPath);
            form.PopulateBenchmarkRows(rows);
            form.SelectBenchmarkTab();
            Application.DoEvents();
            Thread.Sleep(200);
            Application.DoEvents();

            using var bmpBench = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmpBench, new Rectangle(0, 0, form.Width, form.Height));
            bmpBench.Save(Path.Combine(outDir, "gui_benchmark.png"), ImageFormat.Png);
        }

        form.Close();
        return 0;
    }

    private static List<BenchmarkRow> ParseCsv(string path)
    {
        var list = new List<BenchmarkRow>();
        var inv = CultureInfo.InvariantCulture;
        foreach (string line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#') || line.StartsWith("Threads"))
                continue;
            string[] p = line.Split(',');
            if (p.Length < 14) continue;
            list.Add(new BenchmarkRow
            {
                Threads = int.Parse(p[0], inv),
                CppAvgMs = double.Parse(p[1], inv),
                AsmAvgMs = double.Parse(p[2], inv),
                CppRunsMs = [double.Parse(p[4], inv), double.Parse(p[5], inv), double.Parse(p[6], inv), double.Parse(p[7], inv), double.Parse(p[8], inv)],
                AsmRunsMs = [double.Parse(p[9], inv), double.Parse(p[10], inv), double.Parse(p[11], inv), double.Parse(p[12], inv), double.Parse(p[13], inv)]
            });
        }
        return list;
    }

    private static Bitmap GenerateSyntheticGreenScreen(int width, int height)
    {
        var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        // Studio green screen backdrop with subtle lighting gradient
        using (var bgBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Rectangle(0, 0, width, height),
            Color.FromArgb(20, 210, 45),
            Color.FromArgb(12, 165, 32),
            45f))
        {
            g.FillRectangle(bgBrush, 0, 0, width, height);
        }

        // Foreground subject: stylized studio presenter silhouette + desk + laptop + colorful graphic badges
        int cx = width / 2;
        int cy = (int)(height * 0.48);
        int headR = Math.Max(20, height / 9);

        // Shoulders / suit jacket (dark navy)
        using (var suitBrush = new SolidBrush(Color.FromArgb(34, 46, 72)))
        {
            g.FillEllipse(suitBrush, cx - headR * 2.4f, cy + headR * 0.7f, headR * 4.8f, headR * 4.2f);
        }
        // Shirt & tie
        using (var shirtBrush = new SolidBrush(Color.FromArgb(238, 242, 248)))
        {
            PointF[] collar = [new(cx - headR * 0.65f, cy + headR * 0.85f), new(cx + headR * 0.65f, cy + headR * 0.85f), new(cx, cy + headR * 2.3f)];
            g.FillPolygon(shirtBrush, collar);
        }
        using (var tieBrush = new SolidBrush(Color.FromArgb(195, 45, 55)))
        {
            PointF[] tie = [new(cx - headR * 0.16f, cy + headR * 0.95f), new(cx + headR * 0.16f, cy + headR * 0.95f), new(cx + headR * 0.22f, cy + headR * 2.15f), new(cx, cy + headR * 2.45f), new(cx - headR * 0.22f, cy + headR * 2.15f)];
            g.FillPolygon(tieBrush, tie);
        }
        // Head
        using (var skinBrush = new SolidBrush(Color.FromArgb(232, 186, 152)))
        {
            g.FillEllipse(skinBrush, cx - headR * 0.85f, cy - headR * 1.15f, headR * 1.7f, headR * 2.0f);
        }
        // Hair
        using (var hairBrush = new SolidBrush(Color.FromArgb(52, 38, 30)))
        {
            g.FillPie(hairBrush, cx - headR * 0.9f, cy - headR * 1.25f, headR * 1.8f, headR * 1.4f, 180, 180);
        }
        // Glasses
        using (var glassPen = new Pen(Color.FromArgb(28, 32, 40), Math.Max(2f, headR * 0.06f)))
        {
            g.DrawRectangle(glassPen, cx - headR * 0.6f, cy - headR * 0.35f, headR * 0.48f, headR * 0.32f);
            g.DrawRectangle(glassPen, cx + headR * 0.12f, cy - headR * 0.35f, headR * 0.48f, headR * 0.32f);
            g.DrawLine(glassPen, cx - headR * 0.12f, cy - headR * 0.2f, cx + headR * 0.12f, cy - headR * 0.2f);
        }

        // Studio desk & laptop on the bottom
        using (var deskBrush = new SolidBrush(Color.FromArgb(62, 68, 82)))
        {
            g.FillRectangle(deskBrush, width * 0.12f, height * 0.78f, width * 0.76f, height * 0.22f);
        }
        using (var laptopBrush = new SolidBrush(Color.FromArgb(190, 198, 210)))
        {
            g.FillRectangle(laptopBrush, cx - headR * 1.6f, height * 0.67f, headR * 3.2f, height * 0.14f);
        }

        // Accent non-green badge (orange/gold)
        using (var badgeBrush = new SolidBrush(Color.FromArgb(245, 166, 35)))
        {
            g.FillEllipse(badgeBrush, width * 0.72f, height * 0.20f, headR * 1.1f, headR * 1.1f);
        }

        return bmp;
    }

    private static Bitmap GenerateSyntheticBackground(int width, int height)
    {
        var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        // Modern night cityscape / newsroom studio backdrop
        using (var skyBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Rectangle(0, 0, width, height),
            Color.FromArgb(12, 24, 54),
            Color.FromArgb(32, 74, 135),
            90f))
        {
            g.FillRectangle(skyBrush, 0, 0, width, height);
        }

        // Glowing horizon
        using (var glowBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Rectangle(0, (int)(height * 0.55), width, (int)(height * 0.45)),
            Color.FromArgb(32, 74, 135),
            Color.FromArgb(220, 120, 68),
            90f))
        {
            g.FillRectangle(glowBrush, 0, height * 0.55f, width, height * 0.45f);
        }

        // Stylized skyline silhouettes with warm lit windows
        var rng = new Random(42);
        using var bldgBrush = new SolidBrush(Color.FromArgb(18, 26, 44));
        using var winBrush = new SolidBrush(Color.FromArgb(255, 220, 130));
        int x = 0;
        while (x < width)
        {
            int bw = rng.Next(Math.Max(24, width / 28), Math.Max(48, width / 14));
            int bh = rng.Next((int)(height * 0.22), (int)(height * 0.62));
            int by = height - bh;
            g.FillRectangle(bldgBrush, x, by, bw - 3, bh);

            int step = Math.Max(8, width / 120);
            for (int wy = by + step; wy < height - step; wy += step * 2)
            {
                for (int wx = x + step; wx < x + bw - step * 2; wx += step * 2)
                {
                    if (rng.NextDouble() > 0.45)
                        g.FillRectangle(winBrush, wx, wy, Math.Max(3, step / 2), Math.Max(4, step / 2));
                }
            }
            x += bw;
        }

        return bmp;
    }
}
