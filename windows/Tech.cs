using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

// Technická verze bez postavy (uživatel 7. 12. 2026: „vizuál-free verze, bez obrázkových vizuálů; zůstane jen tmavý
// lovecraftovský neon hacker vibe z barev a linií; svitky jen obyčejné panely; komu vadí efekty, má minimalistickou
// variantu – i ta má mít duši, ne holá technická věc“; „černo-červený dark style, ale možnost barevných změn“).
// Pro lidi, kterým postava překáží nebo jim přijde „cringe“; funkce (pult, svitky, karty, hlídače, questy) zůstávají.
//
// Jak to funguje (bez programátora):
//  • Je to skin: složka skins\technicka\ se skin.txt, v něm „bez-postavy = ano“. Vybírá se jako ostatní skiny ve
//    Vzhled → Postava („Technická – bez postavy“), Abyssa se restartuje.
//  • Místo postavy a klobouku sedí v rohu obrazovky „dok“: tmavý panel s tenkou linkou, znakem oka a stavem
//    („3 session · 1 čeká“), pod ním tenká linka se zbývajícím limitem Clauda (místo lucerny). Klik = pult,
//    pravý klik = nabídka, tažením se posune po spodním okraji (jako klobouk). Svitky a questy visí nad ním jako panely.
//  • Efekt (Vzhled → Efekt technické verze, soubor %LOCALAPPDATA%\Gothelper\tech-efekt.txt; výchozí ze skin.txt „efekt“):
//      neon  = linky jemně svítí (statická záře, nic se trvale nehýbe → nezatěžuje procesor),
//      ticha = bez záře a stínů: jen barvy, dvojitá vlasová linka a znak oka – klidné, ale pořád „z hlubiny“.
//      glitch = „corrupted“ (uživatel 7. 12.: „futuristic corrupted feel, ale aby to kolegu neuráželo“): místo záře
//               ostrá kopie linky posunutá o 2 px v doplňkové barvě (tech-posun), jako lehce rozladěný monitor;
//               svitky mají záři stavu stejně posunutou. Statické – stojí stejně jako neon. Výchozí zůstává neon.
//  • Barva (Vzhled → Barva postavy a oken, SkinTint.cs; soubor tech-barva.txt): krvavá (černo-červená, výchozí), jedová (zelená),
//    fialová, ledová (modrá), jantarová nebo vlastní #RRGGBB (ostatní odstíny se dopočtou). Barva mění jen akcent (linky, záře, rámeček terminálu); podklad zůstává černý.
//    Přesné odstíny jdou přepsat v barvy.txt (Tones.cs) – ten má přednost před vším, i před zvolenou barvou.
//  • Vypnuto: postava, pózy, oko, chapadla (i kolem monitoru), zjevení, kabinet, easter eggy,
//    obrázky na kartách (místo nich tmavý panel s linkou) a kreslené svitky/rohy terminálu.
//  • Připnutá okna: místo mlhy neon v barvě akcentu (volba Vzhled → Připnutá okna, PinGlow.cs).
partial class Abyssa {
    // Je vybraná technická verze (skin s „bez-postavy = ano“).
    static bool TechMode { get { return SkinActive && SkinValue("bez-postavy","ne").StartsWith("a",StringComparison.OrdinalIgnoreCase); } }

    static readonly string techEffectPath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","tech-efekt.txt");
    static readonly string techAccentPath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","tech-barva.txt");
    static string techEffect,techAccent;

    // neon / ticha / glitch – vlastní volba z nabídky má přednost před skin.txt.
    static string TechEffect {
        get {
            if(techEffect==null) techEffect=ReadSmall(techEffectPath) ?? SkinValue("efekt","neon");
            if(techEffect.StartsWith("t",StringComparison.OrdinalIgnoreCase)) return "ticha";
            if(techEffect.StartsWith("g",StringComparison.OrdinalIgnoreCase) || techEffect.StartsWith("c",StringComparison.OrdinalIgnoreCase)) return "glitch";
            return "neon";
        }
    }
    static bool TechQuiet { get { return TechMode && TechEffect=="ticha"; } }
    static bool TechGlitch { get { return TechMode && TechEffect=="glitch"; } }
    static string TechAccent {
        get {
            if(techAccent==null) techAccent=ReadSmall(techAccentPath) ?? SkinValue("akcent","krvava");
            return techAccents.ContainsKey(techAccent) || CustomAccent(techAccent)?techAccent:"krvava";
        }
    }
    static bool CustomAccent(string value) { return value.StartsWith("#") && ParseTone(value)!=null; }
    // Barvy zvoleného akcentu; k vlastní barvě se záře, tlumená linka, podklad a doplňková barva dopočtou podobně jako u předvoleb.
    static TechAccentInfo TechColors {
        get {
            TechAccentInfo known;
            if(techAccents.TryGetValue(TechAccent,out known)) return known;
            double h,s,l;ToHsl(ParseTone(TechAccent).Value,out h,out s,out l);
            Func<double,double,double,string> hex=(hue,sat,light) => { var c=FromHsl(hue%360,sat,light,255);return "#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2"); };
            // Linka na černém podkladu musí být vidět i u velmi tmavé volby.
            return new TechAccentInfo { Title=TechAccent,Line=l<.35?hex(h,s,.35):TechAccent,Glow=hex(h,s,Math.Min(.9,Math.Max(l,.35)+.16)),
                Dim=hex(h,s*.7,.21),Frame=hex(h,s*.7,.13),Shift=hex(h+180,s,.6) };
        }
    }
    static string ReadSmall(string path) {
        try { if(File.Exists(path)) { string v=File.ReadAllText(path).Trim();return v.Length>0?v:null; } }
        catch(IOException) {} catch(UnauthorizedAccessException) {}
        return null;
    }

    // Akcenty: název v nabídce, linka (sytá), záře/zvýraznění (světlejší), tlumená linka, podklad rámečku terminálu.
    // Podklad panelů a text jsou ve skin.txt (barva.*) a společné všem akcentům.
    // Shift = doplňková barva „rozladěného signálu“ v efektu glitch (posunutá kopie linky).
    sealed class TechAccentInfo { internal string Title,Line,Glow,Dim,Frame,Shift; }
    static readonly Dictionary<string,TechAccentInfo> techAccents=new Dictionary<string,TechAccentInfo> {
        { "krvava",   new TechAccentInfo { Title="Krvavá (černo-červená)", Line="#E0203A",Glow="#FF4D5E",Dim="#5A1420",Frame="#3A0A12",Shift="#38E8FF" } },
        { "jedova",   new TechAccentInfo { Title="Jedová (zelená)",        Line="#2EE6A8",Glow="#7CFFCF",Dim="#124A3A",Frame="#0C2E24",Shift="#FF3D9A" } },
        { "fialova",  new TechAccentInfo { Title="Fialová",                Line="#A66BFF",Glow="#C9A2FF",Dim="#3A2460",Frame="#26163E",Shift="#3DF0E0" } },
        { "ledova",   new TechAccentInfo { Title="Ledová (modrá)",         Line="#38C8FF",Glow="#9AE6FF",Dim="#123E54",Frame="#0A2838",Shift="#FF3D7F" } },
        { "jantarova",new TechAccentInfo { Title="Jantarová",              Line="#FFB020",Glow="#FFD27A",Dim="#5A3A08",Frame="#382404",Shift="#3DA8FF" } },
    };
    // Barvy, které určuje akcent (klíč z Tones.cs → část akcentu). Volá Tone() před skinem, po barvy.txt.
    static string[] TechTone(string key) {
        if(!TechMode) return null;
        var a=TechColors;
        switch(key) {
            case "tech-linka": case "svitek-okraj": case "karta-okraj": case "pult-okraj": return new[]{a.Line};
            case "tech-zare": case "svitek-zare": case "svitek-predni": case "pripnuto-neon": return new[]{a.Glow};
            case "tech-linka-slaba": return new[]{a.Dim};
            case "ramecek-terminalu": case "karta-tlacitko": return new[]{a.Frame};
            case "tech-posun": return new[]{a.Shift};
        }
        return null;
    }

    // Záře kolem panelu/linky: v tichém efektu žádná (a žádná práce navíc při překreslení).
    // V efektu glitch místo záře ostrá posunutá kopie v barvě tech-posun (akcent; barvy.txt má přednost).
    static Effect TechGlow(Color color,double blur,double opacity) {
        if(TechQuiet) return null;
        if(TechGlitch) {
            string[] shift;
            if(!toneOverrides.TryGetValue("tech-posun",out shift)) shift=TechTone("tech-posun");
            var split=new DropShadowEffect { BlurRadius=0,ShadowDepth=2,Direction=200,Opacity=.75,Color=(Color)ColorConverter.ConvertFromString(shift[0]) };
            split.Freeze();return split;
        }
        var e=new DropShadowEffect { BlurRadius=blur,ShadowDepth=0,Opacity=opacity,Color=color };e.Freeze();
        return e;
    }
    // Záře svitků (stav, najetí myší): tichý efekt žádná, glitch = stejná barva, ale ostřejší a posunutá.
    static Effect TechScrollGlow(DropShadowEffect e) {
        if(TechQuiet) return null;
        if(TechGlitch) { e.BlurRadius=Math.Min(e.BlurRadius,2);e.ShadowDepth=2.5;e.Direction=200; }
        return e;
    }
    static Color ColorOf(Brush b) { var s=b as SolidColorBrush;return s!=null?s.Color:Colors.White; }
    static readonly FontFamily techFont=new FontFamily("Cascadia Mono, Consolas");

    // Znak oka z linek (oko v přerušeném kruhu se svislou zornicí) – „podpis“ technické verze místo postavy.
    UIElement TechSigil(double size,Brush line) {
        var c=new Canvas { Width=28,Height=28 };
        c.Children.Add(new Ellipse { Width=26,Height=26,Stroke=line,StrokeThickness=1,StrokeDashArray=new DoubleCollection{5,2.2},Opacity=.75,Margin=new Thickness(1) });
        c.Children.Add(new System.Windows.Shapes.Path { Data=Geometry.Parse("M4,14 Q14,4.5 24,14 Q14,23.5 4,14 Z"),Stroke=line,StrokeThickness=1.2 });
        c.Children.Add(new System.Windows.Shapes.Path { Data=Geometry.Parse("M14,9.5 L14,18.5"),Stroke=line,StrokeThickness=2.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round });
        return new Viewbox { Child=c,Width=size,Height=size };
    }

    // ── Dok v rohu (místo klobouku) ──────────────────────────────────────────────────────────────────────────────
    Border techDock;
    TextBlock techDockState,techDockSay;
    Rectangle techLimit;
    Border techLimitTrack;
    string techSay;double techSayUntil;
    string techDockShown;
    const double TechDockWidth=210,TechDockHeight=58;

    void LoadTechDock() {
        var line=Tone("tech-linka");
        var title=new TextBlock { Text="A B Y S S A",FontFamily=techFont,FontSize=10,Foreground=line,Opacity=.85 };
        techDockState=new TextBlock { FontFamily=techFont,FontSize=12.5,FontWeight=FontWeights.SemiBold,Foreground=Tone("tech-text"),TextTrimming=TextTrimming.CharacterEllipsis };
        techDockSay=new TextBlock { FontFamily=techFont,FontSize=10.5,Foreground=Tone("tech-tlumene"),TextTrimming=TextTrimming.CharacterEllipsis };
        var words=new StackPanel { VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0) };
        words.Children.Add(title);words.Children.Add(techDockState);words.Children.Add(techDockSay);
        var row=new DockPanel();
        var sigil=TechSigil(30,line);DockPanel.SetDock(sigil,Dock.Left);
        row.Children.Add(sigil);row.Children.Add(words);
        // Tenká linka limitu Clauda (místo lucerny): plná = vyčerpáno; barva od akcentu přes jantar k červené.
        techLimit=new Rectangle { Height=2,HorizontalAlignment=HorizontalAlignment.Left,Width=0,Fill=line };
        techLimitTrack=new Border { Height=2,Margin=new Thickness(0,5,0,0),Background=Tone("tech-linka-slaba"),Child=techLimit,
            ToolTip=T("Limit Clauda (okno 5 h / týden)") };
        var body=new StackPanel();body.Children.Add(row);body.Children.Add(techLimitTrack);
        // Vnitřní vlasová linka = druhý „rám“: dává panelu hloubku i bez záře (tichý efekt).
        var inner=new Border { Child=body,BorderBrush=Tone("tech-linka-slaba"),BorderThickness=new Thickness(1),Padding=new Thickness(8,6,10,6) };
        techDock=new Border { Child=inner,Background=Tone("tech-podklad"),BorderBrush=line,BorderThickness=new Thickness(1),Padding=new Thickness(2),
            Width=TechDockWidth,Height=TechDockHeight,Cursor=System.Windows.Input.Cursors.Hand,Effect=TechGlow(ColorOf(line),10,.55),
            ToolTip=T("Klik = pult · pravý klik = nabídka · tažením posunout") };
        techDock.MouseEnter+=delegate { techDock.BorderBrush=Tone("tech-zare"); };
        techDock.MouseLeave+=delegate { techDock.BorderBrush=Tone("tech-linka"); };
        peekHat=Layer(techDock);peekHat.Width=TechDockWidth;peekHat.Height=TechDockHeight;
        LoadHatPlace();
        BindHatDrag(techDock);
        TechDockFrame();
    }
    // Stav v doku – stačí dvakrát za sekundu a překreslí se, jen když se text změní.
    double nextTechDock;
    void TechDockFrame() {
        if(techDock==null || Now<nextTechDock) return;
        nextTechDock=Now+.5;
        var all=sessions.Values.ToList();
        int waiting=all.Count(s => s.State=="waiting"),working=all.Count(s => s.State=="working" || s.State=="background");
        string state=all.Count==0?T("hlubina mlčí"):
            waiting>0?T("{0} čeká na tebe · {1}",waiting,all.Count):
            working>0?T(working>1 && working<5?"{0} pracují · {1}":"{0} pracuje · {1}",working,all.Count):
            T("vše dokonáno · {0}",all.Count);
        string focusHint=TechFocusHint();
        string say=techSay!=null && Now<techSayUntil?techSay:focusHint!=null?focusHint:T(all.Count==0?"nic se nepohnulo":
            waiting>0?"něco volá z hlubin":working>0?"šepot v terminálech":"ticho po bouři");
        ReadLimits();
        double worst=Math.Max(fiveUsed,weekUsed);
        string shown=state+"|"+say+"|"+Math.Round(worst)+"|"+waiting;
        if(shown==techDockShown) return;
        techDockShown=shown;
        techDockState.Text=state;
        techDockState.Foreground=waiting>0?Tone("stav-ceka"):Tone("tech-text");
        techDockSay.Text=say;
        techLimitTrack.Visibility=worst<0?Visibility.Hidden:Visibility.Visible;
        if(worst>=0) {
            techLimit.Width=Math.Max(0,Math.Min(1,worst/100))*(TechDockWidth-26);
            techLimit.Fill=worst>=LanternLow?Brushes.OrangeRed:worst>=LanternHalf?Tone("stav-ceka"):Tone("tech-linka");
            techLimitTrack.ToolTip=T("Limit Clauda: okno 5 h {0} % · týden {1} %",Math.Round(Math.Max(0,fiveUsed)),Math.Round(Math.Max(0,weekUsed)));
        }
        // Čeká-li někdo na tebe, linka doku chytne barvu čekání (bez blikání – stálý stav).
        if(!techDock.IsMouseOver) techDock.BorderBrush=waiting>0?Tone("stav-ceka"):Tone("tech-linka");
    }
    // Hlášky (Say) se v technické verzi ukážou v doku místo bubliny u postavy.
    bool TechSay(string text) {
        if(!TechMode) return false;
        techSay=text.Replace("\n"," ");techSayUntil=Now+4;nextTechDock=0;
        if(techDockSay!=null) techDockSay.ToolTip=text;
        return true;
    }

    // ── Karty (otázka, povolení, připomínka, hotovo, tým) ────────────────────────────────────────────────────────
    // Karty stojí na obrázku postavy, která drží ceduli (plátno 600 × 400, text vpravo). Bez postavy dostanou místo
    // obrázku tmavý panel s linkou pod textovou částí; obrázek se skryje.
    // wide = karta, která v technické verzi využije celou šířku (otázka / povolení, Asks.cs): panel přes celé plátno.
    void TechCard(Canvas stage,Image portrait,bool wide=false) {
        if(!TechMode) return;
        if(portrait!=null) portrait.Visibility=Visibility.Collapsed;
        var line=Tone("tech-linka");
        var inner=new Border { BorderBrush=Tone("tech-linka-slaba"),BorderThickness=new Thickness(1) };
        var panel=new Border { Width=wide?592:312,Height=392,Background=Tone("tech-podklad"),BorderBrush=line,BorderThickness=new Thickness(1.5),
            Padding=new Thickness(3),Child=inner,Effect=TechGlow(ColorOf(line),14,.6),IsHitTestVisible=false };
        var sigil=TechSigil(34,line);
        Canvas.SetLeft(panel,wide?4:286);Canvas.SetTop(panel,4);
        Canvas.SetLeft(sigil,wide?552:425);Canvas.SetTop(sigil,wide?10:346);
        ((UIElement)sigil).IsHitTestVisible=false;((UIElement)sigil).Opacity=.7;
        stage.Children.Insert(0,panel);stage.Children.Insert(1,sigil);
    }

    // ── Nabídka ─────────────────────────────────────────────────────────────────────────────────────────────────
    // Bez postavy nedávají smysl: schovat do rohu (dok je v rohu pořád), kabinet, easter eggy, zjevení, chapadla, mlha.
    void TechMenu(Forms.ContextMenuStrip menu) {
        if(!TechMode) return;
        string[] drop={"Schovat "+Jmeno(4),"Kabinet kuriozit","Easter eggy","Přehrát zjevení","Chapadla kolem monitoru","Složka na nové obrázky"};
        foreach(var item in menu.Items.Cast<Forms.ToolStripItem>().Where(i => i.Text!=null && drop.Any(d => i.Text.StartsWith(d))).ToList())
            menu.Items.Remove(item);
        var effect=new Forms.ToolStripMenuItem("Efekt technické verze");
        foreach(var pair in new[]{ new[]{"neon","Neon – linky jemně svítí"}, new[]{"ticha","Tichý – bez záře, jen linky a barvy"},
            new[]{"glitch","Corrupted – rozladěný signál"} }) {
            string id=pair[0];
            var item=new Forms.ToolStripMenuItem(pair[1]) { Checked=TechEffect==id };
            item.Click+=delegate { if(!item.Checked) SaveTechChoice(techEffectPath,id); };
            effect.DropDownItems.Add(item);
        }
        menu.Items.Add(effect);
    }
    // Volba se uloží a Abyssa se restartuje (barvy se zapékají do karet a panelů při jejich vzniku).
    void SaveTechChoice(string path,string value) {
        try { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));File.WriteAllText(path,value); }
        catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
        RestartForArt();
    }
    // barvy.txt v Notepadu; neexistuje-li, založí se s nápovědou (klíče technické verze).
    void OpenTonesFile() {
        try {
            if(!File.Exists(tonesPath)) {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(tonesPath));
                File.WriteAllText(tonesPath,"# Vlastní barvy Abyssy: řádek „klíč = #RRGGBB“ (#AARRGGBB = s průhledností). Má přednost před vším.\n"+
                    "# Technická verze: tech-linka, tech-zare, tech-linka-slaba, tech-podklad, tech-text, tech-tlumene,\n"+
                    "# svitek-papir, svitek-inkoust, svitek-tlumene, ramecek-terminalu, stav-ceka …\n# tech-linka = #E0203A\n");
            }
            System.Diagnostics.Process.Start("notepad.exe","\""+tonesPath+"\"");
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(System.ComponentModel.Win32Exception) {}
    }
}
