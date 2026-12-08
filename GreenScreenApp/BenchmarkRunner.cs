using System.Globalization;
using System.Text;

namespace GreenScreenApp;

internal sealed class BenchmarkRow
{
    public int Threads { get; init; }
    public double CppAvgMs { get; init; }
    public double AsmAvgMs { get; init; }
    public double Speedup => AsmAvgMs > 0 ? CppAvgMs / AsmAvgMs : 0;
    public double[] CppRunsMs { get; init; } = [];
    public double[] AsmRunsMs { get; init; } = [];
}

internal static class BenchmarkRunner
{
    public static readonly int[] ThreadCounts = [1, 2, 4, 8, 16, 32, 64];

    public static List<BenchmarkRow> RunFullBenchmark(
        RawBgrImage fg,
        RawBgrImage bg,
        int threshold,
        int tolerance,
        IProgress<(int Step, int Total, string Status)>? progress = null)
    {
        var results = new List<BenchmarkRow>(ThreadCounts.Length);
        var outBuffer = new RawBgrImage(fg.Width, fg.Height);
        int totalSteps = ThreadCounts.Length * 2;
        int currentStep = 0;

        foreach (int threads in ThreadCounts)
        {
            progress?.Report((++currentStep, totalSteps, $"Benchmark C++ ({threads} wątków)..."));
            double[] cppRuns = MeasureLibrary(fg, bg, outBuffer, LibraryMode.Cpp, threshold, tolerance, threads);

            progress?.Report((++currentStep, totalSteps, $"Benchmark ASM AVX2 ({threads} wątków)..."));
            double[] asmRuns = MeasureLibrary(fg, bg, outBuffer, LibraryMode.Asm, threshold, tolerance, threads);

            results.Add(new BenchmarkRow
            {
                Threads = threads,
                CppAvgMs = cppRuns.Average(),
                AsmAvgMs = asmRuns.Average(),
                CppRunsMs = cppRuns,
                AsmRunsMs = asmRuns
            });
        }

        return results;
    }

    private static double[] MeasureLibrary(
        RawBgrImage fg,
        RawBgrImage bg,
        RawBgrImage outBuffer,
        LibraryMode mode,
        int threshold,
        int tolerance,
        int threads)
    {
        // 1 warm-up run (excluded from average)
        ImageProcessor.Process(fg, bg, outBuffer, mode, threshold, tolerance, threads);

        // 5 timed runs
        const int runs = 5;
        var times = new double[runs];
        for (int i = 0; i < runs; i++)
        {
            times[i] = ImageProcessor.Process(fg, bg, outBuffer, mode, threshold, tolerance, threads);
        }

        return times;
    }

    public static void ExportToCsv(string filePath, IEnumerable<BenchmarkRow> rows, int width, int height)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Resolution,{width}x{height}");
        sb.AppendLine("Threads,CppAvgMs,AsmAvgMs,Speedup,CppRun1,CppRun2,CppRun3,CppRun4,CppRun5,AsmRun1,AsmRun2,AsmRun3,AsmRun4,AsmRun5");

        var inv = CultureInfo.InvariantCulture;
        foreach (var r in rows)
        {
            sb.Append(r.Threads.ToString(inv)).Append(',');
            sb.Append(r.CppAvgMs.ToString("F3", inv)).Append(',');
            sb.Append(r.AsmAvgMs.ToString("F3", inv)).Append(',');
            sb.Append(r.Speedup.ToString("F3", inv));

            for (int i = 0; i < 5; i++)
                sb.Append(',').Append((i < r.CppRunsMs.Length ? r.CppRunsMs[i] : 0).ToString("F3", inv));
            for (int i = 0; i < 5; i++)
                sb.Append(',').Append((i < r.AsmRunsMs.Length ? r.AsmRunsMs[i] : 0).ToString("F3", inv));

            sb.AppendLine();
        }

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
    }
}
