using System;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Web.Script.Serialization;
using NinjaTrader.Client;

// A one-shot, read-only query helper. It never calls Command, ConfirmOrders, or price-injection methods.
internal static class Program
{
    private static int Main(string[] args)
    {
        Client c = null;
        try
        {
            if (args.Length != 7)
                throw new ArgumentException("Arguments: port account instrument entryId strategyId knownStopIds knownTargetIds");
            int port;
            if (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535)
                throw new ArgumentException("Bad port.");
            string account = args[1], instrument = args[2], entry = args[3], strategy = args[4];
            c = new Client();
            if (c.SetUp("localhost", port) != 0) throw new InvalidOperationException("SetUp failed.");
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (c.Connected(0) != 0)
            {
                if (DateTime.UtcNow >= deadline) throw new InvalidOperationException("ATI not connected.");
                Thread.Sleep(100);
            }

            bool present = strategy.Length > 0 && Split(c.Strategies(account)).Contains(strategy, StringComparer.Ordinal);
            var stops = Split(args[5]).Concat(present ? Split(c.StopOrders(strategy)) : new string[0]).Distinct().ToArray();
            var targets = Split(args[6]).Concat(present ? Split(c.TargetOrders(strategy)) : new string[0]).Distinct().ToArray();
            var result = new
            {
                status = "ati_observed",
                port,
                observedAt = DateTimeOffset.Now.ToString("o"),
                account,
                instrument,
                accountInstrumentPositionRaw = c.MarketPosition(instrument, account),
                accountAverageEntryRaw = SafeNumber(c.AvgEntryPrice(instrument, account)),
                strategyId = strategy,
                strategyIdFound = present,
                strategyPositionRaw = present ? (int?)c.StrategyPosition(strategy) : null,
                entryOrder = GetOrder(c, entry),
                stopOrders = stops.Select(id => GetOrder(c, id)).ToArray(),
                targetOrders = targets.Select(id => GetOrder(c, id)).ToArray(),
                note = "Values are ATI reads, not proof of account validity or working prices. An absent order is unknown."
            };
            Console.WriteLine(new JavaScriptSerializer().Serialize(result));
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        finally { if (c != null) { try { c.TearDown(); } catch { } } }
    }
    private static string[] Split(string s) { return (s ?? "").Split(new[] {'|'}, StringSplitOptions.RemoveEmptyEntries); }
    private static double? SafeNumber(double d) { return double.IsNaN(d) || double.IsInfinity(d) || d == double.MaxValue ? (double?)null : d; }
    private static object GetOrder(Client c, string id)
    {
        string state = c.OrderStatus(id);
        if (string.IsNullOrEmpty(state)) return new { id, state = "unknown", filled = (int?)null, averageFill = (double?)null };
        return new { id, state, filled = (int?)c.Filled(id), averageFill = SafeNumber(c.AvgFillPrice(id)) };
    }
}
