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
using System.Xml;
using System.Xml.Serialization;
using Microsoft.VisualBasic.FileIO;

namespace CfstGui
{
    public sealed class RunSettings
    {
        public const int DefaultMaxLatency = 9999;
        public const decimal DefaultMaxLossPercent = 100m;
        public const int DefaultDownloadCount = 10;
        public const int DefaultConcurrency = 200;
        public const int DefaultPort = 443;

        public string Source = "IPv4";
        public string CustomFile = "";
        public bool LatencyOnly = false;
        public int MaxLatency = DefaultMaxLatency;
        public decimal MaxLossPercent = DefaultMaxLossPercent;
        public int DownloadCount = DefaultDownloadCount;
        public int Concurrency = DefaultConcurrency;
        public int Port = DefaultPort;
        // Initializers also preserve enabled settings when loading older XML without these fields.
        public bool UseMaxLatency = true;
        public bool UseMaxLossPercent = true;
        public bool UseDownloadCount = true;
        public bool UseConcurrency = true;
        public bool UsePort = true;

        private const string FileName = "cfst-gui.settings.xml";

        public static RunSettings Load(string baseDir)
        {
            string path = Path.Combine(baseDir, FileName);
            if (File.Exists(path))
            {
                try
                {
                    XmlReaderSettings options = new XmlReaderSettings();
                    options.DtdProcessing = DtdProcessing.Prohibit;
                    options.MaxCharactersInDocument = 65536;
                    using (XmlReader reader = XmlReader.Create(path, options))
                    {
                        RunSettings saved = (RunSettings)new XmlSerializer(typeof(RunSettings)).Deserialize(reader);
                        saved.ValidateOptions();
                        return saved;
                    }
                }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
                catch (IOException) { }
                catch (XmlException) { }
                catch (UnauthorizedAccessException) { }
            }
            return new RunSettings();
        }

        public void Save(string baseDir)
        {
            ValidateOptions();
            AtomicFile.Write(Path.Combine(baseDir, FileName), delegate(Stream stream) {
                new XmlSerializer(typeof(RunSettings)).Serialize(stream, this);
            });
        }

        private void ValidateOptions()
        {
            if (Source != "IPv4" && Source != "IPv6" && Source != "Custom")
                throw new ArgumentException("请选择有效的 IP 列表。");
            if (MaxLatency < 1 || MaxLatency > 9999)
                throw new ArgumentException("延迟上限必须介于 1 和 9999 毫秒之间。");
            if (MaxLossPercent < 0m || MaxLossPercent > 100m)
                throw new ArgumentException("丢包率上限必须介于 0% 和 100% 之间。");
            if (Concurrency < 1 || Concurrency > 1000)
                throw new ArgumentException("并发数必须介于 1 和 1000 之间。");
            if (DownloadCount < 1)
                throw new ArgumentException("下载测速数量至少为 1。");
            if (Port < 1 || Port > 65534)
                throw new ArgumentException("测速端口必须介于 1 和 65534 之间。");
        }

        internal string InputFile(string baseDir)
        {
            if (Source != "Custom")
                return Path.Combine(baseDir, Source == "IPv6" ? "ipv6.txt" : "ip.txt");
            if (String.IsNullOrWhiteSpace(CustomFile))
                throw new ArgumentException("请先选择自定义 IP 列表文件。");
            return Path.GetFullPath(Path.Combine(baseDir, CustomFile));
        }

        public void Validate(string baseDir)
        {
            ValidateOptions();
            if (!File.Exists(Path.Combine(baseDir, "cfst.exe")))
                throw new FileNotFoundException("找不到 cfst.exe，请将整个压缩包解压到同一文件夹。");
            string input = InputFile(baseDir);
            if (!File.Exists(input))
                throw new FileNotFoundException("找不到 IP 列表文件：" + input);
        }

        internal RunSettings Snapshot() { return (RunSettings)MemberwiseClone(); }

        internal string Arguments(string input, string output)
        {
            // Fully qualified Windows file names cannot contain quotes or end in a directory separator.
            StringBuilder arguments = new StringBuilder();
            arguments.AppendFormat(CultureInfo.InvariantCulture, "-f \"{0}\" -o \"{1}\" -p 0", input, output);
            if (UseMaxLatency) arguments.AppendFormat(CultureInfo.InvariantCulture, " -tl {0}", MaxLatency);
            if (UseMaxLossPercent) arguments.AppendFormat(CultureInfo.InvariantCulture, " -tlr {0}", MaxLossPercent / 100m);
            if (UseDownloadCount && !LatencyOnly) arguments.AppendFormat(CultureInfo.InvariantCulture, " -dn {0}", DownloadCount);
            if (UseConcurrency) arguments.AppendFormat(CultureInfo.InvariantCulture, " -n {0}", Concurrency);
            if (UsePort) arguments.AppendFormat(CultureInfo.InvariantCulture, " -tp {0}", Port);
            if (LatencyOnly) arguments.Append(" -dd");
            return arguments.ToString();
        }
    }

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
    }

    public static class ResultCsv
    {
        internal const string EngineHeader = "IP 地址,已发送,已接收,丢包率,平均延迟,下载速度(MB/s),地区码";
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static List<ResultRow> Read(string path, bool latencyOnly, Func<bool> isCancelled)
        {
            List<ResultRow> rows = new List<ResultRow>();
            using (TextFieldParser parser = new TextFieldParser(path, new UTF8Encoding(false, true), true))
            {
                parser.SetDelimiters(",");
                parser.HasFieldsEnclosedInQuotes = true;
                string[] header = parser.ReadFields();
                if (header == null || String.Join(",", header) != EngineHeader)
                    throw new InvalidDataException("测速结果的表头与随包测速程序的格式不符。");
                while (!parser.EndOfData)
                {
                    if (rows.Count % 256 == 0 && isCancelled()) break;
                    long line = parser.LineNumber;
                    string[] fields = parser.ReadFields();
                    IPAddress ip;
                    int sent, received;
                    decimal loss, latency, speed;
                    if (fields == null || fields.Length != 7 || !IPAddress.TryParse(fields[0], out ip)
                        || !Int32.TryParse(fields[1], NumberStyles.None, Invariant, out sent)
                        || !Int32.TryParse(fields[2], NumberStyles.None, Invariant, out received)
                        || !Decimal.TryParse(fields[3], NumberStyles.AllowDecimalPoint, Invariant, out loss)
                        || !Decimal.TryParse(fields[4], NumberStyles.AllowDecimalPoint, Invariant, out latency)
                        || !Decimal.TryParse(fields[5], NumberStyles.AllowDecimalPoint, Invariant, out speed)
                        || loss > 1m || received > sent)
                        throw new InvalidDataException("测速结果第 " + line + " 行数据不完整或格式错误。");
                    rows.Add(new ResultRow {
                        IP = fields[0], Sent = sent, Received = received, LossPercent = loss * 100m,
                        Latency = latency, Speed = latencyOnly ? (decimal?)null : speed, Region = fields[6]
                    });
                }
            }
            return rows;
        }

        public static void Export(string path, IEnumerable<ResultRow> rows)
        {
            AtomicFile.Write(path, delegate(Stream stream) {
                using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(true)))
                {
                    writer.WriteLine("IP 地址,已发送,已接收,丢包率,平均延迟(ms),下载速度(MB/s),地区码");
                    foreach (ResultRow row in rows)
                    {
                        writer.WriteLine(String.Join(",", new string[] {
                            CsvText(row.IP), row.Sent.ToString(Invariant), row.Received.ToString(Invariant),
                            row.LossPercent.ToString("0.##", Invariant) + "%", row.Latency.ToString("0.00", Invariant),
                            row.Speed.HasValue ? row.Speed.Value.ToString("0.00", Invariant) : "未测试", CsvText(row.Region)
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
        public int Current;
        public int Total;
    }

    public sealed class RunOutcome
    {
        public bool Cancelled;
        public string Error;
        public string CsvPath;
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
        private int phase;
        private int lastCount = -1;
        internal string Diagnostic;

        internal EngineOutput(Action<RunProgress> notify) { this.notify = notify; }

        internal void ReadStderr(StreamReader reader)
        {
            // When redirected on Windows pb v3 writes snapshots consecutively, with no CR or LF.
            // Keep the last incomplete frame across reads, including partial UTF-8 and counters.
            char[] buffer = new char[2048];
            char[] newlines = new char[] { '\r', '\n' };
            string pending = "";
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                pending += new string(buffer, 0, read);
                while (pending.Length > 0)
                {
                    int boundary = pending.IndexOfAny(newlines);
                    Match first = Counter.Match(pending);
                    if (first.Success)
                    {
                        Match next = first.NextMatch();
                        if (next.Success && (boundary < 0 || next.Index < boundary)) boundary = next.Index;
                    }
                    if (boundary < 0)
                    {
                        if (pending.Length <= 65536) break;
                        boundary = pending.Length; // bound memory even on unexpected diagnostic output
                    }
                    Accept(pending.Substring(0, boundary));
                    pending = pending.Substring(boundary).TrimStart('\r', '\n');
                }
            }
            Accept(pending);
        }

        internal void Accept(string raw)
        {
            if (String.IsNullOrWhiteSpace(raw)) return;
            string text = Escape.Replace(raw, "").Trim();
            Match counter = Counter.Match(text);
            int nextPhase, current = 0, total = 0;
            string detail;
            if (counter.Success)
            {
                if (!Int32.TryParse(counter.Groups[1].Value, out current) ||
                    !Int32.TryParse(counter.Groups[2].Value, out total)) return;
                nextPhase = text.Contains("可用") ? 1 : 2;
                detail = (nextPhase == 1 ? "已测地址 " : "已测下载 ") + current + " / " + total;
                Match available = Available.Match(text);
                if (available.Success) detail += "　可用 " + available.Groups[1].Value;
            }
            else if (text.Contains("开始延迟测速")) { nextPhase = 1; detail = "正在连接候选地址"; }
            else if (text.Contains("开始下载测速")) { nextPhase = 2; detail = "正在测量候选地址的下载速度"; }
            else
            {
                if (!text.StartsWith("#") && !text.Contains("跳过下载测速"))
                {
                    lock (this) Diagnostic = text.Length > 600 ? text.Substring(0, 600) : text;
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
                busy = true;
                ThreadPool.QueueUserWorkItem(delegate { Run(options); });
            }
        }

        public void Stop()
        {
            lock (gate)
            {
                if (!busy) return;
                cancelled = true;
                Terminate(running);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                Stop();
                // Let the worker release the process and its temporary files before the UI exits.
                // Release the lock while waiting, and avoid blocking shutdown on stalled file I/O.
                Stopwatch wait = Stopwatch.StartNew();
                while (busy)
                {
                    int remaining = 3000 - (int)wait.ElapsedMilliseconds;
                    if (remaining <= 0 || !Monitor.Wait(gate, remaining)) break;
                }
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

        private void Run(RunSettings options)
        {
            RunOutcome outcome = new RunOutcome();
            string inputCopy = null, pending = null, final = null;
            Process child = null;
            bool started = false;
            try
            {
                string dir = Path.Combine(baseDir, "results");
                Directory.CreateDirectory(dir);
                string id = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 12);
                final = Path.Combine(dir, id + ".csv");
                pending = final + ".partial";
                string input = options.InputFile(baseDir);
                if (options.Source == "Custom")
                {
                    inputCopy = Path.Combine(dir, id + ".input.tmp");
                    CopyInput(input, inputCopy);
                    input = inputCopy;
                }
                EngineOutput output = new EngineOutput(delegate(RunProgress progress) {
                    Action<RunProgress> handler = Progress;
                    if (handler != null && !IsCancelled()) handler(progress);
                });
                child = new Process();
                child.StartInfo = new ProcessStartInfo {
                    FileName = Path.Combine(baseDir, "cfst.exe"), Arguments = options.Arguments(input, pending),
                    WorkingDirectory = baseDir, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                child.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { output.Accept(e.Data); };
                lock (gate)
                {
                    if (cancelled) return;
                    child.Start();
                    started = true;
                    running = child;
                }
                child.StandardInput.Close();
                child.BeginOutputReadLine();
                output.ReadStderr(child.StandardError);
                child.WaitForExit();
                if (IsCancelled()) return;
                if (child.ExitCode != 0)
                {
                    string diagnostic = output.Diagnostic;
                    if (diagnostic != null && diagnostic.Contains("ParseCIDR"))
                        diagnostic = "IP 列表含有无效的地址或 CIDR 网段。\r\n" + diagnostic;
                    throw new InvalidOperationException("测速程序退出，代码 " + child.ExitCode +
                        (String.IsNullOrEmpty(diagnostic) ? "。" : "。\r\n" + diagnostic));
                }
                if (File.Exists(pending))
                    outcome.Rows = ResultCsv.Read(pending, options.LatencyOnly, IsCancelled);
                else // The upstream executable produces no CSV when zero addresses qualify.
                    File.WriteAllText(pending, ResultCsv.EngineHeader + "\r\n", new UTF8Encoding(false));
            }
            catch (Exception ex) { outcome.Error = ex.Message; }
            finally
            {
                Action<RunOutcome> handler;
                lock (gate)
                {
                    if (started) Terminate(child);
                    running = null;
                    if (child != null) child.Dispose();
                    if (cancelled) outcome = new RunOutcome { Cancelled = true };
                    if (!cancelled && outcome.Error == null)
                    {
                        try { File.Move(pending, final); outcome.CsvPath = final; }
                        catch (Exception ex) { outcome = new RunOutcome { Error = "未能保存本次测速结果：" + ex.Message }; }
                    }
                    AtomicFile.TryDelete(inputCopy);
                    AtomicFile.TryDelete(pending);
                    busy = false;
                    Monitor.PulseAll(gate);
                    handler = disposed ? null : Finished;
                }
                if (handler != null) handler(outcome);
            }
        }
    }
}
