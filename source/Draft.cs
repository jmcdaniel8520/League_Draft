using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace JungleDraft {
    static class Resources {
        internal static Stream Open(string file) => Assembly.GetExecutingAssembly().GetManifestResourceStream(file) ?? throw new InvalidDataException(file);
        internal static string[] Lines(string file) {
            using (var read = new StreamReader(Open(file), Encoding.UTF8))
                return read.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Where(s=>!s.StartsWith("#")).ToArray();
        }
        internal static byte[] Bytes(string file) {
            using (var s=Open(file)) using(var copy=new MemoryStream()) {s.CopyTo(copy);return copy.ToArray();}
        }
    }
    sealed class Hero {
        internal int Id, Difficulty, X, Y;
        internal string Key, Name, Sheet;
        internal HashSet<string> Traits;
        internal string Complexity => Difficulty >= 7 ? "Hard" : Difficulty >= 4 || Difficulty==0 ? "Moderate" : "Easy";
        internal string DifficultyLabel => Difficulty==0?"Moderate · Est.":Complexity+"  ·  "+Difficulty+"/10";
        internal int Yellow => Difficulty >= 7 ? 10000 : Difficulty >= 4 || Difficulty==0 ? 5000 : 1500;
        internal int Green => Difficulty >= 7 ? 50000 : Difficulty >= 4 || Difficulty==0 ? 25000 : 12000;
        internal int ColorFor(Mastery m) => m==null ? -1 : m.Points >= Green ? 2 : m.Points >= Yellow ? 1 : 0;
    }
    sealed class Kit {
        internal Hero Hero;
        internal Dictionary<string,int> Weights;
        internal HashSet<string> Good, Bad;
        internal string Plan, Risk;
        internal double Fit(Hero target) {
            // Limit double counting correlated traits (such as attack damage and auto attacks).
            var w=target.Traits.Where(Weights.ContainsKey).Select(tag=>Weights[tag]).ToList();
            int best=w.Where(i=>i>0).DefaultIfEmpty(0).Max(), worst=w.Where(i=>i<0).DefaultIfEmpty(0).Min();
            double score=best+worst+0.35*(w.Sum()-best-worst);
            if(Good.Contains(target.Key)) score+=2.2;
            if(Bad.Contains(target.Key)) score-=3.8;
            return Math.Max(-6,Math.Min(6,score));
        }
    }
    sealed class Suggestion {
        internal Kit Kit;
        internal double Score;
        internal List<Hero> Targets, Threats;
        internal string Readout, Detail, AllyNote;
        internal string MatchText => Targets.Count>0 ? "Good into " + string.Join(", ", Targets.Select(h=>h.Name)) :
            Threats.Count>0 ? "Watch for " + string.Join(", ", Threats.Select(h=>h.Name)) : "No strong counter interaction";
    }
    sealed class Draft {
        internal List<int> Enemies=new List<int>(), Allies=new List<int>(), Bans=new List<int>();
        internal string Role="";
        internal int OwnPick;
        internal Dictionary<int,Lane> Forced=new Dictionary<int,Lane>(), AllyRoles=new Dictionary<int,Lane>();
        internal bool Active;
        internal IEnumerable<int> Used => Enemies.Concat(Allies).Concat(Bans);
        internal string Key => (Active?"Y":"N")+Role+"|"+OwnPick+"|"+string.Join(",",Enemies)+"|"+string.Join(",",Allies)+"|"+string.Join(",",Bans)+"|"+string.Join(",",AllyRoles);
        internal Draft Copy() => new Draft { Active=Active, Role=Role, OwnPick=OwnPick, Enemies=Enemies.ToList(), Allies=Allies.ToList(), Bans=Bans.ToList(), Forced=new Dictionary<int,Lane>(Forced), AllyRoles=new Dictionary<int,Lane>(AllyRoles) };
    }
    sealed class YiReport {
        internal readonly string Badge, Label, Reason;
        internal YiReport(string badge, string label, string reason) {
            Badge=badge; Label=label; Reason=reason;
        }
    }
    sealed class Mastery {
        internal int Level;
        internal long Points;
        internal Mastery(int level,long points) { Level=level;Points=points; }
    }
    sealed partial class Model {
        internal readonly Dictionary<int,Hero> Heroes=new Dictionary<int,Hero>();
        internal readonly Dictionary<string,Hero> Named=new Dictionary<string,Hero>();
        internal readonly List<Kit> Jungle=new List<Kit>();
        static string[] Words(string s) => s.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        internal Model() {
            foreach(var line in Resources.Lines("roster.txt")) {
                var p=line.Split('|');
                var h=new Hero{Id=int.Parse(p[0]),Key=p[1],Name=p[2],Difficulty=int.Parse(p[3]),Sheet=p[4],X=int.Parse(p[5]),Y=int.Parse(p[6])};
                Heroes.Add(h.Id,h);Named.Add(h.Key,h);
            }
            foreach(var line in Resources.Lines("threats.txt")) {
                var p=Words(line);
                Named[p[0]].Traits=new HashSet<string>(p.Skip(1));
            }
            foreach(var line in Resources.Lines("jungle.txt")) {
                var p=line.Split('|');
                var k=new Kit{Hero=Named[p[0]],Weights=Words(p[1]).Select(a=>a.Split(':')).ToDictionary(a=>a[0],a=>int.Parse(a[1])),
                    Good=new HashSet<string>(Words(p[2])),Bad=new HashSet<string>(Words(p[3])),Plan=p[4],Risk=p[5]};
                Jungle.Add(k);
            }
            LoadLanes();
        }
        internal string Name(int id) => Heroes.ContainsKey(id) ? Heroes[id].Name : "New pick #"+id;
        internal List<Suggestion> Rank(Draft d) => Analyze(d,Lane.Jungle).List;
        // Rank is relative to the whole draft. The separate verdict estimates how
        // playable Yi is in absolute terms, even when someone else ranks higher.
        internal YiReport EvaluateYi(Draft draft, List<Suggestion> ranking) {
            var yi=Named["MasterYi"];
            if(draft.Bans.Contains(yi.Id)) return new YiReport("", "Banned", "Master Yi is banned");
            if(draft.Enemies.Contains(yi.Id)) return new YiReport("", "Taken", "Enemy picked Yi");
            bool locked=draft.OwnPick==yi.Id && draft.Allies.Contains(yi.Id);
            if(!locked && draft.Allies.Contains(yi.Id)) return new YiReport("", "Taken", "Ally picked Yi");
            var enemies=draft.Enemies.Distinct().Where(Heroes.ContainsKey).Select(id=>Heroes[id]).ToList();
            if(enemies.Count==0) return new YiReport("",locked?"Yi locked":"Master Yi",draft.Enemies.Count==0?"Waiting for picks":"No recognized picks");
            int i=ranking.FindIndex(r=>r.Kit.Hero==yi);
            if(i<0 && !locked) return new YiReport("", "Master Yi", "Unavailable");
            // Keep the verdict after the local player locks Yi, without assigning a
            // fictional list position once he's no longer in the available pool.
            var kit=Jungle.First(k=>k.Hero==yi);
            string badge=locked?"Locked":"#"+(i+1);
            double mean=enemies.Average(kit.Fit);
            int Count(string t)=>enemies.Count(h=>h.Traits.Contains(t));
            int stuns=Count("lock"), peel=Count("peel"), burst=Count("burst");
            bool jax=enemies.Any(h=>h.Key=="Jax"), rammus=enemies.Any(h=>h.Key=="Rammus");
            bool weak=mean<=-0.65 || stuns>=3 || (jax && rammus);
            bool strong=!weak && mean>=1.5 && !jax && !rammus && stuns<2 && peel<2;
            string label=weak?"Weak":strong?"Strong":"Fine";
            string reason=
                jax && rammus ? "Dodge and taunt" :
                stuns>=3 ? "Lots of hard CC" :
                rammus ? "Watch Rammus taunt" :
                jax ? "Jax dodges attacks" :
                stuns>=2 ? "Multiple CC threats" :
                peel>=2 ? "Heavy peel" :
                !strong && stuns>0 ? "Wait out hard CC" :
                !strong && peel>0 ? "Wait out their peel" :
                !strong && burst>0 ? "Dodge their burst" :
                Count("front")>0 ? "True damage vs tanks" :
                Count("static")>0 ? "Easy targets to chase" :
                Count("scale")>0 ? "Time to scale" :
                "Look for a reset";
            return new YiReport(badge,label,reason);
        }
        internal Draft Example()=>Example(Lane.Jungle);
        internal Dictionary<int,Mastery> Sample() {
            var data=new Dictionary<int,Mastery>();
            var samples=new[]{new Mastery(3,7500),new Mastery(9,69800),new Mastery(1,810),new Mastery(5,16800),new Mastery(13,125200)};
            foreach(var hero in Heroes.Values) data.Add(hero.Id,samples[hero.Id%samples.Length]);
            data[Named["Nidalee"].Id]=new Mastery(0,0);
            data[Named["Nocturne"].Id]=new Mastery(11,86600);
            data[Named["Elise"].Id]=new Mastery(5,19800);
            return data;
        }
    }

    static class Parse {
        static JavaScriptSerializer Json() => new JavaScriptSerializer{MaxJsonLength=4000000};
        public sealed class Member { public int cellId {get;set;} public int championId {get;set;} public string assignedPosition {get;set;} }
        public sealed class Picks {public int[] myTeamBans {get;set;} public int[] theirTeamBans {get;set;}}
        public sealed class Choice {public int championId {get;set;} public bool completed {get;set;} public string type {get;set;} public bool isAllyAction {get;set;} public int actorCellId {get;set;} }
        public sealed class Session { public int? localPlayerCellId {get;set;} public Member[] myTeam {get;set;} public Member[] theirTeam {get;set;} public Picks bans {get;set;} public Choice[][] actions {get;set;} }
        public sealed class Entry {public int championId {get;set;} public int? championLevel {get;set;} public long? championPoints {get;set;} public string puuid {get;set;} }
        internal static Dictionary<int,Mastery> Masteries(string raw,string accountKey=null) {
            var rows=Json().Deserialize<Entry[]>(raw);
            if(rows==null || rows.Length==0) return null;
            var map=new Dictionary<int,Mastery>();
            foreach(var x in rows) {
                if(x==null || x.championId<1 || !x.championLevel.HasValue || !x.championPoints.HasValue || x.championLevel<0 || x.championPoints<0) return null;
                if(accountKey!=null && !string.IsNullOrWhiteSpace(x.puuid) && Player.KeyFor(x.puuid)!=accountKey)return null;
                map[x.championId]=new Mastery(x.championLevel.Value,x.championPoints.Value);
            }
            return map;
        }
        internal static Draft Read(string raw) {
            var session=Json().Deserialize<Session>(raw);
            if(session?.myTeam==null || session.theirTeam==null) throw new InvalidDataException();
            var mine=session.myTeam.FirstOrDefault(x=>x.cellId==session.localPlayerCellId);
            var d=new Draft{Role=mine?.assignedPosition??"",Active=true};
            var acts=(session.actions??new Choice[0][]).Where(a=>a!=null).SelectMany(a=>a).Where(a=>a!=null).ToList();
            var locks=acts.Where(a=>a.type=="pick" && a.completed && a.championId>0).ToList();
            // Only use completed enemy picks. In clients with no pick actions, use the visible team list.
            bool hasEnemyPicks=acts.Any(a=>a.type=="pick" && !a.isAllyAction);
            bool hasAllyPicks=acts.Any(a=>a.type=="pick" && a.isAllyAction);
            foreach(var m in session.theirTeam) {
                if(m.championId>0 && (!hasEnemyPicks || locks.Any(a=>!a.isAllyAction && (a.actorCellId==m.cellId || a.championId==m.championId))))
                    d.Enemies.Add(m.championId);
            }
            if(d.Enemies.Count==0)
                d.Enemies.AddRange(locks.Where(a=>!a.isAllyAction && !session.myTeam.Any(m=>m.cellId==a.actorCellId)).Select(a=>a.championId));
            foreach(var m in session.myTeam) {
                if(m.championId>0 && (!hasAllyPicks || locks.Any(a=>a.isAllyAction && (a.actorCellId==m.cellId || a.championId==m.championId))))
                    d.Allies.Add(m.championId);
            }
            d.Enemies=d.Enemies.Distinct().Take(5).ToList();
            if(d.Allies.Count==0) d.Allies.AddRange(locks.Where(a=>a.isAllyAction).Select(a=>a.championId));
            d.Allies=d.Allies.Distinct().Take(5).ToList();
            if(mine!=null && d.Allies.Contains(mine.championId)) d.OwnPick=mine.championId;
            foreach(var member in session.myTeam) {
                Lane? assigned=Roles.Parse(member.assignedPosition);
                if(assigned.HasValue && d.Allies.Contains(member.championId)) d.AllyRoles[member.championId]=assigned.Value;
            }
            d.Bans=(session.bans?.myTeamBans??new int[0]).Concat(session.bans?.theirTeamBans??new int[0])
                .Concat(acts.Where(a=>a.completed && a.type=="ban").Select(a=>a.championId)).Where(id=>id>0).Distinct().ToList();
            return d;
        }
    }
}
