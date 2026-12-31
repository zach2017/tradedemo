using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

internal sealed class Options
{
    public static readonly CultureInfo C = CultureInfo.InvariantCulture;
    public const decimal Tick = 0.25m;
    public string Side, Account, Id, Atm, Instrument = "MNQ 03-27", Mode = "sim", EntryType = "stop";
    public string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NinjaTrader 8");
    public int Port = 7911, NearTicks = 30, PollMs = 500, Timeout = 300, FreshSeconds = 10, LogInterval = 30, MonitorSeconds = 300;
    public decimal Entry, Target, StopLoss;
    public bool Confirm, DirectMode;
    public string ArmedPlan;
    public int WaitSeconds = 300;
    public string EntryId { get { return "PROX_" + Id + "_E"; } }
    public string StrategyId { get { return "PROX_" + Id + "_ATM"; } }
    public string Incoming { get { return Path.Combine(Root, "incoming"); } }
    public string Journal { get { return Path.Combine(Root, "proximity-trader"); } }
    public string Destination { get { return Path.Combine(Incoming, "oif_prox_" + Id + ".txt"); } }
    public string TemplatePath { get { return Path.Combine(Root, "templates", "AtmStrategy", Atm + ".xml"); } }
    public string Reservation { get { return Path.Combine(Journal, Id + ".reserved"); } }
    public string LogPath { get { return Path.Combine(Journal, Id + ".log"); } }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i++)
        {
            string key = args[i];
            if (key == "--entry") key = "--start";
            if (key == "--target") key = "--stop";
            if (key == "--ati-port") key = "--port";
            if (!seen.Add(key)) throw new ArgumentException("Duplicate argument: " + key);
            if (key == "--confirm") { o.Confirm = true; continue; }
            if (++i >= args.Length || args[i].StartsWith("--")) throw new ArgumentException("Missing value: " + key);
            string v = args[i];
            switch (key)
            {
                case "--side": o.Side = v.ToUpperInvariant(); break;
                case "--start": o.Entry = Price(v, key); break;
                case "--stop": o.Target = Price(v, key); break;
                case "--stop-loss": o.StopLoss = Price(v, key); break;
                case "--mode":
                    if (v != "atm" && v != "direct") throw new ArgumentException("Use --mode atm or direct.");
                    o.DirectMode = v == "direct"; break;
                case "--wait": o.WaitSeconds = Int(v,10,86400,key); break;
                case "--account-mode": o.Mode = v.ToLowerInvariant(); break;
                case "--account": o.Account = v; break;
                case "--instrument": o.Instrument = v.ToUpperInvariant(); break;
                case "--entry-type": o.EntryType = v.ToLowerInvariant(); break;
                case "--atm": o.Atm = v; break;
                case "--id": o.Id = v; break;
                case "--root": o.Root = Path.GetFullPath(v); break;
                case "--port": o.Port = Int(v, 1, 65535, key); break;
                case "--near-ticks": o.NearTicks = Int(v, 1, 400, key); break;
                case "--poll-ms": o.PollMs = Int(v, 100, 2000, key); break;
                case "--timeout": o.Timeout = Int(v, 5, 3600, key); break;
                case "--fresh-seconds": o.FreshSeconds = Int(v, 2, 60, key); break;
                case "--log-interval": o.LogInterval = Int(v, 5, 3600, key); break;
                case "--monitor-seconds": o.MonitorSeconds = Int(v, 0, 86400, key); break;
                default: throw new ArgumentException("Unknown option: " + key);
            }
        }
        if (o.Side != "BUY" && o.Side != "SELL") throw new ArgumentException("--side buy or sell is required.");
        if (o.Entry <= 0 || o.Target <= 0 || o.StopLoss <= 0) throw new ArgumentException("--start, --stop (target) and --stop-loss are required.");
        if (o.Side == "BUY" ? !(o.StopLoss < o.Entry && o.Entry < o.Target) : !(o.Target < o.Entry && o.Entry < o.StopLoss))
            throw new ArgumentException("BUY: stop-loss < start < target. SELL: target < start < stop-loss.");
        if (o.Mode != "sim" && o.Mode != "live") throw new ArgumentException("--account-mode must be sim or live.");
        if (o.Mode == "live" && String.IsNullOrEmpty(o.Account)) throw new ArgumentException("Live mode requires explicit --account.");
        if (String.IsNullOrEmpty(o.Account)) o.Account = "Sim101";
        if (!Regex.IsMatch(o.Account, @"\A[A-Za-z0-9_.@-]{1,80}\z")) throw new ArgumentException("Invalid account.");
        bool isSim = o.Account.StartsWith("Sim", StringComparison.OrdinalIgnoreCase) || o.Account.StartsWith("Playback", StringComparison.OrdinalIgnoreCase);
        // Restrict simulation mode to the known built-in simulation account.
        if (o.Mode == "sim" && !o.Account.Equals("Sim101", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Simulation requires account Sim101.");
        if (o.Mode == "live" && isSim) throw new ArgumentException("Live account cannot be a simulation/playback name.");
        if (!Regex.IsMatch(o.Instrument, @"\AMNQ (0[1-9]|1[0-2])-\d{2}\z")) throw new ArgumentException("Use the exact MNQ contract, e.g. MNQ 03-27.");
        if (o.EntryType != "stop" && o.EntryType != "limit") throw new ArgumentException("--entry-type must be stop or limit.");
        if (o.DirectMode && seen.Contains("--atm"))
            throw new ArgumentException("Remove --atm when using --mode direct.");
        if (!o.DirectMode && seen.Contains("--wait")) throw new ArgumentException("--wait applies to direct mode only.");
        if (String.IsNullOrEmpty(o.Atm)) o.Atm = "My_MNQ_Bracket";
        if (!Regex.IsMatch(o.Atm, @"\A[A-Za-z0-9_-][A-Za-z0-9_ -]{0,79}\z") || o.Atm.EndsWith(" ")) throw new ArgumentException("Invalid ATM template name.");
        if (o.DirectMode && o.Mode == "live" && !seen.Contains("--monitor-seconds")) o.MonitorSeconds = 0;
        if (o.Confirm && String.IsNullOrEmpty(o.Id)) throw new ArgumentException("Confirmed submission requires a unique --id.");
        if (String.IsNullOrEmpty(o.Id)) o.Id = "preview_" + Guid.NewGuid().ToString("N").Substring(0, 12);
        if (!Regex.IsMatch(o.Id, @"\A[A-Za-z0-9_-]{1,40}\z") || Regex.IsMatch(o.Id, @"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z", RegexOptions.IgnoreCase)) throw new ArgumentException("Invalid --id.");
        return o;
    }
    private static int Int(string v, int min, int max, string key)
    {
        int n;
        if (!int.TryParse(v, NumberStyles.None, C, out n) || n < min || n > max) throw new ArgumentException(key + " must be " + min + "-" + max);
        return n;
    }
    public static decimal Price(string v, string key)
    {
        decimal p;
        if (!decimal.TryParse(v, NumberStyles.AllowDecimalPoint, C, out p) || p <= 0 || p > 10000000m || p % Tick != 0)
            throw new ArgumentException(key + " must be a positive MNQ price in 0.25 increments.");
        return p;
    }
    public static string F(decimal v) { return v.ToString("0.00", C); }
    public string Oif()
    {
        return String.Join(";", new[] {"PLACE", Account, Instrument, Side, "1",
            EntryType == "stop" ? "STOPMARKET" : "LIMIT",
            EntryType == "limit" ? F(Entry) : "", EntryType == "stop" ? F(Entry) : "",
            "DAY", "", EntryId, DirectMode ? "" : Atm, DirectMode ? "" : StrategyId});
    }
}

internal enum Zone { Waiting, Near, Crossed, Invalid, Stale }
internal sealed class Quote
{
    public decimal Last, Bid, Ask;
    public bool Valid { get { return Last > 0 && Bid > 0 && Ask > 0 && Bid <= Ask; } }
}
internal static class Rules
{
    // Rising approach: buy stop or sell limit. Falling: sell stop or buy limit.
    public static bool Rising(Options o) { return (o.Side == "BUY") == (o.EntryType == "stop"); }
    public static decimal Distance(Options o, Quote q)
    {
        return (Rising(o) ? o.Entry - q.Last : q.Last - o.Entry) / Options.Tick;
    }
    public static Zone Classify(Options o, Quote q, bool fresh)
    {
        if (!q.Valid) return Zone.Invalid;
        if (!fresh) return Zone.Stale;
        decimal distance = Distance(o, q);
        // Use the conservative side of the spread, as well as last price.
        if (distance <= 0 || (Rising(o) ? q.Ask >= o.Entry : q.Bid <= o.Entry)) return Zone.Crossed;
        return distance <= o.NearTicks ? Zone.Near : Zone.Waiting;
    }
    public static decimal QuotePrice(double x)
    {
        if (Double.IsNaN(x) || Double.IsInfinity(x) || x <= 0 || x > 10000000) return 0;
        decimal p = (decimal)x;
        return p % Options.Tick == 0 ? p : 0;
    }
}
internal static class AtmValidator
{
    // This is intentionally a strict, one-lot, fixed-price local ATM profile.
    public static string Check(Options o)
    {
        byte[] bytes = File.ReadAllBytes(o.TemplatePath);
        Validate(o, bytes);
        using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(bytes));
    }
    public static void Validate(Options o, byte[] bytes)
    {
        XDocument doc;
        using (var ms = new MemoryStream(bytes))
        using (var reader = XmlReader.Create(ms, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2000000 }))
            doc = XDocument.Load(reader);
        if (doc.Root == null || doc.Root.Name != "NinjaTrader") throw new InvalidDataException("Unsupported ATM XML root.");
        var a = Single(doc.Root, "AtmStrategy");
        Eq(a, "CalculationMode", "Price");
        Eq(a, "Template", o.Atm);
        Eq(a, "DefaultQuantity", "1");
        Eq(a, "EntryQuantity", "1");
        Eq(a, "TimeInForce", "Day");
        foreach (string name in new[] { "IsChase", "IsChaseIfTouched", "IsTargetChase", "ReverseAtStop", "ReverseAtTarget", "UseMitForProfit", "UseStopLimitForStopLossOrders" })
            Eq(a, name, "false");
        if (a.Elements("ShadowTemplate").Any(x => !String.IsNullOrWhiteSpace(x.Value))) throw new InvalidDataException("ATM must not use a shadow template.");
        var b = Single(Single(a, "Brackets"), "Bracket");
        Eq(b, "Quantity", "1");
        if (Options.Price(Single(b, "StopLoss").Value, "ATM StopLoss") != o.StopLoss ||
            Options.Price(Single(b, "Target").Value, "ATM Target") != o.Target)
            throw new InvalidDataException("ATM stop-loss or target does not match the requested absolute prices.");
        if (b.Elements().Any(x => x.Name != "Quantity" && x.Name != "StopLoss" && x.Name != "Target"))
            throw new InvalidDataException("ATM bracket has additional features; use a simple fixed bracket with no stop strategy.");
    }
    private static XElement Single(XElement parent, string name)
    {
        var matches = parent.Elements(name).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("ATM must contain exactly one " + name);
        return matches[0];
    }
    private static void Eq(XElement e, string name, string expected)
    {
        if (!String.Equals(Single(e, name).Value.Trim(), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("ATM " + name + " must be " + expected);
    }
}
internal static class OifWriter
{
    public static void SubmitOnce(Options o, Action verify)
    {
        if (!o.Confirm || (o.DirectMode && !Direct.Authorized(o))) throw new InvalidOperationException("Order is not armed.");
        if (!Directory.Exists(o.Incoming)) throw new DirectoryNotFoundException(o.Incoming);
        Directory.CreateDirectory(o.Journal);
        // A persistent reservation prevents replay even after NinjaTrader consumes incoming.
        // A failure after reservation stays reserved: never retry automatically.
        using (var f = new FileStream(o.Reservation, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            byte[] b = Encoding.ASCII.GetBytes(o.Oif() + "\r\n");
            f.Write(b, 0, b.Length);
            f.Flush(true);
        }
        string temp = Path.Combine(o.Journal, o.Id + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] b = Encoding.ASCII.GetBytes(o.Oif() + "\r\n");
                f.Write(b, 0, b.Length);
                f.Flush(true);
            }
            verify(); // Recheck ATM, current quote and cancellation immediately before moving.
            File.Move(temp, o.Destination); // Same NinjaTrader root; no overwrite.
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
