using System;
using System.Drawing;
using System.Windows.Forms;

namespace CfstGui
{
    internal sealed class AdvancedWindow : Form
    {
        private readonly NumericUpDown latency = Number("maxLatency", 1, 9999);
        private readonly NumericUpDown loss = Number("maxLossPercent", 0, 100);
        private readonly NumericUpDown downloads = Number("downloadCount", 1, Int32.MaxValue);
        private readonly NumericUpDown concurrency = Number("concurrency", 1, 1000);
        private readonly NumericUpDown port = Number("port", 1, 65534);
        private readonly CheckBox useLatency = Option("useMaxLatency", "平均延迟上限（ms）");
        private readonly CheckBox useLoss = Option("useMaxLossPercent", "丢包率上限（%）");
        private readonly CheckBox useDownloads = Option("useDownloadCount", "下载测速 IP 数");
        private readonly CheckBox useConcurrency = Option("useConcurrency", "并发数");
        private readonly CheckBox usePort = Option("usePort", "测速端口");

        private static NumericUpDown Number(string name, decimal minimum, decimal maximum)
        {
            return new NumericUpDown { Name = name, Minimum = minimum, Maximum = maximum,
                Dock = DockStyle.Fill, TextAlign = HorizontalAlignment.Right, Margin = new Padding(0, 5, 0, 4) };
        }

        private static CheckBox Option(string name, string caption)
        {
            return new CheckBox { Name = name, Text = caption, AccessibleName = caption,
                Dock = DockStyle.Fill, Margin = Padding.Empty, AutoSize = false };
        }

        public AdvancedWindow(RunSettings settings)
        {
            Text = "高级设置"; Font = Theme.Font(9.5f, FontStyle.Regular); ForeColor = Theme.Ink; BackColor = Color.White;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false; ShowIcon = false;
            ClientSize = new Size(462, 390); loss.DecimalPlaces = 2;
            TableLayoutPanel layout = Theme.Layout(2, 10); layout.Padding = new Padding(21, 12, 21, 16);
            Theme.Width(layout, -1); Theme.Width(layout, 120);
            foreach (int height in new int[] { 31, 36, 36, 36, 14, 36, 36, 36, -1, 35 }) Theme.Height(layout, height);
            Label title = Theme.Label("测速参数", 13, true); layout.Controls.Add(title, 0, 0); layout.SetColumnSpan(title, 2);
            Label hint = Theme.Label("勾选后可填写数值，取消勾选后使用原版默认值。", 9, false);
            hint.ForeColor = Theme.Muted; layout.Controls.Add(hint, 0, 1); layout.SetColumnSpan(hint, 2);
            AddField(layout, 2, useLatency, latency); AddField(layout, 3, useLoss, loss);
            Panel line = new Panel { BackColor = Theme.Line, Dock = DockStyle.Top, Height = 1, Margin = new Padding(0, 6, 0, 0) };
            layout.Controls.Add(line, 0, 4); layout.SetColumnSpan(line, 2);
            AddField(layout, 5, useConcurrency, concurrency); AddField(layout, 6, usePort, port);
            AddField(layout, 7, useDownloads, downloads);
            useDownloads.Enabled = !settings.LatencyOnly;
            if (settings.LatencyOnly) useDownloads.Text = "下载测速 IP 数（仅测延迟时停用）";
            TableLayoutPanel actions = Theme.Layout(4, 1);
            Theme.Height(actions, -1); Theme.Width(actions, 88); Theme.Width(actions, -1); Theme.Width(actions, 74); Theme.Width(actions, 86);
            Button restore = Theme.Button("恢复默认", "resetSettings", false); restore.Click += delegate { Populate(new RunSettings()); };
            Button cancel = Theme.Button("取消", "cancelSettings", false); cancel.DialogResult = DialogResult.Cancel;
            Button save = Theme.Button("保存", "saveSettings", true); save.Margin = new Padding(7, 0, 0, 0); save.DialogResult = DialogResult.OK;
            actions.Controls.Add(restore, 0, 0); actions.Controls.Add(cancel, 2, 0); actions.Controls.Add(save, 3, 0);
            layout.Controls.Add(actions, 0, 9); layout.SetColumnSpan(actions, 2); Controls.Add(layout);
            AcceptButton = save; CancelButton = cancel; Populate(settings);
        }

        private static void AddField(TableLayoutPanel layout, int row, CheckBox option, NumericUpDown control)
        {
            layout.Controls.Add(option, 0, row);
            control.AccessibleName = option.Text; layout.Controls.Add(control, 1, row);
            EventHandler updateEnabled = delegate { control.Enabled = option.Enabled && option.Checked; };
            option.CheckedChanged += updateEnabled;
            option.EnabledChanged += updateEnabled;
        }

        private void Populate(RunSettings settings)
        {
            latency.Value = settings.MaxLatency; loss.Value = settings.MaxLossPercent; downloads.Value = settings.DownloadCount;
            concurrency.Value = settings.Concurrency; port.Value = settings.Port;
            useLatency.Checked = settings.UseMaxLatency; useLoss.Checked = settings.UseMaxLossPercent;
            useDownloads.Checked = settings.UseDownloadCount; useConcurrency.Checked = settings.UseConcurrency;
            usePort.Checked = settings.UsePort;
            latency.Enabled = useLatency.Checked; loss.Enabled = useLoss.Checked;
            downloads.Enabled = useDownloads.Enabled && useDownloads.Checked;
            concurrency.Enabled = useConcurrency.Checked; port.Enabled = usePort.Checked;
        }

        public void CopyTo(RunSettings settings)
        {
            settings.MaxLatency = (int)latency.Value; settings.MaxLossPercent = loss.Value;
            settings.DownloadCount = (int)downloads.Value; settings.Concurrency = (int)concurrency.Value; settings.Port = (int)port.Value;
            settings.UseMaxLatency = useLatency.Checked; settings.UseMaxLossPercent = useLoss.Checked;
            settings.UseDownloadCount = useDownloads.Checked; settings.UseConcurrency = useConcurrency.Checked;
            settings.UsePort = usePort.Checked;
        }
    }
}
