using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace CfstGui
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow());
        }
    }

    internal static class Theme
    {
        public static readonly Color Canvas = Color.FromArgb(242, 245, 243);
        public static readonly Color Dark = Color.FromArgb(23, 49, 45);
        public static readonly Color Ink = Color.FromArgb(29, 48, 44);
        public static readonly Color Muted = Color.FromArgb(83, 102, 96);
        public static readonly Color Line = Color.FromArgb(212, 222, 217);
        public static readonly Color Accent = Color.FromArgb(9, 111, 91);
        public static readonly Color Pale = Color.FromArgb(226, 242, 234);
        public static readonly Color Warning = Color.FromArgb(155, 70, 41);

        public static Font Font(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        public static Label Label(string text, float size, bool bold)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, Margin = Padding.Empty,
                Font = Font(size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = Ink,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        }

        public static Button Button(string text, string name, bool primary)
        {
            Button button = new Button { Name = name, Text = text, Dock = DockStyle.Fill,
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Cursor = Cursors.Hand,
                Font = Font(9.25f, primary ? FontStyle.Bold : FontStyle.Regular), Margin = Padding.Empty,
                ForeColor = primary ? Color.White : Ink, BackColor = primary ? Accent : Color.White };
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Line;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(6, 98, 80) : Pale;
            return button;
        }

        public static TableLayoutPanel Layout(int columns, int rows)
        {
            return new TableLayoutPanel { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill,
                Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Color.Transparent,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize };
        }

        public static void Height(TableLayoutPanel panel, float height)
        {
            panel.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        }

        public static void Width(TableLayoutPanel panel, float width)
        {
            panel.ColumnStyles.Add(width < 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, width));
        }

        public static Panel Card(Control content, Padding padding)
        {
            Panel card = new Panel { BackColor = Color.White, Dock = DockStyle.Fill, Margin = Padding.Empty,
                Padding = padding };
            card.Paint += delegate(object sender, PaintEventArgs e) {
                ControlPaint.DrawBorder(e.Graphics, card.ClientRectangle, Line, ButtonBorderStyle.Solid);
            };
            card.Controls.Add(content);
            return card;
        }
    }

    internal sealed class GaugeMark : Control
    {
        public GaugeMark() { DoubleBuffered = true; Dock = DockStyle.Fill; Margin = Padding.Empty; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float size = Math.Min(Width, Height) * 0.80f;
            e.Graphics.TranslateTransform((Width - size) / 2, (Height - size) / 2);
            e.Graphics.ScaleTransform(size / 40, size / 40);
            using (SolidBrush tile = new SolidBrush(Color.FromArgb(180, 234, 200)))
            using (Pen pen = new Pen(Theme.Dark, 2.6f))
            using (SolidBrush dot = new SolidBrush(Theme.Dark))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.FillEllipse(tile, 0, 0, 40, 40);
                e.Graphics.DrawArc(pen, 7.5f, 9, 25, 25, 153, 234);
                e.Graphics.DrawLine(pen, 20, 21.5f, 26.5f, 15);
                e.Graphics.FillEllipse(dot, 17.5f, 19, 5, 5);
            }
        }
    }

    internal sealed class PhaseBar : Control
    {
        public double Fraction;
        public Color FillColor = Theme.Accent;
        public PhaseBar() { DoubleBuffered = true; Dock = DockStyle.Fill; Margin = Padding.Empty; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Line);
            using (SolidBrush brush = new SolidBrush(FillColor))
                e.Graphics.FillRectangle(brush, 0, 0, (int)Math.Round(Width * Fraction), Height);
        }
    }

    internal sealed class ResultsGrid : DataGridView
    {
        public string EmptyMessage = "点击“开始测速”获取结果";
        public ResultsGrid() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (RowCount != 0 || String.IsNullOrEmpty(EmptyMessage)) return;
            Rectangle area = ClientRectangle;
            area.Y += ColumnHeadersHeight;
            area.Height = Math.Max(0, area.Height - ColumnHeadersHeight);
            TextRenderer.DrawText(e.Graphics, EmptyMessage, Font, area, Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class MainWindow : Form
    {
        private readonly string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        private readonly ComboBox sourceBox = new ComboBox(), modeBox = new ComboBox();
        private readonly TextBox customPath = new TextBox();
        private readonly Button browseButton = Theme.Button("浏览…", "browseButton", false);
        private readonly Button advancedButton = Theme.Button("高级设置…", "advancedButton", false);
        private readonly Button startButton = Theme.Button("开始测速", "startButton", true);
        private readonly Button copyButton = Theme.Button("复制 IP", "copyButton", false);
        private readonly Button exportButton = Theme.Button("导出 CSV", "exportButton", false);
        private readonly Label statusTitle = Theme.Label("准备就绪", 16, true), elapsed = Theme.Label("00:00", 14, true);
        private readonly Label statusDetail = Theme.Label("使用随包的 IPv4 地址列表", 9, false);
        private readonly Label limits = Theme.Label("", 9, false), resultTitle = Theme.Label("测速结果", 13, true);
        private readonly Label footer = Theme.Label("", 8.5f, false);
        private readonly LinkLabel openFolder = new LinkLabel();
        private readonly PhaseBar progressBar = new PhaseBar();
        private readonly ResultsGrid resultGrid = new ResultsGrid();
        private readonly ToolTip tips = new ToolTip();
        private readonly Timer uiTimer = new Timer();
        private readonly Stopwatch watch = new Stopwatch();
        private readonly object progressLock = new object();
        private TableLayoutPanel configLayout, fileRow;
        private RunSettings options;
        private TestRunner activeRunner;
        private RunProgress pendingProgress;
        private List<ResultRow> rows = new List<ResultRow>();
        private string resultPath;
        private bool stopping, closing, sortedAscending, applyingSettings;
        private int sortedColumn = -1;

        public MainWindow()
        {
            Text = "Cloudflare 测速";
            Font = Theme.Font(9.25f, FontStyle.Regular);
            ForeColor = Theme.Ink;
            BackColor = Theme.Canvas;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1072, 630);
            MinimumSize = new Size(792, 520);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }
            try { options = RunSettings.Load(baseDir); } catch (Exception) { options = new RunSettings(); }
            SuspendLayout();
            TableLayoutPanel window = Theme.Layout(1, 2);
            Theme.Width(window, -1); Theme.Height(window, 76); Theme.Height(window, -1);
            window.Controls.Add(BuildHeader(), 0, 0);
            TableLayoutPanel body = Theme.Layout(3, 1);
            body.Padding = new Padding(18); Theme.Width(body, 228); Theme.Width(body, 14); Theme.Width(body, -1); Theme.Height(body, -1);
            body.Controls.Add(BuildConfig(), 0, 0);
            TableLayoutPanel right = Theme.Layout(1, 3);
            Theme.Width(right, -1); Theme.Height(right, 132); Theme.Height(right, 14); Theme.Height(right, -1);
            right.Controls.Add(BuildStatus(), 0, 0); right.Controls.Add(BuildResults(), 0, 2);
            body.Controls.Add(right, 2, 0); window.Controls.Add(body, 0, 1); Controls.Add(window);
            ApplySettings();
            startButton.Click += delegate { if (activeRunner == null) StartRun(); else StopRun(); };
            advancedButton.Click += delegate { EditSettings(); };
            uiTimer.Interval = 150; uiTimer.Tick += delegate { UpdateLiveStatus(); };
            ResumeLayout(true);
        }

        private Control BuildHeader()
        {
            TableLayoutPanel head = Theme.Layout(4, 1);
            head.BackColor = Theme.Dark; head.Padding = new Padding(16, 0, 22, 0);
            Theme.Width(head, 46); Theme.Width(head, 10); Theme.Width(head, -1); Theme.Width(head, 72); Theme.Height(head, -1);
            head.Controls.Add(new GaugeMark(), 0, 0);
            Label title = Theme.Label("Cloudflare 测速", 19, true); title.ForeColor = Color.White;
            head.Controls.Add(title, 2, 0);
            Button about = Theme.Button("关于", "aboutButton", false);
            about.Margin = new Padding(0, 22, 0, 22); about.BackColor = Theme.Dark; about.ForeColor = Color.White;
            about.FlatAppearance.BorderColor = Color.FromArgb(80, 111, 102);
            about.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 78, 68);
            about.Click += delegate { MessageBox.Show(this,
                "Cloudflare 测速 · Windows 图形版 1.1.0\r\n\r\n" +
                "感谢 XIU2 开源 CloudflareSpeedTest，提供本软件的测速能力。\r\n" +
                "制作这个图形界面，是为了让 Windows 用户方便地设置参数、查看进度和使用结果。\r\n\r\n" +
                "原作者项目\r\nhttps://github.com/XIU2/CloudflareSpeedTest\r\n\r\n" +
                "图形版项目\r\nhttps://github.com/bianshuicheng/CloudflareSpeedTest-Windows-GUI\r\n\r\n" +
                "GPL-3.0 · 许可证与源码随包提供",
                "关于", MessageBoxButtons.OK, MessageBoxIcon.Information); };
            head.Controls.Add(about, 3, 0); return head;
        }

        private static void SetupCombo(ComboBox box, string name, params string[] items)
        {
            box.Name = name; box.Dock = DockStyle.Top; box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.FlatStyle = FlatStyle.Standard; box.Margin = Padding.Empty; box.Items.AddRange(items);
        }

        private Control BuildConfig()
        {
            configLayout = Theme.Layout(1, 11); Theme.Width(configLayout, -1);
            foreach (int height in new int[] { 42, 28, 38, 0, 28, 42, 40, 24, 36, 55, -1 }) Theme.Height(configLayout, height);
            configLayout.Controls.Add(Theme.Label("测速设置", 13, true), 0, 0);
            Label sourceLabel = Theme.Label("地址列表", 9, true);
            configLayout.Controls.Add(sourceLabel, 0, 1);
            SetupCombo(sourceBox, "sourceBox", "IPv4（内置）", "IPv6（内置）", "自定义文件");
            sourceBox.AccessibleName = "地址列表"; configLayout.Controls.Add(sourceBox, 0, 2);
            fileRow = Theme.Layout(2, 1); Theme.Width(fileRow, -1); Theme.Width(fileRow, 60); Theme.Height(fileRow, -1);
            customPath.Name = "customPath"; customPath.AccessibleName = "自定义 IP 列表路径";
            customPath.Dock = DockStyle.Fill; customPath.Margin = new Padding(0, 2, 4, 0);
            fileRow.Controls.Add(customPath, 0, 0); browseButton.Margin = new Padding(0, 0, 0, 6); fileRow.Controls.Add(browseButton, 1, 0);
            browseButton.Click += delegate { BrowseFile(); }; configLayout.Controls.Add(fileRow, 0, 3);
            configLayout.Controls.Add(Theme.Label("测速模式", 9, true), 0, 4);
            SetupCombo(modeBox, "modeBox", "延迟与下载测速", "仅测延迟"); modeBox.AccessibleName = "测速模式";
            configLayout.Controls.Add(modeBox, 0, 5);
            configLayout.Controls.Add(startButton, 0, 6);
            Panel divider = new Panel { Dock = DockStyle.Bottom, Margin = new Padding(0, 0, 0, 6), Height = 1, BackColor = Theme.Line };
            configLayout.Controls.Add(divider, 0, 7); configLayout.Controls.Add(advancedButton, 0, 8);
            limits.ForeColor = Theme.Muted; limits.AutoEllipsis = false; configLayout.Controls.Add(limits, 0, 9);
            sourceBox.SelectedIndexChanged += delegate { if (!applyingSettings) { ReadControls(); SyncSource(); } };
            modeBox.SelectedIndexChanged += delegate { if (!applyingSettings) { ReadControls(); ShowLimits(); } };
            customPath.TextChanged += delegate { if (!applyingSettings) options.CustomFile = customPath.Text; };
            Panel scroll = new Panel { AutoScroll = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            configLayout.Dock = DockStyle.Top;
            scroll.Controls.Add(configLayout);
            return Theme.Card(scroll, new Padding(17, 9, 17, 12));
        }

        private Control BuildStatus()
        {
            TableLayoutPanel stat = Theme.Layout(2, 4);
            Theme.Width(stat, -1); Theme.Width(stat, 100);
            Theme.Height(stat, 19); Theme.Height(stat, 39); Theme.Height(stat, -1); Theme.Height(stat, 5);
            Label stageLabel = Theme.Label("运行状态", 8.75f, true); stageLabel.ForeColor = Theme.Muted;
            Label clockLabel = Theme.Label("用时", 8.75f, false); clockLabel.TextAlign = ContentAlignment.MiddleRight; clockLabel.ForeColor = Theme.Muted;
            stat.Controls.Add(stageLabel, 0, 0); stat.Controls.Add(clockLabel, 1, 0);
            statusTitle.Name = "statusTitle"; elapsed.Name = "elapsed"; elapsed.TextAlign = ContentAlignment.MiddleRight;
            elapsed.Font = new Font("Consolas", 16, FontStyle.Bold); elapsed.ForeColor = Theme.Muted;
            stat.Controls.Add(statusTitle, 0, 1); stat.Controls.Add(elapsed, 1, 1);
            statusDetail.Name = "statusDetail"; statusDetail.ForeColor = Theme.Muted;
            stat.Controls.Add(statusDetail, 0, 2); stat.SetColumnSpan(statusDetail, 2);
            progressBar.Name = "progressBar"; stat.Controls.Add(progressBar, 0, 3); stat.SetColumnSpan(progressBar, 2);
            return Theme.Card(stat, new Padding(18, 13, 18, 16));
        }

        private Control BuildResults()
        {
            TableLayoutPanel content = Theme.Layout(1, 3); Theme.Width(content, -1);
            Theme.Height(content, 54); Theme.Height(content, -1); Theme.Height(content, 34);
            TableLayoutPanel toolbar = Theme.Layout(4, 1); Theme.Height(toolbar, -1);
            Theme.Width(toolbar, -1); Theme.Width(toolbar, 72); Theme.Width(toolbar, 6); Theme.Width(toolbar, 84);
            toolbar.Padding = new Padding(13, 10, 12, 10);
            toolbar.Controls.Add(resultTitle, 0, 0); toolbar.Controls.Add(copyButton, 1, 0); toolbar.Controls.Add(exportButton, 3, 0);
            copyButton.Enabled = exportButton.Enabled = false;
            copyButton.Click += delegate { CopySelected(); }; exportButton.Click += delegate { ExportCsv(); };
            content.Controls.Add(toolbar, 0, 0);
            SetupGrid(); content.Controls.Add(resultGrid, 0, 1);
            TableLayoutPanel bottom = Theme.Layout(2, 1); Theme.Width(bottom, -1); Theme.Width(bottom, 116); Theme.Height(bottom, -1);
            bottom.Padding = new Padding(12, 0, 12, 0); footer.ForeColor = Theme.Muted; bottom.Controls.Add(footer, 0, 0);
            openFolder.Name = "openFolder"; openFolder.Text = "打开结果文件夹"; openFolder.Visible = false; openFolder.Dock = DockStyle.Fill;
            openFolder.LinkColor = Theme.Accent; openFolder.ActiveLinkColor = Theme.Dark; openFolder.TextAlign = ContentAlignment.MiddleRight;
            openFolder.LinkClicked += delegate { OpenResultFolder(); }; bottom.Controls.Add(openFolder, 1, 0);
            content.Controls.Add(bottom, 0, 2);
            return Theme.Card(content, new Padding(1));
        }

        private void SetupGrid()
        {
            resultGrid.Name = "resultGrid"; resultGrid.AccessibleName = "测速结果"; resultGrid.Dock = DockStyle.Fill; resultGrid.Margin = Padding.Empty;
            resultGrid.RowHeadersVisible = false; resultGrid.AllowUserToAddRows = false; resultGrid.AllowUserToDeleteRows = false;
            resultGrid.AllowUserToResizeRows = false; resultGrid.ReadOnly = true; resultGrid.MultiSelect = false;
            resultGrid.VirtualMode = true; resultGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            resultGrid.AutoGenerateColumns = false; resultGrid.BackgroundColor = Color.White; resultGrid.BorderStyle = BorderStyle.None;
            resultGrid.EnableHeadersVisualStyles = false; resultGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            resultGrid.ColumnHeadersHeight = 34; resultGrid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            resultGrid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Canvas, ForeColor = Theme.Muted,
                SelectionBackColor = Theme.Canvas, SelectionForeColor = Theme.Ink, Font = Theme.Font(8.5f, FontStyle.Bold),
                Padding = new Padding(4, 0, 0, 0), WrapMode = DataGridViewTriState.False };
            resultGrid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.White, ForeColor = Theme.Ink,
                SelectionBackColor = Theme.Pale, SelectionForeColor = Theme.Ink, Font = Theme.Font(9, FontStyle.Regular), Padding = new Padding(4, 0, 0, 0) };
            resultGrid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 251, 250);
            resultGrid.GridColor = Theme.Line; resultGrid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; resultGrid.RowTemplate.Height = 32;
            resultGrid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            AddColumn("IP 地址", 155, 108, typeof(string)); AddColumn("延迟 (ms)", 87, 76, typeof(decimal));
            AddColumn("丢包 (%)", 77, 69, typeof(decimal)); AddColumn("下载 (MB/s)", 105, 90, typeof(decimal)); AddColumn("地区码", 65, 54, typeof(string));
            resultGrid.Columns[3].DefaultCellStyle.NullValue = "未测试";
            resultGrid.Columns[3].ToolTipText = "仅对设置数量的候选 IP 测下载。0.00 可能表示未参与下载测试，或本次未测得速度。";
            resultGrid.CellValueNeeded += delegate(object sender, DataGridViewCellValueEventArgs e) {
                if (e.RowIndex < 0 || e.RowIndex >= rows.Count) return;
                ResultRow row = rows[e.RowIndex];
                switch (e.ColumnIndex) { case 0: e.Value = row.IP; break; case 1: e.Value = row.Latency; break;
                    case 2: e.Value = row.LossPercent; break; case 3: e.Value = row.Speed; break; case 4: e.Value = row.Region; break; }
            };
            resultGrid.ColumnHeaderMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e) { if (e.Button == MouseButtons.Left) SortRows(e.ColumnIndex); };
            resultGrid.SelectionChanged += delegate { copyButton.Enabled = rows.Count > 0 && resultGrid.CurrentCell != null; };
            resultGrid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) CopySelected(); };
            resultGrid.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Control && e.KeyCode == Keys.C) { CopySelected(); e.SuppressKeyPress = true; }
            };
        }

        private void AddColumn(string heading, int weight, int minimum, Type type)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn { HeaderText = heading,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = weight, MinimumWidth = minimum,
                ValueType = type, SortMode = DataGridViewColumnSortMode.Programmatic };
            if (type == typeof(decimal)) column.DefaultCellStyle.Format = "0.00";
            resultGrid.Columns.Add(column);
        }

        private void ApplySettings()
        {
            applyingSettings = true;
            sourceBox.SelectedIndex = options.Source == "Custom" ? 2 : options.Source == "IPv6" ? 1 : 0;
            modeBox.SelectedIndex = options.LatencyOnly ? 1 : 0; customPath.Text = options.CustomFile ?? "";
            applyingSettings = false; SyncSource(); ShowLimits();
        }

        private void ReadControls()
        {
            options.Source = sourceBox.SelectedIndex == 2 ? "Custom" : sourceBox.SelectedIndex == 1 ? "IPv6" : "IPv4";
            options.CustomFile = customPath.Text.Trim(); options.LatencyOnly = modeBox.SelectedIndex == 1;
        }

        private void SyncSource()
        {
            bool custom = sourceBox.SelectedIndex == 2;
            fileRow.Visible = custom;
            // The standard ComboBox scales with the current system font and DPI.
            configLayout.RowStyles[3].Height = custom ? Math.Max(33, sourceBox.PreferredHeight + 9) : 0;
            float contentHeight = 0;
            foreach (RowStyle style in configLayout.RowStyles)
                if (style.SizeType == SizeType.Absolute) contentHeight += style.Height;
            configLayout.Height = (int)Math.Ceiling(contentHeight);
            if (statusTitle.Text == "准备就绪") SetDetail(custom ? "选择或输入 IP 列表文件的路径" : "使用随包的 " + options.Source + " 地址列表");
        }

        private void ShowLimits()
        {
            limits.Text = String.Format("并发 {0}　·　端口 {1}\r\n延迟上限 {2} ms",
                options.UseConcurrency ? options.Concurrency : RunSettings.DefaultConcurrency,
                options.UsePort ? options.Port : RunSettings.DefaultPort,
                options.UseMaxLatency ? options.MaxLatency : RunSettings.DefaultMaxLatency);
        }

        private void BrowseFile()
        {
            using (OpenFileDialog dialog = new OpenFileDialog { Title = "选择 IP 地址列表", CheckFileExists = true,
                Filter = "文本列表 (*.txt)|*.txt|所有文件 (*.*)|*.*", RestoreDirectory = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) customPath.Text = dialog.FileName;
        }

        private void EditSettings()
        {
            using (AdvancedWindow dialog = new AdvancedWindow(options))
                if (dialog.ShowDialog(this) == DialogResult.OK) { dialog.CopyTo(options); ShowLimits(); SaveOptions(); }
        }

        private void SaveOptions()
        {
            try { options.Save(baseDir); }
            catch (Exception ex) { if (!closing) SetFooter("设置保存失败：" + ex.Message); }
        }

        private void SetDetail(string message) { statusDetail.Text = message ?? ""; tips.SetToolTip(statusDetail, statusDetail.Text); }
        private void SetFooter(string message) { footer.Text = message; tips.SetToolTip(footer, message); }

        private void StartRun()
        {
            ReadControls();
            TestRunner runner = new TestRunner(baseDir);
            try
            {
                options.Validate(baseDir);
                ResetResults(); stopping = false; activeRunner = runner;
                lock (progressLock) pendingProgress = null;
                runner.Progress += delegate(RunProgress progress) { lock (progressLock) pendingProgress = progress; };
                runner.Finished += delegate(RunOutcome outcome) {
                    try { BeginInvoke((MethodInvoker)delegate { if (!closing && activeRunner == runner) EndRun(runner, outcome); }); }
                    catch (InvalidOperationException) { /* Window has closed. */ }
                };
                SetBusy(true); statusTitle.ForeColor = Theme.Ink; statusTitle.Text = "正在启动"; SetDetail("正在准备测速任务…");
                resultGrid.EmptyMessage = "测速完成后显示本次结果"; resultGrid.Invalidate();
                SetFraction(0, Theme.Accent); watch.Restart(); elapsed.Text = "00:00";
                runner.Start(options); uiTimer.Start(); SaveOptions();
            }
            catch (Exception ex)
            {
                activeRunner = null; runner.Dispose(); ResetResults(); watch.Reset(); uiTimer.Stop(); elapsed.Text = "00:00"; SetBusy(false);
                statusTitle.Text = "无法开始测速"; statusTitle.ForeColor = Theme.Warning; SetDetail(ex.Message); SetFraction(0, Theme.Warning);
                resultGrid.EmptyMessage = "请检查设置后重新开始"; resultGrid.Invalidate();
                MessageBox.Show(this, ex.Message, "无法开始测速", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SetBusy(bool busy)
        {
            sourceBox.Enabled = modeBox.Enabled = customPath.Enabled = browseButton.Enabled = advancedButton.Enabled = !busy;
            startButton.Enabled = true; startButton.Text = busy ? "停止测速" : "开始测速";
            startButton.BackColor = busy ? Theme.Warning : Theme.Accent;
            startButton.FlatAppearance.MouseOverBackColor = busy ? Color.FromArgb(134, 57, 33) : Color.FromArgb(6, 98, 80);
        }

        private void ResetResults()
        {
            rows = new List<ResultRow>(); resultGrid.RowCount = 0; resultPath = null; openFolder.Visible = false;
            foreach (DataGridViewColumn column in resultGrid.Columns) column.HeaderCell.SortGlyphDirection = SortOrder.None;
            sortedColumn = -1; resultTitle.Text = "测速结果"; copyButton.Enabled = exportButton.Enabled = false; SetFooter("");
        }

        private void StopRun()
        {
            if (stopping || activeRunner == null) return;
            stopping = true; startButton.Enabled = false; statusTitle.Text = "正在停止"; SetDetail("正在结束本次测速…"); activeRunner.Stop();
        }

        private void UpdateLiveStatus()
        {
            TimeSpan time = watch.Elapsed;
            elapsed.Text = time.TotalHours >= 1 ? String.Format("{0}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds) : String.Format("{0:00}:{1:00}", time.Minutes, time.Seconds);
            RunProgress item;
            lock (progressLock) { item = pendingProgress; pendingProgress = null; }
            if (item == null || stopping) return;
            statusTitle.Text = item.Stage; SetDetail(item.Detail);
            SetFraction(item.Total > 0 ? (double)item.Current / item.Total : 0, Theme.Accent);
        }

        private void SetFraction(double fraction, Color color)
        {
            progressBar.Fraction = Math.Max(0, Math.Min(1, fraction)); progressBar.FillColor = color; progressBar.Invalidate();
        }

        private void EndRun(TestRunner runner, RunOutcome outcome)
        {
            watch.Stop(); uiTimer.Stop(); UpdateLiveStatus(); activeRunner = null; runner.Dispose(); SetBusy(false);
            if (outcome.Cancelled)
            {
                statusTitle.Text = "已停止"; statusTitle.ForeColor = Theme.Muted; SetDetail("本次测速已取消，可以重新开始。");
                resultGrid.EmptyMessage = "本次测速已停止"; SetFraction(0, Theme.Muted);
            }
            else if (!String.IsNullOrEmpty(outcome.Error))
            {
                statusTitle.Text = "测速失败"; statusTitle.ForeColor = Theme.Warning; SetDetail(outcome.Error);
                resultGrid.EmptyMessage = "本次测速未完成"; SetFraction(0, Theme.Warning);
            }
            else
            {
                rows = outcome.Rows ?? new List<ResultRow>(); resultGrid.RowCount = rows.Count;
                bool any = rows.Count != 0;
                resultTitle.Text = "测速结果  ·  " + rows.Count;
                statusTitle.Text = any ? "测速完成" : "未找到符合条件的 IP"; statusTitle.ForeColor = any ? Theme.Accent : Theme.Ink;
                SetDetail(any ? String.Format("已完成本次测速，共 {0} 个 IP。", rows.Count) : "可以检查网络连接，或在高级设置中放宽筛选条件。");
                SetFraction(1, Theme.Accent); resultGrid.EmptyMessage = "本次测速没有符合条件的 IP";
                if (any) { resultGrid.CurrentCell = resultGrid[0, 0]; resultGrid.Rows[0].Selected = true; }
                copyButton.Enabled = exportButton.Enabled = any;
                if (!String.IsNullOrEmpty(outcome.CsvPath) && File.Exists(outcome.CsvPath)) { resultPath = outcome.CsvPath; openFolder.Visible = true; }
                if (any) SetFooter("点击列标题排序，双击行复制 IP。");
            }
            resultGrid.Invalidate();
        }

        private void SortRows(int column)
        {
            if (column < 0 || rows.Count == 0) return;
            ResultRow selected = SelectedResult();
            sortedAscending = column == sortedColumn ? !sortedAscending : column != 3;
            if (sortedColumn >= 0) resultGrid.Columns[sortedColumn].HeaderCell.SortGlyphDirection = SortOrder.None;
            sortedColumn = column;
            rows.Sort(delegate(ResultRow first, ResultRow second) {
                int order;
                switch (column) { case 0: order = StringComparer.OrdinalIgnoreCase.Compare(first.IP, second.IP); break;
                    case 1: order = first.Latency.CompareTo(second.Latency); break; case 2: order = first.LossPercent.CompareTo(second.LossPercent); break;
                    case 3: order = Nullable.Compare(first.Speed, second.Speed); break; default: order = StringComparer.OrdinalIgnoreCase.Compare(first.Region, second.Region); break; }
                if (order == 0) return StringComparer.OrdinalIgnoreCase.Compare(first.IP, second.IP);
                return sortedAscending ? order : -order;
            });
            resultGrid.Columns[column].HeaderCell.SortGlyphDirection = sortedAscending ? SortOrder.Ascending : SortOrder.Descending;
            resultGrid.Invalidate();
            if (selected != null) { int index = rows.IndexOf(selected); if (index >= 0) resultGrid.CurrentCell = resultGrid[0, index]; }
        }

        private ResultRow SelectedResult()
        {
            DataGridViewCell cell = resultGrid.CurrentCell;
            return cell != null && cell.RowIndex >= 0 && cell.RowIndex < rows.Count ? rows[cell.RowIndex] : null;
        }

        private void CopySelected()
        {
            ResultRow row = SelectedResult(); if (row == null) return;
            try { Clipboard.SetDataObject(row.IP, true, 5, 40); SetFooter("已复制 " + row.IP); }
            catch (System.Runtime.InteropServices.ExternalException) { SetFooter("剪贴板正忙，请再试一次。"); }
        }

        private void ExportCsv()
        {
            if (rows.Count == 0) return;
            using (SaveFileDialog dialog = new SaveFileDialog { Title = "导出测速结果", Filter = "CSV 文件 (*.csv)|*.csv",
                AddExtension = true, DefaultExt = "csv", FileName = "CFST-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv", RestoreDirectory = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ResultCsv.Export(dialog.FileName, rows); SetFooter("已导出 " + Path.GetFileName(dialog.FileName)); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "导出失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        private void OpenResultFolder()
        {
            if (String.IsNullOrEmpty(resultPath)) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.GetDirectoryName(resultPath) + "\"") { UseShellExecute = false }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法打开文件夹", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SyncSource();
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (Size.Width > area.Width || Size.Height > area.Height)
            {
                MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
                Width = Math.Min(Width, area.Width); Height = Math.Min(Height, area.Height); CenterToScreen();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e); if (e.Cancel) return;
            closing = true; uiTimer.Stop(); ReadControls(); SaveOptions();
            if (activeRunner != null) { activeRunner.Dispose(); activeRunner = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { uiTimer.Dispose(); tips.Dispose(); if (activeRunner != null) { activeRunner.Dispose(); activeRunner = null; } }
            base.Dispose(disposing);
        }
    }
}
