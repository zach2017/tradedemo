using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static partial class Program
{
    // Persisted local plan; no credentials. Only used for resuming read-only monitoring.
    public sealed record TradeRecord(string Id, string Account, string AccountMode, string Instrument,
        string Side, string EntryType, decimal Entry, decimal Stop, decimal Target, string Tif,
        string Mode, string? Atm, string EntryId, string StopId, string TargetId, string StrategyId,
        int LogInterval, int AtiPort, string? PositionFile);

    private static TradeRecord RecordFrom(Plan p) => new(p.O.Id, p.O.Account, p.O.AccountMode, p.O.Instrument,
        p.O.Side, p.O.EntryType, p.O.Entry, p.O.Stop, p.O.Target, p.O.Tif, p.O.Mode,
        p.O.Mode == "atm" ? p.AtmName : null, p.EntryId, p.StopId, p.TargetId,
        p.StrategyId, p.O.LogInterval, p.O.AtiPort, p.O.PositionFile);

    private static int ParseInt(string value, int min, int max, string key)
    {
        if (!int.TryParse(value, NumberStyles.None, C, out var n) || n < min || n > max)
            throw new ArgumentException($"{key} must be {min}-{max}.");
        return n;
    }

    private static string ValidatePositionFile(string value)
    {
        if (!Regex.IsMatch(value, @"\A[A-Za-z0-9_. -]{1,180}_Position\.txt\z", RegexOptions.IgnoreCase) ||
            value.Contains(".."))
            throw new ArgumentException("--position-file must be an outgoing position filename, not a path.");
        return value;
    }

    private static bool PositionNameMatches(string filename, string instrument, string account)
    {
        var suffix = "_" + account + "_Position.txt";
        if (!filename.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
        string prefix = filename[..^suffix.Length];
        return new[] { instrument, instrument.Replace("-", "") }.Any(x =>
            prefix.Equals(x, StringComparison.OrdinalIgnoreCase) ||
            prefix.StartsWith(x + " ", StringComparison.OrdinalIgnoreCase));
    }

    private static object PositionUpdate(OifFiles io, TradeRecord r, string? overrideName)
    {
        try
        {
            string[] candidates = overrideName != null
                ? new[] { Path.Combine(io.OutgoingPath, ValidatePositionFile(overrideName)) }
                    .Where(path => PositionNameMatches(Path.GetFileName(path), r.Instrument, r.Account)).ToArray()
                : Directory.EnumerateFiles(io.OutgoingPath, "*_Position.txt")
                    .Where(path => PositionNameMatches(Path.GetFileName(path), r.Instrument, r.Account)).ToArray();
            if (candidates.Length != 1)
                return new { status = candidates.Length == 0 ? "no_matching_position_file" : "ambiguous_position_files",
                    candidates = candidates.Select(Path.GetFileName).ToArray() };
            var f = candidates[0];
            if (!File.Exists(f)) return new { status = "position_file_missing", file = Path.GetFileName(f) };
            using var reader = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            string raw = reader.ReadToEnd().Trim();
            string[] x = raw.Split(';');
            if (x.Length != 3 || x[0].Trim().ToUpperInvariant() is not ("LONG" or "SHORT" or "FLAT") ||
                !int.TryParse(x[1], NumberStyles.Integer, C, out int qty) ||
                !decimal.TryParse(x[2], NumberStyles.Number, C, out decimal avg))
                return new { status = "unparseable_position_update", file = Path.GetFileName(f), raw };
            return new { status = "observed_account_instrument_position", file = Path.GetFileName(f),
                sourceLastModifiedUtc = File.GetLastWriteTimeUtc(f), position = x[0].Trim().ToUpperInvariant(),
                quantity = qty, averageEntry = avg };
        }
        catch (Exception ex) { return new { status = "position_read_error", error = ex.Message }; }
    }

    private static object OrderUpdate(OifFiles io, string id)
    {
        var f = Path.Combine(io.OutgoingPath, id + ".txt");
        try
        {
            var u = io.Status(id);
            if (u == null) return new { orderId = id, status = "no_parseable_update" };
            return new { orderId = id, status = "observed", state = u.State, filled = u.Filled,
                averageFill = u.Average, sourceLastModifiedUtc = File.GetLastWriteTimeUtc(f), raw = u.Raw };
        }
        catch (Exception ex) { return new { orderId = id, status = "read_error", error = ex.Message }; }
    }

    private static void WaitForMonitor(int seconds)
    {
        var clock = Stopwatch.StartNew();
        while (!cancelRequested && (seconds == 0 || clock.Elapsed.TotalSeconds < seconds))
            Thread.Sleep(200);
        Console.WriteLine("Stopping monitoring only. Check NinjaTrader for active orders or positions.");
    }

    private static int WatchExisting(string[] args)
    {
        if (args.Length < 2 || !Regex.IsMatch(args[1], @"\A[A-Za-z0-9_-]{1,40}\z"))
            throw new ArgumentException("Usage: --watch-id ID [--root PATH] [--log-interval SECONDS] [--ati-port PORT]");
        var id = args[1];
        string root = DefaultRoot();
        int? interval = null, port = null;
        int duration = 0;
        string? pos = null;
        var used = new HashSet<string>();
        for (int i = 2; i < args.Length; i += 2)
        {
            string key = args[i];
            if (i + 1 >= args.Length || !used.Add(key)) throw new ArgumentException("Missing or duplicate monitor option " + key);
            string v = args[i + 1];
            switch (key)
            {
                case "--root": root = v; break;
                case "--log-interval": interval = ParseInt(v, 5, 3600, key); break;
                case "--monitor-seconds": duration = ParseInt(v, 0, 86400, key); break;
                case "--ati-port": port = ParseInt(v, 1, 65535, key); break;
                case "--position-file": pos = ValidatePositionFile(v); break;
                default: throw new ArgumentException("Unknown monitor option: " + key);
            }
        }
        var io = new OifFiles(root, id);
        if (!File.Exists(io.ManifestPath))
            throw new FileNotFoundException("No saved trade manifest. Older trade IDs have no manifest; do not resubmit an order to create one.");
        var r = JsonSerializer.Deserialize<TradeRecord>(File.ReadAllText(io.ManifestPath)) ??
                throw new InvalidDataException("Trade manifest is unreadable.");
        if (r.Id != id || r.EntryId != "OIF_" + id + "_E" || r.StopId != "OIF_" + id + "_S" ||
            r.TargetId != "OIF_" + id + "_T" || r.StrategyId != "OIF_" + id + "_ATM")
            throw new InvalidDataException("Trade manifest ID mismatch.");
        int seconds = interval ?? r.LogInterval;
        int ati = port ?? r.AtiPort;
        if (seconds < 5 || seconds > 3600 || ati < 0 || ati > 65535)
            throw new InvalidDataException("Invalid monitoring configuration.");
        if (ati > 0) CheckProbeExists();
        var position = pos ?? r.PositionFile;
        Console.WriteLine($"READ-ONLY monitor: {id} | {r.AccountMode} | {r.Account} | {r.Instrument}");
        io.PrintPaths();
        Console.WriteLine("Appending log: " + io.LogPath);
        ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancelRequested = true; };
        Console.CancelKeyPress += handler;
        try
        {
            using var monitor = new TradeMonitor(io, r, seconds, ati, position);
            monitor.Start();
            monitor.TryEvent("monitor_resumed_read_only");
            WaitForMonitor(duration);
            return 0;
        }
        finally { Console.CancelKeyPress -= handler; }
    }

    private static string ProbePath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
        "..", "..", "..", "AtiStatusReader", "bin", "Release", "net48", "AtiStatusReader.exe"));

    private static void CheckProbeExists()
    {
        if (!File.Exists(ProbePath))
            throw new FileNotFoundException("ATI read-only helper not built. Run build-ati.bat or omit --ati-port for OIF-only logs.", ProbePath);
    }

    private sealed class TradeMonitor : IDisposable
    {
        private readonly OifFiles io;
        private readonly TradeRecord r;
        private readonly int interval, port;
        private readonly string? pos;
        private readonly CancellationTokenSource cancel = new();
        private readonly object gate = new();
        private readonly HashSet<string> knownStops = new(StringComparer.Ordinal);
        private readonly HashSet<string> knownTargets = new(StringComparer.Ordinal);
        private FileStream? file;
        private StreamWriter? writer;
        private Task? worker;
        private bool faultNotified;
        public TradeMonitor(OifFiles io, TradeRecord record, int interval, int port, string? pos)
        {
            this.io = io; r = record; this.interval = interval; this.port = port; this.pos = pos;
        }
        public void Start()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(io.LogPath)!);
            // Single writer. Allows PowerShell Get-Content -Wait but prevents simultaneous monitor writers.
            file = new FileStream(io.LogPath, FileMode.Append, FileAccess.Write, FileShare.Read);
            writer = new StreamWriter(file, new UTF8Encoding(false)) { AutoFlush = true };
            Event("monitor_started");
            Snapshot("initial", false);
            worker = Task.Run(Loop);
        }
        public void Event(string name, int? code = null) =>
            Write(new { observedAt = DateTimeOffset.Now, kind = "event", tradeId = r.Id, account = r.Account,
                accountMode = r.AccountMode, name, code });
        public void TryEvent(string name, int? code = null)
        {
            try { Event(name, code); }
            catch (Exception ex) { Warn(ex); }
        }
        private void Warn(Exception ex)
        {
            if (!faultNotified) { faultNotified = true; Console.Error.WriteLine("STATUS LOG ERROR: " + ex.Message +
                ". Orders may still be working; check NinjaTrader. Logging cannot protect or close a position."); }
        }
        private void Write(object value)
        {
            lock (gate)
            {
                if (writer == null) throw new IOException("Status log is not open.");
                writer.WriteLine(JsonSerializer.Serialize(value));
            }
        }
        private async Task Loop()
        {
            // Initial sample was written by Start; then fixed 30-second default cadence;
            // a slow query is bounded and never delays execution logic.
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(interval));
                while (await timer.WaitForNextTickAsync(cancel.Token))
                {
                    try { Snapshot("periodic", true); }
                    catch (Exception ex) { Warn(ex); }
                }
            }
            catch (OperationCanceledException) { }
        }
        private void Snapshot(string phase, bool queryAti)
        {
            var now = DateTimeOffset.Now;
            var entry = OrderUpdate(io, r.EntryId);
            object stop = r.Mode == "direct" ? OrderUpdate(io, r.StopId) : new { status = "native_atm_child_use_ati_or_control_center" };
            object target = r.Mode == "direct" ? OrderUpdate(io, r.TargetId) : new { status = "native_atm_child_use_ati_or_control_center" };
            object ati = port == 0 ? new { status = "disabled" } :
                queryAti ? Probe() : new { status = "not_polled_initial_or_final" };
            Write(new { observedAt = now, kind = "snapshot", phase, trade = r, entry, stop, target,
                position = PositionUpdate(io, r, pos), ati,
                note = "Observed status only; no update is not proof of no open orders. Planned prices are not verified working order prices." });
            Console.WriteLine($"[{now:yyyy-MM-dd HH:mm:ss zzz}] {r.Id} status logged: {phase} | {io.Status(r.EntryId)?.Raw ?? "entry update unavailable"}");
        }
        private object Probe()
        {
            try
            {
                var cfg = new ProcessStartInfo(ProbePath) { UseShellExecute = false,
                    RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
                foreach (var v in new[] { port.ToString(C), r.Account, r.Instrument, r.EntryId,
                    r.Mode == "atm" ? r.StrategyId : "", string.Join("|", knownStops), string.Join("|", knownTargets) })
                    cfg.ArgumentList.Add(v);
                using var proc = Process.Start(cfg) ?? throw new IOException("Could not start ATI probe.");
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(8000))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                    return new { status = "probe_timeout", port };
                }
                // Both asynchronous stream reads have been initiated to avoid pipe deadlock.
                string data = stdout.GetAwaiter().GetResult();
                string err = stderr.GetAwaiter().GetResult();
                if (proc.ExitCode != 0) return new { status = "probe_failed", port, error = err.Trim(), output = data.Trim() };
                using var doc = JsonDocument.Parse(data);
                var result = doc.RootElement;
                foreach (var pair in new[] { ("stopOrders", knownStops), ("targetOrders", knownTargets) })
                    if (result.TryGetProperty(pair.Item1, out var list) && list.ValueKind == JsonValueKind.Array)
                        foreach (var item in list.EnumerateArray())
                            if (item.TryGetProperty("id", out var v) && v.ValueKind == JsonValueKind.String &&
                                v.GetString() is string orderId && orderId.Length > 0 && pair.Item2.Count < 100)
                                pair.Item2.Add(orderId);
                return result.Clone();
            }
            catch (Exception ex) { return new { status = "probe_error", port, error = ex.Message }; }
        }
        public void Dispose()
        {
            cancel.Cancel();
            try { worker?.GetAwaiter().GetResult(); } catch (Exception ex) { Warn(ex); }
            if (writer != null)
            {
                try { Snapshot("final", false); Event("monitor_stopped"); } catch (Exception ex) { Warn(ex); }
                try { writer.Dispose(); } catch (Exception ex) { Warn(ex); }
            }
            else file?.Dispose();
            cancel.Dispose();
        }
    }
}
