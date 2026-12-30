using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace JungleDraft {
    sealed partial class WindowUI {
        Board board;
        Lane? roleOverride;
        Lane? Assignment=>Roles.Parse(state.Draft.Role);
        Lane LaneNow=>roleOverride??Assignment??Lane.Jungle;
        Draft Context=>manualContext?manual:state.Draft;
        readonly Dictionary<Lane,Hero> pins=new Dictionary<Lane,Hero>();
        readonly List<Button> laneButtons=new List<Button>();
        bool pinFailed=false;
        void SetupRoles() {
            using(var stream=Resources.Open("vs.ico")) {
                var logo=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var image=logo.Frames.OrderByDescending(x=>x.PixelWidth).First();
                F<Image>("Mark").Source=image;
                window.Icon=image;
            }
            LoadPins();
            Btn("Accounts").Click+=(o,e)=>Accounts();
            Btn("YiBox").Click+=(o,e)=>ChoosePin();
            foreach(var choice in new Lane?[]{null,Lane.Top,Lane.Jungle,Lane.Mid,Lane.ADC,Lane.Support}){
                var name=choice?.Display()??"Auto";
                var button=ButtonFor(name,()=>SelectLane(choice));
                button.FontSize=14;button.FontWeight=FontWeights.SemiBold;
                button.Padding=new Thickness(13,6,13,7);
                button.Margin=new Thickness(0,0,4,0);
                button.HorizontalContentAlignment=HorizontalAlignment.Center;
                button.ToolTip=choice.HasValue?"Show "+name+" recommendations":"Follow your assigned position in champ select";
                System.Windows.Automation.AutomationProperties.SetAutomationId(button,name+"Role");
                F<StackPanel>("RoleButtons").Children.Add(button);laneButtons.Add(button);
            }
        }
        void SelectLane(Lane? lane) {
            roleOverride=lane;
            if(manualContext && example) {
                var updated=model.Example(LaneNow);
                manual.Allies=updated.Allies;manual.AllyRoles=updated.AllyRoles;
            }
            HideDialog();expanded=-1;Search.Clear();Render();
        }
        void DrawRoles() {
            board=model.Analyze(Context,LaneNow);
            int i=0;
            foreach(var b in laneButtons) {
                bool chosen=i==(roleOverride.HasValue?(int)roleOverride+1:0);
                bool following=!roleOverride.HasValue && i==(int)LaneNow+1;
                b.Background=B(chosen?"#20433F":following?"#172A31":"Transparent");
                b.Foreground=B(chosen||following?Mint:Muted);
                i++;
            }
            string status=Assignment.HasValue?"Assigned "+Assignment.Value.Display():"No assignment";
            if(roleOverride.HasValue)status=manualContext?"Manual  ·  "+LaneNow.Display():status+"  ·  Viewing "+LaneNow.Display();
            else status=Assignment.HasValue?"Auto  ·  "+status:status+"  ·  Jungle default";
            Set("RoleState",status);
            F<TextBlock>("RoleState").ToolTip=status;
            UpdatePin();
        }
        void UpdatePin() {
            var hero=pins[board.Role];
            var f=model.Pinned(Context,board,hero);
            var portrait=Portrait(hero.Id,40);portrait.ToolTip=null;
            F<Border>("YiIcon").Child=portrait;
            Set("YiRank",f.Badge);
            Show("YiBadge",f.Badge.Length>0);
            Set("YiFit",f.Label);
            Set("YiReason",f.Reason);
            F<TextBlock>("YiFit").Foreground=B(f.Label=="Strong"?Mint:f.Label=="Weak"?Red:f.Label=="Fine"?Yellow:White);
            var box=Btn("YiBox");
            string summary=hero.Name+"   "+f.Badge+"   "+f.Label+"   ·   "+f.Reason;
            box.ToolTip=summary+"\nClick to change your "+board.Role.Display()+" favorite.\nSearch and mastery filters leave this rank unchanged.";
            System.Windows.Automation.AutomationProperties.SetName(box,summary);
        }
        void ChoosePin() {
            choosing=false;group=3;slot=0;
            Modal("Pin a champion for "+LaneNow.Display(),true);
            Query.Clear();choosing=true;Choices();Query.Focus();
        }
        void SavePin(int id) {
            if(!model.Pool[LaneNow].Any(k=>k.Hero.Id==id))return;
            pins[LaneNow]=model.Heroes[id];
            try { profiles.WritePins(ProfileKey,pins);pinFailed=false; }
            catch(IOException){pinFailed=true;}catch(UnauthorizedAccessException){pinFailed=true;}
            HideDialog();Render(false);
        }
        void PositionDialog(int which,int id) {
            var context=Context;
            int index=Group(which).IndexOf(id);
            if(index<0)return;
            choosing=false;
            var map=which==0?board.Enemy:board.Ally;
            Modal(model.Name(id)+"  ·  "+(which==0?"Enemy":"Ally")+" position",false);
            Body.Children.Add(Paragraph("Choose a position for this draft. Auto estimates the best fit from the visible picks. Changes only affect League Draft."));
            var line=new System.Windows.Controls.Primitives.UniformGrid{Columns=6,Margin=new Thickness(0,16,0,14)};
            var assigned=context.Forced.TryGetValue(id,out var saved)?(Lane?)saved:null;
            foreach(var l in new Lane?[]{null,Lane.Top,Lane.Jungle,Lane.Mid,Lane.ADC,Lane.Support}) {
                var t=Txt(l?.Display()??"Auto",14,l==assigned?Mint:White,true);
                t.HorizontalAlignment=HorizontalAlignment.Center;
                var b=ButtonFor(t,()=>{
                    Positions.Assign(Context,id,l);
                    HideDialog();expanded=-1;Render();
                },l==assigned?"#20433F":"#213047");
                b.Margin=new Thickness(0,0,5,0);b.Height=40;line.Children.Add(b);
            }
            Body.Children.Add(line);
            if(map.Best.ContainsKey(id)){
                var lane=map.Best[id];
                Body.Children.Add(Paragraph("Current position  ·  "+lane.Display()+(assigned.HasValue?"  (set by you)":which==1 && context.AllyRoles.ContainsKey(id)?"  (assigned)":"  (estimated)"),Mint,13));
            }
            if(page==1){
                var edit=ButtonFor(Txt("Change or remove pick",14,White,true),()=>Choose(which,index),"#263650");
                edit.HorizontalAlignment=HorizontalAlignment.Left;edit.Margin=new Thickness(0,16,0,0);edit.Padding=new Thickness(14,9,14,9);Body.Children.Add(edit);
            }
            Btn("CloseDialog").Focus();
        }
        string PositionText(int id,Positions pos) {
            if(!pos.Best.TryGetValue(id,out Lane l))return "Unknown";
            string label=l.Display();
            if(Context.Forced.ContainsKey(id))return label+"  ·  Set";
            if(pos==board.Ally && Context.AllyRoles.ContainsKey(id) && Context.AllyRoles[id]==l)return label+"  ·  Assigned";
            return label+(pos.Weight(id,l)<.6?" ?":"  ·  Est.");
        }
    }
}
