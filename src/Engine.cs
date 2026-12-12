using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualBasic.FileIO;

namespace CfstGui
{
    internal static class AtomicFile
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string destination, uint flags);

        internal static void Write(string path, Action<Stream> writeContents)
        {
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    writeContents(stream);
                if (!MoveFileEx(temp, path, 1U | 8U)) // MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH
                    throw new IOException("无法保存文件：" + path, new Win32Exception(Marshal.GetLastWin32Error()));
            }
            finally { TryDelete(temp); }
        }

        internal static void TryDelete(string path)
        {
            try { if (path != null) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public sealed class ResultRow
    {
        public string IP { get; set; }
        public int Sent { get; set; }
        public int Received { get; set; }
        public decimal LossPercent { get; set; }
        public decimal Latency { get; set; }
        public decimal? Speed { get; set; }
        public string Region { get; set; }
        public string DownloadStatus { get; set; }
    }

    public static class ResultCsv
    {
        internal const string EngineHeader = "IP 地址,已发送,已接收,丢包率,平均延迟,下载速度(MB/s),地区码,下载状态";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static List<ResultRow> Read(string path, bool checkpoint)
        {
            List<ResultRow> rows = new List<ResultRow>();
            Dictionary<int, int> positions = checkpoint ? new Dictionary<int, int>() : null;
            using (TextFieldParser parser = new TextFieldParser(path, new UTF8Encoding(false, !checkpoint), true))
            {
                parser.SetDelimiters(",");
                parser.HasFieldsEnclosedInQuotes = true;
                string[] header = parser.ReadFields();
                string expected = checkpoint ? EngineHeader + ",序号" : EngineHeader;
                if (header == null || String.Join(",", header) != expected)
                    throw new InvalidDataException("测速结果的表头与随包测速程序的格式不符。");
                while (!parser.EndOfData)
                {
                    long line = parser.LineNumber;
                    string[] fields;
                    try { fields = parser.ReadFields(); }
                    catch (MalformedLineException)
                    {
                        if (checkpoint && parser.EndOfData) break;
                        throw;
                    }
                    IPAddress ip;
                    int sent, received, sequence = 0;
                    decimal loss, latency, speed;
                    if (fields == null || fields.Length != header.Length || !IPAddress.TryParse(fields[0], out ip)
                        || !Int32.TryParse(fields[1], NumberStyles.None, Invariant, out sent)
                        || !Int32.TryParse(fields[2], NumberStyles.None, Invariant, out received)
                        || !Decimal.TryParse(fields[3], NumberStyles.AllowDecimalPoint, Invariant, out loss)
                        || !Decimal.TryParse(fields[4], NumberStyles.AllowDecimalPoint, Invariant, out latency)
                        || !Decimal.TryParse(fields[5], NumberStyles.AllowDecimalPoint, Invariant, out speed)
                        || loss > 1m || received > sent
                        || (checkpoint && !Int32.TryParse(fields[8], NumberStyles.None, Invariant, out sequence)))
                    {
                        if (checkpoint && parser.EndOfData) break;
                        throw new InvalidDataException("测速结果第 " + line + " 行数据不完整或格式错误。");
                    }
                    ResultRow row = new ResultRow {
                        IP = fields[0], Sent = sent, Received = received, LossPercent = loss * 100m,
                        Latency = latency, Speed = fields[7] == "已完成" ? speed : (decimal?)null,
                        Region = fields[6], DownloadStatus = fields[7]
                    };
                    int previous;
                    if (checkpoint && positions.TryGetValue(sequence, out previous))
                        rows[previous] = row;
                    else
                    {
                        if (checkpoint) positions.Add(sequence, rows.Count);
                        rows.Add(row);
                    }
                }
            }
            return rows;
        }

        public static void Export(string path, IEnumerable<ResultRow> rows)
        {
            Write(path, rows, false);
        }

        internal static void Write(string path, IEnumerable<ResultRow> rows, bool raw)
        {
            AtomicFile.Write(path, delegate(Stream stream) {
                using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(true)))
                {
                    writer.WriteLine(raw ? EngineHeader : "IP 地址,已发送,已接收,丢包率,平均延迟(ms),下载速度(MB/s),地区码,下载状态");
                    foreach (ResultRow row in rows)
                    {
                        string loss = raw ? (row.LossPercent / 100m).ToString("0.00", Invariant)
                            : row.LossPercent.ToString("0.##", Invariant) + "%";
                        string speed = row.Speed.HasValue ? row.Speed.Value.ToString("0.00", Invariant) : (raw ? "0.00" : "");
                        writer.WriteLine(String.Join(",", new string[] {
                            CsvText(row.IP), row.Sent.ToString(Invariant), row.Received.ToString(Invariant),
                            loss, row.Latency.ToString("0.00", Invariant), speed, CsvText(row.Region), CsvText(row.DownloadStatus)
                        }));
                    }
                }
            });
        }

        private static string CsvText(string value)
        {
            value = value ?? "";
            // A region reported by a remote endpoint is data, including when it begins like a formula.
            if (value.Length != 0 && "=+-@\t\r\n".IndexOf(value[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    public sealed class RunProgress
    {
        public string Stage;
        public string Detail;
        public long Current;
        public long Total;
    }

    public sealed class RunOutcome
    {
        public bool Cancelled;
        public string Error;
        public string CsvPath;
        public string Notice;
        public List<ResultRow> Rows = new List<ResultRow>();
    }

    // stdout contains the stage announcements; cfst's progress bar writes to stderr.
    // Classify counters by their own suffix as the two redirected pipes can arrive out of order.
    internal sealed class EngineOutput
    {
        private static readonly Regex Escape = new Regex(@"\x1B\[[0-?]*[ -/]*[@-~]", RegexOptions.Compiled);
        private static readonly Regex Counter = new Regex(@"(?<!\d)(\d+)\s*/\s*(\d+)\s*\[", RegexOptions.Compiled);
        private static readonly Regex Available = new Regex(@"可用\s*[:：]\s*(\d+)", RegexOptions.Compiled);
        private readonly Action<RunProgress> notify;
        private readonly Action<string> log;
        private int phase;
        private long lastCount = -1;
        internal string Diagnostic;

        internal EngineOutput(Action<RunProgress> notify, Action<string> log)
        {
            this.notify = notify;
            this.log = log;
        }

        internal void Accept(string raw)
        {
            if (String.IsNullOrWhiteSpace(raw)) return;
            string text = Escape.Replace(raw, "").Trim();
            if (text.StartsWith("[调试]") || text.StartsWith("[提示]") || text.StartsWith("[信息]"))
            {
                log(text);
                return;
            }
            Match counter = Counter.Match(text);
            int nextPhase;
            long current = 0, total = 0;
            string detail;
            if (counter.Success)
            {
                if (!Int64.TryParse(counter.Groups[1].Value, out current) ||
                    !Int64.TryParse(counter.Groups[2].Value, out total)) return;
                nextPhase = text.Contains("可用") ? 1 : 2;
                detail = (nextPhase == 1 ? "已测地址 " : "已测下载 ") + current + " / " + total;
                Match available = Available.Match(text);
                if (available.Success) detail += "　可用 " + available.Groups[1].Value;
                int qualified = text.IndexOf("达标", StringComparison.Ordinal);
                if (qualified >= 0) detail += "　" + text.Substring(qualified);
            }
            else if (text.Contains("开始延迟测速")) { nextPhase = 1; detail = "正在连接候选地址"; }
            else if (text.Contains("开始下载测速")) { nextPhase = 2; detail = "正在测量候选地址的下载速度"; }
            else
            {
                if (!text.StartsWith("#") && !text.StartsWith("[GUI]"))
                {
                    lock (this) Diagnostic = text.Length > 600 ? text.Substring(0, 600) : text;
                    log(text);
                }
                return;
            }
            lock (this)
            {
                if (nextPhase < phase || (nextPhase == phase && (!counter.Success || current <= lastCount))) return;
                if (phase != nextPhase) lastCount = -1;
                phase = nextPhase;
                if (counter.Success) lastCount = current;
                notify(new RunProgress { Stage = phase == 1 ? "正在测延迟" : "正在测下载速度",
                    Detail = detail, Current = current, Total = total });
            }
        }
    }

    public sealed class TestRunner : IDisposable
    {
        private readonly string baseDir;
        private readonly object gate = new object();
        private bool busy, cancelled, disposed;
        private Process running;
        private Timer stopTimer;
        public string LogPath { get; private set; }
        public event Action<RunProgress> Progress;
        public event Action<RunOutcome> Finished;

        public TestRunner(string baseDir) { this.baseDir = Path.GetFullPath(baseDir); }

        public void Start(RunSettings settings)
        {
            RunSettings options = settings.Snapshot();
            options.Validate(baseDir);
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("TestRunner");
                if (busy) throw new InvalidOperationException("当前测速仍在运行。");
                cancelled = false;
                LogPath = null;
                busy = true;
                ThreadPool.QueueUserWorkItem(delegate { Run(options); });
            }
        }

        public void Stop()
        {
            lock (gate)
            {
                if (!busy || cancelled) return;
                cancelled = true;
                if (running == null) return;
                try
                {
                    running.StandardInput.WriteLine("stop");
                    running.StandardInput.Flush();
                }
                catch (IOException) { } // Exited after finishing its last measurement.
                catch (InvalidOperationException) { }
                Process current = running;
                stopTimer = new Timer(delegate {
                    lock (gate)
                    {
                        if (running == current) Terminate(current);
                    }
                }, null, 8000, Timeout.Infinite);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                Stop();
                while (busy) Monitor.Wait(gate);
            }
        }

        private static void Terminate(Process process)
        {
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { } // already exited
            catch (Win32Exception) { if (!process.HasExited) throw; }
        }

        private bool IsCancelled() { lock (gate) return cancelled; }

        private void CopyInput(string source, string temp)
        {
            bool nonempty = false;
            using (StreamReader reader = new StreamReader(source, new UTF8Encoding(false, true), true))
            using (StreamWriter writer = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (IsCancelled()) return;
                    string address = line.Trim();
                    if (address.Length == 0) continue;
                    nonempty = true;
                    writer.WriteLine(address);
                }
            }
            if (!nonempty) throw new InvalidDataException("IP 列表为空，请添加 IP 地址或 CIDR 网段，每行一条。");
        }

        private static string SaveResults(string pending, string destination)
        {
            string folder = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(folder);
            string name = Path.GetFileNameWithoutExtension(destination);
            // Rename in the target directory so simultaneous runs never replace one another.
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(pending, temp);
                for (int suffix = 0; ; suffix++)
                {
                    string target = suffix == 0 ? destination : Path.Combine(folder, name + "-" + suffix + ".csv");
                    try { File.Move(temp, target); return target; }
                    catch (IOException) { if (!File.Exists(target)) throw; }
                }
            }
            finally { AtomicFile.TryDelete(temp); }
        }

        private void FinishResults(RunSettings options, RunOutcome outcome, string pending, string target)
        {
            string checkpoint = pending + ".checkpoint";
            if (File.Exists(pending))
                outcome.Rows = ResultCsv.Read(pending, false);
            else if (File.Exists(checkpoint))
            {
                outcome.Rows = ResultCsv.Read(checkpoint, true);
                if (outcome.Rows.Count == 0) return;
                ResultCsv.Write(pending, outcome.Rows, true);
                outcome.Cancelled = true;
                outcome.Notice = "已从中断记录恢复本次结果。";
            }
            else if (outcome.Cancelled) return;
            else throw new InvalidDataException("测速内核没有生成结果文件，请使用随包的 cfst.exe。");

            // A user can still interrupt while a large completed CSV is being read.
            outcome.Cancelled |= IsCancelled();
            if (outcome.Cancelled && outcome.Rows.Count == 0) return;
            if (!options.AutoSave && !outcome.Cancelled) return;
            string suffix = outcome.Cancelled ? "-中断.csv" : ".csv";
            string fallback = pending.Substring(0, pending.Length - ".partial".Length) + suffix;
            if (target != null)
            {
                if (outcome.Cancelled) target = Path.ChangeExtension(target, null) + suffix;
                try { outcome.CsvPath = SaveResults(pending, target); return; }
                catch (Exception ex)
                {
                    outcome.Notice = "指定位置无法写入，结果已另存至 results 文件夹。" + ex.Message;
                }
            }
            File.Move(pending, fallback);
            outcome.CsvPath = fallback;
        }

        private void Run(RunSettings options)
        {
            RunOutcome outcome = new RunOutcome();
            string inputCopy = null, pending = null;
            Process child = null;
            StreamWriter debug = null;
            bool started = false;
            bool keepRecovery = false;
            try
            {
                string dir = Path.Combine(baseDir, "results");
                Directory.CreateDirectory(dir);
                string id = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 12);
                pending = Path.Combine(dir, id + ".partial");
                string input = options.InputFile(baseDir);
                if (options.Source == "Custom")
                {
                    inputCopy = Path.Combine(dir, id + ".input.tmp");
                    CopyInput(input, inputCopy);
                    input = inputCopy;
                }
                else if (options.Source == "Inline" && options.InlineText.Length > 20000)
                {
                    inputCopy = Path.Combine(dir, id + ".input.tmp");
                    File.WriteAllText(inputCopy, options.InlineAddresses().Replace(',', '\n'), new UTF8Encoding(false));
                    input = inputCopy;
                }
                if (options.Debug)
                {
                    LogPath = Path.Combine(dir, id + ".log");
                    debug = new StreamWriter(LogPath, false, new UTF8Encoding(true));
                    debug.AutoFlush = true;
                    debug.WriteLine("本次测速调试日志  " + DateTime.Now);
                }
                EngineOutput output = new EngineOutput(delegate(RunProgress progress) {
                    Action<RunProgress> handler = Progress;
                    if (handler != null && !IsCancelled()) handler(progress);
                }, delegate(string message) {
                    if (debug == null) return;
                    lock (debug)
                    {
                        try { debug.WriteLine(message); }
                        catch (IOException) { outcome.Notice = "调试日志写入失败，请检查磁盘空间。"; }
                    }
                });
                child = new Process();
                child.StartInfo = new ProcessStartInfo {
                    FileName = Path.Combine(baseDir, "cfst.exe"), Arguments = options.Arguments(input, pending),
                    WorkingDirectory = baseDir, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                child.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { output.Accept(e.Data); };
                child.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { output.Accept(e.Data); };
                lock (gate)
                {
                    if (cancelled) return;
                    child.Start();
                    started = true;
                    running = child;
                }
                child.BeginOutputReadLine();
                child.BeginErrorReadLine();
                child.WaitForExit();
                lock (gate)
                {
                    running = null;
                    outcome.Cancelled = cancelled;
                }
                if (child.ExitCode != 0 && !outcome.Cancelled)
                {
                    string diagnostic = output.Diagnostic;
                    if (diagnostic != null && diagnostic.Contains("ParseCIDR"))
                        diagnostic = "IP 列表含有无效的地址或 CIDR 网段。\r\n" + diagnostic;
                    outcome.Error = "测速程序退出，代码 " + child.ExitCode +
                        (String.IsNullOrEmpty(diagnostic) ? "。" : "。\r\n" + diagnostic);
                    if (!File.Exists(pending + ".checkpoint")) return;
                }
                keepRecovery = true;
                FinishResults(options, outcome, pending, options.CustomOutputFile(baseDir));
                keepRecovery = false;
                if (outcome.Rows.Count > 0 && outcome.Error != null)
                {
                    outcome.Notice = "内核提前退出，已保存可恢复的结果。" + outcome.Error;
                    outcome.Error = null;
                }
            }
            catch (Exception ex)
            {
                outcome.Error = ex.Message;
                if (keepRecovery) outcome.Error += " 可用的原始记录保留在 results 文件夹。";
            }
            finally
            {
                Action<RunOutcome> handler;
                lock (gate)
                {
                    if (stopTimer != null) { stopTimer.Dispose(); stopTimer = null; }
                    if (started) Terminate(child);
                    running = null;
                    if (child != null) child.Dispose();
                    if (debug != null)
                    {
                        try { debug.Dispose(); } catch (IOException) { outcome.Notice = "调试日志写入失败。"; }
                    }
                    if (!started && cancelled) outcome.Cancelled = true;
                    AtomicFile.TryDelete(inputCopy);
                    if (pending != null)
                    {
                        AtomicFile.TryDelete(pending + ".writing");
                        if (!keepRecovery)
                        {
                            AtomicFile.TryDelete(pending);
                            AtomicFile.TryDelete(pending + ".checkpoint");
                        }
                    }
                    busy = false;
                    Monitor.PulseAll(gate);
                    handler = disposed ? null : Finished;
                }
                if (handler != null) handler(outcome);
            }
        }
    }
}
