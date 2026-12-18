using System.Drawing.Imaging;
using System.Globalization;

namespace GreenScreenApp;

internal sealed class MainForm : Form
{
    private readonly PictureBox _picFg = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(30, 34, 42) };
    private readonly PictureBox _picBg = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(30, 34, 42) };
    private readonly PictureBox _picOut = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(30, 34, 42) };

    private readonly RadioButton _rbCpp = new() { Text = "C++ (Release /O2)", AutoSize = true };
    private readonly RadioButton _rbAsm = new() { Text = "ASM x64 (AVX2)", AutoSize = true, Checked = true };

    private readonly TrackBar _tbThreshold = new() { Minimum = 0, Maximum = 255, Value = 100, TickFrequency = 15, Dock = DockStyle.Fill };
    private readonly Label _lblThresholdVal = new() { Text = "100", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };

    private readonly TrackBar _tbTolerance = new() { Minimum = 0, Maximum = 255, Value = 35, TickFrequency = 15, Dock = DockStyle.Fill };
    private readonly Label _lblToleranceVal = new() { Text = "35", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };

    private readonly NumericUpDown _numThreads = new() { Minimum = 1, Maximum = 64, Width = 65, Font = new Font("Segoe UI", 9.5f) };
    private readonly Label _lblTime = new() { Text = "Czas ostatniego przetwarzania: —", AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(16, 124, 65) };
    private readonly Label _lblStatus = new() { Text = "Gotowy. Wczytaj obraz greenscreen oraz nowe tło.", AutoSize = true, ForeColor = Color.FromArgb(70, 75, 85) };

    private readonly DataGridView _dgvBenchmark = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = Color.White,
        RowHeadersVisible = false
    };

    private readonly ProgressBar _progressBench = new() { Dock = DockStyle.Fill, Height = 22 };
    private readonly Label _lblBenchStatus = new() { Text = "Wczytaj parę obrazów i uruchom benchmark.", AutoSize = true };
    private readonly Button _btnRunBench = new() { Text = "Uruchom pełny benchmark (1..64 wątki)", AutoSize = true, Height = 36, BackColor = Color.FromArgb(0, 102, 204), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new Padding(10, 0, 10, 0) };
    private readonly Button _btnExportCsv = new() { Text = "Eksportuj do CSV", AutoSize = true, Height = 36, Enabled = false, Padding = new Padding(10, 0, 10, 0) };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };

    private Bitmap? _fgBitmap;
    private Bitmap? _bgOriginalBitmap;
    private Bitmap? _bgScaledBitmap;
    private Bitmap? _outBitmap;

    private RawBgrImage? _fgRaw;
    private RawBgrImage? _bgRaw;
    private RawBgrImage? _outRaw;

    private List<BenchmarkRow> _lastBenchRows = [];

    public MainForm()
    {
        Text = "Green Screen / Chroma Key Remover — C++ (/O2) vs ASM x64 (AVX2)";
        MinimumSize = new Size(960, 620);
        Size = new Size(1180, 700);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(245, 247, 250);

        int defaultThreads = Math.Clamp(Environment.ProcessorCount, 1, 64);
        _numThreads.Value = defaultThreads;

        BuildLayout();
        WireEvents();
    }

    private void BuildLayout()
    {
        var tabProcess = new TabPage("Przetwarzanie obrazu") { Padding = new Padding(10), BackColor = Color.FromArgb(245, 247, 250) };
        var tabBench = new TabPage("Benchmark (1–64 wątki)") { Padding = new Padding(12), BackColor = Color.FromArgb(245, 247, 250) };

        BuildProcessTab(tabProcess);
        BuildBenchmarkTab(tabBench);

        _tabs.TabPages.Add(tabProcess);
        _tabs.TabPages.Add(tabBench);

        var header = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.FromArgb(22, 32, 48), Padding = new Padding(14, 0, 14, 0) };
        var lblTitle = new Label
        {
            Text = "Green Screen / Chroma Key Remover (x64 • 24-bit BGR • C++ /O2 vs MASM AVX2)",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var lblCpu = new Label
        {
            Text = $"Wątki logiczne CPU: {Environment.ProcessorCount}",
            ForeColor = Color.FromArgb(170, 200, 230),
            AutoSize = false,
            Width = 230,
            Dock = DockStyle.Right,
            TextAlign = ContentAlignment.MiddleRight
        };
        header.Controls.Add(lblTitle);
        header.Controls.Add(lblCpu);

        Controls.Add(_tabs);
        Controls.Add(header);
    }

    private void BuildProcessTab(TabPage page)
    {
        var mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            ColumnCount = 1
        };
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 64f));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));

        // Preview row: 3 PictureBoxes
        var previewPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1
        };
        previewPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        previewPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        previewPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

        previewPanel.Controls.Add(WrapPreview("1. Obraz z greenscreenem (Foreground)", _picFg), 0, 0);
        previewPanel.Controls.Add(WrapPreview("2. Nowe tło (Background)", _picBg), 1, 0);
        previewPanel.Controls.Add(WrapPreview("3. Obraz wynikowy (Result)", _picOut), 2, 0);

        // Controls panel
        var controlsGroup = new GroupBox
        {
            Text = "Panel sterowania",
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            BackColor = Color.White
        };

        var ctrlGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4
        };
        ctrlGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));
        ctrlGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
        ctrlGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ctrlGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
        ctrlGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
        ctrlGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Row 0: Action buttons
        var btnFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoSize = true };
        var btnLoadFg = CreateButton("Wczytaj Greenscreen", Color.FromArgb(45, 95, 165), Color.White);
        var btnLoadBg = CreateButton("Wczytaj Tło", Color.FromArgb(45, 95, 165), Color.White);
        var btnProcess = CreateButton("Przetwórz", Color.FromArgb(16, 124, 65), Color.White);
        var btnCompare = CreateButton("Porównaj C++ vs ASM (Weryfikacja bit-w-bit)", Color.FromArgb(110, 70, 170), Color.White);
        var btnSave = CreateButton("Zapisz Wynik (.bmp)", Color.FromArgb(70, 80, 95), Color.White);

        btnLoadFg.Click += (_, _) => LoadForegroundDialog();
        btnLoadBg.Click += (_, _) => LoadBackgroundDialog();
        btnProcess.Click += (_, _) => RunProcessing();
        btnCompare.Click += (_, _) => RunBitExactComparison();
        btnSave.Click += (_, _) => SaveResultDialog();

        btnFlow.Controls.AddRange([btnLoadFg, btnLoadBg, btnProcess, btnCompare, btnSave]);
        ctrlGrid.Controls.Add(btnFlow, 0, 0);
        ctrlGrid.SetColumnSpan(btnFlow, 2);

        // Row 1 Left: Threshold slider
        ctrlGrid.Controls.Add(CreateSliderPanel("Próg zieleni (Threshold, 0–255):", _tbThreshold, _lblThresholdVal), 0, 1);

        // Row 2 Left: Tolerance slider
        ctrlGrid.Controls.Add(CreateSliderPanel("Tolerancja zieleni (Tolerance, 0–255):", _tbTolerance, _lblToleranceVal), 0, 2);

        // Row 1 Right: Library RadioButtons
        var libPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 0, 0), WrapContents = false };
        libPanel.Controls.Add(new Label { Text = "Biblioteka DLL:", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(0, 5, 10, 0) });
        _rbCpp.Margin = new Padding(0, 3, 12, 0);
        _rbAsm.Margin = new Padding(0, 3, 0, 0);
        libPanel.Controls.Add(_rbCpp);
        libPanel.Controls.Add(_rbAsm);
        ctrlGrid.Controls.Add(libPanel, 1, 1);

        // Row 2 Right: Thread count + preset buttons
        var threadPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 0, 0), WrapContents = false };
        threadPanel.Controls.Add(new Label { Text = "Wątki (1–64):", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(0, 6, 8, 0) });
        _numThreads.Margin = new Padding(0, 3, 6, 0);
        threadPanel.Controls.Add(_numThreads);
        foreach (int preset in BenchmarkRunner.ThreadCounts)
        {
            int p = preset;
            var btnPreset = new Button
            {
                Text = p.ToString(CultureInfo.InvariantCulture),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(42, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(236, 240, 246),
                Padding = new Padding(4, 0, 4, 0),
                Margin = new Padding(3, 2, 0, 0)
            };
            btnPreset.Click += (_, _) => _numThreads.Value = p;
            threadPanel.Controls.Add(btnPreset);
        }
        ctrlGrid.Controls.Add(threadPanel, 1, 2);

        // Row 3: Timing & status
        var statusPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(4, 6, 0, 0) };
        statusPanel.Controls.Add(_lblTime);
        statusPanel.Controls.Add(_lblStatus);
        ctrlGrid.Controls.Add(statusPanel, 0, 3);
        ctrlGrid.SetColumnSpan(statusPanel, 2);

        controlsGroup.Controls.Add(ctrlGrid);
        mainLayout.Controls.Add(previewPanel, 0, 0);
        mainLayout.Controls.Add(controlsGroup, 0, 1);
        page.Controls.Add(mainLayout);
    }

    private void BuildBenchmarkTab(TabPage page)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var topFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        topFlow.Controls.Add(_btnRunBench);
        topFlow.Controls.Add(_btnExportCsv);
        topFlow.Controls.Add(_lblBenchStatus);
        _lblBenchStatus.Margin = new Padding(14, 9, 0, 0);

        _dgvBenchmark.Columns.Add("Threads", "Wątki");
        _dgvBenchmark.Columns.Add("CppAvg", "C++ (/O2) średnia [ms]");
        _dgvBenchmark.Columns.Add("AsmAvg", "ASM (AVX2) średnia [ms]");
        _dgvBenchmark.Columns.Add("Speedup", "Przyspieszenie (C++/ASM)");
        _dgvBenchmark.Columns.Add("CppRuns", "C++ (5 prób) [ms]");
        _dgvBenchmark.Columns.Add("AsmRuns", "ASM (5 prób) [ms]");

        layout.Controls.Add(topFlow, 0, 0);
        layout.Controls.Add(_progressBench, 0, 1);
        layout.Controls.Add(_dgvBenchmark, 0, 2);
        page.Controls.Add(layout);
    }

    private static GroupBox WrapPreview(string title, PictureBox pic)
    {
        var box = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(6), BackColor = Color.White };
        box.Controls.Add(pic);
        return box;
    }

    private static Control CreateSliderPanel(string labelText, TrackBar trackBar, Label valueLabel)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lbl = new Label
        {
            Text = labelText,
            AutoSize = true,
            MinimumSize = new Size(255, 0),
            Anchor = AnchorStyles.Left,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 6, 0)
        };
        valueLabel.AutoSize = true;
        valueLabel.MinimumSize = new Size(48, 0);
        valueLabel.Anchor = AnchorStyles.Left;
        valueLabel.TextAlign = ContentAlignment.MiddleLeft;
        valueLabel.Margin = new Padding(6, 0, 8, 0);

        trackBar.Dock = DockStyle.None;
        trackBar.TickStyle = TickStyle.None;
        trackBar.AutoSize = false;
        trackBar.Height = 28;
        trackBar.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        trackBar.Margin = new Padding(0, 6, 0, 0);

        panel.Controls.Add(lbl, 0, 0);
        panel.Controls.Add(trackBar, 1, 0);
        panel.Controls.Add(valueLabel, 2, 0);
        return panel;
    }

    private static Button CreateButton(string text, Color backColor, Color foreColor)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            Height = 34,
            BackColor = backColor,
            ForeColor = foreColor,
            FlatStyle = FlatStyle.Flat,
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(0, 2, 8, 2)
        };
    }

    private void WireEvents()
    {
        _tbThreshold.ValueChanged += (_, _) => _lblThresholdVal.Text = _tbThreshold.Value.ToString(CultureInfo.InvariantCulture);
        _tbTolerance.ValueChanged += (_, _) => _lblToleranceVal.Text = _tbTolerance.Value.ToString(CultureInfo.InvariantCulture);
        _btnRunBench.Click += async (_, _) => await RunBenchmarkAsync();
        _btnExportCsv.Click += (_, _) => ExportBenchmarkCsvDialog();
    }

    public void LoadImagesFromPaths(string fgPath, string bgPath)
    {
        using (var srcFg = Image.FromFile(fgPath))
        {
            _fgBitmap?.Dispose();
            _fgBitmap = RawBgrImage.ConvertTo24BppRgb(srcFg);
            _fgRaw = RawBgrImage.FromBitmap(_fgBitmap);
            _picFg.Image = _fgBitmap;
        }

        using (var srcBg = Image.FromFile(bgPath))
        {
            _bgOriginalBitmap?.Dispose();
            _bgOriginalBitmap = RawBgrImage.ConvertTo24BppRgb(srcBg);
        }

        SyncBackgroundToForeground();
    }

    public void RunProcessingNow()
    {
        RunProcessing();
    }

    public void SelectBenchmarkTab()
    {
        _tabs.SelectedIndex = 1;
    }

    public void PopulateBenchmarkRows(List<BenchmarkRow> rows)
    {
        _lastBenchRows = rows;
        _dgvBenchmark.Rows.Clear();
        var inv = CultureInfo.InvariantCulture;
        foreach (var r in rows)
        {
            _dgvBenchmark.Rows.Add(
                r.Threads,
                r.CppAvgMs.ToString("F3", inv),
                r.AsmAvgMs.ToString("F3", inv),
                $"{r.Speedup.ToString("F2", inv)}x",
                string.Join(", ", r.CppRunsMs.Select(x => x.ToString("F3", inv))),
                string.Join(", ", r.AsmRunsMs.Select(x => x.ToString("F3", inv))));
        }
        _btnExportCsv.Enabled = rows.Count > 0;
        if (_fgRaw != null)
        {
            _lblBenchStatus.Text = $"Zakończono benchmark dla {_fgRaw.Width}x{_fgRaw.Height} (1 rozgrzewka + średnia z 5 prób).";
        }
    }

    private void LoadForegroundDialog()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Wybierz obraz z greenscreenem (Foreground)",
            Filter = "Obrazy|*.bmp;*.png;*.jpg;*.jpeg|Wszystkie pliki|*.*"
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        using var src = Image.FromFile(dlg.FileName);
        _fgBitmap?.Dispose();
        _fgBitmap = RawBgrImage.ConvertTo24BppRgb(src);
        _fgRaw = RawBgrImage.FromBitmap(_fgBitmap);
        _picFg.Image = _fgBitmap;

        SyncBackgroundToForeground();
        _lblStatus.Text = $"Wczytano Greenscreen: {_fgRaw.Width}x{_fgRaw.Height} (24-bit BGR, stride={_fgRaw.Stride} B).";
    }

    private void LoadBackgroundDialog()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Wybierz obraz nowego tła (Background)",
            Filter = "Obrazy|*.bmp;*.png;*.jpg;*.jpeg|Wszystkie pliki|*.*"
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        using var src = Image.FromFile(dlg.FileName);
        _bgOriginalBitmap?.Dispose();
        _bgOriginalBitmap = RawBgrImage.ConvertTo24BppRgb(src);

        SyncBackgroundToForeground();
        if (_fgRaw != null && _bgRaw != null)
        {
            _lblStatus.Text = $"Wczytano Tło i dopasowano do {_fgRaw.Width}x{_fgRaw.Height}.";
        }
        else
        {
            _picBg.Image = _bgOriginalBitmap;
            _lblStatus.Text = $"Wczytano Tło: {_bgOriginalBitmap.Width}x{_bgOriginalBitmap.Height}.";
        }
    }

    private void SyncBackgroundToForeground()
    {
        if (_fgRaw == null || _bgOriginalBitmap == null) return;

        _bgScaledBitmap?.Dispose();
        if (_bgOriginalBitmap.Width == _fgRaw.Width && _bgOriginalBitmap.Height == _fgRaw.Height)
        {
            _bgScaledBitmap = (Bitmap)_bgOriginalBitmap.Clone();
        }
        else
        {
            _bgScaledBitmap = RawBgrImage.ResizeTo24BppRgb(_bgOriginalBitmap, _fgRaw.Width, _fgRaw.Height);
        }

        _bgRaw = RawBgrImage.FromBitmap(_bgScaledBitmap);
        _picBg.Image = _bgScaledBitmap;
        _outRaw = new RawBgrImage(_fgRaw.Width, _fgRaw.Height);
    }

    private void RunProcessing()
    {
        if (_fgRaw == null || _bgRaw == null)
        {
            MessageBox.Show("Najpierw wczytaj obraz z greenscreenem oraz obraz nowego tła.", "Brak obrazów", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _outRaw ??= new RawBgrImage(_fgRaw.Width, _fgRaw.Height);
        Array.Clear(_outRaw.Data, 0, _outRaw.Data.Length);

        LibraryMode mode = _rbAsm.Checked ? LibraryMode.Asm : LibraryMode.Cpp;
        int threshold = _tbThreshold.Value;
        int tolerance = _tbTolerance.Value;
        int threads = (int)_numThreads.Value;

        try
        {
            double elapsedMs = ImageProcessor.Process(_fgRaw, _bgRaw, _outRaw, mode, threshold, tolerance, threads);

            _outBitmap?.Dispose();
            _outBitmap = _outRaw.ToBitmap();
            _picOut.Image = _outBitmap;

            string libName = mode == LibraryMode.Asm ? "ASM x64 (AVX2)" : "C++ (Release /O2)";
            _lblTime.Text = $"Czas ostatniego przetwarzania ({libName}, {threads} wątków): {elapsedMs.ToString("F3", CultureInfo.InvariantCulture)} ms";
            _lblStatus.Text = $"Przetworzono {_fgRaw.Width}x{_fgRaw.Height} px | Threshold={threshold}, Tolerance={tolerance}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Błąd przetwarzania: {ex.Message}", "Błąd", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RunBitExactComparison()
    {
        if (_fgRaw == null || _bgRaw == null)
        {
            MessageBox.Show("Najpierw wczytaj oba obrazy.", "Brak obrazów", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int threshold = _tbThreshold.Value;
        int tolerance = _tbTolerance.Value;
        int threads = (int)_numThreads.Value;

        var (isIdentical, diffBytes, firstDiff) = ImageProcessor.CompareBitExact(_fgRaw, _bgRaw, threshold, tolerance, threads);

        if (isIdentical)
        {
            _lblStatus.Text = $"Weryfikacja bit-w-bit: ZGODNOŚĆ 100% (0 różnic na {_fgRaw.Data.Length:N0} bajtów).";
            MessageBox.Show(
                $"Wyniki bibliotek C++ (/O2) i ASM (AVX2) są w 100% identyczne co do bajtu!\nRozmiar: {_fgRaw.Width}x{_fgRaw.Height} ({_fgRaw.Data.Length:N0} bajtów), różnice: 0.",
                "Weryfikacja bit-w-bit: OK",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        else
        {
            _lblStatus.Text = $"Weryfikacja bit-w-bit: NIEZGODNOŚĆ ({diffBytes} bajtów, pierwszy indeks: {firstDiff}).";
            MessageBox.Show(
                $"Wykryto różnice między C++ a ASM!\nLiczba różniących się bajtów: {diffBytes}\nPierwsza różnica pod indeksem: {firstDiff}",
                "Weryfikacja bit-w-bit: BŁĄD",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void SaveResultDialog()
    {
        if (_outBitmap == null)
        {
            MessageBox.Show("Brak obrazu wynikowego do zapisania. Kliknij najpierw 'Przetwórz'.", "Brak wyniku", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new SaveFileDialog
        {
            Title = "Zapisz wynik jako 24-bit BMP",
            Filter = "Bitmapa 24-bit (*.bmp)|*.bmp",
            DefaultExt = "bmp",
            FileName = _rbAsm.Checked ? "out_asm.bmp" : "out_cpp.bmp"
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        _outBitmap.Save(dlg.FileName, ImageFormat.Bmp);
        _lblStatus.Text = $"Zapisano wynik: {dlg.FileName}";
    }

    private async Task RunBenchmarkAsync()
    {
        if (_fgRaw == null || _bgRaw == null)
        {
            MessageBox.Show("Najpierw wczytaj parę obrazów na zakładce 'Przetwarzanie obrazu'.", "Brak obrazów", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _btnRunBench.Enabled = false;
        _btnExportCsv.Enabled = false;
        _progressBench.Value = 0;
        _progressBench.Maximum = BenchmarkRunner.ThreadCounts.Length * 2;
        _dgvBenchmark.Rows.Clear();

        int threshold = _tbThreshold.Value;
        int tolerance = _tbTolerance.Value;
        RawBgrImage fg = _fgRaw;
        RawBgrImage bg = _bgRaw;

        var progress = new Progress<(int Step, int Total, string Status)>(p =>
        {
            _progressBench.Value = Math.Min(p.Step, _progressBench.Maximum);
            _lblBenchStatus.Text = p.Status;
        });

        try
        {
            var rows = await Task.Run(() => BenchmarkRunner.RunFullBenchmark(fg, bg, threshold, tolerance, progress));
            PopulateBenchmarkRows(rows);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Błąd benchmarku: {ex.Message}", "Błąd", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _btnRunBench.Enabled = true;
        }
    }

    private void ExportBenchmarkCsvDialog()
    {
        if (_lastBenchRows.Count == 0 || _fgRaw == null) return;

        using var dlg = new SaveFileDialog
        {
            Title = "Eksportuj wyniki benchmarku do CSV",
            Filter = "Plik CSV (*.csv)|*.csv",
            DefaultExt = "csv",
            FileName = $"benchmark_{_fgRaw.Width}x{_fgRaw.Height}.csv"
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        BenchmarkRunner.ExportToCsv(dlg.FileName, _lastBenchRows, _fgRaw.Width, _fgRaw.Height);
        _lblBenchStatus.Text = $"Wyeksportowano CSV: {dlg.FileName}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fgBitmap?.Dispose();
            _bgOriginalBitmap?.Dispose();
            _bgScaledBitmap?.Dispose();
            _outBitmap?.Dispose();
        }
        base.Dispose(disposing);
    }
}
