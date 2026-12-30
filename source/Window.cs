using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows.Shapes;
using System.Reflection;
using Screen=System.Windows.Forms.Screen;
using Path=System.Windows.Shapes.Path;
using static System.Windows.Visibility;
using static System.Windows.VerticalAlignment;

[assembly:AssemblyTitle("League Draft")]
[assembly:AssemblyProduct("League Draft")]
[assembly:AssemblyVersion("2.1.0.0")]
namespace JungleDraft {
    sealed partial class WindowUI {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after,int x,int y,int width,int height,uint flags);
        [STAThread] public static void Main() {
            var app=new Application();
            var ui=new WindowUI();
            ui.window.ShowActivated=false;
            ui.window.WindowStartupLocation=WindowStartupLocation.Manual;
            ui.window.SourceInitialized+=(s,e)=>ui.Place();
            ui.window.Loaded+=(s,e)=>{ui.Place();ui.Watch();};
            ui.window.Closed+=(s,e)=>ui.closed=true;
            app.Run(ui.window);
        }
        void Place() {
            var hwnd=new WindowInteropHelper(window).Handle;
            int dark=1;
            try {DwmSetWindowAttribute(hwnd,20,ref dark,4);} catch {}
            var screen=Screen.AllScreens.Where(m=>!m.Primary).OrderByDescending(m=>m.WorkingArea.X>=0).ThenBy(m=>Math.Abs(m.WorkingArea.X)).FirstOrDefault()??Screen.PrimaryScreen;
            var area=screen.WorkingArea;
            var scale=HwndSource.FromHwnd(hwnd)?.CompositionTarget?.TransformToDevice??Matrix.Identity;
            int w=Math.Min(area.Width,(int)(window.Width*scale.M11)),h=Math.Min(area.Height,(int)(window.Height*scale.M22));
            SetWindowPos(hwnd,IntPtr.Zero,area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h,0x14);
        }
        readonly Model model=new Model();
        readonly League league=new League();
        readonly Window window;
        readonly Dictionary<int,ImageSource> portraits=new Dictionary<int,ImageSource>();
        readonly Dictionary<int,Mastery> sample;
        readonly Dictionary<string,SolidColorBrush> colors=new Dictionary<string,SolidColorBrush>();
        Snapshot state=new Snapshot();
        Draft manual=new Draft();
        bool closed,example,choosing,offlineExample,manualContext;
        readonly ToggleButton[] switches;
        int page;
        int group,slot;
        int expanded=-1;
        const string White="#EFF4FB", Muted="#A2B2C7", Mint="#71E7C1", Yellow="#F4CB64", Red="#FF828A", Slate="#162030";
        string[] labels={"New","Learning","Familiar"};
        string[] tints={Red,Yellow,Mint};
        T F<T>(string name) where T:FrameworkElement => (T)window.FindName(name);
        Button Btn(string n)=>F<Button>(n);
        void Show(string n,bool yes) => F<FrameworkElement>(n).Visibility=yes?Visible:Collapsed;
        void Set(string n,string s) => F<TextBlock>(n).Text=s;
        TextBox Search=>F<TextBox>("Search");
        TextBox Query=>F<TextBox>("Query");
        StackPanel Body=>F<StackPanel>("ModalBody");
        Draft Current=>page==1?manual:state.Draft;
        bool Fake=>selected==null && page==1 && example && offlineExample && !state.Connected && state.Masteries==null;
        SolidColorBrush B(string value) {
            if(!colors.TryGetValue(value,out var b)) {
                b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));b.Freeze();colors.Add(value,b);
            }
            return b;
        }
        TextBlock Txt(string text,double size=14,string color=White,bool bold=false) =>
            new TextBlock{Text=text,FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=Center,TextTrimming=TextTrimming.CharacterEllipsis};
        Button ButtonFor(object content,Action action,string bg="Transparent") {
            var btn=new Button{Content=content,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=Center,
                Background=B(bg),Padding=new Thickness(0),FontWeight=FontWeights.Normal};
            btn.Click+=(o,s)=>action();
            return btn;
        }
        static Grid GridOf(params double[] widths) {
            var g=new Grid();
            foreach(double n in widths) g.ColumnDefinitions.Add(new ColumnDefinition{Width=n<0?new GridLength(-n,GridUnitType.Star):new GridLength(n)});
            return g;
        }
        static void Cell(Grid g,int index,FrameworkElement o, double indent=0) {
            if(indent!=0) o.Margin=new Thickness(indent,0,0,0);
            Grid.SetColumn(o,index);g.Children.Add(o);
        }
        static StackPanel Stack(params UIElement[] items) {
            var s=new StackPanel{VerticalAlignment=Center};
            foreach(var el in items)s.Children.Add(el);
            return s;
        }
        static StackPanel Horizontal(params UIElement[] items) {
            var s=Stack(items);s.Orientation=Orientation.Horizontal;return s;
        }
        FrameworkElement Portrait(int id,int width) {
            if(!portraits.ContainsKey(id)) return new Border{Width=width,Height=width,Background=B("#26374B"),CornerRadius=new CornerRadius(5),Child=Txt("?")};
            return new Border{Width=width,Height=width,CornerRadius=new CornerRadius(width>=36?7:4),ToolTip=model.Name(id),
                Background=new ImageBrush(portraits[id]){Stretch=System.Windows.Media.Stretch.UniformToFill},VerticalAlignment=Center,
                BorderBrush=B("#22FFFFFF"),BorderThickness=new Thickness(1)};
        }
        void LoadPortraits() {
            var sheets=new Dictionary<string,BitmapImage>();
            foreach(var h in model.Heroes.Values) {
                if(!sheets.ContainsKey(h.Sheet)) {
                    using(var s=Resources.Open(h.Sheet)) {
                        var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=s;img.EndInit();img.Freeze();
                        sheets.Add(h.Sheet,img);
                    }
                }
                var crop=new CroppedBitmap(sheets[h.Sheet],new Int32Rect(h.X+2,h.Y+2,44,44));crop.Freeze();
                portraits.Add(h.Id,crop);
            }
        }
        WindowUI(string dataRoot=null) {
            profiles=new ProfileStore(dataRoot??System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"League Draft"));
            using(var layout=Resources.Open("Layout.xaml")) window=(Window)XamlReader.Load(layout);
            LoadPortraits();
            sample=model.Sample();
            SetupRoles();
            switches=new[]{F<ToggleButton>("RedSwitch"),F<ToggleButton>("YellowSwitch"),F<ToggleButton>("GreenSwitch")};
            foreach(var toggle in switches) {
                toggle.Checked+=FilterChanged;
                toggle.Unchecked+=FilterChanged;
            }
            Btn("Live").Click+=(s,e)=>Go(0);
            Btn("Manual").Click+=(s,e)=>Go(1);
            Btn("Masteries").Click+=(s,e)=>Go(2);
            Btn("SeeAll").Click+=(s,e)=>Go(2);
            Btn("Example").Click+=(s,e)=>LoadExample();
            Btn("Enter").Click+=(s,e)=>{manual=new Draft();example=false;Go(1);Choose(0,0);};
            Btn("Load").Click+=(s,e)=>LoadExample();
            Btn("CopyLive").Click+=(s,e)=>{manual=state.Draft.Copy();example=false;Go(1);};
            Btn("Clear").Click+=(s,e)=>{manual=new Draft();example=false;Go(1);};
            Btn("Reset").Click+=(s,e)=>Search.Clear();
            Btn("Info").Click+=(s,e)=>Guide();
            Btn("CloseDialog").Click+=(s,e)=>HideDialog();
            Search.TextChanged+=(s,e)=>{expanded=-1;List(true);};
            Query.TextChanged+=(s,e)=>{if(choosing) Choices();};
            window.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape) {
                    if(F<Border>("Shade").IsVisible) HideDialog();
                    else Search.Clear();
                    e.Handled=true;
                }
                if(e.Key==Key.Enter && choosing && Query.IsKeyboardFocused) {
                    var found=ChoicesForQuery().FirstOrDefault();
                    if(found!=null) Select(found.Id);
                    e.Handled=true;
                }
            };
            F<Canvas>("Scenery").SizeChanged+=(s,e)=>Forest();
            Render();
        }
        async void Watch() {
            while(!closed) {
                var next=await Task.Run(()=>league.Poll());
                if(closed) return;
                Apply(next);
                await Task.Delay(next.Draft.Active?950:next.Connected?2800:4500);
            }
        }
        void Apply(Snapshot next) {
            var before=state;
            bool accountChanged=before.Player?.Key!=next.Player?.Key;
            bool playerUpdate=accountChanged || before.Player?.Label!=next.Player?.Label || before.Masteries!=next.Masteries;
            state=next;
            if(state.Connected) offlineExample=false;
            if(accountChanged) {
                if(next.Player!=null)selected=null;
                if(!accountDialog && choosing && group==3)HideDialog();
                LoadPins();
                expanded=-1;
                foreach(var toggle in switches)toggle.IsChecked=true;
            }
            if(playerUpdate && state.Masteries!=null && profiles.Remembered(state.Player?.Key)) {
                RememberPlayer();
                if(selected!=null && selected.Player.Key==state.Player.Key){selected=null;LoadPins();}
            }
            if(accountDialog && (playerUpdate || before.Status!=next.Status))Accounts();
            if(next.Draft.Active && (!before.Draft.Active || accountChanged)) {roleOverride=null;Go(0);return;}
            if(next.Draft.Active && before.Draft.Active) {
                foreach(var item in before.Draft.Forced.Where(x=>next.Draft.Enemies.Contains(x.Key)||next.Draft.Allies.Contains(x.Key)).ToArray())
                    next.Draft.Forced[item.Key]=item.Value;
                if(before.Draft.Key!=next.Draft.Key && page==0 && !choosing)HideDialog();
            }
            if(before.Draft.Key!=next.Draft.Key || before.Phase!=next.Phase || before.Status!=next.Status || playerUpdate) {
                bool reset=accountChanged || (page==0 && before.Draft.Key!=next.Draft.Key);
                if(reset) {expanded=-1;Search.Clear();}
                Render(reset);
            }
        }
        void LoadExample() {manual=model.Example(LaneNow);example=true;offlineExample=!state.Connected;Go(1);}
        void Go(int index) {
            if(index==0 && selected!=null){selected=null;LoadPins();}
            if(index==0 && manualContext && state.Draft.Active)roleOverride=null;
            if(index!=2) manualContext=index==1;
            HideDialog();page=index;expanded=-1;Search.Clear();Render();
        }
        void FilterChanged(object sender,RoutedEventArgs e) {
            expanded=-1;
            List(true);
        }
        void Render(bool reset=true) {
            for(int i=0;i<3;i++) {
                var b=Btn(new[]{"Live","Manual","Masteries"}[i]);
                b.Background=B(i==page?"#203B3C":"Transparent");b.Foreground=B(i==page?Mint:Muted);
            }
            DrawRoles();
            RefreshAccountButton();
            Set("Status",state.Status);
            F<TextBlock>("Status").ToolTip=state.Status;
            F<System.Windows.Shapes.Ellipse>("Dot").Fill=B(state.Connected?Mint:"#889BB1");
            bool waiting=page==0 && !state.Draft.Active;
            Show("Waiting",waiting);Show("Board",!waiting);
            Set("Footer",waiting?"Read-only  •  Runs locally on this PC": page==2?"Difficulty sets the mastery thresholds.   Click ? for details.":"Draft fit determines rank.   Mastery only changes the color label.");
            if(pinFailed)Set("Footer","Favorite saved for this session only.");
            if(waiting) {Idle();return;}
            Show("Team",page!=2);
            if(page!=2) Teams();
            Set("Heading",LaneNow.Display()+(page==2?" mastery":" counters"));
            var hint=F<TextBlock>("Hint");
            hint.Foreground=B(Muted);
            hint.Text=page==2?"Sorted by mastery points. Harder champions need more practice to reach green.":
                Current.Enemies.Any(id=>!model.Heroes.ContainsKey(id))?"A newer champion is missing from this version. Only recognized picks are scored.":
                board.Summary+"    •    Click a portrait to adjust positions.";
            if(selected!=null) {
                hint.Foreground=B(Yellow);
                hint.Text=(page==2?"":board.Summary+"    •    ")+"Saved mastery for "+selected.Player.Label+"  ·  "+selected.At.ToLocalTime().ToString("g");
            }
            else if(Fake) {hint.Foreground=B(Yellow);hint.Text=board.Summary+"    •    Sample mastery while offline.";}
            else if(state.Masteries==null) {hint.Text=(page==2?"":board.Summary+"    •    ")+"Mastery unavailable. Connect to League to sync.";}
            List(reset);
        }
        void Idle() {
            string body=state.Connected?"Enemy picks will appear automatically as the other team locks in.":
                "Sign in to League of Legends. You can also enter picks without the client.";
            if(state.Connected && (state.Phase=="InProgress" || state.Phase=="GameStart" || state.Phase=="Reconnect")) body="Game in progress. Your next draft will appear here automatically.";
            Set("WaitTitle",state.Connected?"Waiting for champ select":state.Status=="Looking for League"?"Looking for League":"Waiting for League");
            Set("WaitBody",body);
            var highlights=F<UniformGrid>("Highlights");highlights.Children.Clear();
            bool ready=state.Masteries!=null;
            Set("Sync",ready?"Highest mastery  ·  "+LaneNow.Display():"Mastery colors");
            if(ready) {
                foreach(var h in model.Pool[LaneNow].Select(k=>k.Hero).OrderByDescending(h=>GetMastery(h).Points).ThenBy(h=>h.Name).Take(3)) {
                    var tile=GridOf(57,-1);
                    Cell(tile,0,Portrait(h.Id,42),4);
                    Cell(tile,1,Stack(Txt(h.Name,15,White,true),Rating(h,true)));
                    highlights.Children.Add(Tile(tile,highlights.Children.Count));
                }
            } else {
                for(int i=0;i<3;i++) {
                    var circle=new Ellipse{Fill=B(tints[i]),Width=9,Height=9,Margin=new Thickness(0,1,8,0)};
                    highlights.Children.Add(Tile(Stack(Horizontal(circle,Txt(labels[i],15,tints[i],true)),
                        Txt(new[]{"Little practice","Some practice","High mastery"}[i],13,Muted)),i));
                }
            }
        }
        Border Tile(UIElement c,int index)=>new Border{Background=B(Slate),CornerRadius=new CornerRadius(9),
            Margin=new Thickness(index==0?0:5,0,index==2?0:5,0),Padding=new Thickness(13,12,9,12),Child=c};
        Mastery GetMastery(Hero h) {
            var map=Fake?sample:PointsForView;
            return map==null?null:map.TryGetValue(h.Id,out var m)?m:new Mastery(0,0);
        }
        static string Points(Mastery m)=>m==null?"No data":$"M{m.Level}  ·  {m.Points:N0} pts";
        FrameworkElement Rating(Hero h,bool compact=false) {
            var data=GetMastery(h);
            int mark=h.ColorFor(data);
            string tint=mark<0?Muted:tints[mark];
            var dot=new Ellipse{Fill=B(tint),Width=8,Height=8,Margin=new Thickness(0,1,7,0)};
            var top=Horizontal(dot,Txt(compact?Points(data):mark<0?"Unknown":labels[mark],compact?13:14,tint,true));
            var s=Stack(top);
            if(!compact) {var sub=Txt(Points(data),12,Muted);sub.Margin=new Thickness(0,3,0,0);s.Children.Add(sub);}
            s.ToolTip=$"{h.Name}   •   {Points(data)}\nDifficulty  ·  {h.DifficultyLabel}\nYellow at {h.Yellow:N0} points   •   Green at {h.Green:N0} points";
            return s;
        }
        void Teams() {
            bool edit=page==1;
            Show("ManualTools",edit);Show("CopyLive",edit && state.Draft.Active);Show("Role",!edit);
            Set("Role","Estimated positions  ·  Click to adjust");
            Set("Count",edit?(example?"Sample picks":"Manual picks"):Current.Enemies.Count+" of 5 locked");
            var panel=F<UniformGrid>("Enemies");panel.Children.Clear();
            for(int i=0;i<5;i++) {
                int pos=i;
                var g=GridOf(49,-1);
                bool filled=i<Current.Enemies.Count;
                if(filled) {
                    int id=Current.Enemies[i];
                    Cell(g,0,Portrait(id,37));
                    var roleLabel=Txt(PositionText(id,board.Enemy),12,Current.Forced.ContainsKey(id)?Mint:Muted);
                    var name=Txt(model.Name(id),14,White,true);
                    Cell(g,1,Stack(name,roleLabel),2);
                } else {
                    var plus=Txt(edit?"+":"?",20,edit?Mint:Muted);
                    plus.HorizontalAlignment=HorizontalAlignment.Center;
                    Cell(g,0,plus);Cell(g,1,Txt(edit?"Add pick":"Waiting",13,Muted));
                }
                FrameworkElement v;
                if(filled || edit) {
                    int pickId=filled?Current.Enemies[i]:0;
                    var b=ButtonFor(g,()=>{if(filled)PositionDialog(0,pickId);else Choose(0,pos);},Slate);
                    b.ToolTip=filled?model.Name(pickId)+"  ·  Click to adjust position"+(edit?" or change pick":""):"Add an enemy";
                    v=b;
                } else v=new Border{Background=B(Slate),Child=g,CornerRadius=new CornerRadius(7)};
                v.Margin=new Thickness(i==0?0:4,0,i==4?0:4,0);panel.Children.Add(v);
            }
            var line=F<StackPanel>("Others");line.Children.Clear();
            for(int j=1;j<=2;j++) {
                int pickGroup=j;
                var items=Group(pickGroup);
                var title=Txt(j==1?"Allies":"Bans",13,Muted,true);title.Margin=new Thickness(j==1?0:25,0,10,0);
                line.Children.Add(title);
                if(!edit && !items.Any())line.Children.Add(Txt("—",13,Muted));
                for(int k=0;k<items.Count;k++) {
                    int index=k;
                    var icon=Portrait(items[k],25);
                    FrameworkElement entry=icon;
                    int champ=items[k];
                    if(pickGroup==1 && champ!=Current.OwnPick) {
                        var b=ButtonFor(icon,()=>PositionDialog(1,champ));
                        icon.ToolTip=null;
                        b.ToolTip=model.Name(champ)+"  ·  "+PositionText(champ,board.Ally)+"  ·  Click to adjust";
                        entry=b;
                    } else if(edit) {
                        var b=ButtonFor(icon,()=>Choose(pickGroup,index));
                        b.ToolTip="Change or remove "+model.Name(champ);entry=b;
                    }
                    entry.Margin=new Thickness(0,0,5,0);line.Children.Add(entry);
                }
                if(edit && items.Count<(j==1?5:10)) {
                    var t=Txt("+",17,Mint);t.HorizontalAlignment=HorizontalAlignment.Center;
                    var add=ButtonFor(t,()=>Choose(pickGroup,items.Count),"#1C2A3A");
                    add.ToolTip=j==1?"Add an allied pick":"Add a ban";add.Width=26;add.Height=26;line.Children.Add(add);
                }
            }
        }
        List<int> Group(int which) => which==0?Current.Enemies:which==1?Current.Allies:Current.Bans;

        static string Norm(string text) => new string(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        static bool Matches(Hero h,string term) => Norm(h.Name).Contains(term)||Norm(h.Key).Contains(term);
        static Grid Columns()=> GridOf(46,55,133,-1,150,24);
        void List(bool reset) {
            if(board==null)return;
            bool mastery=page==2;
            string term=Norm(Search.Text);
            Show("Placeholder",Search.Text.Length==0);Show("Reset",Search.Text.Length>0);
            var head=F<Grid>("ColumnNames");head.Children.Clear();
            var cols=Columns();cols.Margin=new Thickness(0,0,12,0);
            Cell(cols,0,Txt("#",12,Muted,true),16);
            Cell(cols,1,Txt("CHAMPION",12,Muted,true));Grid.SetColumnSpan(cols.Children[1],2);
            Cell(cols,3,Txt(mastery?"PRACTICE THRESHOLDS":"MATCHUP",12,Muted,true));
            Cell(cols,4,Txt(Fake?"SAMPLE MASTERY":selected!=null?"SAVED MASTERY":"YOUR MASTERY",12,Muted,true));
            head.Children.Add(cols);
            var panel=F<StackPanel>("Rows");
            var scroll=F<ScrollViewer>("ListScroll");
            double offset=scroll.VerticalOffset;
            panel.Children.Clear();
            var suggestions=mastery?model.Pool[LaneNow].OrderByDescending(k=>GetMastery(k.Hero)?.Points??0).ThenBy(k=>k.Hero.Name).Select(k=>new Suggestion{Kit=k}).ToList():board.List;
            bool rated=Fake || PointsForView!=null;
            foreach(var toggle in switches) toggle.IsEnabled=rated;
            bool filtering=rated && switches.Any(x=>x.IsChecked!=true);
            int i=0;
            bool hiddenByColor=false;
            foreach(var r in suggestions) {
                var hero=r.Kit.Hero;
                int place=++i;
                if(!Matches(hero,term)) continue;
                int band=hero.ColorFor(GetMastery(hero));
                if(band>=0 && switches[band].IsChecked!=true) {hiddenByColor=true;continue;}
                var g=Columns();g.Height=66;
                bool active=expanded==hero.Id;
                var rank=Txt(place.ToString("00"),14,place<=3?Mint:Muted,true);
                rank.HorizontalAlignment=HorizontalAlignment.Center;
                Cell(g,0,rank);
                Cell(g,1,Portrait(hero.Id,42));
                var name=Txt(hero.Name,16,White,true);name.ToolTip=hero.Name;
                var difficulty=Txt(hero.DifficultyLabel,12,Muted);difficulty.Margin=new Thickness(0,3,0,0);
                var champ=Stack(name,difficulty);champ.Margin=new Thickness(0,0,6,0);Cell(g,2,champ);
                var a=Txt(mastery?$"Yellow at {hero.Yellow:N0} points":r.Kit.Plan,14,White);
                var b=Txt(mastery?$"Green at {hero.Green:N0} points":(string.IsNullOrEmpty(r.Readout)?r.MatchText:r.Readout),13,Muted);
                b.Margin=new Thickness(0,3,0,0);
                var pair=Stack(a,b);pair.Margin=new Thickness(0,0,14,0);pair.ToolTip=a.Text+"\n"+b.Text;Cell(g,3,pair);
                Cell(g,4,Rating(hero));
                Cell(g,5,Txt(active?"\uE70E":"\uE70D",11,Muted));
                ((TextBlock)g.Children[5]).FontFamily=new FontFamily("Segoe MDL2 Assets");
                var body=Stack(g);
                if(active) {
                    var detail=Stack();detail.Margin=new Thickness(17,0,23,14);
                    detail.Children.Add(new Border{Height=1,Background=B("#304055"),Margin=new Thickness(0,0,0,9)});
                    if(!mastery) {
                        detail.Children.Add(Paragraph(r.Kit.Plan+". "+r.Kit.Risk,White,14));
                        detail.Children.Add(Paragraph(r.Detail,Muted,13));
                        if(!string.IsNullOrEmpty(r.AllyNote))detail.Children.Add(Paragraph("Team fit  ·  "+r.AllyNote,"#9FCAFF",13));
                        if(r.Targets.Any()) detail.Children.Add(Paragraph("Good into "+string.Join(", ",r.Targets.Select(h=>h.Name))+".",Mint,13));
                        if(r.Threats.Any()) detail.Children.Add(Paragraph("Watch out for "+string.Join(", ",r.Threats.Select(h=>h.Name))+".",Yellow,13));
                    } else detail.Children.Add(Paragraph(r.Kit.Plan+". "+r.Kit.Risk,White,14));
                    detail.Children.Add(Paragraph($"Mastery level and points are shown separately from rank. {hero.Name} turns yellow at {hero.Yellow:N0} points and green at {hero.Green:N0}.",Muted,13));
                    body.Children.Add(detail);
                }
                var row=ButtonFor(body,()=>{expanded=active?-1:hero.Id;List(false);},active?"#1B3040":place==1&&!mastery?"#142930":"#141E2D");
                row.Tag=hero.Id;
                row.Margin=new Thickness(0,0,0,5);
                panel.Children.Add(row);
            }
            string absent=suggestions.Count==0?(Current.Enemies.Count==0?
                (page==0?"Waiting for the first enemy to lock in.":"Add an enemy pick above to start ranking champions."):"No recognized enemy picks yet."):"No champions found. Try a different name.";
            if(hiddenByColor) absent="The mastery switches are hiding these picks. Turn a color back on to show them.";
            Show("Empty",panel.Children.Count==0);Show("ColumnNames",panel.Children.Count!=0);
            Set("Empty",absent);
            Set("Total",suggestions.Count==0?"":term=="" && !filtering?suggestions.Count+(mastery?" champions":" ranked"):panel.Children.Count+" of "+suggestions.Count);
            scroll.ScrollToVerticalOffset(reset?0:offset);
            if(expanded!=-1) {
                var open=panel.Children.OfType<Button>().FirstOrDefault(x=>x.Background==B("#1B3040"));
                if(open!=null) open.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>open.BringIntoView()));
            }
        }
        TextBlock Paragraph(string s,string color=Muted,int size=14) {
            var x=Txt(s,size,color);x.TextWrapping=TextWrapping.Wrap;x.TextTrimming=TextTrimming.None;
            x.LineHeight=size+6;x.Margin=new Thickness(0,2,0,2);
            return x;
        }
        void Modal(string title,bool search) {
            Set("DialogTitle",title);
            Show("Shade",true);Show("PickerBox",search);Body.Children.Clear();
            ((Grid)F<Border>("Shade").Parent).Children[0].IsEnabled=false;
            F<ScrollViewer>("ModalScroll").ScrollToTop();
        }
        void HideDialog() {
            accountDialog=false;
            Show("Shade",false);
            ((Grid)F<Border>("Shade").Parent).Children[0].IsEnabled=true;
            choosing=false;Body.Children.Clear();
        }
        void Choose(int which,int index) {
            group=which;slot=index;choosing=false;
            var list=Group(group);
            string title=new[]{"Choose an enemy","Choose an ally","Ban a champion"}[group];
            if(slot<list.Count) title="Replace "+model.Name(list[slot]);
            Modal(title,true);Query.Clear();choosing=true;Choices();
            Query.Focus();
        }
        IEnumerable<Hero> ChoicesForQuery() {
            string term=Norm(Query.Text);
            var used=new HashSet<int>(manual.Used);
            IEnumerable<Hero> choices=group==3?model.Pool[LaneNow].Select(k=>k.Hero):model.Heroes.Values.Where(h=>!used.Contains(h.Id));
            return choices.Where(h=>Matches(h,term)).OrderByDescending(h=>Norm(h.Name).StartsWith(term)).ThenBy(h=>h.Name);
        }
        void Select(int id) {
            if(group==3){SavePin(id);return;}
            var picks=Group(group);
            if(slot<picks.Count) {
                var old=picks[slot];manual.Forced.Remove(old);manual.AllyRoles.Remove(old);
                if(manual.OwnPick==old)manual.OwnPick=0;
            }
            if(id==0) {if(slot<picks.Count) picks.RemoveAt(slot);}
            else if(!Current.Used.Contains(id)) {
                if(slot<picks.Count) picks[slot]=id;
                else if(picks.Count<(group==2?10:5))picks.Add(id);
            }
            example=false;
            HideDialog();expanded=-1;Search.Clear();Render();
        }
        void Choices() {
            Show("PickHint",Query.Text.Length==0);
            Body.Children.Clear();
            var items=Group(group);
            if(group!=3 && slot<items.Count) {
                var b=ButtonFor(Txt("Remove "+model.Name(items[slot]),14,Red,true),()=>Select(0),"#302331");
                b.Padding=new Thickness(12,8,12,8);b.Margin=new Thickness(0,1,5,10);Body.Children.Add(b);
            }
            var grid=new UniformGrid{Columns=4};
            foreach(var h in ChoicesForQuery()) {
                var p=GridOf(41,-1);Cell(p,0,Portrait(h.Id,30));Cell(p,1,Txt(h.Name,13,White));
                var item=ButtonFor(p,()=>Select(h.Id),"#1D293B");
                item.Height=44;item.Margin=new Thickness(0,0,5,6);item.ToolTip=h.Name;
                grid.Children.Add(item);
            }
            if(grid.Children.Count==0) Body.Children.Add(Paragraph("No matching champions available."));
            Body.Children.Add(grid);F<ScrollViewer>("ModalScroll").ScrollToTop();
        }
        void Guide() {
            Modal("How League Draft works",false);
            void Section(string title) {
                var h=Txt(title,16,White,true);h.Margin=new Thickness(0,9,0,4);Body.Children.Add(h);
            }
            void Note(string body) => Body.Children.Add(Paragraph(body));
            Section("Positions and matchups");
            Note("Auto follows the role assigned to you in champ select and uses Jungle while waiting. Choose a role to override it. New live drafts start on Auto. Select enemy or ally portraits to adjust positions locally.");
            Note("Est. means estimated, ? means uncertain and Set means you chose the position. The app compares possible lineups from visible picks. It has no access to hidden enemy assignments.");
            Note("Top and Mid prioritize lane trades. Jungle emphasizes the full composition. ADC and Support consider both opponents and the allied partner. Matchup rules, team balance and pair bonuses affect the order. Picks and bans are excluded. Scores do not represent patch win rates.");
            Section("Your favorite");
            Note("Click the champion beside the title to pin a different favorite for each role. The number shows the rank before filters. Weak, Fine and Strong describe the matchup. For Master Yi the verdict also accounts for lockdown and attack denial.");
            Section("Personal mastery");
            Note("The three switches hide or show each color across lists. Search and switches keep the original rank numbers. Unknown mastery stays visible.");
            Note("M is your mastery level. The color estimates familiarity from your mastery points and Riot’s difficulty rating. It cannot predict the outcome of your next game.");
            var g=new UniformGrid{Columns=4,Margin=new Thickness(0,7,0,7)};
            string[][] data={new[]{"Difficulty","New","Learning","Familiar"},new[]{"Easy  1–3","0–1,499","1,500–11,999","12,000+"},new[]{"Moderate  4–6","0–4,999","5,000–24,999","25,000+"},new[]{"Hard  7–10","0–9,999","10,000–49,999","50,000+"}};
            for(int r=0;r<4;r++)for(int c=0;c<4;c++){
                var cell=Txt(data[r][c],13,c==0?White:tints[c-1],r==0);cell.Margin=new Thickness(0,3,0,3);g.Children.Add(cell);
            }
            Body.Children.Add(g);
            Note("A zero difficulty value uses the Moderate thresholds and displays Est. as a reminder.");
            Note("Gray means the client has no usable mastery response. Once synced, champions absent from the returned list count as zero points. Sample points appear only in a labeled offline example.");
            Section("Accounts");
            Note("Live follows the signed-in League player. To keep a local copy of their Riot ID and mastery, open Accounts and choose Remember account. Select a saved copy for Manual and Mastery. Follow League or Live returns to the active account.");
            Note("Your pin choices are saved separately for each account. Saved mastery uses Windows user encryption. Anyone using your Windows session can see profiles you remember. Forget removes the saved name and mastery.");
            Section("Local connection");
            Note("Open the League of Legends desktop client and sign in. Live switches to your draft when champ select starts. In Manual, select portraits to change picks or remove them. Search filters the ranked list without changing the order.");
            Note("The app only reads the local client. It sends no picks, saves no login credentials, and has no external server. The League Client API is unsupported and may change.");
            Section("Data and attribution");
            Note("Champion names, portraits and difficulty values come from Riot Data Dragon 16.24.1. Draft rules and practice thresholds are local estimates.");
            Body.Children.Add(Paragraph("League Draft is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc",Muted,12));
            Btn("CloseDialog").Focus();
        }

        void Forest() {
            var canvas=F<Canvas>("Scenery");
            double w=canvas.ActualWidth,h=canvas.ActualHeight;
            canvas.Children.Clear();
            if(w<1 || h<1) return;
            var visual=new DrawingVisual();
            using(var d=visual.RenderOpen()) {
                d.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
                Point P(double x,double y)=>new Point(w*x,h*y);
                var sky=new RadialGradientBrush{Center=new Point(.5,.54),GradientOrigin=new Point(.5,.54),RadiusX=.55,RadiusY=.6};
                sky.GradientStops.Add(new GradientStop(B("#33747D").Color,0));
                sky.GradientStops.Add(new GradientStop(B("#1C3950").Color,.5));
                sky.GradientStops.Add(new GradientStop(B("#111B2C").Color,1));
                d.DrawRectangle(sky,null,new Rect(0,0,w,h));
                var rnd=new Random(917);
                for(int i=0;i<85;i++) {
                    double x=rnd.NextDouble()*.84+.08,y=rnd.NextDouble()*.58+.06,r=rnd.NextDouble()*.9+.22;
                    d.DrawEllipse(B(i%4==0?"#80DDF9ED":"#487FE3E5"),null,P(x,y),r,r);
                }
                double rad=Math.Min(34,h*.135);
                d.DrawEllipse(B("#106AE3C6"),null,P(.5,.395),rad*1.38,rad*1.38);
                d.DrawEllipse(B("#0E8DF9D8"),null,P(.5,.395),rad*1.9,rad*1.9);
                d.DrawEllipse(B("#A6F7DA"),null,P(.5,.395),rad,rad);
                void Shape(string fill,params Point[] points) {
                    var geo=new StreamGeometry();
                    using(var z=geo.Open()){z.BeginFigure(points[0],true,true);for(int j=1;j<points.Length;j++)z.LineTo(points[j],false,false);}
                    geo.Freeze();d.DrawGeometry(B(fill),null,geo);
                }
                Shape("#235064",P(0,1),P(0,.5),P(.24,.46),P(.31,.31),P(.315,.35),P(.34,.32),P(.41,.55),P(.455,.48),P(.52,.58),P(.60,.36),P(.645,.48),P(.7,.3),P(.8,.62),P(1,.54),P(1,1));
                Shape("#306477",P(.20,.57),P(.31,.31),P(.295,.43),P(.32,.41),P(.25,.55));
                Shape("#306477",P(.54,.52),P(.60,.36),P(.59,.45),P(.62,.47),P(.57,.50));
                Shape("#1B394F",P(0,1),P(0,.46),P(.21,.4),P(.36,.58),P(.4,.56),P(.52,.68),P(.61,.53),P(.66,.57),P(.8,.38),P(1,.51),P(1,1));
                Shape("#2D6373",P(0,.67),P(1,.67),P(1,1),P(0,1));
                for(int i=0;i<68;i++) {
                    double x=.5+(rnd.NextDouble()-.5)*.38,y=.675+.31*rnd.NextDouble();
                    double span=rnd.NextDouble()*.036;
                    d.DrawLine(new Pen(B(Math.Abs(.5-x)<.04?"#80AAF1E7":"#4055A5A9"),1.25),P(x,y),P(x+span,y));
                }
                void Tree(double x,double y,double height,string fill) {
                    double width=height*.195;
                    for(int j=0;j<4;j++) {
                        double a=y-height+height*j*.19,b=a+height*(.40+.018*j);
                        double f=width*(.45+j*.21);
                        Shape(fill,new Point(x,a),new Point(x-f,b),new Point(x,b-height*.045),new Point(x+f,b));
                    }
                }
                for(int side=0;side<2;side++) {
                    double X(double u)=>side==0?u:1-u;
                    for(int layer=0;layer<3;layer++) {
                        string shade=new[]{"#173447","#13283C","#111B2C"}[layer];
                        double length=.466-.052*layer+.005*side;
                        double Start(double t)=>.42+.105*layer+Math.Sin(t*18+side*2)*.026+(.275+.006*layer)*(t/length);
                        var bank=new List<Point>();
                        bank.Add(P(X(0),1));
                        for(double x=0;x<length;x+=.006) {
                            double y=Start(x);
                            bank.Add(P(X(x),y));
                            double ht=(.04+rnd.NextDouble()*.15)*(1+layer*.48)*(1.25-x*1.8)*h;
                            Tree(X(x)*w,y*h+1,Math.Min(ht,y*h-.02*h),shade);
                        }
                        bank.Add(P(X(length),Start(length)));
                        bank.Add(P(X(length-.18),1));
                        Shape(shade,bank.ToArray());
                    }
                }
                var fade=new LinearGradientBrush(B("#00111B2C").Color,B("#11111B2C").Color,90);
                fade.GradientStops.Clear();fade.GradientStops.Add(new GradientStop(B("#00111B2C").Color,0));fade.GradientStops.Add(new GradientStop(B("#111B2C").Color,1));
                d.DrawRectangle(fade,null,new Rect(0,.71*h,w,.29*h));
                for(int side=0;side<2;side++) {
                    var edge=new LinearGradientBrush(B("#111B2C").Color,B("#00111B2C").Color,new Point(side,0),new Point(1-side,0));
                    d.DrawRectangle(edge,null,new Rect(side==0?0:w*.8,0,w*.2,h));
                }
                d.Pop();
            }
            var img=new DrawingImage(visual.Drawing);img.Freeze();
            canvas.Children.Add(new Image{Source=img,Width=w,Height=h,Stretch=System.Windows.Media.Stretch.Fill});
        }
#if TEST
        internal static void Verify() {
            var app=new Application();
            var ui=new WindowUI(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"league-ui-"+Guid.NewGuid().ToString("N")));
            var root=(FrameworkElement)ui.window.Content;
            void Capture(string name,int w=934,int h=828) {
                root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();ui.Forest();root.UpdateLayout();
                var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
                bitmap.Render(root);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var file=File.Create(name+".png"))encoder.Save(file);
            }
            ui.Apply(new Snapshot{Connected=true,Status="League connected",Phase="Lobby",Masteries=ui.sample});
            Capture("lobby");
            ui.Apply(new Snapshot{Status="League offline"});
            ui.LoadExample();Capture("sample");
            var rows=ui.F<StackPanel>("Rows");
            var all=ui.board.List;
            string yiRank=ui.F<TextBlock>("YiRank").Text;
            void CheckRows() {
                var expected=all.Where(r=>{
                    var h=r.Kit.Hero;
                    return Matches(h,Norm(ui.Search.Text)) && ui.switches[h.ColorFor(ui.GetMastery(h))].IsChecked==true;
                }).ToArray();
                if(rows.Children.Count!=expected.Length) throw new Exception("wrong number of filtered rows");
                for(int index=0;index<expected.Length;index++) {
                    var row=(Button)rows.Children[index];
                    var line=(Grid)((StackPanel)row.Content).Children[0];
                    var number=((TextBlock)line.Children[0]).Text;
                    if((int)row.Tag!=expected[index].Kit.Hero.Id || number!=(all.IndexOf(expected[index])+1).ToString("00")) throw new Exception("filter changed rank or order");
                }
                if(ui.F<TextBlock>("YiRank").Text!=yiRank || ui.F<TextBlock>("YiFit").Text!="Strong") throw new Exception("pinned Yi changed with filter");
            }
            for(int mask=0;mask<8;mask++) {
                for(int band=0;band<3;band++)ui.switches[band].IsChecked=(mask & (1<<band))!=0;
                CheckRows();
                if(mask==0 && ui.F<TextBlock>("Empty").Visibility!=Visible) throw new Exception("no empty state");
                if(mask==6)Capture("filtered");
                ui.Search.Text="i";CheckRows();ui.Search.Clear();
            }
            // The top seven picks are red here. The first displayed rank must stay 08.
            var original=new Dictionary<int,Mastery>(ui.sample);
            for(int i=0;i<8;i++)ui.sample[all[i].Kit.Hero.Id]=new Mastery(5,i<7?0:11000);
            ui.switches[0].IsChecked=false;
            CheckRows();
            if((int)((Button)rows.Children[0]).Tag!=all[7].Kit.Hero.Id)throw new Exception("first visible pick should be #8");
            Capture("eight");
            foreach(var kv in original)ui.sample[kv.Key]=kv.Value;
            ui.switches[0].IsChecked=true;
            ui.Search.Text="nida";
            if(ui.F<StackPanel>("Rows").Children.Count!=1)throw new Exception("filter");
            ui.Search.Clear();
            ui.Choose(0,1);Capture("fullpicker");ui.Query.Text="yi";Capture("picker");
            ui.Select(11);
            if(ui.manual.Enemies[1]!=11) throw new Exception("edit");
            if(ui.F<TextBlock>("YiFit").Text!="Taken" || ui.F<Border>("YiBadge").Visibility==Visible)throw new Exception("stale Yi badge");
            if(ui.switches.Any(t=>t.IsEnabled) || rows.Children.Count!=ui.board.List.Count)throw new Exception("unknown mastery");
            ui.Choose(0,1);ui.Select(0);
            if(ui.manual.Enemies.Count!=4) throw new Exception("remove");
            ui.Go(2);ui.Guide();Capture("guide");ui.HideDialog();
            var d=ui.model.Example();d.Active=true;d.Role="jungle";
            ui.Apply(new Snapshot{Phase="ChampSelect",Connected=true,Status="Champ select",Draft=d,Masteries=ui.sample});
            if(ui.page!=0)throw new Exception("auto-switch");
            Capture("preview");
            ui.switches[0].IsChecked=false;
            var live=d.Copy();
            live.Enemies=new[]{"Leona","Nautilus","Vi","Jinx"}.Select(k=>ui.model.Named[k].Id).ToList();
            ui.Apply(new Snapshot{Phase="ChampSelect",Connected=true,Status="Champ select",Draft=live,Masteries=ui.sample});
            if(ui.F<TextBlock>("YiFit").Text!="Weak" || ui.switches[0].IsChecked!=false)throw new Exception("updating live draft");
            Capture("weak",737,680);
            ui.Apply(new Snapshot{Phase="ChampSelect",Connected=true,Status="Champ select",Draft=d,Masteries=ui.sample});
            ui.switches[0].IsChecked=true;
            ui.expanded=ui.model.Named["Nidalee"].Id;ui.Render();Capture("small",737,515);
            ui.Go(2);Capture("mastery");
            ui.Go(1);ui.manual=new Draft();ui.example=false;ui.Render();Capture("empty");
            ui.Apply(new Snapshot{Connected=true,Phase="Lobby",Status="League connected",Masteries=ui.sample});
            ui.LoadExample();
            foreach(var lane in Roles.All) {
                ui.SelectLane(lane);
                if(ui.board.Role!=lane || rows.Children.Count!=ui.board.List.Count)throw new Exception("role selection "+lane);
                Capture(lane.ToString());
                ui.Go(2);
                if(rows.Children.Count!=ui.model.Pool[lane].Count)throw new Exception("mastery pool "+lane);
                ui.Go(1);
            }
            ui.SelectLane(Lane.Top);ui.ChoosePin();ui.Query.Text="fiora";
            if(ui.ChoicesForQuery().Single().Key!="Fiora")throw new Exception("pin search");
            ui.Select(ui.model.Named["Fiora"].Id);
            ui.SelectLane(Lane.Jungle);
            if(ui.pins[Lane.Jungle].Key!="MasterYi" || ui.pins[Lane.Top].Key!="Fiora")throw new Exception("role-specific pins");
            ui.PositionDialog(0,ui.manual.Enemies[0]);Capture("position");ui.HideDialog();
            var sim=ui.model.Example(Lane.ADC);sim.Active=true;sim.Role="bottom";
            Snapshot Sim(Draft x)=>new Snapshot{Phase="ChampSelect",Status="Champ select",Connected=true,Masteries=ui.sample,Draft=x};
            ui.Apply(Sim(sim));
            if(ui.page!=0 || ui.LaneNow!=Lane.ADC || ui.roleOverride!=null)throw new Exception("automatic assignment");
            Capture("bot-live");
            Positions.Assign(ui.state.Draft,sim.Enemies[0],Lane.Mid);
            var next=ui.model.Example(Lane.Support);next.Active=true;next.Role="utility";ui.Apply(Sim(next));
            if(ui.LaneNow!=Lane.Support || ui.board.Enemy.At(Lane.Mid)!=sim.Enemies[0])throw new Exception("swap and persist correction");
            ui.SelectLane(Lane.Top);
            var later=next.Copy();later.Role="middle";ui.Apply(Sim(later));
            if(ui.LaneNow!=Lane.Top)throw new Exception("override lost on update");
            ui.SelectLane(null);
            if(ui.LaneNow!=Lane.Mid)throw new Exception("return to auto");
            ui.SelectLane(Lane.Support);
            ui.Apply(new Snapshot{Phase="Lobby",Status="League connected",Masteries=ui.sample,Connected=true});
            ui.Apply(Sim(d));
            if(ui.LaneNow!=Lane.Jungle || ui.state.Draft.Forced.Count>0)throw new Exception("reset at new draft");
            var north=new Player(Player.KeyFor("first-fixture"),"North Star#A1");
            var south=new Player(Player.KeyFor("second-fixture"),"South Shore#B2");
            Snapshot Person(Player user,long score)=>new Snapshot{Connected=true,Player=user,Phase="Lobby",Status="League connected",
                Masteries=new Dictionary<int,Mastery>{{99,new Mastery(8,score)}}};
            ui.Apply(Person(north,81200));
            ui.SelectLane(Lane.Mid);
            if(ui.profiles.All().Count!=0 || ui.pins[Lane.Mid].Key!="Lux")throw new Exception("unexpected profile");
            ui.SavePin(ui.model.Named["Ahri"].Id);
            ui.RememberPlayer();
            if(ui.profiles.All().Count!=1)throw new Exception("save failed "+ui.storageNotice);
            ui.Apply(Person(north,88800));
            if(ui.profiles.All().Single().Values[99].Points!=88800)throw new Exception("refresh saved");
            ui.Apply(Person(south,1200));
            if(ui.pins[Lane.Mid].Key!="Lux"||ui.GetMastery(ui.model.Named["Lux"]).Points!=1200)throw new Exception("leaked profile");
            ui.RememberPlayer();ui.Accounts();Capture("accounts");ui.HideDialog();
            var northProfile=ui.profiles.All().Single(x=>x.Player.Key==north.Key);
            ui.UseProfile(northProfile);
            if(ui.page!=2 || ui.pins[Lane.Mid].Key!="Ahri" || ui.GetMastery(ui.model.Named["Lux"]).Points!=88800)throw new Exception("switch profiles");
            Capture("remembered");
            ui.Go(1);if(ui.selected==null)throw new Exception("manual profile");
            ui.Go(0);
            if(ui.selected!=null || ui.GetMastery(ui.model.Named["Lux"]).Points!=1200)throw new Exception("Live must return to active player");
            ui.UseProfile(northProfile);
            var current=Person(south,1200);current.Draft=sim;current.Phase="ChampSelect";
            ui.Apply(current);
            if(ui.page!=0 || ui.selected!=null || ui.LaneNow!=Lane.ADC)throw new Exception("draft starts in live");
            ui.Apply(new Snapshot{Status="League offline"});
            ui.Accounts();Capture("accounts-offline");ui.HideDialog();
            ui.UseProfile(northProfile);ui.ForgetProfile(north.Key);
            if(ui.selected!=null||ui.profiles.Remembered(north.Key)||ui.PointsForView!=null)throw new Exception("forget");
            ui.profiles.Forget(south.Key);ui.HideDialog();
            Console.WriteLine("Desktop, account and interaction tests passed.");
        }
#endif
    }
}
