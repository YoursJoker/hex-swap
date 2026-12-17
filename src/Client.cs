using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace HexSwap
{
    public class QueueInfo { public int id { get; set; } }
    public class GameData
    {
        public QueueInfo queue { get; set; }
        public int queueId { get; set; }
        public bool isCustomGame { get; set; }
    }
    public class Flow
    {
        public string phase { get; set; }
        public GameData gameData { get; set; }
        public int QueueId()
        {
            if (gameData == null || gameData.isCustomGame) return 0;
            return gameData.queue == null ? gameData.queueId : gameData.queue.id;
        }
    }
    public class ReadyCheck
    {
        public string state { get; set; }
        public string playerResponse { get; set; }
    }
    public class Champion
    {
        public int cellId { get; set; }
        public int championId { get; set; }
    }
    public class Selection
    {
        public int? localPlayerCellId { get; set; }
        public Champion[] myTeam { get; set; }
        public Champion[] benchChampions { get; set; }
        public bool? benchEnabled { get; set; }
    }

    internal interface IClient : IDisposable
    {
        Task<Flow> GameFlow();
        Task<Selection> Select();
        Task<ReadyCheck> Ready();
        Task Accept();
        Task Swap(int id);
    }

    internal class ClientError : Exception
    {
        internal readonly int Code;
        internal ClientError(int code) { Code = code; }
    }

    public sealed class HeroInfo
    {
        public int id { get; set; }
        public string name { get; set; }
        public string description { get; set; }
    }

    internal interface IHeroAssets
    {
        Task<HeroInfo[]> Heroes();
        Task<byte[]> Icon(int id);
    }

    internal sealed class LeagueClient : IClient, IHeroAssets
    {
        readonly HttpClient http;
        const string ChampPath = "/lol-champ-select/v1/session";
        const string ReadyPath = "/lol-matchmaking/v1/ready-check";

        internal LeagueClient(int port, string token)
        {
            // The LCU presents a self-signed certificate on loopback. This handler never
            // follows redirects, uses a proxy, or accepts an external request target.
            var handler = new HttpClientHandler {
                SslProtocols = System.Security.Authentication.SslProtocols.Tls12,
                UseProxy = false, AllowAutoRedirect = false, UseCookies = false, MaxConnectionsPerServer = 6,
                ServerCertificateCustomValidationCallback = (request, cert, chain, errors) =>
                    request.RequestUri.Host == "127.0.0.1" && request.RequestUri.Port == port
            };
            http = new HttpClient(handler) {
                BaseAddress = new Uri("https://127.0.0.1:" + port),
                Timeout = TimeSpan.FromMilliseconds(2000)
            };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("riot:" + token)));
            http.DefaultRequestHeaders.ExpectContinue = false;
        }

        public static IClient Connect()
        {
            int session = Process.GetCurrentProcess().SessionId;
            string command = null, folder = null;
            int parent = 0;
            using (var search = new ManagementObjectSearcher(
                "SELECT CommandLine,ExecutablePath,ParentProcessId FROM Win32_Process " +
                "WHERE Name='LeagueClientUx.exe' AND SessionId=" + session))
            using (var results = search.Get())
            {
                if (results.Count == 0) throw new ClientError(-1);
                if (results.Count > 1) throw new ClientError(-2);
                foreach (ManagementObject row in results)
                using (row)
                {
                    command = row["CommandLine"] as string;
                    folder = Path.GetDirectoryName(row["ExecutablePath"] as string);
                    parent = Convert.ToInt32(row["ParentProcessId"]);
                }
            }
            int port;
            var portMatch = Regex.Match(command ?? "", @"--app-port=(\d+)");
            var tokenMatch = Regex.Match(command ?? "", @"--remoting-auth-token=([^\s""]+)");
            if (tokenMatch.Success && Int32.TryParse(portMatch.Groups[1].Value, out port)
                && port > 0 && port <= 65535)
                return new LeagueClient(port, tokenMatch.Groups[1].Value);

            if (String.IsNullOrEmpty(folder))
            {
                var root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Tencent\LOL", "InstallPath", null) as string;
                if (!String.IsNullOrEmpty(root)) folder = Path.Combine(root, "LeagueClient");
            }
            if (!String.IsNullOrEmpty(folder))
            {
                var path = Path.Combine(folder, "lockfile");
                if (File.Exists(path))
                {
                    string[] fields;
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream))
                        fields = reader.ReadToEnd().Trim().Split(':');
                    if (fields.Length == 5 && fields[0] == "LeagueClient" && fields[1] == parent.ToString()
                        && fields[4] == "https" && fields[3].Length > 0
                        && Int32.TryParse(fields[2], out port) && port > 0 && port <= 65535)
                        return new LeagueClient(port, fields[3]);
                }
            }
            throw new ClientError(String.IsNullOrEmpty(command) ? -3 : -4);
        }

        async Task<T> Get<T>(string path)
        {
            using (var response = await http.GetAsync(path).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode) throw new ClientError((int)response.StatusCode);
                var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new JavaScriptSerializer().Deserialize<T>(json.TrimStart('\uFEFF'));
            }
        }

        async Task Post(string path)
        {
            using (var response = await http.PostAsync(path, null).ConfigureAwait(false))
                if (!response.IsSuccessStatusCode) throw new ClientError((int)response.StatusCode);
        }

        public Task<HeroInfo[]> Heroes() { return Get<HeroInfo[]>("/lol-game-data/assets/v1/champion-summary.json"); }
        public Task<byte[]> Icon(int id)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException("id");
            return http.GetByteArrayAsync("/lol-game-data/assets/v1/champion-icons/" + id + ".png");
        }
        public Task<Flow> GameFlow() { return Get<Flow>("/lol-gameflow/v1/session"); }
        public Task<Selection> Select() { return Get<Selection>(ChampPath); }
        public Task<ReadyCheck> Ready() { return Get<ReadyCheck>(ReadyPath); }
        public Task Accept() { return Post(ReadyPath + "/accept"); }
        public Task Swap(int id)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException("id");
            return Post(ChampPath + "/bench/swap/" + id);
        }
        public void Dispose() { http.Dispose(); }
    }
}
