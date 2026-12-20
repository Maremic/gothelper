using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

// Daily rhythm: small poses that make Abyssa follow the day and the work, without popping anything up.
//   night.png    – after 22:00 she stands with a candle: it is late and she stays up because of you (sleeping stays normal).
//   morning.png  – 6:00–9:00 she holds her coffee; outside those hours the same mug reminds you to drink once an hour.
//   tired-1/2    – a long block without a break (no 5 min pause): now and then she yawns, later her hat slides down.
//   deliver.png  – a handoff ("Předat") is written: she offers the scroll; a click opens the handoff file.
//   dizzy.png    – shaken while being dragged: dizzy for a few seconds after she is put down.
// A missing picture simply switches that pose off (pictures are requested in ANIMACE.md).
partial class Abyssa {
    // Times in minutes / hours; kept together so they are easy to change.
    const double BreakMinutes=5, TiredMinutes=90, VeryTiredMinutes=120, TiredEveryMinutes=8, TiredShowSeconds=25;
    const double DeliverMinutes=10, DizzySeconds=6, DrinkEveryMinutes=60, DrinkShowSeconds=30;
    const int NightFrom=22, NightTo=5, MorningFrom=6, MorningTo=9;
    static readonly string[] DrinkLines={"Napij se – ať ti nevyschne inkoust.","Pitný režim: sklenice vody, ne lektvaru.",
        "I chobotnice potřebuje vodu. Ty taky.","Doplň tekutiny, než se vrhneme na další kolo."};

    readonly Dictionary<string,BitmapSource> moodArt=new Dictionary<string,BitmapSource>();
    readonly Dictionary<string,BitmapSource> moodViolet=new Dictionary<string,BitmapSource>();
    Image mood;
    string moodShown="";
    double blockStart, nextDrink, drinkUntil=-1, deliverUntil=-1, dizzyUntil=-1;
    int drinkLine;
    string deliverFile="";
    readonly List<double> shakeTurns=new List<double>();
    int shakeSign;
    bool shaken;

    void LoadMoods(Grid body,string folder) {
        foreach(string name in new[]{"night","morning","tired-1","tired-2","deliver","dizzy"}) {
            string path=ArtPath(folder,name+".png");
            if(!File.Exists(path)) continue;
            try { moodArt[name]=TrimPose(LoadArt(path)); } catch(Exception) {}
        }
        mood=new Image { Visibility=Visibility.Collapsed };
        if(moodArt.Count>0) foreach(var art in moodArt.Values) { ArtScaling(mood,art);break; }
        body.Children.Add(mood);
        blockStart=Now;nextDrink=Now+DrinkEveryMinutes*60;
        LoadCabinet(folder);
    }
    static bool Between(int from,int to) { int h=DateTime.Now.Hour;return from<to?h>=from && h<to:h>=from || h<to; }
    // Called every frame (cheap): a break resets the work block; outside the coffee hours she reminds you to drink every hour.
    void TrackRhythm(uint idleSeconds) {
        bool onBreak=idleSeconds>=BreakMinutes*60;
        if(onBreak) blockStart=Now;
        TrackCurios((Now-blockStart)/60,onBreak);CabinetFrame();
        if(Now>=nextDrink && idleSeconds<60 && moodArt.ContainsKey("morning")) {
            nextDrink=Now+DrinkEveryMinutes*60;
            if(Between(MorningFrom,MorningTo)) return; // she holds the mug all morning anyway
            drinkUntil=Now+DrinkShowSeconds;
            if(witch.IsVisible) { var lines=SkinLines("napij-se",DrinkLines);Say(lines[drinkLine++%lines.Length]);bubbleUntil=Now+7; }
        }
    }
    // Poses that matter now (dizzy, handoff scroll, drink reminder): shown even over the working laptop, not while asleep.
    string UrgentMood() {
        if(Now<dizzyUntil && moodArt.ContainsKey("dizzy")) return "dizzy";
        if(Now<deliverUntil && moodArt.ContainsKey("deliver")) return "deliver";
        if(Now<drinkUntil) return "drink";
        return "";
    }
    // Calm poses of the standing figure: coffee 6–9, a yawn after a long block, the candle after 22:00 (it is late, she stays up for you).
    string CalmMood() {
        double block=(Now-blockStart)/60;
        if(block>=TiredMinutes && ((block-TiredMinutes)*60)%(TiredEveryMinutes*60)<TiredShowSeconds) {
            string tired=block>=VeryTiredMinutes && moodArt.ContainsKey("tired-2")?"tired-2":"tired-1";
            if(moodArt.ContainsKey(tired)) return tired;
        }
        string knit=KnitMood(block);
        if(knit!=null) return knit;
        if(Between(MorningFrom,MorningTo) && moodArt.ContainsKey("morning")) return "morning";
        if(Between(NightFrom,NightTo) && moodArt.ContainsKey("night")) return "night";
        return "";
    }
    void ShowMood(string name) {
        string picture=name=="drink"?"morning":name;
        BitmapSource art=moodArt[picture],purple;
        if(violetVisit) {
            if(!moodViolet.TryGetValue(picture,out purple)) moodViolet[picture]=purple=Violet(art);
            art=purple;
        }
        if(mood.Source!=art) mood.Source=art;
        mood.Visibility=Visibility.Visible;moodShown=name;
    }
    void HideMood() { if(mood!=null && mood.Visibility==Visibility.Visible) mood.Visibility=Visibility.Collapsed;moodShown=""; }
    // urgent=true runs before the working/sleeping poses, urgent=false only for the standing figure.
    bool MoodPose(bool canPose,bool urgent) {
        string name=canPose && !pressed?(urgent?UrgentMood():CalmMood()):"";
        if(name.Length==0) { if(!urgent) HideMood();return false; }
        if(urgent) { ShowPart(workArt,false);HideActivity();ShowPart(restPoses[0],false);sleepPose=false; }
        EndPose();ClearDance();RestFog();eye.Rest();ShowPart(upper,false);ShowPart(tip,false);
        ShowMood(name);
        return true;
    }
    // A handoff file is ready: she offers the scroll for a while (Linux path from connect.py → \\wsl.localhost\...).
    void OfferHandoff(SessionInfo s) {
        if(!moodArt.ContainsKey("deliver") || s.HandoffNote.Length==0) return;
        string file=s.HandoffNote;
        if(file.StartsWith("/") && s.Distro.Length>0) file=@"\\wsl.localhost\"+s.Distro+file.Replace('/','\\');
        deliverFile=file;deliverUntil=Now+DeliverMinutes*60;
    }
    // Clicked while in a rhythm pose: a short answer instead of the body zones of the standing figure.
    bool TouchMood() {
        if(moodShown.Length==0) return false;
        pulse=Now;
        switch(moodShown) {
            case "deliver":
                deliverUntil=-1;
                try { Process.Start(new ProcessStartInfo(deliverFile) { UseShellExecute=true }); }
                catch(Exception) {
                    try { Process.Start("notepad.exe","\""+deliverFile+"\""); } catch(Exception) { Say("Svitek se nepodařilo otevřít."); }
                }
                break;
            case "dizzy": Say("Svět se ještě točí…");break;
            case "morning": Say("Nejdřív kafe. Pak kód.");break;
            case "knit-1": case "knit-2": case "knit-3": Say("Pletu ti šálu. Roste, dokud pracuješ.");break;
            case "drink": drinkUntil=-1;Say("Na zdraví.");break;
            case "night": Say("Je pozdě. Svítím ti, dokud nepůjdeš spát.");break;
            default: Say("Dlouho bez přestávky. Protáhneme chapadla?");break;
        }
        return true;
    }
    // Shaking while dragged: count quick changes of direction; five within 1.5 s make her dizzy once she is put down.
    void TrackShake(double dx) {
        if(Math.Abs(dx)<6) return;
        int sign=Math.Sign(dx);
        if(shakeSign!=0 && sign!=shakeSign) {
            shakeTurns.Add(Now);
            shakeTurns.RemoveAll(t => Now-t>1.5);
            if(shakeTurns.Count>=5) shaken=true;
        }
        shakeSign=sign;
    }
    void EndShake() {
        if(shaken && moodArt.ContainsKey("dizzy")) dizzyUntil=Now+DizzySeconds;
        shaken=false;shakeSign=0;shakeTurns.Clear();
    }
}
