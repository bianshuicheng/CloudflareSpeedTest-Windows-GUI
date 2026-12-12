using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CfstGui
{
    internal sealed class AdvancedWindow : Form
    {
        private readonly RunSettings original;
        private readonly TabControl tabs = new TabControl { Name = "advancedTabs", Dock = DockStyle.Fill, Margin = Padding.Empty };
        private readonly CheckBox useLatency = Option("useMaxLatency", "平均延迟上限（ms）");
        private readonly CheckBox useMinLatency = Option("useMinLatency", "平均延迟下限（ms）");
        private readonly CheckBox useLoss = Option("useMaxLossPercent", "丢包率上限（%）");
        private readonly CheckBox usePingTimes = Option("usePingTimes", "每个 IP 的延迟测速次数");
        private readonly CheckBox useConcurrency = Option("useConcurrency", "并发数");
        private readonly CheckBox usePort = Option("usePort", "测速端口");
        private readonly CheckBox allIp = Option("allIp", "测试 IPv4 网段中的全部地址");
        private readonly NumericUpDown latency = Number("maxLatency", 1, 9999);
        private readonly NumericUpDown minLatency = Number("minLatency", 0, 9999);
        private readonly NumericUpDown loss = Number("maxLossPercent", 0, 100, 2);
        private readonly NumericUpDown pingTimes = Number("pingTimes", 1, Int32.MaxValue);
        private readonly NumericUpDown concurrency = Number("concurrency", 1, 1000);
        private readonly NumericUpDown port = Number("port", 1, 65534);

        private readonly CheckBox httping = Option("httping", "使用 HTTP 测延迟（默认使用 TCP）");
        private readonly CheckBox useStatus = Option("useHttpStatusCode", "指定有效的 HTTP 状态码");
        private readonly NumericUpDown status = Number("httpStatusCode", 100, 599);
        private readonly CheckBox useRegions = Option("useRegions", "按地区筛选");
        private readonly TextBox regions = TextField("regions", "地区码，多个用逗号分隔");
        private readonly TextBox search = TextField("regionSearch", "搜索常用地区");
        private readonly CheckedListBox regionList = new CheckedListBox {
            Name = "regionList", AccessibleName = "常用地区，可多选", Dock = DockStyle.Fill,
            CheckOnClick = true, IntegralHeight = false, MultiColumn = true,
            BorderStyle = BorderStyle.FixedSingle, Margin = Padding.Empty
        };
        private bool syncingRegions;
        private static readonly string[] CommonRegions = {
            "HKG  香港", "TPE  台北", "KHH  高雄", "NRT  东京成田", "KIX  大阪关西",
            "ICN  首尔仁川", "SIN  新加坡", "BKK  曼谷", "MNL  马尼拉", "KUL  吉隆坡",
            "LAX  洛杉矶", "SJC  圣何塞", "SEA  西雅图", "SFO  旧金山", "YYZ  多伦多",
            "FRA  法兰克福", "LHR  伦敦", "AMS  阿姆斯特丹", "CDG  巴黎", "SYD  悉尼"
        };

        private readonly CheckBox useDownloads = Option("useDownloadCount", "下载测速 IP 数");
        private readonly CheckBox useDownloadTime = Option("useDownloadTime", "每个 IP 的下载时长上限（秒）");
        private readonly CheckBox useMinSpeed = Option("useMinSpeed", "下载速度下限（MB/s）");
        private readonly CheckBox useUrl = Option("useUrl", "测速地址（HTTP 延迟与下载测速共用）");
        private readonly NumericUpDown downloads = Number("downloadCount", 1, Int32.MaxValue);
        private readonly NumericUpDown downloadTime = Number("downloadTime", 1, Int32.MaxValue);
        private readonly NumericUpDown minSpeed = Number("minSpeed", 0, Int32.MaxValue, 3);
        private readonly TextBox url = TextField("url", "HTTP 延迟与下载测速地址");

        private readonly CheckBox limitDisplay = Option("limitDisplay", "限制表格显示的 IP 数量");
        private readonly NumericUpDown displayCount = Number("displayCount", 0, Int32.MaxValue);
        private readonly CheckBox autoSave = Option("autoSave", "测速完成后自动保存 CSV");
        private readonly CheckBox useOutputPath = Option("useOutputPath", "指定 CSV 文件名和保存位置");
        private readonly TextBox outputPath = TextField("outputPath", "保存 CSV 的路径");
        private readonly Button browseOutput = Theme.Button("浏览…", "browseOutput", false);
        private readonly CheckBox debug = Option("debug", "开启调试日志");

        public AdvancedWindow(RunSettings settings)
        {
            original = settings;
            Text = "高级设置";
            Font = Theme.Font(9.5f, FontStyle.Regular);
            ForeColor = Theme.Ink;
            BackColor = Color.White;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            ClientSize = new Size(604, 494);
            TableLayoutPanel body = Theme.Layout(1, 3);
            body.Padding = new Padding(18, 8, 18, 16);
            Theme.Width(body, -1);
            Theme.Height(body, 34);
            Theme.Height(body, -1);
            Theme.Height(body, 50);
            body.Controls.Add(Hint("勾选后可填写参数。取消勾选后保留输入，测速时使用原版默认值。"), 0, 0);
            tabs.Padding = new Point(14, 6);
            body.Controls.Add(tabs, 0, 1);
            AddLatencyTab();
            AddHttpTab();
            AddDownloadTab();
            AddOutputTab();
            body.Controls.Add(BuildActions(), 0, 2);
            Controls.Add(body);
            Populate(settings);
        }

        internal void SelectRegionsTab()
        {
            tabs.SelectedIndex = 1;
            Shown += delegate {
                if (useRegions.Checked) regions.Focus();
                else useRegions.Focus();
            };
        }

        private static CheckBox Option(string name, string caption)
        {
            return new CheckBox { Name = name, Text = caption, AccessibleName = caption,
                Dock = DockStyle.Fill, Margin = Padding.Empty, AutoSize = false };
        }

        private static NumericUpDown Number(string name, decimal minimum, decimal maximum, int decimals = 0)
        {
            return new NumericUpDown { Name = name, Minimum = minimum, Maximum = maximum,
                DecimalPlaces = decimals, Dock = DockStyle.Fill, TextAlign = HorizontalAlignment.Right,
                Margin = new Padding(0, 5, 0, 4) };
        }

        private static TextBox TextField(string name, string caption)
        {
            return new TextBox { Name = name, AccessibleName = caption, Dock = DockStyle.Fill,
                Margin = new Padding(0, 5, 0, 4) };
        }

        private static Label Hint(string text)
        {
            Label label = Theme.Label(text, 9, false);
            label.ForeColor = Theme.Muted;
            return label;
        }

        private TableLayoutPanel AddTab(string caption, int inputWidth, params int[] heights)
        {
            TabPage tab = new TabPage(caption) { BackColor = Color.White, Padding = new Padding(16, 12, 16, 10) };
            TableLayoutPanel layout = Theme.Layout(2, heights.Length);
            Theme.Width(layout, -1);
            Theme.Width(layout, inputWidth);
            foreach (int height in heights) Theme.Height(layout, height);
            tab.Controls.Add(layout);
            tabs.TabPages.Add(tab);
            return layout;
        }

        private static void AddWide(TableLayoutPanel layout, int row, Control control)
        {
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        private static void Bind(CheckBox option, Control input)
        {
            EventHandler update = delegate { input.Enabled = option.Enabled && option.Checked; };
            option.CheckedChanged += update;
            option.EnabledChanged += update;
            input.Enabled = option.Enabled && option.Checked;
        }

        private static void AddNumber(TableLayoutPanel layout, int row, CheckBox option, NumericUpDown input)
        {
            layout.Controls.Add(option, 0, row);
            layout.Controls.Add(input, 1, row);
            input.AccessibleName = option.Text;
            Bind(option, input);
        }

        private void AddLatencyTab()
        {
            TableLayoutPanel page = AddTab("延迟与 IP", 143, 38, 38, 38, 38, 38, 38, 41, 45, -1);
            AddNumber(page, 0, useLatency, latency);
            AddNumber(page, 1, useMinLatency, minLatency);
            AddNumber(page, 2, useLoss, loss);
            AddNumber(page, 3, usePingTimes, pingTimes);
            AddNumber(page, 4, useConcurrency, concurrency);
            AddNumber(page, 5, usePort, port);
            AddWide(page, 6, allIp);
            allIp.Enabled = original.Source != "IPv6";
            AddWide(page, 7, Hint("默认在 IPv4 网段中抽样。全量测试可能耗时较长。\r\n混合列表中仅 IPv4 使用全量测试，IPv6 在指定网段内随机抽样。"));
        }

        private void AddHttpTab()
        {
            TableLayoutPanel page = AddTab("HTTP 与地区", 143, 35, 35, 27, 38, 25, 36, -1);
            AddWide(page, 0, httping);
            AddNumber(page, 1, useStatus, status);
            AddWide(page, 2, Hint("默认接受 200、301、302。指定状态码或地区时会自动开启 HTTP 测速。"));
            TableLayoutPanel filter = Theme.Layout(2, 1);
            Theme.Width(filter, 130);
            Theme.Width(filter, -1);
            Theme.Height(filter, -1);
            filter.Controls.Add(useRegions, 0, 0);
            filter.Controls.Add(regions, 1, 0);
            AddWide(page, 3, filter);
            AddWide(page, 4, Hint("可多选常用地区，也可输入任意 2 或 3 位地区码，用逗号分隔，如 HKG,NRT。"));
            TableLayoutPanel toolbar = Theme.Layout(3, 1);
            Theme.Width(toolbar, 130);
            Theme.Width(toolbar, -1);
            Theme.Width(toolbar, 92);
            Theme.Height(toolbar, -1);
            toolbar.Controls.Add(Theme.Label("搜索常用地区", 9, false), 0, 0);
            toolbar.Controls.Add(search, 1, 0);
            Button clear = Theme.Button("清空选择", "clearRegions", false);
            clear.Margin = new Padding(8, 3, 0, 4);
            clear.Click += delegate { regions.Clear(); search.Clear(); };
            toolbar.Controls.Add(clear, 2, 0);
            AddWide(page, 5, toolbar);
            AddWide(page, 6, regionList);
            Bind(useRegions, regions);
            Bind(useRegions, toolbar);
            Bind(useRegions, regionList);
            httping.CheckedChanged += delegate {
                if (!httping.Checked) useRegions.Checked = useStatus.Checked = false;
                useUrl.Enabled = !original.LatencyOnly || httping.Checked;
            };
            useStatus.CheckedChanged += delegate { if (useStatus.Checked) httping.Checked = true; };
            useRegions.CheckedChanged += delegate { if (useRegions.Checked) httping.Checked = true; };
            regions.TextChanged += delegate { if (!syncingRegions) RefreshRegionChecks(); };
            search.TextChanged += delegate { FilterRegions(); };
            regionList.ItemCheck += ChangeRegion;
            regionList.Resize += delegate { regionList.ColumnWidth = Math.Max(1, regionList.ClientSize.Width / 4); };
            FilterRegions();
        }

        private void FilterRegions()
        {
            string query = search.Text.Trim();
            regionList.BeginUpdate();
            try
            {
                regionList.Items.Clear();
                foreach (string item in CommonRegions)
                    if (item.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) regionList.Items.Add(item);
                RefreshRegionChecks();
            }
            finally { regionList.EndUpdate(); }
        }

        private List<string> RegionTokens()
        {
            List<string> tokens = new List<string>();
            foreach (string code in Regex.Split(regions.Text.ToUpperInvariant(), @"[,，、;；\s]+"))
                if (code.Length > 0 && !tokens.Contains(code)) tokens.Add(code);
            return tokens;
        }

        private void RefreshRegionChecks()
        {
            List<string> codes = RegionTokens();
            syncingRegions = true;
            try
            {
                for (int i = 0; i < regionList.Items.Count; i++)
                    regionList.SetItemChecked(i, codes.Contains(regionList.Items[i].ToString().Substring(0, 3)));
            }
            finally { syncingRegions = false; }
        }

        private void ChangeRegion(object sender, ItemCheckEventArgs e)
        {
            if (syncingRegions) return;
            List<string> selected = RegionTokens();
            string code = regionList.Items[e.Index].ToString().Substring(0, 3);
            if (e.NewValue == CheckState.Checked)
            {
                if (!selected.Contains(code)) selected.Add(code);
            }
            else selected.Remove(code);
            syncingRegions = true;
            try { regions.Text = String.Join(",", selected); }
            finally { syncingRegions = false; }
        }

        private void AddDownloadTab()
        {
            TableLayoutPanel page = AddTab("下载与网址", 143, 38, 38, 38, 53, 38, 37, 59, -1);
            AddNumber(page, 0, useDownloads, downloads);
            AddNumber(page, 1, useDownloadTime, downloadTime);
            AddNumber(page, 2, useMinSpeed, minSpeed);
            useDownloads.Enabled = useDownloadTime.Enabled = useMinSpeed.Enabled = !original.LatencyOnly;
            AddWide(page, 3, Hint(original.LatencyOnly ? "当前选择了“仅测延迟”，下载参数已停用。"
                : "设置速度下限后，会继续测速，直到达标的 IP 数量足够或测完所有候选地址。"));
            AddWide(page, 4, useUrl);
            AddWide(page, 5, url);
            Bind(useUrl, url);
            AddWide(page, 6, Hint("请填写完整的 http:// 或 https:// 地址，并在“延迟与 IP”中设置相应端口。\r\n仅使用 TCP 测延迟时，无需测速地址。"));
        }

        private void AddOutputTab()
        {
            TableLayoutPanel page = AddTab("输出与调试", 143, 38, 36, 39, 33, 38, 54, 37, 45, -1);
            AddNumber(page, 0, limitDisplay, displayCount);
            AddWide(page, 1, Hint("填 0 时隐藏表格数据。取消勾选或点击主窗口的“显示全部”可查看全部结果。"));
            AddWide(page, 2, autoSave);
            AddWide(page, 3, useOutputPath);
            TableLayoutPanel pathRow = Theme.Layout(2, 1);
            Theme.Width(pathRow, -1);
            Theme.Width(pathRow, 85);
            Theme.Height(pathRow, -1);
            pathRow.Controls.Add(outputPath, 0, 0);
            browseOutput.Margin = new Padding(8, 3, 0, 5);
            browseOutput.Click += delegate { ChooseOutputFile(); };
            pathRow.Controls.Add(browseOutput, 1, 0);
            AddWide(page, 4, pathRow);
            Bind(useOutputPath, pathRow);
            autoSave.CheckedChanged += delegate { useOutputPath.Enabled = autoSave.Checked; };
            AddWide(page, 5, Hint("默认保存在程序目录的 results 文件夹。同名文件会自动另存。\r\n即使关闭自动保存，中断测速时也会保存已完成的结果。"));
            AddWide(page, 6, debug);
            AddWide(page, 7, Hint("点击主窗口的“查看日志”，可排查 HTTP 状态码、地区不匹配、连接超时等问题。"));
        }

        private void ChooseOutputFile()
        {
            using (SaveFileDialog dialog = new SaveFileDialog {
                Title = "指定自动保存位置", Filter = "CSV 文件 (*.csv)|*.csv", AddExtension = true,
                DefaultExt = "csv", FileName = "result.csv", RestoreDirectory = true, OverwritePrompt = false
            })
                if (dialog.ShowDialog(this) == DialogResult.OK) outputPath.Text = dialog.FileName;
        }

        private Control BuildActions()
        {
            TableLayoutPanel actions = Theme.Layout(4, 1);
            actions.Padding = new Padding(0, 13, 0, 0);
            Theme.Height(actions, -1);
            Theme.Width(actions, 96);
            Theme.Width(actions, -1);
            Theme.Width(actions, 84);
            Theme.Width(actions, 95);
            Button restore = Theme.Button("恢复默认", "resetSettings", false);
            restore.Click += delegate { Populate(new RunSettings()); };
            Button cancel = Theme.Button("取消", "cancelSettings", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = Theme.Button("保存", "saveSettings", true);
            save.Margin = new Padding(9, 0, 0, 0);
            save.Click += delegate {
                try
                {
                    RunSettings edited = original.Snapshot();
                    CopyTo(edited);
                    edited.ValidateOptions();
                    edited.CustomOutputFile(AppDomain.CurrentDomain.BaseDirectory);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "请检查高级设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            actions.Controls.Add(restore, 0, 0);
            actions.Controls.Add(cancel, 2, 0);
            actions.Controls.Add(save, 3, 0);
            AcceptButton = save;
            CancelButton = cancel;
            return actions;
        }

        private void Populate(RunSettings settings)
        {
            latency.Value = settings.MaxLatency;
            minLatency.Value = settings.MinLatency;
            loss.Value = settings.MaxLossPercent;
            pingTimes.Value = settings.PingTimes;
            downloads.Value = settings.DownloadCount;
            downloadTime.Value = settings.DownloadTime;
            minSpeed.Value = settings.MinSpeed;
            concurrency.Value = settings.Concurrency;
            port.Value = settings.Port;
            url.Text = settings.Url;
            status.Value = settings.HttpStatusCode;
            regions.Text = settings.Regions;
            search.Clear();
            outputPath.Text = settings.OutputPath;
            displayCount.Value = settings.DisplayCount;
            useLatency.Checked = settings.UseMaxLatency;
            useMinLatency.Checked = settings.UseMinLatency;
            useLoss.Checked = settings.UseMaxLossPercent;
            usePingTimes.Checked = settings.UsePingTimes;
            useDownloads.Checked = settings.UseDownloadCount;
            useDownloadTime.Checked = settings.UseDownloadTime;
            useMinSpeed.Checked = settings.UseMinSpeed;
            useConcurrency.Checked = settings.UseConcurrency;
            usePort.Checked = settings.UsePort;
            allIp.Checked = settings.AllIp;
            httping.Checked = settings.Httping;
            useStatus.Checked = settings.Httping && settings.UseHttpStatusCode;
            useRegions.Checked = settings.Httping && settings.UseRegions;
            useUrl.Enabled = !original.LatencyOnly || settings.Httping;
            useUrl.Checked = settings.UseUrl;
            limitDisplay.Checked = settings.LimitDisplay;
            autoSave.Checked = settings.AutoSave;
            useOutputPath.Enabled = settings.AutoSave;
            useOutputPath.Checked = settings.UseOutputPath;
            debug.Checked = settings.Debug;
        }

        public void CopyTo(RunSettings settings)
        {
            settings.MaxLatency = (int)latency.Value;
            settings.MinLatency = (int)minLatency.Value;
            settings.MaxLossPercent = loss.Value;
            settings.PingTimes = (int)pingTimes.Value;
            settings.DownloadCount = (int)downloads.Value;
            settings.DownloadTime = (int)downloadTime.Value;
            settings.MinSpeed = minSpeed.Value;
            settings.Concurrency = (int)concurrency.Value;
            settings.Port = (int)port.Value;
            settings.Url = url.Text.Trim();
            settings.HttpStatusCode = (int)status.Value;
            settings.Regions = useRegions.Checked ? RunSettings.NormalizeRegions(regions.Text) : regions.Text.Trim();
            settings.OutputPath = outputPath.Text.Trim();
            settings.DisplayCount = (int)displayCount.Value;
            settings.UseMaxLatency = useLatency.Checked;
            settings.UseMinLatency = useMinLatency.Checked;
            settings.UseMaxLossPercent = useLoss.Checked;
            settings.UsePingTimes = usePingTimes.Checked;
            settings.UseDownloadCount = useDownloads.Checked;
            settings.UseDownloadTime = useDownloadTime.Checked;
            settings.UseMinSpeed = useMinSpeed.Checked;
            settings.UseConcurrency = useConcurrency.Checked;
            settings.UsePort = usePort.Checked;
            settings.AllIp = allIp.Checked;
            settings.Httping = httping.Checked;
            settings.UseHttpStatusCode = useStatus.Checked;
            settings.UseRegions = useRegions.Checked;
            settings.UseUrl = useUrl.Checked;
            settings.LimitDisplay = limitDisplay.Checked;
            settings.AutoSave = autoSave.Checked;
            settings.UseOutputPath = useOutputPath.Checked;
            settings.Debug = debug.Checked;
        }
    }
}
