using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace CfstGui
{
    internal sealed class InformationWindow : Form
    {
        private readonly TextBox body = new TextBox {
            Name = "informationText", Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            BackColor = Color.White, ForeColor = Theme.Ink, Font = Theme.Font(9.5f, FontStyle.Regular)
        };
        private readonly Button action;
        private readonly string logPath;
        private Process running;

        public InformationWindow(string path)
        {
            logPath = path;
            Text = path == null ? "帮助与版本" : "本次测速日志";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(520, 320);
            ClientSize = new Size(750, 488);
            ShowIcon = ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            TableLayoutPanel layout = Theme.Layout(1, 2);
            layout.Padding = new Padding(14);
            Theme.Width(layout, -1);
            Theme.Height(layout, 49);
            Theme.Height(layout, -1);
            TableLayoutPanel bar = Theme.Layout(3, 1);
            Theme.Width(bar, -1);
            Theme.Width(bar, 110);
            Theme.Width(bar, 150);
            Theme.Height(bar, 34);
            bar.Controls.Add(Theme.Label(path == null ? "Windows 1.2.0  ·  内核基于 v2.3.5" : Path.GetFileName(path), 10, true), 0, 0);
            action = Theme.Button(path == null ? "检查上游内核更新" : "刷新日志", "infoAction", true);
            action.Click += delegate { if (logPath == null) ReadCore("-v"); else ReadLog(); };
            if (path == null)
            {
                Button help = Theme.Button("参数帮助", "coreHelp", false);
                help.Margin = new Padding(0, 0, 6, 0);
                help.Click += delegate { ReadCore("-h"); };
                bar.Controls.Add(help, 1, 0);
            }
            bar.Controls.Add(action, 2, 0);
            layout.Controls.Add(bar, 0, 0);
            layout.Controls.Add(body, 0, 1);
            Controls.Add(layout);
            Shown += delegate { if (logPath == null) ReadCore("-h"); else ReadLog(); };
        }

        private void ReadLog()
        {
            try
            {
                using (FileStream file = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    const int window = 256 * 1024;
                    bool truncated = file.Length > window;
                    if (truncated) file.Seek(-window, SeekOrigin.End);
                    using (StreamReader reader = new StreamReader(file, Encoding.UTF8))
                    {
                        if (truncated) reader.ReadLine();
                        body.Text = (truncated ? "显示末尾部分，完整日志位于 " + logPath + "\r\n" : "") + reader.ReadToEnd();
                    }
                    body.SelectionStart = body.TextLength;
                    body.ScrollToCaret();
                }
            }
            catch (Exception ex) { body.Text = ex.Message; }
        }

        private async void ReadCore(string argument)
        {
            if (running != null) return;
            action.Enabled = false;
            body.Text = argument == "-v" ? "正在检查原作者发布的内核版本…" : "正在读取参数帮助…";
            try
            {
                string executable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cfst.exe");
                running = Process.Start(new ProcessStartInfo(executable, argument) {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                    RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                });
                var output = running.StandardOutput.ReadToEndAsync();
                var errors = running.StandardError.ReadToEndAsync();
                string text = (await output) + (await errors);
                if (!IsDisposed) body.Text = text.Trim().Replace("\r\n", "\n").Replace("\n", "\r\n");
            }
            catch (Exception ex) { if (!IsDisposed) body.Text = ex.Message; }
            finally
            {
                if (running != null) running.Dispose();
                running = null;
                if (!IsDisposed) action.Enabled = true;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (running != null && !running.HasExited)
            {
                try { running.Kill(); } catch (InvalidOperationException) { }
            }
            base.OnFormClosed(e);
        }
    }
}
