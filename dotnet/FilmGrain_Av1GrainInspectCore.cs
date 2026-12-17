using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace FilmGrainStudioPreview
{
    internal sealed class Av1GrainInspectResult
    {
        public string PathValue;
        public int Serial;
        public MediaProbeIdentity Identity;
        public string State;
        public int ExitCode = -1;
        public string StandardError;
        public string FailureMessage;
    }

    internal sealed class Av1GrainInspectCore : IDisposable
    {
        internal const string None = "av1grain.none";
        internal const string Luma = "av1grain.sample_luma";
        internal const string LumaChroma = "av1grain.luma_chroma";
        internal const string Present = "av1grain.sample_present";
        internal const string NotFound = "av1grain.sample_not_found";
        internal const string TimedOut = "av1grain.sample_timeout";
        private const int SamplePackets = 96;
        private const int TimeoutMilliseconds = 5000;

        private static readonly Regex GrainField = new Regex(
            @"^\s*\d+\s+(film_grain_params_present|apply_grain|num_y_points|chroma_scaling_from_luma|num_cb_points|num_cr_points)\s+[01]+\s*=\s*(\d+)\s*$",
            RegexOptions.CultureInvariant);

        private readonly object sync = new object();
        private Process currentProcess;
        private int requestSerial;
        private bool disposed;

        public event Action<Av1GrainInspectResult> Completed;

        public void Start(string path, string ffmpegPath)
        {
            int serial;
            Process oldProcess;
            lock (sync)
            {
                if (disposed) throw new ObjectDisposedException("Av1GrainInspectCore");
                serial = ++requestSerial;
                oldProcess = currentProcess;
                currentProcess = null;
            }
            CancelProcess(oldProcess);
            Thread worker = new Thread(delegate() { RunInspect(path, ffmpegPath, serial); });
            worker.IsBackground = true;
            worker.Name = "FGS AV1 Grain Inspect Core";
            worker.Start();
        }

        public void Cancel()
        {
            Process process;
            lock (sync)
            {
                requestSerial++;
                process = currentProcess;
                currentProcess = null;
            }
            CancelProcess(process);
        }

        private static void CancelProcess(Process process)
        {
            if (process != null) ThreadPool.QueueUserWorkItem(delegate { Kill(process); });
        }

        private void RunInspect(string path, string ffmpegPath, int serial)
        {
            if (!IsCurrent(serial)) return;
            var result = new Av1GrainInspectResult { PathValue = path, Serial = serial };
            var sample = new HeaderSample();
            var errors = new StringBuilder();
            try
            {
                result.Identity = MediaProbeIdentity.Capture(path, ffmpegPath);
                string arguments = "-hide_banner -nostdin -loglevel trace -i " + QuoteArgument(path)
                    + " -map 0:v:0 -c:v copy -bsf:v trace_headers -frames:v "
                    + SamplePackets.ToString(CultureInfo.InvariantCulture) + " -an -sn -dn -f null -";
                var startInfo = new ProcessStartInfo(ffmpegPath, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };
                using (var process = new Process { StartInfo = startInfo })
                {
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        string line = e.Data;
                        if (line == null || sample.Read(line)) return;
                        if (line.Length > 1000) line = line.Substring(0, 1000);
                        if (errors.Length > 3000) errors.Remove(0, errors.Length - 3000);
                        errors.AppendLine(line);
                    };
                    if (!IsCurrent(serial)) return;
                    if (!process.Start()) throw new InvalidOperationException("Unable to start FFmpeg.");
                    try
                    {
                        lock (sync)
                        {
                            if (disposed || serial != requestSerial) return;
                            currentProcess = process;
                        }
                        process.BeginErrorReadLine();
                        if (process.WaitForExit(TimeoutMilliseconds))
                        {
                            process.WaitForExit(); // Drain asynchronous stderr before reading the sample.
                            result.ExitCode = process.ExitCode;
                            if (result.ExitCode == 0)
                            {
                                result.State = sample.Summarize();
                                if (result.State == null) result.FailureMessage = "No recognizable AV1 headers in sample.";
                            }
                            if (result.State == null) result.StandardError = errors.ToString();
                        }
                        else
                        {
                            result.State = TimedOut;
                        }
                    }
                    finally
                    {
                        Kill(process);
                        lock (sync)
                        {
                            if (ReferenceEquals(currentProcess, process)) currentProcess = null;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                result.FailureMessage = ex.Message;
            }

            if (!IsCurrent(serial)) return;
            Action<Av1GrainInspectResult> handler = Completed;
            if (handler != null)
            {
                try { handler(result); } catch { }
            }
        }

        private sealed class HeaderSample
        {
            private int packets;
            private bool sequenceSeen;
            private bool applied;
            private bool luma;
            private bool chroma;
            private bool currentFrameHasGrain;

            internal bool Read(string line)
            {
                if (!line.StartsWith("[trace_headers @ ", StringComparison.Ordinal)) return false;
                int prefixEnd = line.IndexOf(']');
                if (prefixEnd < 0) return false;
                string field = line.Substring(prefixEnd + 1).TrimStart();
                if (field.StartsWith("Packet:", StringComparison.Ordinal)) packets++;
                if (field == "Frame Header" || field.StartsWith("Packet:", StringComparison.Ordinal))
                    currentFrameHasGrain = false;

                Match match = GrainField.Match(field);
                if (!match.Success) return true;
                string value = match.Groups[2].Value;
                switch (match.Groups[1].Value)
                {
                    case "film_grain_params_present": sequenceSeen = true; break;
                    case "apply_grain":
                        currentFrameHasGrain = value == "1";
                        applied |= currentFrameHasGrain;
                        break;
                    case "num_y_points": luma |= currentFrameHasGrain && value != "0"; break;
                    default: chroma |= currentFrameHasGrain && value != "0"; break;
                }
                return true;
            }

            internal string Summarize()
            {
                if (!sequenceSeen || packets == 0) return null;
                if (chroma) return LumaChroma;
                if (luma) return Luma;
                if (applied) return Present;
                // A successful copy that stopped below the packet limit reached EOF.
                return packets < SamplePackets ? None : NotFound;
            }
        }

        internal static string GetFailureDetail(string errorText)
        {
            string last = "";
            foreach (string line in (errorText ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string value = line.Trim();
                if (value.Length == 0) continue;
                last = value;
                if (value.StartsWith("Error", StringComparison.OrdinalIgnoreCase)) return value;
            }
            return last;
        }

        internal static string SourceGrainAction(string state)
        {
            if (state == None) return "ADDED";
            if (state == Luma || state == LumaChroma || state == Present) return "REPLACED";
            return "";
        }

        internal bool IsCurrent(int serial)
        {
            lock (sync) return !disposed && serial == requestSerial;
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); } catch { }
        }

        public void Dispose()
        {
            lock (sync)
            {
                disposed = true;
                Completed = null;
            }
            Cancel();
        }
    }
}
