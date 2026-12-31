using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

internal static class Direct
{
    public static string Stop(Options o) { return "PROX_" + o.Id + "_S"; }
    public static string Target(Options o) { return "PROX_" + o.Id + "_T"; }
    public static string Exits(Options o)
    {
        string head = "PLACE;" + o.Account + ";" + o.Instrument + ";" + (o.Side == "BUY" ? "SELL" : "BUY") + ";1;";
        string link = ";DAY;PROX_" + o.Id + "_OCO;";
        return head + "STOPMARKET;;" + Options.F(o.StopLoss) + link + Stop(o) + ";;\r\n" +
               head + "LIMIT;" + Options.F(o.Target) + ";" + link + Target(o) + ";;";
    }
    public static string Plan(Options o)
    {
        return o.Mode + "|" + o.Root + "|" + o.Oif() + "|" + Exits(o);
    }
    public static bool Authorized(Options o)
    {
        return o.DirectMode && o.Confirm && o.ArmedPlan == Plan(o) &&
            ((o.Mode == "sim" && o.Account == "Sim101") ||
             (o.Mode == "live" && !String.IsNullOrWhiteSpace(o.Account) &&
              !o.Account.StartsWith("Sim",StringComparison.OrdinalIgnoreCase) &&
              !o.Account.StartsWith("Playback",StringComparison.OrdinalIgnoreCase)));
    }
    static string FileFor(Options o, string id) { return Path.Combine(o.Root,"outgoing",id+".txt"); }
    public static void Check(Options o)
    {
        foreach (string tag in new[]{"cancel","exits"})
            if (File.Exists(Path.Combine(o.Journal,o.Id+"."+tag+".reserved")) ||
                File.Exists(Path.Combine(o.Incoming,"oif_direct_"+tag+"_"+o.Id+".txt")))
                throw new IOException("Existing direct files for ID " + o.Id);
        if (!Directory.Exists(Path.Combine(o.Root,"outgoing"))) throw new IOException("Missing outgoing folder.");
        foreach (string id in new[]{o.EntryId,Stop(o),Target(o)})
            if (File.Exists(FileFor(o,id))) throw new IOException("Existing order update for " + id);
    }
    static string Read(Options o, string id)
    {
        try
        {
            using (var file = new FileStream(FileFor(o,id), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var reader = new StreamReader(file)) return reader.ReadToEnd().Trim();
        }
        catch(IOException) { return ""; }
        catch(UnauthorizedAccessException) { return ""; }
    }
    public static string Decision(Options o, string raw)
    {
        string[] f=raw.Split(';');
        int qty;
        decimal avg;
        if(f.Length!=3 || !int.TryParse(f[1].Trim(),NumberStyles.None,Options.C,out qty)) return "wait";
        string state=f[0].Trim().ToUpperInvariant();
        if(qty==0 && (state=="REJECTED" || state=="CANCELLED" || state=="CANCELED")) return "closed";
        if(state!="FILLED") return "wait";
        if(qty!=1 || !decimal.TryParse(f[2].Trim(),NumberStyles.AllowDecimalPoint,Options.C,out avg) ||
           avg%Options.Tick!=0 || avg<=Math.Min(o.StopLoss,o.Target) || avg>=Math.Max(o.StopLoss,o.Target)) return "unsafe";
        return "exits";
    }
    static void Send(Options o,string tag,string body)
    {
        if(!Authorized(o)) throw new InvalidOperationException("Direct mode guard failed.");
        string path=Path.Combine(o.Journal,o.Id+"."+tag+".reserved");
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            var bytes=Encoding.ASCII.GetBytes(body+"\r\n");
            stream.Write(bytes,0,bytes.Length);
            stream.Flush(true);
        }
        string temp=Path.Combine(o.Journal,Guid.NewGuid().ToString("N")+".tmp");
        File.Copy(path,temp);
        File.Move(temp,Path.Combine(o.Incoming,"oif_direct_"+tag+"_"+o.Id+".txt"));
    }
    public static string Status(Options o)
    {
        return "entry=["+Read(o,o.EntryId)+"] stop=["+Read(o,Stop(o))+"] target=["+Read(o,Target(o))+"]";
    }
    static string State(string raw)
    {
        var f=raw.Split(';');
        if(f.Length!=3) return "UNKNOWN";
        string name=f[0].Trim().ToUpperInvariant();
        return name=="CANCELED" ? "CANCELLED" : name;
    }
    public static string Warning(Options o)
    {
        string s=State(Read(o,Stop(o))), t=State(Read(o,Target(o)));
        if((s=="FILLED" && t=="CANCELLED") || (t=="FILLED" && s=="CANCELLED") || (Active(s)&&Active(t))) return "";
        return "URGENT: Check exits and position on "+o.Account+" now. Stop="+s+" Target="+t;
    }
    static bool Active(string state) { return state=="WORKING" || state=="ACCEPTED" || state=="TRIGGERPENDING"; }
    public static bool Manage(Options o, ManualResetEventSlim cancel, Action<string> report)
    {
        var timer=Stopwatch.StartNew();
        double next=0, requested=-1, missing=-1;
        bool warned=false;
        while(true)
        {
            string raw=Read(o,o.EntryId);
            string action=Decision(o,raw);
            if(action=="closed") { report("Entry ended without a fill: "+raw); return false; }
            if(action=="unsafe") throw new IOException("Reported fill is invalid or outside bracket. No exits sent. Check Orders and Positions immediately for " + o.Account + ".");
            if(action=="exits")
            {
                Send(o,"exits",Exits(o));
                report("Fill "+raw+" | OCO exits delivered. Checking both orders.");
                break;
            }
            double elapsed=timer.Elapsed.TotalSeconds;
            if (raw.Length==0 || State(raw)=="UNKNOWN")
            {
                if (missing<0) missing=elapsed;
            }
            else missing=-1;
            bool lost = missing>=0 && elapsed-missing>=5;
            if (lost && !warned)
            {
                warned=true;
                report("URGENT: No readable entry state for 5 seconds. Check orders and position immediately.");
            }
            if(requested<0 && (cancel.IsSet || elapsed>=o.WaitSeconds || (lost && o.Mode=="live")))
            {
                try { Send(o,"cancel","CANCEL;;;;;;;;;;"+o.EntryId+";;"); }
                catch(Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { report("URGENT: cancellation delivery uncertain. Check NinjaTrader immediately. "+ex.Message); }
                requested=elapsed;
                report("Cancellation attempted. Watching for a fill or cancellation for 30 seconds.");
            }
            if(requested>=0 && elapsed-requested>=30) throw new IOException("Entry outcome unknown. Check Orders and Positions immediately for " + o.Account + ".");
            if(elapsed>=next) { report("Waiting for entry fill ["+raw+"]"); next=elapsed+o.LogInterval; }
            Thread.Sleep(100);
        }
        timer.Restart();
        warned=false;
        while(timer.Elapsed.TotalSeconds<30)
        {
            string s=State(Read(o,Stop(o))), t=State(Read(o,Target(o)));
            if((Active(s)&&Active(t)) || (s=="FILLED" && t=="CANCELLED") || (t=="FILLED" && s=="CANCELLED"))
            { report(Status(o)); return true; }
            if(!warned && timer.Elapsed.TotalSeconds>=2)
            {
                report("URGENT: exits still unconfirmed. Inspect the position now. "+Status(o));
                warned=true;
            }
            if(s=="REJECTED" || t=="REJECTED" || (s=="FILLED" && t=="FILLED")) break;
            Thread.Sleep(100);
        }
        throw new IOException("Exit pair unconfirmed or failed. Check Orders and Positions immediately for " + o.Account + ". "+Status(o));
    }
}
