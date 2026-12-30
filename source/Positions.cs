using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
namespace JungleDraft {
    enum Lane { Top, Jungle, Mid, ADC, Support }
    static class Roles {
        internal static readonly Lane[] All=(Lane[])Enum.GetValues(typeof(Lane));
        internal const string Codes="TJMAS";
        internal static Lane? Parse(string value) {
            switch((value??"").Trim().ToLowerInvariant()) {
                case "top":return Lane.Top;
                case "jungle":case "jgl":case "jg":return Lane.Jungle;
                case "mid":case "middle":return Lane.Mid;
                case "adc":case "bot":case "bottom":return Lane.ADC;
                case "support":case "utility":case "sup":return Lane.Support;
                default:return null;
            }
        }
        internal static string Display(this Lane lane) => lane==Lane.ADC?"ADC":lane.ToString();
        internal static bool Duo(this Lane lane) => lane==Lane.ADC || lane==Lane.Support;
        internal static Lane Partner(this Lane lane)=>lane==Lane.ADC?Lane.Support:Lane.ADC;
        internal static readonly string[] Defaults={"Garen","MasterYi","Lux","Ashe","Lux"};
    }
    sealed class Positions {
        internal Dictionary<int,Lane> Best=new Dictionary<int,Lane>();
        internal Dictionary<int,double[]> Chance=new Dictionary<int,double[]>();
        internal double Weight(int id,Lane role)=>Chance.ContainsKey(id)?Chance[id][(int)role]:0;
        internal int At(Lane role)=>Best.FirstOrDefault(p=>p.Value==role).Key;
        internal static void Assign(Draft draft,int id,Lane? role) {
            var side=draft.Enemies.Contains(id)?draft.Enemies:draft.Allies;
            if(!side.Contains(id))return;
            draft.Forced.Remove(id);
            if(!role.HasValue)return;
            foreach(int other in side.Where(x=>draft.Forced.TryGetValue(x,out var existing)&&existing==role))draft.Forced.Remove(other);
            draft.Forced[id]=role.Value;
        }
        // At most 120 injective arrangements. Keep both the best complete layout
        // and each pick's share of the weight in each position. No hidden roles.
        internal Positions(List<int> side,Dictionary<int,string> order,Draft d,bool friendly,Lane role) {
            int[] ids=side.Where(id=>id>0 && (!friendly || id!=d.OwnPick)).Distinct().Take(5).ToArray();
            if(ids.Length==0)return;
            var fixedRoles=new Dictionary<int,Lane>();
            foreach(int id in ids) {
                Chance[id]=new double[5];
                if(d.Forced.TryGetValue(id,out var forced) && !fixedRoles.ContainsValue(forced))fixedRoles[id]=forced;
            }
            if(friendly)foreach(int id in ids) {
                if(!fixedRoles.ContainsKey(id) && d.AllyRoles.TryGetValue(id,out var assigned) && !fixedRoles.ContainsValue(assigned) && assigned!=role)
                    fixedRoles[id]=assigned;
            }
            int reserved=friendly && ids.Length<=4 && !fixedRoles.ContainsValue(role) ? 1<<(int)role:0;
            double total=0,best=-1;
            var assignment=new Lane[ids.Length];
            void Visit(int n,int mask,double product) {
                if(n==ids.Length) {
                    total+=product;
                    for(int j=0;j<n;j++) {
                        Chance[ids[j]][(int)assignment[j]]+=product;
                        if(product>best)Best[ids[j]]=assignment[j];
                    }
                    best=Math.Max(best,product);return;
                }
                int id=ids[n];
                var prefs=order.TryGetValue(id,out var profile)?profile:"";
                foreach(var lane in Roles.All) {
                    int bit=1<<(int)lane;
                    if((mask&bit)!=0 || (fixedRoles.TryGetValue(id,out var force) && force!=lane))continue;
                    int rank=prefs.IndexOf(Roles.Codes[(int)lane]);
                    double weight=rank==0?1:rank==1?.29:rank==2?.105:rank>=3?.04:.004;
                    assignment[n]=lane;
                    Visit(n+1,mask|bit,product*weight);
                }
            }
            Visit(0,reserved,1);
            if(total>0)foreach(int id in ids)for(int i=0;i<5;i++) Chance[id][i]/=total;
        }
    }
    sealed class Board {
        internal Lane Role;
        internal Positions Enemy,Ally;
        internal List<Suggestion> List=new List<Suggestion>();
        internal string Summary;
    }
    sealed partial class Model {
        internal Dictionary<Lane,List<Kit>> Pool=new Dictionary<Lane,List<Kit>>();
        internal Dictionary<int,string> Order=new Dictionary<int,string>();
        readonly Dictionary<int,Kit> laneKits=new Dictionary<int,Kit>();
        readonly Dictionary<int,string> styles=new Dictionary<int,string>();
        readonly Dictionary<string,string> profiles=new Dictionary<string,string> {
            ["bruiser"]="dive:3 brawl:2 soft:2 scale:2 static:1 kite:-3 peel:-1",
            ["juggernaut"]="brawl:3 front:3 dive:2 static:2 kite:-4 poke:-2 dash:-1",
            ["diver"]="soft:3 poke:3 static:2 scale:2 peel:-3 lock:-2",
            ["assassin"]="soft:3 static:2 poke:3 scale:1 front:-3 lock:-3 peel:-2",
            ["duelist"]="attack:3 brawl:3 dive:2 scale:1 poke:-2 peel:-2 lock:-2",
            ["shred"]="front:4 heal:2 brawl:3 static:1 burst:-2 poke:-2 lock:-1",
            ["tank"]="ad:3 attack:2 burst:2 dive:2 scale:-2 heal:-2",
            ["guard"]="dive:4 engage:3 burst:2 dash:2 poke:-3 heal:-1",
            ["poke"]="static:3 soft:2 brawl:2 front:1 dive:-3 dash:-1 heal:-2",
            ["ranged"]="brawl:3 static:2 scale:2 dive:-3 lock:-2",
            ["control"]="dive:3 brawl:3 dash:1 static:2 poke:-2",
            ["pick"]="soft:3 static:3 channel:2 front:-2 peel:-1",
            ["battle"]="brawl:3 dive:3 front:2 static:2 poke:-3 kite:-1",
            ["burn"]="front:4 brawl:3 heal:1 static:2 burst:-2 poke:-2",
            ["scale"]="front:3 static:2 scale:2 burst:-2 dive:-3",
            ["burst"]="dive:2 soft:3 dash:1 channel:2 front:-3 poke:-2",
            ["hyper"]="front:3 brawl:2 scale:2 dive:-3 burst:-2",
            ["siege"]="static:3 soft:2 brawl:2 dive:-3 heal:-1 engage:-1",
            ["bully"]="scale:4 static:2 soft:2 peel:-2 lock:-2",
            ["follow"]="soft:3 static:2 attack:2 peel:-3 lock:-3",
            ["safe"]="pick:4 engage:3 dive:2 poke:1 scale:-2",
            ["utility"]="brawl:3 kite:2 soft:2 static:1 dive:-2 burst:-1",
            ["catch"]="static:3 soft:3 heal:2 channel:2 front:-2 engage:-1",
            ["engage"]="soft:3 poke:2 static:2 scale:2 peel:-3",
            ["enchant"]="poke:3 brawl:2 static:2 scale:1 pick:-3 engage:-2"
        };
        readonly Dictionary<string,string> risks=new Dictionary<string,string> {
            ["bruiser"]="Trade when your gap closer is ready. Back off if they can kite the return trip.",
            ["juggernaut"]="Freeze near your tower so ranged opponents have to walk up.",
            ["diver"]="Keep an exit until their main disengage spell is down.",
            ["assassin"]="Track crowd control before committing your escape.",
            ["duelist"]="Look for a long lane and keep an eye on the enemy jungler.",
            ["shred"]="Take extended trades. Avoid spending your defensive tool on poke.",
            ["tank"]="Save crowd control for carries and respect sustained health damage.",
            ["guard"]="Hold protection for the second attacker if the first engage is a feint.",
            ["poke"]="Ward your flank before pushing past the river.",
            ["ranged"]="Keep enough space to avoid a second gap closer.",
            ["control"]="Keep a control spell ready when you step up to clear the wave.",
            ["pick"]="Look for a catch when the opponent steps out from behind minions.",
            ["battle"]="Avoid short trades that end before your sustained damage matters.",
            ["burn"]="Fight around narrow entries where enemies cannot easily spread out.",
            ["scale"]="Give up a contested minion if taking it risks losing the rest of the wave.",
            ["burst"]="Wait for a clean target before committing your full rotation.",
            ["hyper"]="Hit the nearest safe target until their main engage is down.",
            ["siege"]="Hold a safe line behind your minions when pressuring the tower.",
            ["bully"]="Use early pressure to create a lead before the enemy scales.",
            ["follow"]="Wait for your teammate to start the fight and check the follow-up range.",
            ["safe"]="Keep your defensive cooldown for the enemy's strongest catch.",
            ["utility"]="Look for an ally in range before starting a fight.",
            ["catch"]="Watch which enemy can turn a hook into an engage on your carry.",
            ["engage"]="Check that your lane partner can follow before you go in.",
            ["enchant"]="Stay in range to help your carry without giving them a double engage."
        };
        void LoadLanes() {
            foreach(var lane in Roles.All) Pool[lane]=new List<Kit>();
            Pool[Lane.Jungle]=Jungle;
            foreach(var k in Jungle)Order[k.Hero.Id]="J";
            foreach(string line in Resources.Lines("lanes.txt")){
                var p=line.Split('|');var head=Words(p[0]);var h=Named[head[0]];
                string roles=head[1],style=head[2];
                if(Order.ContainsKey(h.Id)&&!roles.Contains("J"))roles+="J";
                if(roles.Contains("J") && !Order.ContainsKey(h.Id))throw new InvalidDataException(h.Key);
                Order[h.Id]=roles;styles.Add(h.Id,style);
                var k=new Kit{Hero=h,Weights=Words(profiles[style]).Select(a=>a.Split(':')).ToDictionary(a=>a[0],a=>int.Parse(a[1])),
                    Good=new HashSet<string>(Words(p[1])),Bad=new HashSet<string>(Words(p[2])),Plan=p[3],Risk=risks[style]};
                laneKits.Add(h.Id,k);
                foreach(char code in roles.Where(c=>c!='J')) Pool[(Lane)Roles.Codes.IndexOf(code)].Add(k);
            }
        }
        internal Draft Example(Lane lane) {
            var d=new Draft {
                Enemies=new[]{"Kayle","Karthus","Xerath","Jinx","Sona"}.Select(key=>Named[key].Id).ToList(),
                Bans=new[]{"Shaco","Yasuo","Yone","Morgana","Draven","Leona"}.Select(key=>Named[key].Id).ToList()
            };
            var allies=new[]{"Renekton","Vi","Ahri","Kaisa","Nautilus"};
            foreach(var other in Roles.All.Where(l=>l!=lane)){
                var h=Named[allies[(int)other]];d.Allies.Add(h.Id);d.AllyRoles[h.Id]=other;
            }
            return d;
        }
        static bool Trait(Hero h,string t)=>h.Traits.Contains(t);
        static bool Any(Hero h,params string[] tags)=>tags.Any(h.Traits.Contains);
        static double Clamp(double v)=>Math.Max(-6,Math.Min(6,v));
        double Pair(Kit k,Hero h,Lane lane) {
            double fit=k.Fit(h);
            if(lane==Lane.Jungle)return fit;
            if(laneKits.TryGetValue(h.Id,out var opponent)) {
                if(opponent.Good.Contains(k.Hero.Key))fit-=1.8;
                if(opponent.Bad.Contains(k.Hero.Key))fit+=1.25;
            }
            if(k.Good.Contains(h.Key))fit=Math.Max(3.75,fit);
            if(k.Bad.Contains(h.Key))fit=Math.Min(-2.9,fit);
            return Clamp(fit);
        }
        // Explicit bot pair interactions work in either direction. Other combos
        // use the identities of the two kits, independent of mastery.
        readonly Dictionary<string,string> duos=new Dictionary<string,string> {
            ["Caitlyn"]="Lux Morgana Zyra Karma",
            ["Lucian"]="Nami Milio Braum",
            ["KogMaw"]="Lulu Milio Braum",
            ["Jinx"]="Lulu Milio Thresh TahmKench",
            ["Xayah"]="Rakan Thresh",
            ["Kaisa"]="Nautilus Rell Leona Alistar",
            ["Samira"]="Nautilus Rell Alistar Leona",
            ["Nilah"]="Taric Soraka Yuumi",
            ["Draven"]="Thresh Leona Blitzcrank Pyke",
            ["MissFortune"]="Leona Nautilus Rell Seraphine",
            ["Ezreal"]="Karma Lux Bard",
            ["Jhin"]="Zyra Lux Morgana Xerath",
            ["Ashe"]="Braum Seraphine Zyra",
            ["Twitch"]="Lulu Yuumi Milio",
            ["Vayne"]="Lulu Milio Nami",
            ["Aphelios"]="Thresh Lulu Braum",
            ["Zeri"]="Yuumi Lulu Milio",
            ["Varus"]="Ashe Karma Lux",
            ["Kalista"]="Renata Taric Thresh",
            ["Yasuo"]="Alistar Rakan Nautilus",
            ["Tristana"]="Leona Nautilus",
            ["Yunara"]="Lulu Milio",
            ["Senna"]="TahmKench Seraphine"
        };
        double DuoFit(Hero adc,Hero support,out string why) {
            string a=styles.TryGetValue(adc.Id,out var av)?av:"",s=styles.TryGetValue(support.Id,out var sv)?sv:"";
            bool explicitPair=duos.TryGetValue(adc.Key,out var listed) && Words(listed).Contains(support.Key);
            bool go=Any(support,"engage","lock","pick");
            bool protect=Any(support,"peel","heal");
            if(explicitPair) {
                why=adc.Key=="Lucian"&&support.Key=="Nami"?"Tidecaller’s Blessing boosts Lucian’s burst":
                    adc.Key=="Xayah"&&support.Key=="Rakan"?"Shared recall and extra dash range":
                    adc.Key=="Caitlyn"?"Chain traps after allied control":
                    adc.Key=="MissFortune"?"Hold targets inside Bullet Time":
                    a=="hyper" || a=="shred"?"Protect sustained attacks":go?"Chain control into a quick kill":"Trade together and sustain";
                return 6;
            }
            if((a=="hyper"||a=="shred"||a=="scale") && protect){why="Protection buys time to scale";return 3.6;}
            if((a=="follow"||a=="diver"||a=="bully") && go){why="All-in threat with allied setup";return 3.6;}
            if((a=="siege"||a=="poke"||a=="utility") && Any(support,"poke","pick")){why="Stack ranged pressure";return 3.2;}
            if(a=="safe" && (s=="catch"||s=="engage")){why="Safe farming gives room to roam";return 2;}
            if(a=="follow" && !go){why="Limited setup for an all-in";return -1.8;}
            if(Any(adc,"static","soft") && !protect && !go){why="Little safety against a dive";return -.8;}
            why="No special pair bonus";return 0;
        }
        double Allies(Kit k,Lane lane,List<Hero> allies,Hero partner,out string note) {
            note="";
            if(allies.Count==0)return 0;
            var h=k.Hero;
            var reasons=new List<string>();double points=0;
            void Add(double v,string text){points+=v;reasons.Add(text);}
            if(allies.Count>=2) {
                if(!allies.Any(x=>Trait(x,"front")) && Trait(h,"front"))Add(2.3,"Adds a frontline");
                if(!allies.Any(x=>Any(x,"engage","pick","lock")) && Any(h,"engage","pick","lock"))Add(2,"Adds a way to start fights");
                if(allies.Count(x=>Trait(x,"ad"))>=2 && !allies.Any(x=>Trait(x,"ap")) && Trait(h,"ap"))Add(2,"Adds magic damage");
                if(allies.Count(x=>Trait(x,"ap"))>=2 && !allies.Any(x=>Trait(x,"ad")) && Trait(h,"ad"))Add(2,"Adds physical damage");
            }
            if(allies.Any(x=>Any(x,"attack","scale")&&Trait(x,"soft")) && Trait(h,"peel"))Add(1.6,"Protects a scaling carry");
            if(allies.Any(x=>Trait(x,"engage")) && Any(h,"dive","burst"))Add(1.3,"Follows allied engage");
            double utility=Math.Min(5,points);
            if(lane.Duo() && partner!=null) {
                double pair=lane==Lane.ADC?DuoFit(h,partner,out note):DuoFit(partner,h,out note);
                note=partner.Name+" · "+note;
                return .82*pair+.18*utility;
            }
            note=string.Join(" · ",reasons.Take(2));
            return utility;
        }
        internal Board Analyze(Draft d,Lane lane) {
            var b=new Board{Role=lane,Enemy=new Positions(d.Enemies,Order,d,false,lane),Ally=new Positions(d.Allies,Order,d,true,lane)};
            var enemies=d.Enemies.Distinct().Where(Heroes.ContainsKey).Select(id=>Heroes[id]).ToList();
            var allies=d.Allies.Distinct().Where(id=>id!=d.OwnPick && Heroes.ContainsKey(id)).Select(id=>Heroes[id]).ToList();
            var excluded=new HashSet<int>(d.Used);
            Hero Likely(Positions pos,Lane l) {
                int id=pos.At(l);
                return Heroes.ContainsKey(id) && pos.Weight(id,l)>=.40? Heroes[id]:null;
            }
            var opponent=Likely(b.Enemy,lane);
            var support=lane.Duo()?Likely(b.Enemy,lane.Partner()):null;
            var partner=lane.Duo()?Likely(b.Ally,lane.Partner()):null;
            string facing=string.Join(" + ",new[]{opponent,support}.Where(x=>x!=null).Select(x=>x.Name));
            b.Summary=facing==""?"Waiting for a likely "+(lane.Duo()?"bot lane":lane.Display()+" opponent"):(lane.Duo()?"Bot vs ":"Vs ")+facing;
            if(partner!=null)b.Summary+="   ·   With "+partner.Name;
            if(enemies.Count==0)return b;
            double focus=new[]{.60,.20,.50,.24,.26}[(int)lane];
            double synergy=new[]{.15,.20,.20,.38,.40}[(int)lane];
            if(allies.Count==0)synergy=0;
            if(lane.Duo() && partner==null)synergy=Math.Min(synergy,.14);
            // A flex or unfilled lane automatically transfers unused weight to
            // team composition. Estimates below 10% are treated as residual noise.
            double Weight(Hero enemy,Lane which){
                double p=b.Enemy.Weight(enemy.Id,which);
                return p>=.1?p:0;
            }
            double Mix(Hero h) {
                double direct=Weight(h,lane);
                if(!lane.Duo())return direct;
                double across=Weight(h,lane.Partner());
                return .50*direct+.50*across;
            }
            double mass=enemies.Sum(Mix);
            foreach(var k in Pool[lane].Where(x=>!excluded.Contains(x.Hero.Id))) {
                var pairs=enemies.Select(h=>new{H=h,Base=k.Fit(h),Match=Pair(k,h,lane),W=Mix(h)}).ToList();
                double team=pairs.Average(p=>p.Base);
                double direct=pairs.Sum(p=>p.W*p.Match);
                double ally=Allies(k,lane,allies,partner,out var note);
                double total=team*(1-synergy-focus*mass)+direct*focus+synergy*ally;
                // Rare flex choices should need a clear matchup advantage over
                // established solo laners and supports. Leave the original jungle pool intact.
                int preference=Order[k.Hero.Id].IndexOf(Roles.Codes[(int)lane]);
                bool niche=lane!=Lane.Jungle && preference>0;
                if(niche)total-=preference==1?.34:.60;
                bool uncommon=(lane==Lane.Top && new[]{"Briar","Graves","JarvanIV","LeeSin","RekSai","XinZhao"}.Contains(k.Hero.Key))
                    || (lane==Lane.Mid && new[]{"Nunu","Nocturne","Lucian"}.Contains(k.Hero.Key))
                    || (lane==Lane.Support && new[]{"Elise","Shaco","Amumu"}.Contains(k.Hero.Key));
                if(uncommon)total-=.9;
                var positive=pairs.Where(p=>p.Match>=1.5).OrderByDescending(p=>p.Match+3*p.W).Select(p=>p.H).ToList();
                var negative=pairs.Where(p=>p.Match<=-1.5).OrderBy(p=>p.Match-3*p.W).Select(p=>p.H).ToList();
                string match=mass<.35 || facing==""?"":(direct/mass>=1.4?"Favors you vs ":direct/mass<=-.8?"Caution vs ":"Even vs ")+facing;
                string detail=mass<.35 || facing==""?"No clear lane opponent yet. The other revealed picks carry more weight.":
                    (lane.Duo()?"Bot lane":"Direct matchup")+" · "+match+".";
                if(niche) detail+=uncommon?" Rare flex pick for this role.":" Secondary role for this champion.";
                b.List.Add(new Suggestion{Kit=k,Score=total,Targets=positive,Threats=negative,
                    Readout=lane.Duo() && partner!=null && Math.Abs(ally)>1?note:lane==Lane.Jungle?"":match,
                    Detail=detail,AllyNote=note});
            }
            b.List=b.List.OrderByDescending(x=>Math.Round(x.Score,5)).ThenByDescending(x=>x.Targets.Count).ThenBy(x=>x.Threats.Count).ThenBy(x=>x.Kit.Hero.Name).ToList();
            return b;
        }
        internal YiReport Pinned(Draft d,Board b,Hero h) {
            if(h.Key=="MasterYi")return EvaluateYi(d,b.List);
            if(d.Bans.Contains(h.Id))return new YiReport("","Banned",h.Name);
            if(d.Enemies.Contains(h.Id))return new YiReport("","Taken","Enemy · "+h.Name);
            if(d.Allies.Contains(h.Id) && d.OwnPick!=h.Id)return new YiReport("","Taken","Ally · "+h.Name);
            int index=b.List.FindIndex(x=>x.Kit.Hero.Id==h.Id);
            bool own=d.OwnPick==h.Id && h.Id>0;
            Suggestion r=index>=0?b.List[index]:null;
            if(own && r==null && d.Enemies.Count>0) {
                var copy=d.Copy();copy.Allies.Remove(h.Id);copy.OwnPick=0;
                r=Analyze(copy,b.Role).List.FirstOrDefault(x=>x.Kit.Hero.Id==h.Id);
            }
            if(r==null)return new YiReport("",h.Name,"Waiting for picks");
            string verdict=r.Score>=1.45?"Strong":r.Score<-.40?"Weak":"Fine";
            string reason=verdict=="Weak"&&r.Threats.Count>0?"Risk vs "+r.Threats[0].Name:
                verdict=="Strong"&&r.Targets.Count>0?"Good vs "+r.Targets[0].Name:
                b.Role.Duo()&&r.AllyNote!=""?"With "+r.AllyNote.Split('·')[0].Trim():
                r.Threats.Count>0?"Watch "+r.Threats[0].Name:r.Targets.Count>0?"Good vs "+r.Targets[0].Name:"Mixed matchup";
            int opp=b.Enemy.At(b.Role);
            if(b.Role!=Lane.Jungle && !b.Role.Duo() && Heroes.TryGetValue(opp,out var rival) && b.Enemy.Weight(opp,b.Role)>=.6) {
                double value=Pair(r.Kit,rival,b.Role);
                reason=(value>=1.4?"Good vs ":value<=-.8?"Risk vs ":"Even vs ")+rival.Name;
            }
            return new YiReport(own?"Locked":"#"+(index+1),verdict,reason);
        }
    }
}
