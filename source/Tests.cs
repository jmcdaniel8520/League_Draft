using System;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace JungleDraft {
    class Tests {
        static int total;
        static void Check(bool ok, string label) {if(!ok)throw new Exception(label);total++;}
        [STAThread] static int Main(string[] args) {
            try {
                var model=new Model();
                Check(string.Join(",",Roles.Defaults)=="Garen,MasterYi,Lux,Ashe,Lux","new pin defaults");
                Check(Roles.All.All(role=>model.Pool[role].Any(k=>k.Hero.Key==Roles.Defaults[(int)role])),"all defaults eligible");
                TestSessions();
                var demo=model.Example();
                Check(model.Order.Count==model.Heroes.Count,"All known champions have roles");
                Check(Roles.Parse("TOP")==Lane.Top && Roles.Parse("JUNGLE")==Lane.Jungle && Roles.Parse("middle")==Lane.Mid &&
                    Roles.Parse("bottom")==Lane.ADC && Roles.Parse("utility")==Lane.Support && Roles.Parse("fill")==null,"LCU aliases");
                foreach(var lane in Roles.All) {
                    var champions=model.Pool[lane];
                    Check(champions.Count>=25 && champions.Select(k=>k.Hero.Id).Distinct().Count()==champions.Count,"roster "+lane);
                    foreach(var k in champions)Check(k.Good.Concat(k.Bad).All(model.Named.ContainsKey) && !k.Bad.Overlaps(k.Good),"missing counter "+k.Hero.Name);
                    var fixture=model.Example(lane);var board=model.Analyze(fixture,lane);
                    Check(board.List.Count>0 && board.List.All(s=>champions.Contains(s.Kit) && !fixture.Used.Contains(s.Kit.Hero.Id)),"filter pools");
                    Check(board.Enemy.Best.Values.Distinct().Count()==5,"unique positions");
                    Check(board.Enemy.At(lane)==fixture.Enemies[(int)lane],"estimate in sample "+lane);
                    Check(!board.Ally.Best.Values.Contains(lane),"leave room for player");
                    Check(model.Analyze(new Draft(),lane).List.Count==0,"empty "+lane);
                    Check(board.List.Select(x=>x.Kit.Hero.Id).SequenceEqual(model.Analyze(fixture.Copy(),lane).List.Select(x=>x.Kit.Hero.Id)),"stable order");
                    Console.WriteLine(lane+" ("+champions.Count+") "+board.Summary+" => "+string.Join(", ",board.List.Take(5).Select(x=>x.Kit.Hero.Name)));
                    foreach(var hero in model.Heroes.Values) {
                        var one=new Draft {Enemies=new List<int>{hero.Id}};
                        var layout=model.Analyze(one,lane);
                        Check(Math.Abs(layout.Enemy.Chance[hero.Id].Sum()-1)<1e-7 && layout.List.All(x=>x.Kit.Hero!=hero && !double.IsNaN(x.Score)),"single enemy "+hero.Name+" role "+lane);
                    }
                }
                var flex=new Draft{Enemies=new List<int>{model.Named["Vayne"].Id,model.Named["Yasuo"].Id,model.Named["Pantheon"].Id}};
                var baseline=model.Analyze(flex,Lane.Top);
                Positions.Assign(flex,flex.Enemies[0],Lane.Top);
                var change=model.Analyze(flex,Lane.Top);
                Check(change.Enemy.At(Lane.Top)==flex.Enemies[0] && Math.Abs(change.Enemy.Weight(flex.Enemies[0],Lane.Top)-1)<.00001,"manual role correction");
                Check(!change.List.Select(x=>x.Kit.Hero.Id).SequenceEqual(baseline.List.Select(x=>x.Kit.Hero.Id)),"corrected lane changes ranks");
                Positions.Assign(flex,flex.Enemies[1],Lane.Top);
                Check(!flex.Forced.ContainsKey(flex.Enemies[0])&&flex.Forced.Count==1,"override collision");
                Positions.Assign(flex,flex.Enemies[1],null);
                Check(flex.Forced.Count==0,"auto reset");
                var duo=model.Example(Lane.Support);
                duo.Allies=new List<int>{model.Named["Lucian"].Id};duo.AllyRoles.Clear();
                var nami=model.Named["Nami"];
                var scoreWith=model.Analyze(duo,Lane.Support).List.Single(x=>x.Kit.Hero==nami);
                duo.Allies.Clear();
                Check(scoreWith.Score>model.Analyze(duo,Lane.Support).List.Single(x=>x.Kit.Hero==nami).Score && scoreWith.AllyNote.Contains("Lucian"),"bot pairing");
                var roster=Parse.Read(@"{""localPlayerCellId"":1,""myTeam"":[{""cellId"":1,""assignedPosition"":""bottom""},{""cellId"":2,""championId"":89,""assignedPosition"":""utility""}],""theirTeam"":[{""championId"":11,""assignedPosition"":""top""}]}");
                Check(Roles.Parse(roster.Role)==Lane.ADC && roster.AllyRoles[89]==Lane.Support && model.Analyze(roster,Lane.ADC).Enemy.At(Lane.Jungle)==11,"visible data only");
                Console.WriteLine($"{model.Heroes.Count} champions, {model.Jungle.Count} junglers");
                foreach(var hero in model.Heroes.Values) Check(hero.Traits.Count>0,hero.Name);
                var tags=new HashSet<string>(model.Heroes.Values.SelectMany(x=>x.Traits));
                foreach(var kit in model.Jungle) {
                    Check(kit.Bad.Concat(kit.Good).All(model.Named.ContainsKey),kit.Hero.Name);
                    Check(kit.Weights.Keys.All(tags.Contains),kit.Hero.Name);
                }
                Check(model.Jungle.Select(k=>k.Hero.Id).Distinct().Count()==model.Jungle.Count,"no duplicated candidates");
                var n=model.Named["Nidalee"];
                Check(n.ColorFor(new Mastery(0,0))==0 && n.ColorFor(null)==-1,"unknown vs new");
                Check(n.ColorFor(new Mastery(6,49000))==1 && n.ColorFor(new Mastery(7,50000))==2,"Nidalee threshold");
                Check(model.Named["Warwick"].ColorFor(new Mastery(5,12000))==2,"easy champion");
                Check(model.Rank(new Draft()).Count==0,"no blind suggestions");
                foreach(var set in new[]{"Kayle Karthus Xerath Jinx Sona","Tryndamere MasterYi Yasuo Jinx Nautilus","Sion Sejuani Chogath TahmKench Ornn","Riven LeeSin Irelia Kalista Rakan","Velkoz Jayce Xerath Jhin Ziggs","Morgana Lux Ashe Nautilus Leona","Evelynn Twitch Shaco Rengar Akali"}) {
                    var names=set.Split(' ');
                    var d=new Draft {Enemies=names.Select(s=>model.Named[s].Id).ToList()};
                    var ranking=model.Rank(d);
                    Console.WriteLine(set+" => "+string.Join(", ",ranking.Take(5).Select(r=>r.Kit.Hero.Key+" "+r.Score.ToString("0.0"))));
                    Check(ranking.All(r=>!d.Enemies.Contains(r.Kit.Hero.Id)),"enemy filtering");
                }
                var first=model.Rank(demo).First();
                Check(first.Kit.Hero==n,"strongest matchup independent of mastery");
                var yi=model.Named["MasterYi"];
                Draft Against(params string[] enemies)=>new Draft{Enemies=enemies.Select(key=>model.Named[key].Id).ToList()};
                YiReport Review(Draft d)=>model.EvaluateYi(d,model.Rank(d));
                Check(Review(new Draft()).Badge=="" && Review(new Draft()).Reason=="Waiting for picks","idle Yi");
                Check(Review(demo).Badge=="#"+(model.Rank(demo).FindIndex(s=>s.Kit.Hero==yi)+1),"original rank in Yi card");
                Check(Review(demo).Label=="Strong","immobile backline");
                var tanks=Review(Against("DrMundo","Sion"));
                Check(tanks.Label=="Strong" && tanks.Reason.Contains("tanks"),"tank matchup");
                Check(Review(Against("Ezreal")).Label=="Fine","neutral Yi matchup");
                var cc=Review(Against("Leona","Nautilus","Vi","Jinx"));
                Check(cc.Label=="Weak" && cc.Reason=="Lots of hard CC","lockdown matchup");
                Check(Review(Against("Jax")).Label=="Weak" && Review(Against("Rammus")).Label=="Weak","attack counters");
                Check(Review(Against("MasterYi")).Badge=="" && Review(Against("MasterYi")).Reason.Contains("Enemy"),"enemy Yi");
                var removed=demo.Copy();removed.Bans.Add(yi.Id);
                Check(Review(removed).Badge=="" && Review(removed).Label=="Banned","banned Yi");
                removed.Bans.Remove(yi.Id);removed.Allies.Add(yi.Id);
                Check(Review(removed).Label=="Taken" && Review(removed).Reason.Contains("Ally"),"ally Yi");
                removed.OwnPick=yi.Id;
                Check(Review(removed).Badge=="Locked" && Review(removed).Label==Review(demo).Label,"own Yi lock");
                foreach(var enemy in model.Heroes.Values.Where(h=>h!=yi)) {
                    var solo=Against(enemy.Key);
                    var ranks=model.Rank(solo);
                    var report=model.EvaluateYi(solo,ranks);
                    Check(report.Badge=="#"+(ranks.FindIndex(s=>s.Kit.Hero==yi)+1) && report.Reason.Length>0 && report.Reason.Length<=23,"Yi vs "+enemy.Name);
                }
                demo.Bans.Add(n.Id); demo.Allies.Add(model.Rank(demo).First().Kit.Hero.Id);
                Check(model.Rank(demo).All(r=>!demo.Used.Contains(r.Kit.Hero.Id)),"all picks/bans");
                var json=@"{""localPlayerCellId"":1,""myTeam"":[{""cellId"":1,""assignedPosition"":""jungle"",""championId"":0},{""cellId"":2,""championId"":24}],
                    ""theirTeam"":[{""cellId"":5,""championId"":11},{""cellId"":6,""championId"":555},{""cellId"":7,""championId"":0}],
                    ""bans"":{""myTeamBans"":[-1,0,35],""theirTeamBans"":[35,45]},
                    ""actions"":[[{""type"":""ban"",""completed"":true,""championId"":41},{""type"":""ban"",""completed"":false,""championId"":99}],
                    [{""type"":""pick"",""isAllyAction"":true,""completed"":true,""actorCellId"":2,""championId"":24},{""type"":""pick"",""completed"":true,""actorCellId"":5,""championId"":11},
                     {""type"":""pick"",""completed"":false,""actorCellId"":6,""championId"":555}]]}";
                var draft=Parse.Read(json);
                Check(draft.Role=="jungle" && draft.Enemies.SequenceEqual(new[]{11}) && draft.Allies.SequenceEqual(new[]{24}),"hover filtering");
                var local=Parse.Read(@"{""localPlayerCellId"":1,""myTeam"":[{""cellId"":1,""championId"":11}],""theirTeam"":[{""championId"":64}]}");
                Check(local.OwnPick==11 && Review(local).Badge=="Locked","recognized player's own Yi");
                Check(draft.Bans.SequenceEqual(new[]{35,45,41}),"bans");
                var legacy=Parse.Read(@"{""myTeam"":[{""championId"":1}],""theirTeam"":[{""championId"":64},{""championId"":11}]}");
                Check(legacy.Enemies.SequenceEqual(new[]{64,11}) && legacy.Allies.Single()==1,"team-only payload");
                var actions=Parse.Read(@"{""myTeam"":[],""theirTeam"":[{""championId"":0}],""actions"":[[{""championId"":11,""actorCellId"":6,""type"":""pick"",""completed"":true}]]}");
                Check(actions.Enemies.Single()==11,"visible completed action");
                Check(Parse.Masteries("[]")==null && Parse.Masteries("[{}]")==null,"mastery errors");
                Check(Parse.Masteries(@"[{""championId"":76,""championPoints"":1234,""championLevel"":2}]")[76].Level==2,"mastery level");
                if(args.Contains("--live")) {
                    var client=new League();
                    Snapshot snapshot=client.Poll();
                    if(!snapshot.Connected) Console.WriteLine(client.LastFailure);
                    Console.WriteLine($"Live check: {snapshot.Status}, phase {snapshot.Phase}, mastery rows {snapshot.Masteries?.Count}, picks {snapshot.Draft.Enemies.Count}");
                    Check(snapshot.Connected && snapshot.Masteries!=null && snapshot.Player!=null,"live local client");
                    Console.WriteLine("Player detected, full Riot ID available: "+snapshot.Player.Label.Contains("#"));
                    Console.WriteLine("Nidalee indicator: "+new[]{"red","yellow","green"}[n.ColorFor(snapshot.Masteries.TryGetValue(n.Id,out var mm)?mm:new Mastery(0,0))]);
                }
#if DESKTOP
                if(args.Contains("--preview")) WindowUI.Verify();
#endif
                Console.WriteLine("Passed "+total+" checks.");return 0;
            } catch(Exception e) { Console.Error.WriteLine(e);return 1; }
        }
        static void TestSessions() {
            var test=new League();
            const string first="{\"gameName\":\"North Star\",\"tagLine\":\"A1\",\"puuid\":\"test-one\"}";
            const string second="{\"gameName\":\"North Star\",\"tagLine\":\"B2\",\"puuid\":\"test-two\"}";
            const string oldPoints="[{\"puuid\":\"test-one\",\"championId\":99,\"championLevel\":11,\"championPoints\":88000}]";
            const string newPoints="[{\"puuid\":\"test-two\",\"championId\":99,\"championLevel\":1,\"championPoints\":800}]";
            string player=first,points=oldPoints;
            int calls=0;
            string Get(string path) {
                switch(path) {
                    case "/lol-summoner/v1/current-summoner":return player;
                    case "/lol-gameflow/v1/gameflow-phase":return "\"Lobby\"";
                    case "/lol-champion-mastery/v1/local-player/champion-mastery":calls++;return points;
                    default:throw new Exception("unexpected route");
                }
            }
            var a=test.ReadSession(Get);
            Check(a.Player.Label=="North Star#A1" && a.Masteries[99].Points==88000,"account A connected");
            Check(test.ReadSession(Get).Masteries[99].Points==88000 && calls==1,"cache belongs to A");
            player=second;points=newPoints;
            var b=test.ReadSession(Get);
            Check(b.Player.Key!=a.Player.Key && b.Player.Label=="North Star#B2" && b.Masteries[99].Points==800 && calls==2,"B immediately replaces A");
            player=null;
            var loggedOut=test.ReadSession(Get);
            Check(!loggedOut.Connected && loggedOut.Player==null && loggedOut.Masteries==null,"clear on logout");
            player=first;
            Check(test.ReadSession(Get).Masteries==null,"discard a stale mastery response");
            player=second;points=newPoints;
            string Change(string path) {
                var reply=Get(path);
                if(path.EndsWith("local-player/champion-mastery"))player=first;
                return reply;
            }
            var switched=test.ReadSession(Change);
            Check(!switched.Connected && switched.Player==null && switched.Masteries==null,"discard in-flight swap");
            points=oldPoints;
            Check(test.ReadSession(Get).Masteries[99].Level==11,"resync after changing accounts");
            Check(Player.Read("{}")==null && Player.Read(@"{""puuid"":""00000000-0000""}")==null,"no placeholder identities");
        }
    }
}
