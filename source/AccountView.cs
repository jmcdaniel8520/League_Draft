using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Security.Cryptography;

namespace JungleDraft {
    sealed partial class WindowUI {
        readonly ProfileStore profiles;
        SavedProfile selected;
        bool accountDialog;
        string storageNotice="";
        string ProfileKey=>selected?.Player.Key??state.Player?.Key;
        Dictionary<int,Mastery> PointsForView=>selected?.Values??state.Masteries;
        void LoadPins() {
            pinFailed=false;
            try {profiles.ReadPins(ProfileKey,model,pins);}
            catch(IOException){pinFailed=true;} catch(UnauthorizedAccessException){pinFailed=true;}
        }
        void RefreshAccountButton(){
            var active=state.Player;
            bool saved=selected!=null;
            var label=saved?"Saved · "+selected.Player.Label:active?.Label??"Accounts";
            Set("AccountName",label);
            F<TextBlock>("AccountName").Foreground=B(saved?Yellow:active!=null?Mint:White);
            Btn("Accounts").ToolTip=(saved?"Saved mastery for "+selected.Player.Label:
                active==null?"Waiting for a signed-in League player":"Following "+active.Label)+"\nClick to switch profiles or manage saved mastery.";
        }
        void UseProfile(SavedProfile profile) {
            selected=profile;
            LoadPins();
            // Saved mastery can only appear in Manual or Mastery.
            if(profile!=null && page==0)manualContext=false;
            Go(profile!=null && page==0?2:page);
        }
        bool Store(Action operation,bool clearNotice=true) {
            try{operation();if(clearNotice)storageNotice="";return true;}
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is CryptographicException) {
                storageNotice="Could not update this PC’s saved profiles. Live mastery still works.";
                return false;
            }
        }
        void RememberPlayer() {
            if(state.Player==null || state.Masteries==null)return;
            Store(()=>profiles.Remember(state.Player,state.Masteries));
        }
        void ForgetProfile(string key) {
            if(Store(()=>profiles.Forget(key)) && selected?.Player.Key==key) {
                selected=null;LoadPins();Render();
            }
            Accounts();
        }
        void Accounts() {
            choosing=false;
            Modal("League accounts",false);accountDialog=true;
            var live=state.Player;
            bool saved=selected!=null;
            bool available=live!=null && state.Masteries!=null;
            string name=live?.Label??"No account connected";
            var line=GridOf(-1,128);
            var current=Txt(name,18,White,true);current.ToolTip=name;
            var detail=Txt(live==null?"Sign in through the League client.":available?
                $"Mastery synced  ·  {state.Masteries.Count} "+(state.Masteries.Count==1?"champion":"champions"):"Waiting for mastery data",13,Muted);
            detail.Margin=new Thickness(0,5,6,0);
            Cell(line,0,Stack(current,detail));
            var follow=ButtonFor(Txt(saved?"Follow League":"Following League",13,Mint,true),()=>UseProfile(null),"#20433F");
            follow.HorizontalContentAlignment=HorizontalAlignment.Center;follow.Height=34;
            if(!saved){follow.Cursor=System.Windows.Input.Cursors.Arrow;follow.IsHitTestVisible=false;follow.Focusable=false;}
            Cell(line,1,follow);
            Body.Children.Add(new Border{Background=B("#192737"),Padding=new Thickness(15,13,15,13),CornerRadius=new CornerRadius(8),Child=line});
            var how=Paragraph("To change your live account, sign out in Riot and sign into League with the other account. League Draft follows automatically.",Muted,14);
            how.Margin=new Thickness(0,12,0,13);Body.Children.Add(how);
            var bar=GridOf(-1,168);
            Cell(bar,0,Txt("Saved on this PC",16,White,true));
            bool remembered=profiles.Remembered(live?.Key);
            var save=ButtonFor(Txt(remembered?"Update saved copy":"Remember account",13,White,true),()=>{RememberPlayer();Accounts();},"#264259");
            save.HorizontalContentAlignment=HorizontalAlignment.Center;save.Height=34;
            save.IsEnabled=available;
            Cell(bar,1,save);Body.Children.Add(bar);
            Body.Children.Add(Paragraph("Save an encrypted copy of your Riot ID and mastery for Manual and Mastery. It updates when that account connects. Live always uses the signed-in player.",Muted,13));
            var records=new List<SavedProfile>();
            Store(()=>records=profiles.All(),false);
            if(storageNotice!="")Body.Children.Add(Paragraph(storageNotice,Yellow,13));
            if(records.Count==0) {
                var empty=Paragraph("No saved profiles. Connect and choose Remember account to add one.",Muted,13);
                empty.Margin=new Thickness(0,14,0,4);Body.Children.Add(empty);
            }
            foreach(var record in records) {
                bool connected=live?.Key==record.Player.Key;
                bool inUse=selected?.Player.Key==record.Player.Key;
                var row=GridOf(-1,116,86);
                var title=Txt(record.Player.Label,15,White,true);title.ToolTip=record.Player.Label;
                Cell(row,0,Stack(title,Txt("Saved "+record.At.ToLocalTime().ToString("g"),12,Muted)));
                var use=ButtonFor(Txt(inUse?"Selected":connected&&available?"Use live":"Use saved",13,Mint,true),
                    ()=>UseProfile(connected&&state.Masteries!=null?null:record),"#1C3B3E");
                use.Height=32;use.HorizontalContentAlignment=HorizontalAlignment.Center;Cell(row,1,use);
                var forget=ButtonFor(Txt("Forget",13,Red,true),()=>ForgetProfile(record.Player.Key));
                forget.ToolTip="Remove the saved name and mastery from this Windows account. Your favorite choices stay in place.";
                forget.HorizontalContentAlignment=HorizontalAlignment.Center;forget.Height=32;Cell(row,2,forget,8);
                Body.Children.Add(new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=B("#2D4057"),Margin=new Thickness(0,10,0,1),Padding=new Thickness(0,10,0,0),Child=row});
            }
            Btn("CloseDialog").Focus();
        }
    }
}
