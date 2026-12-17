using System;
using System.IO;
using System.Threading.Tasks;
using HexSwap;

class Tests : Demo
{
    int accepts,swaps;
    bool unavailable,failAccept;
    Action onCheck;
    TaskCompletionSource<bool> pending;
    public override Task Accept()
    {
        accepts++;
        if (failAccept) throw new ClientError(409);
        return base.Accept();
    }
    public override Task<ReadyCheck> Ready()
    {
        if (onCheck != null) onCheck();
        return base.Ready();
    }
    public override async Task Swap(int id)
    {
        swaps++;
        if (pending != null) await pending.Task;
        if (unavailable) { Heroes = new[] {103,99}; return; }
        await base.Swap(id);
    }
    static void Assert(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }
    async Task Run()
    {
        var prefs = new Options();
        Assert(prefs.Mayhem && !prefs.Aram,"defaults");
        var config = Path.GetTempFileName();
        try {
            prefs.Save(config);
            var saved = Options.Read(config);
            Assert(saved.Mayhem && !saved.Aram,"save and reload");
            File.WriteAllText(config,"{");
            Assert(!Options.Read(config).Mayhem,"corrupt config fails closed");
        } finally { File.Delete(config); }
        var queue = Session.gameData.queue;
        using (var app = new Engine(() => this,prefs))
        {
            Session.phase="ReadyCheck";
            queue.id=450; await app.Poll();
            Assert(accepts==0,"regular ARAM off");
            queue.id=420; await app.Poll();
            queue.id=0; await app.Poll();
            Assert(accepts==0,"ranked and unknown ignored");
            queue.id=2400;
            Check.playerResponse="Accepted"; await app.Poll();
            Check.playerResponse="Declined"; await app.Poll();
            Check.playerResponse="None"; Check.state="Completed"; await app.Poll();
            Assert(accepts==0,"previous responses and ended checks ignored");
            Check.state="InProgress";
            onCheck=()=>prefs.Mayhem=false; await app.Poll();
            prefs.Mayhem=true; onCheck=()=>queue.id=450; await app.Poll();
            Assert(accepts==0,"queue or switch changed while waiting");
            queue.id=2400; onCheck=null;
            await app.Poll(); await app.Poll();
            Assert(accepts==1,"mayhem accepted once");
            Session.phase="Matchmaking"; await app.Poll();
            Session.phase="ReadyCheck"; queue.id=450; prefs.Aram=true;
            await app.Poll();
            Assert(accepts==2,"regular opt-in on next match");
            Session.phase="Matchmaking"; await app.Poll();
            Session.phase="ReadyCheck"; failAccept=true;
            await app.Poll(); await app.Poll();
            Assert(accepts==3,"no retry on 409");
            Session.phase="ChampSelect"; queue.id=420; await app.Poll();
            Assert(!await app.Swap(81) && swaps==0 && app.Bench.Length==0,"no swaps in ranked");
            queue.id=450; await app.Poll();
            Assert(!await app.Swap(1000) && swaps==0,"invalid hero rejected");
            pending=new TaskCompletionSource<bool>();
            var first=app.Swap(81);
            Assert(!await app.Swap(99) && swaps==1,"concurrent click rejected");
            pending.SetResult(true);
            Assert(await first && app.Current==81 && app.Bench[0]==103,"swap and refresh");
            unavailable=true; queue.id=2400; await app.Poll();
            Assert(!await app.Swap(222) && app.Pending==0,"teammate took the hero");
            Session.phase="InProgress"; await app.Poll();
            Assert(app.Current==0 && app.Bench.Length==0,"cleared after selection");
        }
        bool fail=true;
        using (var app = new Engine(()=> { if (fail) throw new ClientError(-3); return this; },prefs))
        {
            await app.Poll(); Assert(app.Error==-3,"access diagnostic");
            fail=false; await app.Poll(); Assert(app.Error==0,"reconnected");
        }
    }
    static void Main(string[] args)
    {
        if (args.Length==2 && args[0]=="--fixture")
        {
            try
            {
                using (var client = new LeagueClient(Int32.Parse(args[1]),"fixture"))
                {
                    var entry=client.Heroes().GetAwaiter().GetResult()[0];
                    Assert(entry.id==103 && entry.description=="阿狸","HTTPS localized champion summary");
                    var png=client.Icon(entry.id).GetAwaiter().GetResult();
                    Assert(png.Length>1000 && png[0]==137,"HTTPS champion PNG");
                    var engine = new Engine(()=>client,new Options());
                    engine.Poll().GetAwaiter().GetResult();
                    Assert(engine.Error==0 && engine.Phase=="ReadyCheck","HTTPS ready check");
                    engine.Poll().GetAwaiter().GetResult();
                    Assert(engine.Bench.Length==1 && engine.Current==103,"HTTPS roster");
                    Assert(engine.Swap(81).GetAwaiter().GetResult(),"HTTPS swap and verify");
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.GetType().Name + " " + e.HResult);
                Console.Error.WriteLine(e.Message);
                Environment.ExitCode=1;
            }
            return;
        }
        if (args.Length>0 && args[0]=="--probe")
        {
            try
            {
                using (var c=LeagueClient.Connect()) {
                    Console.WriteLine("LCU phase: " + c.GameFlow().GetAwaiter().GetResult().phase);
                }
            }
            catch (ClientError e) { Console.WriteLine("LCU status: " + e.Code); }
            catch (Exception e) { Console.WriteLine(e.GetType().Name); }
            return;
        }
        new Tests().Run().GetAwaiter().GetResult();
    }
}
