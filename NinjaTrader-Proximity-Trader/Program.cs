using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using NinjaTrader.Client;

internal sealed class ReaderService : IDisposable
{
    private Client client;
    private readonly Options options;
    private bool subscribed;
    private decimal previous;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastChange = -1;
    public ReaderService(Options o, ManualResetEventSlim cancel)
    {
        options = o;
        try
        {
            client = new Client();
            if (client.SetUp("127.0.0.1", o.Port) != 0) throw new InvalidOperationException("ATI SetUp failed.");
            var wait = Stopwatch.StartNew();
            while (client.Connected(0) != 0)
            {
                if (cancel.IsSet) throw new OperationCanceledException();
                if (wait.Elapsed.TotalSeconds >= 15) throw new TimeoutException("ATI not accepting connection. Enable Automated Trading Interface and check port.");
                cancel.Wait(250);
            }
            if (client.SubscribeMarketData(o.Instrument) != 0) throw new InvalidOperationException("Market data subscription failed.");
            subscribed = true;
        }
        catch { Dispose(); throw; }
    }
    public Quote Read()
    {
        if (client.Connected(0) != 0) throw new InvalidOperationException("ATI disconnected; no automatic reconnect or retry.");
        var q = new Quote {
            Last = Rules.QuotePrice(client.MarketData(options.Instrument, 0)),
            Bid = Rules.QuotePrice(client.MarketData(options.Instrument, 1)),
            Ask = Rules.QuotePrice(client.MarketData(options.Instrument, 2))
        };
        if (!q.Valid) { previous = 0; lastChange = -1; }
        else
        {
            if (previous > 0 && q.Last != previous) lastChange = clock.Elapsed.TotalSeconds;
            previous = q.Last;
        }
        return q;
    }
    public bool Fresh { get { return lastChange >= 0 && clock.Elapsed.TotalSeconds - lastChange <= options.FreshSeconds; } }
    public void CheckFlat()
    {
        if(client.Connected(0)!=0 || client.MarketPosition(options.Instrument,options.Account)!=0)
            throw new InvalidOperationException("ATI unavailable or position is not flat. Entry blocked.");
    }
    public string OrderStatus()
    {
        if (client.Connected(0) != 0) return "ATI disconnected; order state unknown";
        string state = client.OrderStatus(options.EntryId);
        if (String.IsNullOrWhiteSpace(state)) return "unknown (no ATI update)";
        return state + " | filled=" + client.Filled(options.EntryId) + " | avgFill=" + client.AvgFillPrice(options.EntryId).ToString("0.00", Options.C);
    }
    public void Dispose()
    {
        if (client == null) return;
        if (subscribed) { try { client.UnsubscribeMarketData(options.Instrument); } catch { } }
        try { client.TearDown(); } catch { }
        client = null;
    }
}

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || Array.Exists(args, a => a == "--help" || a == "-h"))
            {
                Console.WriteLine(@"ProximityTrader - MNQ ATI reader + one-shot OIF trigger
Required: --side buy|sell --start ENTRY --stop TARGET --stop-loss LOSS
          (--entry / --target are aliases)
Defaults: --port 7911 --instrument ""MNQ 03-27"" --entry-type stop
          --account-mode sim --account Sim101 --atm My_MNQ_Bracket
          --near-ticks 30 --poll-ms 500 --timeout 300 --fresh-seconds 10
          --log-interval 30 --monitor-seconds 300
Optional: --root ""C:\Users\YOU\Documents\NinjaTrader 8""
          --id UNIQUE --confirm
Without --confirm: monitor and preview only; no OIF created.
--mode atm (default) requires a matching local ATM for confirmed submission.
--mode direct uses Sim101 or explicit --account-mode live --account NAME without ATM.
Live direct monitoring defaults to unlimited. --wait 300 sets fill timeout.
After a direct fill, two OCO exits are sent separately from the entry.
Keep the app running. Ctrl+C during fill wait requests cancellation.
--monitor-seconds 0 keeps status monitoring until Ctrl+C.
--self-test runs offline rule/format/ATM tests.
From CMD: run.bat --examples prints examples; run.bat --usage prints the full guide.");
                return 0;
            }
            if (args.Length == 1 && args[0] == "--self-test") return SelfTest.Run();
            return Run(Options.Parse(args));
        }
        catch (OperationCanceledException) { Console.WriteLine("Cancelled. Check NinjaTrader if an order was already submitted."); return 2; }
        catch (Exception ex) { Console.Error.WriteLine("ERROR: " + ex.Message); return 1; }
    }
    private static int Run(Options o)
    {
        string hash = null;
        Console.WriteLine("MODE: " + (o.Confirm ? "CONFIRMED " + o.Mode.ToUpperInvariant() : "PREVIEW ONLY") +
            " | " + o.Account + " | " + o.Instrument + " | ATI port " + o.Port);
        Console.WriteLine("Side: {0} | Entry type: {1} | Entry: {2} | Stop loss: {3} | Target: {4}",
            o.Side, o.EntryType, Options.F(o.Entry), Options.F(o.StopLoss), Options.F(o.Target));
        Console.WriteLine("Near: {0} ticks = {1} points | Approach: {2}", o.NearTicks, Options.F(o.NearTicks * Options.Tick), Rules.Rising(o) ? "from below" : "from above");
        if (!o.DirectMode) Console.WriteLine("ATM: " + o.TemplatePath);
        Console.WriteLine("OIF: " + o.Destination);
        Console.WriteLine(o.Oif());
        if (o.DirectMode) Console.WriteLine("DIRECT " + o.Account + " | Only after a confirmed fill inside bracket:\n" + Direct.Exits(o));
        Console.WriteLine("Log: " + o.LogPath);
        if (!Directory.Exists(o.Root)) throw new DirectoryNotFoundException("NinjaTrader user data root is missing: " + o.Root);
        if (o.Confirm)
        {
            if (!Directory.Exists(o.Incoming)) throw new DirectoryNotFoundException(o.Incoming);
            if (File.Exists(o.Reservation) || File.Exists(o.Destination) || File.Exists(Path.Combine(o.Root, "outgoing", o.EntryId + ".txt")))
                throw new IOException("Trade ID already reserved or used. Check NinjaTrader; do not replay a trade.");
            if (o.DirectMode)
            {
                Direct.Check(o);
                Console.WriteLine("Keep app running. Account " + o.Account + " can be unprotected until both exits are accepted. Ctrl+C while awaiting fill requests cancellation.");
            }
            else
            {
            hash = AtmValidator.Check(o);
            Console.WriteLine("ATM file matches the requested one-lot Price-mode bracket. NinjaTrader runtime acceptance is not verified.");
            Console.WriteLine("WARNING: on trigger this will submit a real order if account is live. Entry may remain working after this app exits. Verify the account, contract, native ATM, and actual protective orders in NinjaTrader.");
            }
            string token = (o.Mode == "live" ? "LIVE ARM " + o.Account + " " : "ARM ") + o.Id;
            if(o.DirectMode && o.Mode=="live")
            {
                if(Console.IsInputRedirected) throw new InvalidOperationException("Live direct arming requires an interactive console.");
                Console.WriteLine("REAL MONEY: Verify account, expiry, flat position, no conflicting orders and both exit prices. Missing updates or rejected exits can leave the position open.");
            }
            Console.Write("Type exactly " + token + " to arm: ");
            if (Console.ReadLine() != token) { Console.WriteLine("Not armed. No OIF created."); return 2; }
            if(o.DirectMode) o.ArmedPlan=Direct.Plan(o);
        }
        else if (!o.DirectMode)
        {
            try { AtmValidator.Check(o); Console.WriteLine("ATM XML check passed."); }
            catch (Exception ex) { Console.WriteLine("PREVIEW: ATM not verified (" + ex.Message + "). Confirmed mode will require a matching template."); }
        }
        Directory.CreateDirectory(o.Journal);
        using (var log = new StreamWriter(new FileStream(o.LogPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = true })
        using (var cancel = new ManualResetEventSlim(false))
        {
            ConsoleCancelEventHandler handler = (s, e) => { e.Cancel = true; cancel.Set(); };
            Console.CancelKeyPress += handler;
            bool submitted = false;
            try
            {
                Log(log, "START " + (o.Confirm ? "ARMED " : "PREVIEW ") + o.Oif());
                using (var reader = new ReaderService(o, cancel))
                {
                    var timer = Stopwatch.StartNew();
                    double nextLog = 0;
                    Console.WriteLine("Reading quotes. Waiting for a change in last price before considering any trigger.");
                    while (!cancel.IsSet && timer.Elapsed.TotalSeconds < o.Timeout)
                    {
                        Quote q = reader.Read();
                        Zone state = Rules.Classify(o, q, reader.Fresh);
                        string line = Format(o, q, state);
                        Console.WriteLine(DateTimeOffset.Now.ToString("HH:mm:ss") + " | " + line);
                        if (timer.Elapsed.TotalSeconds >= nextLog) { Log(log, line); nextLog = timer.Elapsed.TotalSeconds + o.LogInterval; }
                        if (state == Zone.Crossed)
                        {
                            Log(log, "DISARMED: price/spread hit or crossed entry; no OIF created.");
                            Console.WriteLine("Entry already reached/crossed. Stopping without chasing.");
                            return 2;
                        }
                        if (state == Zone.Near)
                        {
                            Log(log, "NEAR " + line);
                            if (!o.Confirm)
                            {
                                Console.WriteLine("PREVIEW: would create this OIF; no order file written.");
                                Log(log, "PREVIEW TRIGGER: NO OIF");
                                return 0;
                            }
                            OifWriter.SubmitOnce(o, () =>
                            {
                                if (cancel.IsSet || timer.Elapsed.TotalSeconds >= o.Timeout) throw new OperationCanceledException();
                                if (o.DirectMode)
                                {
                                    if(!Direct.Authorized(o)) throw new InvalidOperationException("Plan changed after confirmation.");
                                    Direct.Check(o);
                                    if(o.Mode=="live") reader.CheckFlat();
                                }
                                else if (AtmValidator.Check(o) != hash) throw new InvalidDataException("ATM changed after arming.");
                                if (Rules.Classify(o, reader.Read(), reader.Fresh) != Zone.Near) throw new InvalidOperationException("Quote left the eligible zone before dispatch; reservation retained.");
                                if (cancel.IsSet || timer.Elapsed.TotalSeconds >= o.Timeout) throw new OperationCanceledException();
                            });
                            submitted = true;
                            if (o.DirectMode)
                            {
                                Action<string> report = message => {
                                    try { Console.WriteLine(message); } catch(IOException) { }
                                    try { Log(log,message); } catch(IOException) { try { Console.Error.WriteLine("Journal write failed."); } catch(IOException) { } }
                                };
                                report("Direct entry OIF moved. Waiting for fill.");
                                if (!Direct.Manage(o,cancel,report)) return 2;
                            }
                            else
                            {
                            Log(log, "OIF MOVED " + o.Destination);
                            Console.WriteLine("OIF moved to incoming: " + o.Destination);
                            Console.WriteLine("Submission is not acceptance or a fill. No further OIF will be created.");
                            }
                            Monitor(o, reader, log, cancel);
                            return 0;
                        }
                        cancel.Wait(o.PollMs);
                    }
                    Log(log, cancel.IsSet ? "CANCELLED BEFORE DISPATCH" : "ARMING TIMEOUT: NO OIF");
                    Console.WriteLine(cancel.IsSet ? "Cancelled. No OIF created." : "Timed out. No OIF created.");
                    return 2;
                }
            }
            catch (Exception ex)
            {
                Log(log, "ERROR " + ex.Message + " | OIF moved by this process=" + submitted);
                if (submitted || File.Exists(o.Reservation)) Console.Error.WriteLine("URGENT: Check Orders, Positions and both exits immediately. Reservation retained. No automatic retry.");
                throw;
            }
            finally
            {
                Console.CancelKeyPress -= handler;
                if (submitted) Console.WriteLine("Monitoring stopped only; this does not cancel the order or close a position.");
            }
        }
    }
    private static string Format(Options o, Quote q, Zone state)
    {
        return String.Format(Options.C, "{0} | Last: {1} Bid: {2} Ask: {3} | {4} entry: {5} | Target: {6} SL: {7} | Distance: {8} ticks | {9}",
            o.Instrument, Display(q.Last), Display(q.Bid), Display(q.Ask), o.Side, Options.F(o.Entry), Options.F(o.Target), Options.F(o.StopLoss),
            q.Last > 0 ? Math.Abs(Rules.Distance(o, q)).ToString("0", Options.C) : "N/A", state);
    }
    private static string Display(decimal p) { return p > 0 ? Options.F(p) : "N/A"; }
    private static void Log(StreamWriter log, string line)
    {
        log.WriteLine(DateTimeOffset.Now.ToString("o", Options.C) + " | " + line.Replace("\r", " ").Replace("\n", " "));
    }
    private static void Monitor(Options o, ReaderService reader, StreamWriter log, ManualResetEventSlim cancel)
    {
        var timer = Stopwatch.StartNew();
        double next = 0;
        string lastAlert="";
        while (!cancel.IsSet && (o.MonitorSeconds == 0 || timer.Elapsed.TotalSeconds < o.MonitorSeconds))
        {
            if (o.DirectMode)
            {
                string alert=Direct.Warning(o);
                if (alert!=lastAlert)
                {
                    if(alert.Length>0) { Console.Error.WriteLine(alert); Log(log,alert); }
                    lastAlert=alert;
                }
            }
            if (timer.Elapsed.TotalSeconds >= next)
            {
                string status;
                try
                {
                    Quote q = reader.Read();
                    status = "Last=" + Display(q.Last) + " | " + o.EntryId + " | " + reader.OrderStatus();
                }
                catch (Exception ex) { status = "Read error; order state unknown: " + ex.Message; }
                if (o.DirectMode) status += " | " + Direct.Status(o);
                Console.WriteLine("STATUS " + status);
                Log(log, "STATUS " + status);
                next = timer.Elapsed.TotalSeconds + o.LogInterval;
            }
            cancel.Wait(250);
        }
        Log(log, "STATUS MONITOR ENDED (no cancel sent)");
    }
}
