using System;
using System.Linq;
using System.Text;
using System.Xml.Linq;

internal static class SelfTest
{
    private static void Check(bool value, string name)
    {
        if (!value) throw new Exception("Self-test failed: " + name);
        Console.WriteLine("PASS " + name);
    }
    private static Options Opt(string side, string type)
    {
        return Options.Parse(new[] { "--side", side, "--start", "26600", "--stop", side == "buy" ? "27700" : "25500",
            "--stop-loss", side == "buy" ? "26599" : "26601", "--entry-type", type, "--id", "test01" });
    }
    private static Quote Q(decimal p) { return new Quote { Last = p, Bid = p - 0.25m, Ask = p + 0.25m }; }
    private static void Reject(Action a, string name)
    {
        bool rejected = false;
        try { a(); } catch (ArgumentException) { rejected = true; } catch (System.IO.InvalidDataException) { rejected = true; }
        Check(rejected, name);
    }
    public static int Run()
    {
        var args = new[] {"--mode","direct","--side","buy","--entry","27750","--target","27760","--stop-loss","27748","--id","demo"};
        var d = Options.Parse(args);
        Check(d.Oif()=="PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;27750.00;DAY;;PROX_demo_E;;","direct entry");
        Check(Direct.Exits(d)=="PLACE;Sim101;MNQ 03-27;SELL;1;STOPMARKET;;27748.00;DAY;PROX_demo_OCO;PROX_demo_S;;\r\nPLACE;Sim101;MNQ 03-27;SELL;1;LIMIT;27760.00;;DAY;PROX_demo_OCO;PROX_demo_T;;","linked exits");
        Check(Direct.Decision(d,"Working;0;0")=="wait" && Direct.Decision(d,"Filled;1;27750.25")=="exits","fill gating");
        Check(Direct.Decision(d,"Filled;1;27760")=="unsafe" && Direct.Decision(d,"Cancelled;0;0")=="closed","unsafe or cancelled");
        var liveArgs=args.Concat(new[]{"--account-mode","live","--account","Example123","--confirm"}).ToArray();
        var live=Options.Parse(liveArgs);
        Check(!Direct.Authorized(live),"unarmed live direct blocked");
        live.ArmedPlan=Direct.Plan(live);
        Check(Direct.Authorized(live) && live.MonitorSeconds==0,"armed direct plan");
        Check(live.Oif().Split(';')[1]=="Example123" && Direct.Exits(live).Split('\n').All(line=>line.Split(';').Length==13 && line.Split(';')[1]=="Example123"),"consistent account across three orders");
        var liveSell=Options.Parse(new[]{"--mode","direct","--account-mode","live","--account","Example123","--side","sell","--entry","27750","--stop-loss","27752","--target","27740"});
        Check(!liveSell.Confirm && Direct.Exits(liveSell).Split('\n').All(line=>line.StartsWith("PLACE;Example123;MNQ 03-27;BUY;1;")),"sell preview and exit routing");
        Check(Direct.Decision(live,"Filled;1;27748")=="unsafe" && Direct.Decision(live,"Filled;0;27750")=="unsafe","invalid live fills blocked");
        live.Account="Changed";
        Check(!Direct.Authorized(live),"changed account blocked");
        Reject(()=>Options.Parse(args.Concat(new[]{"--account-mode","live"}).ToArray()),"missing account");
        Reject(()=>Options.Parse(args.Concat(new[]{"--account-mode","live","--account","Sim101"}).ToArray()),"simulation account in live mode");
        Reject(()=>Options.Parse(args.Concat(new[]{"--atm","Test"}).ToArray()),"no direct ATM");
        Reject(()=>Options.Parse(args.Concat(new[]{"--account-mode","live","--account","Example;bad"}).ToArray()),"account delimiter rejected");
        args[3]="sell"; args[7]="27740"; args[9]="27752";
        Check(Direct.Exits(Options.Parse(args)).Contains(";BUY;1;LIMIT;27740.00;"),"short exits");
        var buy = Opt("buy", "stop");
        var sell = Opt("sell", "stop");
        Check(Rules.Classify(buy, Q(26592.50m), true) == Zone.Near, "buy stop at exactly 30 ticks");
        Check(Rules.Classify(buy, Q(26592.25m), true) == Zone.Waiting, "buy stop at 31 ticks");
        Check(Rules.Classify(sell, Q(26607.50m), true) == Zone.Near, "sell stop at exactly 30 ticks");
        Check(Rules.Classify(sell, Q(26607.75m), true) == Zone.Waiting, "sell stop at 31 ticks");
        Check(Rules.Classify(buy, Q(26600m), true) == Zone.Crossed, "entry reached");
        Check(Rules.Classify(buy, Q(26599.75m), true) == Zone.Crossed, "ask reached entry");
        Check(Rules.Classify(sell, Q(26600.25m), true) == Zone.Crossed, "bid reached entry");
        Check(Rules.Classify(buy, Q(26595m), false) == Zone.Stale, "stale quote blocked");
        Check(Rules.Classify(buy, new Quote(), true) == Zone.Invalid, "missing quote blocked");
        Check(Rules.Classify(Opt("buy", "limit"), Q(26607.50m), true) == Zone.Near, "buy limit from above");
        Check(Rules.Classify(Opt("sell", "limit"), Q(26592.50m), true) == Zone.Near, "sell limit from below");
        Check(buy.Oif() == "PLACE;Sim101;MNQ 03-27;BUY;1;STOPMARKET;;26600.00;DAY;;PROX_test01_E;My_MNQ_Bracket;PROX_test01_ATM", "exact stop OIF");
        Check(Opt("buy", "limit").Oif().Contains(";LIMIT;26600.00;;DAY;"), "limit OIF field positions");
        Check(buy.Oif().Split(';').Length == 13, "13 OIF fields");
        Check(Rules.QuotePrice(double.MaxValue) == 0, "invalid price sentinel");
        Reject(() => Options.Price("26600.10", "price"), "off-tick price rejected");
        Reject(() => Options.Parse(new[] { "--side", "buy", "--start", "26600", "--stop", "26500", "--stop-loss", "26599" }), "wrong target side rejected");
        Reject(() => Options.Parse(new[] { "--side", "buy", "--start", "26600", "--stop", "27700", "--stop-loss", "26599", "--account", "1102684" }), "non-sim account rejected without live mode");
        Reject(() => Options.Parse(new[] { "--side", "buy", "--start", "26600", "--stop", "27700", "--stop-loss", "26599", "--confirm" }), "confirmed mode requires ID");
        var a = new XElement("AtmStrategy", new XElement("Template", buy.Atm),
            new XElement("CalculationMode", "Price"), new XElement("TimeInForce", "Day"),
            new XElement("EntryQuantity", 1), new XElement("DefaultQuantity", 1),
            new XElement("Brackets", new XElement("Bracket", new XElement("Quantity", 1),
                new XElement("StopLoss", "26599"), new XElement("Target", "27700"))));
        foreach (var n in new[] {"IsChase","IsChaseIfTouched","IsTargetChase","ReverseAtStop","ReverseAtTarget","UseMitForProfit","UseStopLimitForStopLossOrders"})
            a.Add(new XElement(n, "false"));
        var xml = new XElement("NinjaTrader", a);
        AtmValidator.Validate(buy, Encoding.UTF8.GetBytes(xml.ToString()));
        Check(true, "matching ATM");
        a.Element("Brackets").Element("Bracket").Element("Target").Value = "27701";
        Reject(() => AtmValidator.Validate(buy, Encoding.UTF8.GetBytes(xml.ToString())), "mismatched ATM rejected");
        Console.WriteLine("Offline tests passed. No NinjaTrader connection or file submission.");
        return 0;
    }
}
