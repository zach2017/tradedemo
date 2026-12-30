using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

internal static partial class Program
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static volatile bool cancelRequested;
    private const string SimAccount = "Sim101";

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || args.Contains("--help")) { Help(); return 0; }
            if (args.Length == 1 && args[0] == "--self-test") { SelfTest(); return 0; }
            if (args[0] == "--paths")
            {
                string root = DefaultRoot();
                if (args.Length == 3 && args[1] == "--root") root = args[2];
                else if (args.Length != 1) throw new ArgumentException("Usage: --paths [--root PATH]");
                new OifFiles(root, "paths").PrintPaths();
                return 0;
            }

            if (args[0] == "--watch-id") return WatchExisting(args);

            var o = Options.Parse(args);
            var p = new Plan(o);
            var io = new OifFiles(o.Root, o.Id);
            io.PrintPaths();
            Console.WriteLine($"Account: {o.Account} | Mode: {o.AccountMode.ToUpperInvariant()} | Instrument: {o.Instrument} | Qty: 1");
            Console.WriteLine($"Time in force: {o.Tif} | Status log interval: {o.LogInterval} seconds");
            Console.WriteLine($"Status log: {io.LogPath}");
            if (o.AtiPort > 0) Console.WriteLine($"Optional read-only ATI monitoring: localhost:{o.AtiPort}");
            Console.WriteLine($"Trade ID: {o.Id} | Side: {o.Side} | Entry: {o.EntryType} {F(o.Entry)}");
            Console.WriteLine($"Stop: {F(o.Stop)} | Target: {F(o.Target)} | Mode: {o.Mode}");
            Console.WriteLine($"Entry OIF: {p.EntryLine}");
            if (o.Mode == "direct")
            {
                Console.WriteLine("Exit OIF lines (only after confirmed fill):");
                foreach (var line in p.ExitLines) Console.WriteLine(line);
            }
            else
            {
                Console.WriteLine($"Required local ATM template: {p.AtmName}");
                Console.WriteLine($"Price mode, qty 1, stop {F(o.Stop)}, target {F(o.Target)}; verify these in NinjaTrader.");
            }
            if (!o.Submit)
            {
                Console.WriteLine("PREVIEW ONLY: No files written and no orders submitted. Add --confirm to request an interactive confirmation.");
                return 0;
            }

            if (o.AccountMode == "live")
                Console.Error.WriteLine("LIVE ACCOUNT: Real futures orders can execute and cause losses. Verify exact account name and local ATM bracket in NinjaTrader.");
            Console.WriteLine($"Verify account {o.Account} is FLAT for this instrument and has NO working orders.");
            Console.WriteLine("Verify market status, expiry, entry side, and that the pending order price is valid.");
            if (o.Mode == "atm")
                Console.WriteLine("Verify the named local ATM template has the exact absolute prices above, one stop/target, qty 1, and no trailing/auto-reverse.");
            else
                Console.WriteLine("DIRECT SIMULATION ONLY: there is an unprotected gap after entry fill. Keep this app open; if it crashes or an exit is rejected, manage the position in NinjaTrader.");
            io.CheckFolders();
            if (o.Mode == "atm")
                io.CheckTemplate(p.AtmName);

            if (o.AtiPort > 0) CheckProbeExists();
            Console.WriteLine("No files have been created. This confirmation authorizes the displayed entry and its planned exits/cancellation.");
            if (Console.IsInputRedirected)
                throw new InvalidOperationException("Confirmation requires an interactive console; redirected input is not accepted.");
            string confirmation = Confirmation(o);
            Console.Write($"Type {confirmation} to submit to {o.Account} (anything else cancels): ");
            if (!string.Equals(Console.ReadLine(), confirmation, StringComparison.Ordinal))
            {
                Console.WriteLine("Cancelled. No files written.");
                return 0;
            }

            ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancelRequested = true; };
            Console.CancelKeyPress += handler;
            try
            {
                io.Reserve(p); // persistent duplicate-ID guard BEFORE any dispatch
                using var monitor = new TradeMonitor(io, RecordFrom(p), o.LogInterval, o.AtiPort, o.PositionFile);
                monitor.Start(); // first log is written BEFORE any order file; failure aborts dispatch
                try
                {
                    if (cancelRequested)
                    {
                        monitor.Event("cancelled_before_dispatch");
                        return 0;
                    }
                    io.Send("entry", new[] { p.EntryLine });
                    monitor.TryEvent("entry_oif_delivered");
                    Console.WriteLine("Entry instruction delivered; file delivery is NOT order acceptance.");
                    Console.WriteLine("Verify Control Center > Orders and Log.");
                    int result = o.Mode == "atm" ? 0 : RunDirect(io, p);
                    monitor.TryEvent(o.Mode == "atm" ? "native_atm_monitoring" : "direct_execution_phase_finished", result);
                    if (o.Mode == "atm")
                        Console.WriteLine("Native ATM owns the bracket. Verify entry and child orders in NinjaTrader; monitoring only from here.");
                    else if (result != 0)
                        Console.Error.WriteLine("Direct execution reported an issue. Inspect NinjaTrader immediately; log monitoring continues only.");
                    Console.WriteLine($"Logging status every {o.LogInterval}s to {io.LogPath}. Ctrl+C stops monitoring (does not cancel working ATM/exit orders).");
                    WaitForMonitor(o.MonitorSeconds);
                    return result;
                }
                catch
                {
                    Console.Error.WriteLine("Order state may be UNCERTAIN. Inspect NinjaTrader Orders, Positions and Log immediately. Do not resend this ID.");
                    monitor.TryEvent("execution_error");
                    throw;
                }
            }
            finally { Console.CancelKeyPress -= handler; }
        }
        catch (Exception ex) { Console.Error.WriteLine("ERROR: " + ex.Message); return 1; }
    }

    private static int RunDirect(OifFiles io, Plan p)
    {
        var deadline = DateTime.UtcNow.AddSeconds(p.O.WaitSeconds);
        DateTime? cancelDeadline = null;
        string? previous = null;
        Console.WriteLine("Monitoring entry; Ctrl+C requests entry cancellation (does not guarantee cancellation).");

        while (true)
        {
            var current = io.Status(p.EntryId);
            if (current != null)
            {
                if (current.Raw != previous) { previous = current.Raw; Console.WriteLine("Entry: " + current.Raw); }
                // Qty is one: a reported filled quantity of one establishes full execution.
                if (current.Filled == 1 && current.Average > 0)
                {
                    if (current.Average <= Math.Min(p.O.Stop, p.O.Target) ||
                        current.Average >= Math.Max(p.O.Stop, p.O.Target))
                    {
                        Console.Error.WriteLine("Entry filled outside the planned bracket. Exits NOT submitted. Manage Sim101 position immediately in NinjaTrader.");
                        return 3;
                    }
                    io.Send("exits", p.ExitLines);
                    Console.WriteLine("Exit instructions delivered with one shared OCO ID. Verify both are accepted.");
                    return MonitorExits(io, p);
                }
                if (current.Filled != 0 || current.IsFilled || current.State == "UNKNOWN")
                {
                    Console.Error.WriteLine("Inconsistent/unknown entry status. Inspect NinjaTrader immediately; no automatic exits sent.");
                    return 3;
                }
                if (current.IsCancelled || current.State == "REJECTED")
                {
                    Console.WriteLine("Entry terminal without fill. No exits submitted.");
                    return current.IsCancelled ? 0 : 2;
                }
            }

            if (cancelDeadline == null && (cancelRequested || DateTime.UtcNow >= deadline))
            {
                // A fill may race cancellation. Continue monitoring; never assume success.
                io.Send("cancel", new[] { Line("CANCEL", "", "", "", "", "", "", "", "", "", p.EntryId, "", "") });
                cancelDeadline = DateTime.UtcNow.AddSeconds(30);
                Console.Error.WriteLine("Entry cancellation requested; waiting for fill or explicit cancellation.");
            }
            if (cancelDeadline != null && DateTime.UtcNow >= cancelDeadline.Value)
            {
                Console.Error.WriteLine("Entry cancellation/fill unconfirmed. Check Orders and Positions immediately. DO NOT rerun.");
                return 3;
            }
            Thread.Sleep(200);
        }
    }

    private static int MonitorExits(OifFiles io, Plan p)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        string? previous = null;
        while (DateTime.UtcNow < deadline)
        {
            var stop = io.Status(p.StopId);
            var target = io.Status(p.TargetId);
            string info = $"Stop: {stop?.Raw ?? "no update"} | Target: {target?.Raw ?? "no update"}";
            if (info != previous) { previous = info; Console.WriteLine(info); }

            if (stop != null && target != null)
            {
                if ((stop.IsFilled && target.IsCancelled) || (target.IsFilled && stop.IsCancelled))
                {
                    Console.WriteLine("One exit filled and the other canceled according to OIF updates. Confirm flat position in NinjaTrader.");
                    return 0;
                }
                if (stop.State == "REJECTED" || target.State == "REJECTED" ||
                    stop.State == "UNKNOWN" || target.State == "UNKNOWN" ||
                    (stop.IsCancelled && !target.IsFilled) || (target.IsCancelled && !stop.IsFilled))
                {
                    Console.Error.WriteLine("Exit rejection/cancellation or uncertain status. Inspect and manage Sim101 position/working orders immediately.");
                    return 3;
                }
                if (stop.IsActive && target.IsActive)
                {
                    Console.WriteLine("Both exits report active status. Verify prices, quantity, OCO and position. OIF cannot guarantee continued protection.");
                    return 0;
                }
            }
            else if (stop?.State == "REJECTED" || target?.State == "REJECTED")
            {
                Console.Error.WriteLine("An exit was rejected. Check Sim101 immediately.");
                return 3;
            }
            Thread.Sleep(200);
        }
        Console.Error.WriteLine("Exit status not confirmed. Inspect NinjaTrader immediately. Do not auto-resend.");
        return 3;
    }

    private static string DefaultRoot() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NinjaTrader 8");
    private static bool IsConfirmed(string? response, string id) =>
        string.Equals(response, "SUBMIT " + id, StringComparison.Ordinal);

    private static string Confirmation(Options o) => o.AccountMode == "live"
        ? $"LIVE SUBMIT {o.Account} {o.Id}" : "SUBMIT " + o.Id;

    private static string F(decimal n) => n.ToString("0.00", C);
    private static string Line(params string[] fields)
    {
        if (fields.Length != 13 || fields.Any(x => x.Contains(';') || x.Contains('\r') || x.Contains('\n')))
            throw new InvalidOperationException("Invalid OIF fields.");
        return string.Join(";", fields);
    }

    private static string Place(Options o, string action, string type, decimal limit, decimal stop,
        string oco, string id, string atm = "", string strategyId = "")
        => Line("PLACE", o.Account, o.Instrument, action, "1", type,
            limit == 0 ? "" : F(limit), stop == 0 ? "" : F(stop), o.Tif, oco, id, atm, strategyId);

    private sealed class Plan
    {
        public Options O { get; }
        public string EntryId => "OIF_" + O.Id + "_E";
        public string StopId => "OIF_" + O.Id + "_S";
        public string TargetId => "OIF_" + O.Id + "_T";
        public string Oco => "OIF_" + O.Id + "_OCO";
        public string StrategyId => "OIF_" + O.Id + "_ATM";
        public string AtmName => O.Atm ?? $"OIF_MNQ_{O.Side}_{F(O.Stop).Replace('.', '_')}_{F(O.Target).Replace('.', '_')}";
        public Plan(Options o) { O = o; }
        public string EntryLine => Place(O, O.Side, O.EntryType,
            O.EntryType == "LIMIT" ? O.Entry : 0,
            O.EntryType == "STOPMARKET" ? O.Entry : 0, "",
            // ATM strategy can be referenced with strategy ID; use entry ID to get entry update if supported.
            EntryId, O.Mode == "atm" ? AtmName : "", O.Mode == "atm" ? StrategyId : "");
        public string[] ExitLines
        {
            get
            {
                var action = O.Side == "BUY" ? "SELL" : "BUY";
                return new[] {
                    Place(O, action, "STOPMARKET", 0, O.Stop, Oco, StopId),
                    Place(O, action, "LIMIT", O.Target, 0, Oco, TargetId)
                };
            }
        }
    }

    private sealed class OifFiles
    {
        private readonly string root, incoming, outgoing, journal, id;
        public OifFiles(string rootPath, string tradeId)
        {
            root = Path.GetFullPath(rootPath);
            incoming = Path.Combine(root, "incoming");
            outgoing = Path.Combine(root, "outgoing");
            journal = Path.Combine(root, "oif-cli-journal");
            id = tradeId;
        }
        public string OutgoingPath => outgoing;
        public string LogPath => Path.Combine(journal, "logs", id + ".jsonl");
        public string ManifestPath => Path.Combine(journal, id + ".trade.json");
        public void PrintPaths()
        {
            Console.WriteLine("NinjaTrader root: " + root);
            Console.WriteLine("OIF destination: " + incoming);
            Console.WriteLine("Order updates: " + outgoing);
            Console.WriteLine("Duplicate prevention journal: " + journal);
            Console.WriteLine("Trade log folder: " + Path.Combine(journal, "logs"));
            Console.WriteLine("Incoming folder exists: " + Directory.Exists(incoming));
            Console.WriteLine("Outgoing folder exists: " + Directory.Exists(outgoing));
        }
        public void CheckFolders()
        {
            if (!Directory.Exists(incoming) || !Directory.Exists(outgoing))
                throw new DirectoryNotFoundException("NinjaTrader incoming/outgoing missing under " + root + ". Start NT; check Documents folder or --root.");
        }
        public void CheckTemplate(string name)
        {
            var path = Path.Combine(root, "templates", "AtmStrategy", name + ".xml");
            if (!File.Exists(path)) throw new FileNotFoundException("Required local ATM template not found: " + path + ". Create/save it in NinjaTrader first.");
            // We intentionally do not assume a proprietary XML schema or alter a template.
        }
        public void Reserve(Plan p)
        {
            Directory.CreateDirectory(journal);
            // Prior outgoing files can indicate manual or incompatible tool activity.
            foreach (var key in new[] { p.EntryId, p.StopId, p.TargetId })
                if (File.Exists(Path.Combine(outgoing, key + ".txt")))
                    throw new InvalidOperationException("An order update already exists for " + key + ". Choose a new ID only after reconciling Orders.");
            var reservation = Path.Combine(journal, id + ".lock");
            using var fs = new FileStream(reservation, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(fs, new UTF8Encoding(false));
            writer.WriteLine(DateTimeOffset.Now.ToString("o"));
            writer.WriteLine(p.EntryLine);
            if (p.O.Mode == "direct") foreach (var line in p.ExitLines) writer.WriteLine(line);
            writer.Flush();
            using var manifest = new FileStream(ManifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            System.Text.Json.JsonSerializer.Serialize(manifest, RecordFrom(p));
        }
        public void Send(string phase, string[] lines)
        {
            var stem = $"oif_{id}_{phase}_{Guid.NewGuid():N}";
            var staged = Path.Combine(journal, stem + ".tmp");
            var destination = Path.Combine(incoming, stem + ".txt");
            // Stage complete ASCII/CRLF content outside watched folder, rename on same volume.
            File.WriteAllText(staged, string.Join("\r\n", lines) + "\r\n", Encoding.ASCII);
            var receipt = Path.Combine(journal, id + "_" + phase + ".intent");
            using (var fs = new FileStream(receipt, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false))) { w.WriteLine(stem); foreach (var l in lines) w.WriteLine(l); }
            File.Move(staged, destination, false);
            Console.WriteLine("OIF moved: " + destination);
        }
        public Update? Status(string orderId)
        {
            var file = Path.Combine(outgoing, orderId + ".txt");
            try
            {
                if (!File.Exists(file)) return null;
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                var raw = reader.ReadToEnd().Trim();
                return Update.Parse(raw);
            }
            catch (IOException) { return null; } // temporarily locked/incomplete file; poll again
        }
    }

    private sealed record Update(string Raw, string State, int Filled, decimal Average)
    {
        public bool IsFilled => State == "FILLED" && Filled == 1;
        public bool IsCancelled => State is "CANCELLED" or "CANCELED";
        public bool IsActive => State is "ACCEPTED" or "WORKING" or "TRIGGERPENDING";
        public static Update? Parse(string raw)
        {
            var fields = raw.Split(';');
            if (fields.Length != 3 || !int.TryParse(fields[1], NumberStyles.Integer, C, out int f) ||
                !decimal.TryParse(fields[2], NumberStyles.Number, C, out decimal a)) return null;
            var state = Regex.Replace(fields[0].Trim().ToUpperInvariant(), @"\s+", "");
            return new Update(raw, state, f, a);
        }
    }

    private sealed class Options
    {
        public string Instrument = "MNQ 03-27";
        public string Side = "";
        public string EntryType = "";
        public decimal Entry, Stop, Target;
        public string Id = "";
        public string Root = DefaultRoot();
        public string Mode = "atm";
        public string AccountMode = "sim";
        public string Account = SimAccount;
        public string Tif = "DAY";
        public int LogInterval = 30;
        public int MonitorSeconds = 0;
        public int AtiPort = 0;
        public string? PositionFile;
        public string? Atm;
        public bool Submit;
        public int WaitSeconds = 300;

        public static Options Parse(string[] args)
        {
            var o = new Options();
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i++)
            {
                string key = args[i];
                if (!used.Add(key)) throw new ArgumentException("Duplicate option: " + key);
                if (key == "--confirm" || key == "--submit") { o.Submit = true; continue; }
                if (i + 1 == args.Length || args[i + 1].StartsWith("--")) throw new ArgumentException("Missing value for " + key);
                var value = args[++i];
                switch (key)
                {
                    case "--instrument": o.Instrument = value.Trim().ToUpperInvariant(); break;
                    case "--side": o.Side = value.ToUpperInvariant(); break;
                    case "--entry-type": o.EntryType = value.ToUpperInvariant(); if (o.EntryType == "STOP") o.EntryType = "STOPMARKET"; break;
                    case "--entry": o.Entry = Price(value); break;
                    case "--stop": o.Stop = Price(value); break;
                    case "--target": o.Target = Price(value); break;
                    case "--mode": o.Mode = value.ToLowerInvariant(); break;
                    case "--account-mode": o.AccountMode = value.ToLowerInvariant(); break;
                    case "--account": o.Account = value; break;
                    case "--tif": o.Tif = value.ToUpperInvariant(); break;
                    case "--log-interval": o.LogInterval = ParseInt(value, 5, 3600, key); break;
                    case "--monitor-seconds": o.MonitorSeconds = ParseInt(value, 0, 86400, key); break;
                    case "--ati-port": o.AtiPort = ParseInt(value, 1, 65535, key); break;
                    case "--position-file": o.PositionFile = ValidatePositionFile(value); break;
                    case "--atm": o.Atm = value; break;
                    case "--root": o.Root = value; break;
                    case "--id": o.Id = value; break;
                    case "--wait": if (!int.TryParse(value, NumberStyles.None, C, out o.WaitSeconds) || o.WaitSeconds < 10 || o.WaitSeconds > 86400) throw new ArgumentException("--wait must be 10-86400 seconds"); break;
                    default: throw new ArgumentException("Unknown argument: " + key);
                }
            }
            if (o.Submit && !used.Contains("--id")) throw new ArgumentException("--confirm / --submit requires a unique explicit --id.");
            if (o.Id == "") o.Id = "preview_" + Guid.NewGuid().ToString("N")[..8];
            if (!Regex.IsMatch(o.Id, @"\A[A-Za-z0-9_-]{1,40}\z")) throw new ArgumentException("ID must be 1-40 letters, digits, underscores or hyphens.");
            if (!Regex.IsMatch(o.Instrument, @"\AMNQ (0[1-9]|1[0-2])-[0-9]{2}\z")) throw new ArgumentException("Use an MNQ contract such as MNQ 03-27.");
            if (o.Side is not ("BUY" or "SELL")) throw new ArgumentException("--side must be buy or sell.");
            if (o.EntryType is not ("LIMIT" or "STOPMARKET")) throw new ArgumentException("--entry-type must be limit or stop.");
            if (o.Mode is not ("atm" or "direct")) throw new ArgumentException("--mode must be atm or direct.");
            if (o.AccountMode is not ("sim" or "live")) throw new ArgumentException("--account-mode must be sim or live.");
            if (!Regex.IsMatch(o.Account, @"\A[A-Za-z0-9_. -]{1,80}\z") || o.Account != o.Account.Trim())
                throw new ArgumentException("Account name contains unsupported characters or whitespace.");
            if (o.AccountMode == "sim" && o.Account != SimAccount)
                throw new ArgumentException("Simulation mode is restricted to Sim101. Use explicit --account-mode live with your exact account name for live orders.");
            if (o.AccountMode == "live")
            {
                if (!used.Contains("--account") || o.Account.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) ||
                    o.Account.StartsWith("Playback", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Live mode requires explicit --account with the real account Name (not Sim101 or Playback).");
                if (o.Submit && (o.Account.Equals("YOUR_LIVE_ACCOUNT", StringComparison.OrdinalIgnoreCase) ||
                    o.Account.Equals("EXAMPLE_ACCOUNT", StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("Replace the example account name before submitting.");
                if (o.Mode != "atm")
                    throw new ArgumentException("Direct fill-then-exits mode is simulation-only. Live mode requires native ATM.");
                if (string.IsNullOrWhiteSpace(o.Atm))
                    throw new ArgumentException("Live mode requires explicit --atm with a saved and verified local Price-mode ATM template.");
            }
            if (o.Tif is not ("DAY" or "GTC")) throw new ArgumentException("--tif must be DAY or GTC.");
            if (o.Atm != null && (o.Mode != "atm" || !Regex.IsMatch(o.Atm, @"\A[A-Za-z0-9 _-]{1,100}\z"))) throw new ArgumentException("Invalid ATM template name or mode.");
            if (o.Entry == 0 || o.Stop == 0 || o.Target == 0) throw new ArgumentException("Entry, stop and target prices are required.");
            if (o.Side == "BUY" && !(o.Stop < o.Entry && o.Entry < o.Target)) throw new ArgumentException("BUY requires stop < entry < target.");
            if (o.Side == "SELL" && !(o.Target < o.Entry && o.Entry < o.Stop)) throw new ArgumentException("SELL requires target < entry < stop.");
            return o;
        }
        private static decimal Price(string value)
        {
            if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, C, out var price) ||
                price <= 0 || price > 1000000m || price % 0.25m != 0)
                throw new ArgumentException("MNQ prices must be positive and aligned to 0.25 points, e.g. 22250.25.");
            return price;
        }
    }

    private static void Help()
    {
        Console.WriteLine("""
            OifTrader: MNQ one-contract OIF order tool (sim and dry-run by default).
              --side buy|sell --entry-type stop|limit
              --entry PRICE --stop PRICE --target PRICE
              [--instrument "MNQ 03-27"] [--mode atm|direct]
              [--atm "Local template name"] [--root "Path to NinjaTrader 8"]
              [--account-mode sim|live] [--account NAME] [--tif DAY|GTC]
              [--id UNIQUE] [--wait SECONDS] [--confirm]
              [--log-interval 30] [--monitor-seconds 0] [--ati-port 7911]
              [--position-file "exact_position_filename.txt"]
            ATM mode (default): requires saved local ATM template with exact Price settings.
            Direct mode: no template; submits OCO exits after confirmed entry fill, SIM ONLY.
            --wait applies to direct entry monitoring (default 300 seconds); then requests cancel.
            Live mode requires explicit real account, native ATM template, and LIVE SUBMIT confirmation.
            --confirm requests interactive confirmation before creating any files.
            --submit is a backward-compatible alias; both require a unique ID.
            --paths [--root PATH] displays the actual folders and exits without writes.
            Status JSONL log every 30s (default); monitor until Ctrl+C or --monitor-seconds.
            --watch-id ID [--root PATH] [--ati-port PORT] [--log-interval SECONDS] resumes read-only monitoring.
            OIF needs no port or DLL; optional read-only ATI probe requires build-ati.bat.
            --self-test runs offline validation; never writes OIFs.
            """);
    }

    private static void SelfTest()
    {
        var a = Options.Parse(new[] {"--side","buy","--entry-type","stop","--entry","22250","--stop","22245","--target","22260","--mode","direct","--id","test"});
        var p = new Plan(a);
        void Check(bool b, string label) { if (!b) throw new Exception("FAILED: " + label); Console.WriteLine("PASS: " + label); }
        Check(p.EntryLine == "PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;22250.00;DAY;;OIF_test_E;;", "buy stop-entry fields");
        Check(p.ExitLines[0] == "PLACE;Sim101;MNQ 03-27;SELL;1;STOPMARKET;;22245.00;DAY;OIF_test_OCO;OIF_test_S;;", "stop exit fields");
        Check(p.ExitLines[1] == "PLACE;Sim101;MNQ 03-27;SELL;1;LIMIT;22260.00;;DAY;OIF_test_OCO;OIF_test_T;;", "target exit fields");
        Check(Update.Parse("Filled;1;22250.25")?.IsFilled == true, "fill parser");
        Check(Update.Parse("Cancelled;0;0")?.IsCancelled == true, "cancel parser");
        Check(Update.Parse("Filled;1;") == null, "incomplete update ignored");
        Check(Line("CANCEL","","","","","","","","","","OIF_test_E","","").Split(';').Length == 13, "cancel fields");
        var b = new Plan(Options.Parse(new[] {"--side","sell","--entry-type","limit","--entry","22250","--stop","22255","--target","22240","--id","short"}));
        Check(b.EntryLine.Contains(";SELL;1;LIMIT;22250.00;;DAY;") && b.EntryLine.EndsWith(";OIF_MNQ_SELL_22255_00_22240_00;OIF_short_ATM"), "short limit ATM fields");
        Check(b.ExitLines.All(l => l.Split(';')[3] == "BUY"), "short exit direction");
        try { Options.Parse(new[] {"--side","buy","--entry-type","limit","--entry","22250.10","--stop","22245","--target","22260"}); throw new Exception("FAILED: tick validation"); }
        catch (ArgumentException) { Console.WriteLine("PASS: tick validation"); }
        try { Options.Parse(new[] {"--side","sell","--entry-type","limit","--entry","22250","--stop","22245","--target","22260"}); throw new Exception("FAILED: side validation"); }
        catch (ArgumentException) { Console.WriteLine("PASS: side validation"); }
        var sample = new[] {"--side","buy","--entry-type","limit","--entry","22250","--stop","22245","--target","22260","--id","approval"};
        Check(!Options.Parse(sample).Submit, "default preview only");
        Check(Options.Parse(sample.Concat(new[] {"--confirm"}).ToArray()).Submit, "confirm flag requests submission");
        Check(Options.Parse(sample.Concat(new[] {"--submit"}).ToArray()).Submit, "legacy submit alias");
        Check(IsConfirmed("SUBMIT approval", "approval"), "exact confirmation accepted");
        Check(!IsConfirmed("yes", "approval") && !IsConfirmed("SUBMIT other", "approval") &&
              !IsConfirmed("", "approval") && !IsConfirmed(null, "approval"), "other response or EOF cancels");
        var live = Options.Parse(sample.Concat(new[] {"--account-mode","live","--account","EXAMPLE_ACCOUNT","--atm","Test_ATM"}).ToArray());
        Check(new Plan(live).EntryLine.StartsWith("PLACE;EXAMPLE_ACCOUNT;"), "live explicit account serialization");
        Check(Confirmation(live) == "LIVE SUBMIT EXAMPLE_ACCOUNT approval", "live confirmation includes account and id");
        Check(live.LogInterval == 30, "default status interval");
        try { Options.Parse(sample.Concat(new[] {"--account-mode","live","--account","EXAMPLE_ACCOUNT","--atm","Test_ATM","--mode","direct"}).ToArray()); throw new Exception("FAILED: live direct rejected"); }
        catch (ArgumentException) { Console.WriteLine("PASS: live direct rejected"); }
        try { Options.Parse(sample.Concat(new[] {"--account-mode","live","--account","EXAMPLE_ACCOUNT"}).ToArray()); throw new Exception("FAILED: live requires ATM"); }
        catch (ArgumentException) { Console.WriteLine("PASS: live requires ATM"); }
        try { Options.Parse(sample.Concat(new[] {"--account","EXAMPLE_ACCOUNT"}).ToArray()); throw new Exception("FAILED: implicit live rejected"); }
        catch (ArgumentException) { Console.WriteLine("PASS: implicit live rejected"); }
        Check(PositionNameMatches("MNQ 0327 CME_EXAMPLE_ACCOUNT_Position.txt", "MNQ 03-27", "EXAMPLE_ACCOUNT"), "position filename matching");
        Check(!PositionNameMatches("MNQ 0627 CME_EXAMPLE_ACCOUNT_Position.txt", "MNQ 03-27", "EXAMPLE_ACCOUNT"), "position mismatch rejected");
        Console.WriteLine("Offline checks passed; no files written.");
    }
}
