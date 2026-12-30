using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace JungleDraft {
    sealed class Snapshot {
        internal Player Player;
        internal string Status="Looking for League";
        internal bool Connected;
        internal Draft Draft=new Draft();
        internal Dictionary<int,Mastery> Masteries;
        internal string Phase="";
    }
    sealed class League {
        internal string LastFailure {get;private set;}
        static League() {ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;}
        const string PhasePath="/lol-gameflow/v1/gameflow-phase";
        const string PlayerPath="/lol-summoner/v1/current-summoner";
        const string DraftPath="/lol-champ-select/v1/session";
        const string MasteryPath="/lol-champion-mastery/v1/local-player/champion-mastery";
        static readonly X509Certificate2 Riot=new X509Certificate2(Resources.Bytes("riot.cer"));
        static bool CheckCertificate(object sender,X509Certificate cert,X509Chain original,SslPolicyErrors errors) {
            if(cert==null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors)!=0) return false;
            using(var certificate=new X509Certificate2(cert))
            using(var chain=new X509Chain()) {
                chain.ChainPolicy.ExtraStore.Add(Riot);
                chain.ChainPolicy.VerificationFlags=X509VerificationFlags.AllowUnknownCertificateAuthority;
                chain.ChainPolicy.RevocationMode=X509RevocationMode.NoCheck;
                return chain.Build(certificate) && chain.ChainElements.Count>1 &&
                    chain.ChainElements[chain.ChainElements.Count-1].Certificate.RawData.SequenceEqual(Riot.RawData);
            }
        }
        static IEnumerable<string> Locations() {
            foreach(string name in new[]{"LeagueClientUx","LeagueClient"}) {
                foreach(Process p in Process.GetProcessesByName(name)) {
                    string folder=null;
                    using(p) try {folder=Path.GetDirectoryName(p.MainModule.FileName);} catch { }
                    if(folder!=null) yield return folder;
                }
            }
            var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Riot Games\Metadata\league_of_legends.live\league_of_legends.live.product_settings.yaml");
            string[] lines=null;
            try {if(File.Exists(file)) lines=File.ReadAllLines(file);} catch { }
            if(lines!=null) foreach(var s in lines) if(s.StartsWith("product_install_full_path:",StringComparison.Ordinal)) {
                var folder=s.Substring(s.IndexOf(':')+1).Trim().Trim('"','\'').Replace('/','\\');
                if(folder.Length>3 && folder[1]==':') yield return folder;
            }
            yield return @"C:\Riot Games\League of Legends";
        }
        internal static string Find() => Locations().Select(d=>Path.Combine(d,"lockfile")).FirstOrDefault(File.Exists);
        sealed class Connection {
            readonly string auth;
            readonly int port;
            internal Connection(string path) {
                using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(f)) {
                    if(f.Length>1024) throw new InvalidDataException();
                    string[] fields=reader.ReadToEnd().Trim().Split(':');
                    if(fields.Length!=5 || fields[4]!="https" || !int.TryParse(fields[2],out port) || port<1 || port>65535 || fields[3].Length<1)
                        throw new InvalidDataException();
                    auth="Basic "+Convert.ToBase64String(Encoding.UTF8.GetBytes("riot:"+fields[3]));
                }
            }
            internal string Get(string path) {
                if(path!=PhasePath && path!=DraftPath && path!=MasteryPath && path!=PlayerPath) throw new InvalidOperationException();
                var r=(HttpWebRequest)WebRequest.Create("https://127.0.0.1:"+port+path);
                r.Method="GET"; r.AllowAutoRedirect=false; r.Proxy=null;
                r.Timeout=2200; r.ReadWriteTimeout=2200;
                r.ServerCertificateValidationCallback=CheckCertificate;
                r.Headers[HttpRequestHeader.Authorization]=auth;
                try {
                    using(var response=(HttpWebResponse)r.GetResponse())
                    using(var sr=new StreamReader(response.GetResponseStream())) {
                        if(response.StatusCode!=HttpStatusCode.OK) throw new InvalidDataException();
                        return sr.ReadToEnd();
                    }
                } catch(WebException e) {
                    using(var error=e.Response as HttpWebResponse) {
                        if(error!=null && error.StatusCode==HttpStatusCode.NotFound && (path==DraftPath || path==PlayerPath)) return null;
                    }
                    throw;
                }
            }
        }
        Connection connection;
        Dictionary<int,Mastery> mastery;
        DateTime nextMastery;
        bool drafting;
        string owner;
        void ClearPlayer(){
            mastery=null;owner=null;drafting=false;nextMastery=DateTime.MinValue;
        }
        internal Snapshot ReadSession(Func<string,string> get) {
            var result=new Snapshot();
            var player=Player.Read(get(PlayerPath));
            if(player==null) {ClearPlayer();result.Status="Waiting for sign-in";return result;}
            if(owner!=player.Key){ClearPlayer();owner=player.Key;}
            result.Player=player;
            result.Phase=get(PhasePath).Trim().Trim('"');
            result.Connected=true;
            result.Status="League connected";
            if(result.Phase=="ChampSelect") {
                var raw=get(DraftPath);
                if(raw!=null) {
                    result.Draft=Parse.Read(raw);
                    result.Status="Champ select";
                } else result.Status="Waiting for draft data";
            }
            if(DateTime.UtcNow>=nextMastery || (result.Draft.Active && !drafting)) {
                // Bracket every refresh with identity reads. An in-flight switch
                // cannot bind the previous player's cached data to the next player.
                try {mastery=Parse.Masteries(get(MasteryPath),owner);} catch {mastery=null;}
                var confirmed=Player.Read(get(PlayerPath));
                if(confirmed?.Key!=owner) {
                    ClearPlayer();return new Snapshot{Status="Switching account"};
                }
                result.Player=confirmed;
                nextMastery=DateTime.UtcNow.AddSeconds(mastery==null ? 10 : 120);
            }
            drafting=result.Draft.Active;
            result.Masteries=mastery;
            return result;
        }
        internal Snapshot Poll() {
            try {
                if(connection==null) {
                    var lockfile=Find();
                    if(lockfile==null)return new Snapshot{Status="League offline"};
                    connection=new Connection(lockfile);
                }
                var result=ReadSession(connection.Get);
                if(!result.Connected)connection=null;
                return result;
            } catch(Exception e) {
                LastFailure=e.GetType().Name+" "+(e as WebException)?.Status+" "+e.InnerException?.GetType().Name+" "+e.InnerException?.StackTrace;
                connection=null; ClearPlayer();
                return new Snapshot{Status=e is WebException && ((WebException)e).Status==WebExceptionStatus.TrustFailure ?
                    "Certificate check failed" : "Reconnecting to League"};
            }
        }
    }
}
