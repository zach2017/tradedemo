using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using NinjaTrader.Client;

namespace MnqReader
{
    internal static class Program
    {
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

        private static int Main(string[] args)
        {
            try
            {
                if (Array.Exists(args, a => a == "--help" || a == "-h"))
                {
                    Console.WriteLine(
                        "MnqReader [--instrument \"MNQ 03-27\"] [--host localhost] [--port 7777]\n" +
                        "          [--watch] [--interval 1] [--timeout 30] [--json]\n" +
                        "Default: retrieve one quote and exit. Interval and timeout are in seconds.");
                    return 0;
                }

                var options = Options.Parse(args);
                return ReadQuotes(options);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        private static int ReadQuotes(Options o)
        {
            using (var stop = new ManualResetEventSlim(false))
            {
                ConsoleCancelEventHandler cancel = (sender, e) =>
                {
                    e.Cancel = true;
                    stop.Set();
                };
                Console.CancelKeyPress += cancel;
                Client client = null;
                bool subscribed = false;

                try
                {
                    Console.Error.WriteLine("Connecting to NinjaTrader at " + o.Host + ":" + o.Port);
                    client = new Client();

                    // SetUp MUST be the first DLL API method when using a custom port.
                    if (client.SetUp(o.Host, o.Port) != 0)
                        throw new InvalidOperationException("SetUp failed. Check the configured host/port.");

                    // Connected(0) suppresses NinjaTrader's popup message.
                    var connectionDeadline = DateTime.UtcNow.AddSeconds(o.Timeout);
                    while (!stop.IsSet && client.Connected(0) != 0)
                    {
                        if (DateTime.UtcNow >= connectionDeadline)
                            throw new TimeoutException("Cannot connect. Verify NinjaTrader is running and ATI is enabled.");
                        stop.Wait(500);
                    }
                    if (stop.IsSet) return 0;

                    if (client.SubscribeMarketData(o.Instrument) != 0)
                        throw new InvalidOperationException("Subscription failed. Check the exact contract name and market data connection.");
                    subscribed = true;

                    Console.Error.WriteLine("Subscribed: " + o.Instrument + ". Waiting for valid last price...");
                    var quoteDeadline = DateTime.UtcNow.AddSeconds(o.Timeout);
                    bool received = false;

                    while (!stop.IsSet)
                    {
                        if (client.Connected(0) != 0)
                            throw new InvalidOperationException("ATI connection lost. Restart after reconnecting.");

                        // MarketData reads prices. Last/Bid/Ask methods would INJECT data, not read it.
                        double last = client.MarketData(o.Instrument, 0);
                        double bid = client.MarketData(o.Instrument, 1);
                        double ask = client.MarketData(o.Instrument, 2);

                        if (!Valid(last))
                        {
                            if (!received && DateTime.UtcNow >= quoteDeadline)
                                throw new TimeoutException("No valid price received. Check the contract, data feed, entitlement and market session.");
                            if (received)
                                Console.Error.WriteLine("Last price unavailable; not emitting a quote.");
                            stop.Wait(received ? o.Interval * 1000 : 250);
                            continue;
                        }

                        received = true;
                        var observed = DateTimeOffset.Now.ToString("o", Culture);
                        if (o.Json)
                        {
                            // Instrument was validated against a restrictive pattern at argument parsing.
                            Console.WriteLine("{{\"instrument\":\"{0}\",\"observedAt\":\"{1}\",\"last\":{2},\"bid\":{3},\"ask\":{4}}}",
                                o.Instrument, observed, Number(last, true), Number(bid, true), Number(ask, true));
                        }
                        else
                        {
                            Console.WriteLine("{0} | {1} | Last: {2} | Bid: {3} | Ask: {4}",
                                observed, o.Instrument, Number(last, false), Number(bid, false), Number(ask, false));
                        }

                        if (!o.Watch) return 0;
                        stop.Wait(o.Interval * 1000);
                    }
                    return 0;
                }
                finally
                {
                    if (client != null)
                    {
                        if (subscribed)
                        {
                            try
                            {
                                if (client.UnsubscribeMarketData(o.Instrument) != 0)
                                    Console.Error.WriteLine("Warning: UnsubscribeMarketData reported an error.");
                            }
                            catch (Exception ex) { Console.Error.WriteLine("Unsubscribe error: " + ex.Message); }
                        }
                        try
                        {
                            if (client.TearDown() != 0)
                                Console.Error.WriteLine("Warning: TearDown reported an error.");
                        }
                        catch (Exception ex) { Console.Error.WriteLine("Disconnect error: " + ex.Message); }
                    }
                    Console.CancelKeyPress -= cancel;
                }
            }
        }

        private static bool Valid(double value)
        {
            return value > 0 && !double.IsNaN(value) && !double.IsInfinity(value) && value != double.MaxValue;
        }

        private static string Number(double value, bool json)
        {
            return Valid(value) ? value.ToString("0.00", Culture) : (json ? "null" : "N/A");
        }

        private sealed class Options
        {
            public string Instrument = "MNQ 03-27";
            public string Host = "localhost";
            public int Port = 7777;
            public int Interval = 1;
            public int Timeout = 30;
            public bool Watch;
            public bool Json;

            public static Options Parse(string[] args)
            {
                var result = new Options();
                for (int i = 0; i < args.Length; i++)
                {
                    string flag = args[i];
                    switch (flag)
                    {
                        case "--instrument": result.Instrument = Next(args, ref i).Trim().ToUpperInvariant(); break;
                        case "--host": result.Host = Next(args, ref i).Trim(); break;
                        case "--port": result.Port = Integer(Next(args, ref i), 1, 65535, flag); break;
                        case "--interval": result.Interval = Integer(Next(args, ref i), 1, 3600, flag); break;
                        case "--timeout": result.Timeout = Integer(Next(args, ref i), 1, 300, flag); break;
                        case "--watch": result.Watch = true; break;
                        case "--json": result.Json = true; break;
                        default: throw new ArgumentException("Unknown argument: " + flag + ". Use --help.");
                    }
                }
                if (!Regex.IsMatch(result.Instrument, @"\AMNQ (0[1-9]|1[0-2])-\d{2}\z"))
                    throw new ArgumentException("Instrument must look like MNQ 03-27 (use the exact expiry displayed in NinjaTrader).");
                if (string.IsNullOrWhiteSpace(result.Host))
                    throw new ArgumentException("Host cannot be empty.");
                return result;
            }
            private static string Next(string[] args, ref int i)
            {
                if (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("Missing value for " + args[i - 1]);
                return args[i];
            }
            private static int Integer(string value, int min, int max, string flag)
            {
                int n;
                if (!int.TryParse(value, NumberStyles.None, Culture, out n) || n < min || n > max)
                    throw new ArgumentException(flag + " must be an integer from " + min + " to " + max);
                return n;
            }
        }
    }
}
