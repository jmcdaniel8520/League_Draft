using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace JungleDraft {
    sealed class Player {
        // Only the on-screen Riot ID and a non-reversible file key leave this parser.
        public sealed class Identity {
            public string puuid {get;set;}
            public string gameName {get;set;}
            public string tagLine {get;set;}
        }
        internal readonly string Key, Label;
        internal Player(string key,string label) { Key=key;Label=label; }
        internal static string KeyFor(string id) {
            if(string.IsNullOrWhiteSpace(id) || id.Length>256 || id.Trim('0','-',' ').Length==0) return null;
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("League Draft/account/"+id.Trim()))).Replace("-","");
        }
        internal static Player Read(string json) {
            if(string.IsNullOrWhiteSpace(json))return null;
            var data=new JavaScriptSerializer().Deserialize<Identity>(json);
            string key=KeyFor(data?.puuid);
            if(key==null)return null;
            string name=(data.gameName??"").Trim(),tag=(data.tagLine??"").Trim();
            string label=name.Length==0?"League player":name+(tag.Length>0?"#"+tag:"");
            label=new string(label.Where(c=>!char.IsControl(c)).Take(70).ToArray());
            return new Player(key,label);
        }
    }

    sealed class SavedProfile {
        internal Player Player;
        internal DateTime At;
        internal Dictionary<int,Mastery> Values;
    }
    sealed class ProfileStore {
        readonly string folder;
        internal ProfileStore(string folder){this.folder=folder;}
        static readonly byte[] purpose=Encoding.UTF8.GetBytes("League Draft/mastery/v1");
        static bool Valid(string key)=>key!=null && key.Length==64 && key.All(Uri.IsHexDigit);
        string ProfilePath(string key) {
            if(!Valid(key))throw new ArgumentException("Invalid profile key.");
            return Path.Combine(folder,key+".profile");
        }
        internal bool Remembered(string key)=>Valid(key)&&File.Exists(ProfilePath(key));
        static void WriteLocal(string path,byte[] data) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(temp,data);
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            } finally { if(File.Exists(temp))File.Delete(temp); }
        }
        internal void Remember(Player player,Dictionary<int,Mastery> values) {
            if(player==null || values==null || values.Count==0)throw new InvalidOperationException("No synced mastery.");
            using(var mem=new MemoryStream())using(var w=new BinaryWriter(mem,Encoding.UTF8,true)){
                w.Write(1);w.Write(player.Key);w.Write(player.Label);w.Write(DateTime.UtcNow.Ticks);
                w.Write(values.Count);
                foreach(var row in values){w.Write(row.Key);w.Write(row.Value.Level);w.Write(row.Value.Points);}
                w.Flush();
                var sealedData=ProtectedData.Protect(mem.ToArray(),purpose,DataProtectionScope.CurrentUser);
                WriteLocal(ProfilePath(player.Key),sealedData);
            }
        }
        internal void Forget(string key)=>File.Delete(ProfilePath(key));
        SavedProfile Load(string path) {
            var info=new FileInfo(path);
            if(info.Length>256000 || (info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            var data=ProtectedData.Unprotect(File.ReadAllBytes(path),purpose,DataProtectionScope.CurrentUser);
            using(var r=new BinaryReader(new MemoryStream(data))) {
                if(r.ReadInt32()!=1)return null;
                var player=new Player(r.ReadString(),r.ReadString());
                if(!Valid(player.Key)||player.Key!=Path.GetFileNameWithoutExtension(path))return null;
                var when=new DateTime(r.ReadInt64(),DateTimeKind.Utc);
                int count=r.ReadInt32();
                if(count<1 || count>2000)return null;
                var map=new Dictionary<int,Mastery>();
                for(int i=0;i<count;i++) {
                    int id=r.ReadInt32(),level=r.ReadInt32();long points=r.ReadInt64();
                    if(id<=0||level<0||points<0)return null;
                    map.Add(id,new Mastery(level,points));
                }
                return new SavedProfile{Player=player,At=when,Values=map};
            }
        }
        internal List<SavedProfile> All() {
            var result=new List<SavedProfile>();
            if(Directory.Exists(folder))foreach(var file in Directory.GetFiles(folder,"*.profile")) {
                try {var profile=Load(file);if(profile!=null)result.Add(profile);}
                catch(Exception e) when(e is CryptographicException || e is IOException || e is ArgumentException || e is UnauthorizedAccessException){}
            }
            return result.OrderByDescending(x=>x.At).ToList();
        }
        string FavoritePath(string key)=>Path.Combine(folder,Valid(key)?key+".pins":"offline.pins");
        internal void ReadPins(string key,Model model,Dictionary<Lane,Hero> result) {
            foreach(var lane in Roles.All)result[lane]=model.Named[Roles.Defaults[(int)lane]];
            string file=FavoritePath(key);
            bool legacy=key==null && !File.Exists(file);
            if(legacy)file=Path.Combine(folder,"favorites.txt");
            if(!File.Exists(file))return;
            foreach(string line in File.ReadAllLines(file)){
                var p=line.Split('=');
                var lane=Roles.Parse(p[0]);
                if(p.Length!=2||!lane.HasValue)continue;
                if(legacy && p[1]==new[]{"Garen","MasterYi","Ahri","Jinx","Thresh"}[(int)lane])continue;
                if(model.Named.TryGetValue(p[1],out var hero) && model.Pool[lane.Value].Any(k=>k.Hero==hero))
                    result[lane.Value]=hero;
            }
        }
        internal void WritePins(string key,Dictionary<Lane,Hero> favorites) {
            var changes=Roles.All.Where(l=>favorites[l].Key!=Roles.Defaults[(int)l]).Select(l=>l.Display()+"="+favorites[l].Key);
            WriteLocal(FavoritePath(key),Encoding.UTF8.GetBytes(string.Join(Environment.NewLine,changes)));
        }
    }
}
