using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace HexSwap
{
    public sealed class Options
    {
        public bool Mayhem {get;set;}
        public bool Aram {get;set;}
        public bool Pinned {get;set;}
        public Options() { Mayhem = true; }
        public bool Enabled(int queue) { return queue == 2400 ? Mayhem : queue == 450 && Aram; }

        public static Options Read(string file)
        {
            if (!File.Exists(file)) return new Options();
            try
            {
                var options = new JavaScriptSerializer().Deserialize<Options>(File.ReadAllText(file));
                if (options != null) return options;
            }
            catch (Exception) { }
            // Avoid accidentally enabling automation after a corrupt settings file.
            return new Options {Mayhem = false};
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file + ".tmp", new JavaScriptSerializer().Serialize(this));
            if (File.Exists(file)) File.Replace(file + ".tmp", file, null);
            else File.Move(file + ".tmp", file);
        }
    }

    // UI operations and continuations run on the dispatcher. Only discovery and I/O leave it.
    internal sealed class Engine : IDisposable
    {
        readonly Func<IClient> discover;
        readonly Options settings;
        IClient client;
        public IHeroAssets Assets { get { return client as IHeroAssets; } }
        bool stopped, accepted;
        int revision, attempts;
        DateTime retryAfter;
        public int Error = -5;
        public int Current, Pending, Queue;
        public int[] Bench = new int[0];
        public string Phase = "";
        public Action Changed = delegate {};
        public Action<string,bool> Log = delegate {};
        public Func<int,string> Name = id => "#" + id;
        public bool Supported { get { return Queue == 450 || Queue == 2400; } }

        public Engine(Func<IClient> discover, Options settings)
        {
            this.discover = discover;
            this.settings = settings;
        }

        void SetRoster(Selection select)
        {
            Champion me = null;
            if (select != null && select.myTeam != null)
                me = select.myTeam.FirstOrDefault(x => x.cellId == select.localPlayerCellId);
            Current = me == null ? 0 : me.championId;
            Bench = select == null || select.benchEnabled == false || select.benchChampions == null
                ? new int[0] : select.benchChampions.Select(x => x.championId)
                    .Where(id => id > 0 && id != Current).Distinct().ToArray();
        }

        async Task MaybeAccept(int queue)
        {
            if (!settings.Enabled(queue) || accepted || attempts >= 2 || DateTime.UtcNow < retryAfter) return;
            ReadyCheck ready = await client.Ready();
            if (stopped || ready == null || ready.state != "InProgress" || ready.playerResponse != "None") return;
            // Revalidate queue and switch after the asynchronous check.
            Flow latest = await client.GameFlow();
            if (stopped || latest == null || latest.phase != "ReadyCheck" ||
                latest.QueueId() != queue || !settings.Enabled(queue)) return;
            attempts++;
            try
            {
                await client.Accept();
                accepted = true;
                Log("已自动接受" + (queue == 2400 ? "海克斯大乱斗" : "普通大乱斗"),false);
            }
            catch (Exception ex)
            {
                var failure = ex as ClientError;
                if (failure != null && failure.Code < 500) attempts = 2;
                retryAfter = DateTime.UtcNow.AddMilliseconds(1200);
                Log("自动接受未确认，请查看客户端",true);
            }
        }

        public async Task Poll()
        {
            if (stopped || Pending != 0) return;
            int serial = revision;
            try
            {
                if (client == null)
                {
                    var next = await Task.Run(discover);
                    if (stopped) { next.Dispose(); return; }
                    client = next;
                }
                var flow = await client.GameFlow();
                if (stopped || serial != revision) return;
                int queue = flow == null ? 0 : flow.QueueId();
                string phase = flow == null ? "None" : flow.phase ?? "None";
                Selection select = null;
                if (phase == "ChampSelect" && (queue == 2400 || queue == 450))
                    select = await client.Select();
                if (stopped || serial != revision) return;
                Error = 0;
                Queue = queue;
                Phase = phase;
                SetRoster(select);
                Changed();
                if (phase == "ReadyCheck") await MaybeAccept(queue);
                else
                {
                    attempts = 0;
                    accepted = false;
                    retryAfter = DateTime.MinValue;
                }
            }
            catch (Exception ex)
            {
                if (stopped || serial != revision) return;
                var failure = ex as ClientError;
                Error = failure == null ? -6 : failure.Code;
                Phase = "";
                Queue = 0;
                SetRoster(null);
                if (Error == 404) { Error = 0; Phase = "None"; }
                else if (client != null) { client.Dispose(); client = null; }
                Changed();
            }
        }

        public async Task<bool> Swap(int id)
        {
            if (stopped || client == null || Pending != 0 || !Supported ||
                Phase != "ChampSelect" || Current <= 0 || !Bench.Contains(id)) return false;
            revision++;
            Pending = id;
            Changed();
            try
            {
                await client.Swap(id);
                // Only confirm the exchange once the new hero belongs to this player's cell.
                foreach (var delay in new[] {0,100,220,400})
                {
                    if (delay != 0) await Task.Delay(delay);
                    if (stopped) return false;
                    var session = await client.Select();
                    if (stopped) return false;
                    SetRoster(session);
                    if (Current == id)
                    {
                        Log("已换到" + Name(id),false);
                        return true;
                    }
                    if (!Bench.Contains(id)) break;
                }
                Log("未确认换到" + Name(id) + "，请查看客户端",true);
            }
            catch (Exception)
            {
                if (!stopped) Log("未能换到" + Name(id) + "，请检查候补席或换人冷却",true);
            }
            finally
            {
                Pending = 0;
                revision++;
                if (!stopped) Changed();
            }
            return false;
        }

        public async Task Run()
        {
            while (!stopped)
            {
                await Poll();
                if (stopped) break;
                await Task.Delay(client == null ? 4000 : Phase == "ChampSelect" ? 180 :
                    Phase == "Matchmaking" || Phase == "ReadyCheck" ? 450 : 1200);
            }
        }

        public void Dispose()
        {
            stopped = true;
            if (client != null) client.Dispose();
        }
    }
}
