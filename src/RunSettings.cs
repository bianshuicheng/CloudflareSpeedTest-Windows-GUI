using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Serialization;

namespace CfstGui
{
    public sealed class RunSettings
    {
        public const int DefaultMaxLatency = 9999;
        public const decimal DefaultMaxLossPercent = 100m;
        public const int DefaultDownloadCount = 10;
        public const int DefaultConcurrency = 200;
        public const int DefaultPort = 443;
        public const string DefaultUrl = "https://cf.xiu2.xyz/url";

        public string Source = "IPv4";
        public string CustomFile = "";
        public string InlineText = "";
        public bool LatencyOnly;
        public int MaxLatency = DefaultMaxLatency;
        public int MinLatency;
        public decimal MaxLossPercent = DefaultMaxLossPercent;
        public int PingTimes = 4;
        public int DownloadCount = DefaultDownloadCount;
        public int DownloadTime = 10;
        public decimal MinSpeed;
        public int Concurrency = DefaultConcurrency;
        public int Port = DefaultPort;
        public string Url = DefaultUrl;
        public bool Httping;
        public int HttpStatusCode = 200;
        public string Regions = "";
        public bool AllIp;
        public bool Debug;
        public int DisplayCount = 10;
        public string OutputPath = "";

        // Initializers also supply defaults for fields missing from older settings files.
        public bool UseMaxLatency = true;
        public bool UseMinLatency = true;
        public bool UseMaxLossPercent = true;
        public bool UsePingTimes = true;
        public bool UseDownloadCount = true;
        public bool UseDownloadTime = true;
        public bool UseMinSpeed = true;
        public bool UseConcurrency = true;
        public bool UsePort = true;
        public bool UseUrl = true;
        public bool UseHttpStatusCode;
        public bool UseRegions;
        public bool LimitDisplay = true;
        public bool AutoSave = true;
        public bool UseOutputPath;

        private const string FileName = "cfst-gui.settings.xml";
        private static readonly Regex Separators = new Regex(@"[,，、;；\s]+");

        public static RunSettings Load(string baseDir)
        {
            string path = Path.Combine(baseDir, FileName);
            if (File.Exists(path))
            {
                try
                {
                    XmlReaderSettings options = new XmlReaderSettings();
                    options.DtdProcessing = DtdProcessing.Prohibit;
                    options.MaxCharactersInDocument = 4194304;
                    using (XmlReader reader = XmlReader.Create(path, options))
                    {
                        RunSettings saved = (RunSettings)new XmlSerializer(typeof(RunSettings)).Deserialize(reader);
                        if (saved != null)
                        {
                            saved.ValidateStoredValues();
                            return saved;
                        }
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
            ValidateStoredValues();
            AtomicFile.Write(Path.Combine(baseDir, FileName), delegate(Stream stream) {
                new XmlSerializer(typeof(RunSettings)).Serialize(stream, this);
            });
        }

        // Only reject values which the controls cannot represent. A dormant URL can become
        // active after changing modes, so validate combinations at edit/run time instead.
        private void ValidateStoredValues()
        {
            if (Source != "IPv4" && Source != "IPv6" && Source != "Custom" && Source != "Inline")
                throw new ArgumentException("请选择有效的 IP 列表。");
            if (MaxLatency < 1 || MaxLatency > 9999 || MinLatency < 0 || MinLatency > 9999)
                throw new ArgumentException("平均延迟的范围为 0 到 9999 毫秒，上限至少为 1 毫秒。");
            if (MaxLossPercent < 0m || MaxLossPercent > 100m)
                throw new ArgumentException("丢包率上限必须介于 0% 和 100% 之间。");
            if (Concurrency < 1 || Concurrency > 1000)
                throw new ArgumentException("并发数必须介于 1 和 1000 之间。");
            if (PingTimes < 1 || DownloadCount < 1 || DownloadTime < 1)
                throw new ArgumentException("延迟测速次数、下载测速数量和时长均须至少为 1。");
            if (MinSpeed < 0 || MinSpeed > Int32.MaxValue)
                throw new ArgumentException("请填写有效的下载速度下限。");
            if (Port < 1 || Port > 65534)
                throw new ArgumentException("测速端口必须介于 1 和 65534 之间。");
            if (HttpStatusCode < 100 || HttpStatusCode > 599)
                throw new ArgumentException("HTTP 状态码必须介于 100 和 599 之间。");
            if (DisplayCount < 0)
                throw new ArgumentException("显示数量不能小于 0。");
        }

        internal void ValidateOptions()
        {
            ValidateStoredValues();
            if (UseMinLatency && UseMaxLatency && MinLatency > MaxLatency)
                throw new ArgumentException("平均延迟下限不能超过上限。");
            if (UseUrl && (Httping || !LatencyOnly))
            {
                Uri endpoint;
                string url = (Url ?? "").Trim();
                if (!Uri.TryCreate(url, UriKind.Absolute, out endpoint) || String.IsNullOrEmpty(endpoint.Host)
                    || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
                    || url.IndexOfAny(new[] { '"', '\\', '\r', '\n', '\0' }) >= 0)
                    throw new ArgumentException("请填写完整的 http:// 或 https:// 测速地址。");
            }
            if (Httping && UseRegions) NormalizeRegions(Regions);
            if (AutoSave && UseOutputPath && (String.IsNullOrWhiteSpace(OutputPath)
                || !String.Equals(Path.GetExtension(OutputPath.Trim()), ".csv", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("请指定一个以 .csv 结尾的结果文件名。");
        }

        internal static string NormalizeRegions(string text)
        {
            List<string> codes = new List<string>();
            foreach (string code in Separators.Split((text ?? "").ToUpperInvariant()))
            {
                if (code.Length == 0) continue;
                if (!Regex.IsMatch(code, "^[A-Z]{2,3}$"))
                    throw new ArgumentException("地区码应为 2 或 3 个英文字母，可用逗号分隔多个地区，例如 HKG,NRT。");
                if (!codes.Contains(code)) codes.Add(code);
            }
            if (codes.Count == 0)
                throw new ArgumentException("请选择或输入地区码。若需测试全部地区，请取消“按地区筛选”。");
            return String.Join(",", codes);
        }

        internal string InlineAddresses()
        {
            List<string> addresses = new List<string>();
            foreach (string item in Separators.Split(InlineText ?? ""))
            {
                if (item.Length == 0) continue;
                string[] parts = item.Split('/');
                IPAddress address;
                int prefix;
                if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out address)
                    || parts[0].IndexOfAny(new[] { '%', '[', ']' }) >= 0
                    || (address.AddressFamily == AddressFamily.InterNetwork && address.ToString() != parts[0])
                    || (parts.Length == 2 && (!Int32.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out prefix)
                        || prefix > (address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128))))
                    throw new ArgumentException("无效的 IP 地址或 CIDR 网段：" + item);
                addresses.Add(item);
            }
            if (addresses.Count == 0)
                throw new ArgumentException("请输入至少一个 IP 地址或 CIDR 网段。");
            return String.Join(",", addresses);
        }

        internal string InputFile(string baseDir)
        {
            if (Source == "Inline") return null;
            if (Source != "Custom")
                return Path.Combine(baseDir, Source == "IPv6" ? "ipv6.txt" : "ip.txt");
            if (String.IsNullOrWhiteSpace(CustomFile))
                throw new ArgumentException("请先选择自定义 IP 列表文件。");
            return Path.GetFullPath(Path.Combine(baseDir, CustomFile));
        }

        internal string CustomOutputFile(string baseDir)
        {
            if (!AutoSave || !UseOutputPath) return null;
            return Path.GetFullPath(Path.Combine(baseDir, OutputPath.Trim()));
        }

        public void Validate(string baseDir)
        {
            ValidateOptions();
            CustomOutputFile(baseDir);
            if (!File.Exists(Path.Combine(baseDir, "cfst.exe")))
                throw new FileNotFoundException("找不到 cfst.exe，请将整个压缩包解压到同一文件夹。");
            if (Source == "Inline") InlineAddresses();
            else
            {
                string input = InputFile(baseDir);
                if (!File.Exists(input))
                    throw new FileNotFoundException("找不到 IP 列表文件：" + input);
            }
        }

        internal RunSettings Snapshot() { return (RunSettings)MemberwiseClone(); }

        internal string Arguments(string input, string output)
        {
            // The GUI uses a private result file and controls the display limit and final CSV location.
            StringBuilder args = new StringBuilder("-gui -p 0");
            if (Source == "Inline" && String.IsNullOrEmpty(input))
                args.Append(" -ip ").Append(InlineAddresses());
            else
                args.Append(" -f \"").Append(input).Append("\"");
            args.Append(" -o \"").Append(output).Append("\"");
            if (UseMaxLatency) args.Append(" -tl ").Append(MaxLatency);
            if (UseMinLatency) args.Append(" -tll ").Append(MinLatency);
            if (UseMaxLossPercent) args.Append(" -tlr ").Append((MaxLossPercent / 100m).ToString(CultureInfo.InvariantCulture));
            if (UsePingTimes) args.Append(" -t ").Append(PingTimes);
            if (UseConcurrency) args.Append(" -n ").Append(Concurrency);
            if (UsePort) args.Append(" -tp ").Append(Port);
            if (UseUrl && (Httping || !LatencyOnly)) args.Append(" -url \"").Append(Url.Trim()).Append("\"");
            if (Httping)
            {
                args.Append(" -httping");
                if (UseHttpStatusCode) args.Append(" -httping-code ").Append(HttpStatusCode);
                if (UseRegions) args.Append(" -cfcolo ").Append(NormalizeRegions(Regions));
            }
            if (LatencyOnly) args.Append(" -dd");
            else
            {
                if (UseDownloadCount) args.Append(" -dn ").Append(DownloadCount);
                if (UseDownloadTime) args.Append(" -dt ").Append(DownloadTime);
                if (UseMinSpeed) args.Append(" -sl ").Append(MinSpeed.ToString(CultureInfo.InvariantCulture));
            }
            if (AllIp && Source != "IPv6") args.Append(" -allip");
            if (Debug) args.Append(" -debug");
            if (args.Length > 32000)
                throw new ArgumentException("参数过长，请缩短测速地址或将 IP 列表保存为文件后导入。");
            return args.ToString();
        }
    }
}
