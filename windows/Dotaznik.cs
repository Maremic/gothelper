using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// Úvodní dotazník (quest:303, 30. 12. 2026): při prvním spuštění jazyk a jméno → postava → barva → krátká nápověda, přehled všeho, co jde připojit, a tlačítko
// „Připojit Claude Code“. Dřív se Abyssa zeptala jen na jméno a postavu s barvou musel nový člověk hledat v nabídce.
//  • Každý krok jde přeskočit (zůstane, co bylo) a okno kdykoli zavřít: uloží se jen kroky potvrzené tlačítkem Další.
//  • Postavy, barvy i jejich ukládání jsou tytéž jako v nabídce Vzhled (Skins.cs, SkinTint.cs), tady se jen jinak ukazují.
//  • Jazyk platí hned po kliknutí (dotazník se překreslí); nabídka a ostatní okna se přeloží až restartem na konci.
//  • Postava a barva se načítají při startu, proto se Abyssa po dotazníku restartuje: jednou, na konci a jen když se něco změnilo.
//    Kdo zvolil „Připojit Claude Code“, tomu se průvodce připojením otevře až po restartu (soubor po-dotazniku.txt).
//  • Sám se ukáže jednou: kdo má jmeno.txt nebo dotaznik.txt, toho se už neptá. Znovu: Nastavení → Úvodní dotazník.
// Překlady: lang/en/intro.txt.
partial class Abyssa {
    static readonly string introSeenPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","dotaznik.txt");
    static readonly string introNextPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","po-dotazniku.txt");
    static readonly string[] introTitles={"Jak ti mám říkat?","Kdo ti má dělat společnost?","Jaká barva se ti líbí?","Ještě pár věcí na začátek"};

    // Nový člověk: ještě neřekl jméno a dotazník ani nezavřel.
    static bool FirstRun { get { return !File.Exists(userNamePath) && !File.Exists(introSeenPath); } }

    Window introWindow;
    StackPanel introPage,introFoot;   // introFoot = tlačítka pod obsahem, vidět jsou i bez rolování
    ScrollViewer introScroll;
    string introFolder;            // složka programu s obrázky postav
    int introStep;
    bool introFirst;
    List<SkinLook> introLooks;
    // „wanted“ = co je zrovna vybrané, „kept“ = co je potvrzené tlačítkem Další (jen to se uloží).
    string introName,introNameKept;
    SkinLook introWanted,introKept;
    string introTint,introTintKept;
    string introLanguage;          // jazyk před otevřením dotazníku; jiný na konci = restart

    void AddIntroMenu(Forms.ContextMenuStrip menu,string appFolder) {
        introFolder=appFolder;
        menu.Items.Add("Úvodní dotazník…",null,delegate { OpenIntro(); });
        // Až bude Abyssa na ploše; pult po startu se otevírá dřív (priorita Loaded), takže okno zůstane nad ním.
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
            if(FirstRun) { OpenIntro();return; }
            if(!File.Exists(introNextPath)) return;
            try { File.Delete(introNextPath); } catch(IOException) { return; } catch(UnauthorizedAccessException) { return; }
            OpenSetup(-1,true);
        }));
    }

    // Nabízené postavy: Abyssa (když je v balíčku), pak odemčené skiny s názvem a ta, která je zrovna vybraná.
    static List<SkinLook> IntroLooks(string appFolder) {
        var looks=new List<SkinLook>();
        if(AbyssaShipped(appFolder)) looks.Add(new SkinLook());
        foreach(var pair in SkinTitles(appFolder)) {
            bool here=SkinActive && pair.Key.Equals(skinId,StringComparison.OrdinalIgnoreCase);
            if(here || !SkinLocked(pair.Key) && pair.Key!=pair.Value) looks.Add(LookOf(appFolder,pair.Key,pair.Value));
        }
        return looks;
    }

    void OpenIntro() {
        if(introWindow!=null) { ShowPaper(introWindow);return; }
        introFirst=FirstRun;introStep=0;introLanguage=Language;
        introName=NameNow;introNameKept=null;
        introLooks=IntroLooks(introFolder);
        introWanted=introKept=introLooks.FirstOrDefault(IsCurrentLook) ?? CurrentLook;
        introTint=introTintKept=TintCurrent(introKept);
        introPage=new StackPanel { Margin=new Thickness(26,20,26,8) };
        introFoot=new StackPanel { Margin=new Thickness(26,8,26,12) };
        introScroll=new ScrollViewer { Content=introPage,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        var whole=new DockPanel();
        DockPanel.SetDock(introFoot,Dock.Bottom);whole.Children.Add(introFoot);whole.Children.Add(introScroll);
        introWindow=PaperWindow(T("Abyssa · Úvodní dotazník"),whole);
        introWindow.Width=720;introWindow.Height=600;
        introWindow.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape) { e.Handled=true;introWindow.Close(); } };
        // Zapnuto / vypnuto se mohlo změnit v okně, které dotazník otevřel.
        introWindow.Activated+=delegate { if(introFeatures!=null && introStep==introTitles.Length-1) IntroFeatures(); };
        introWindow.Closed+=delegate { if(introWindow!=null) FinishIntro(false); };
        DrawIntro();
        ShowPaper(introWindow);
    }
    static bool IsCurrentLook(SkinLook look) { return look.Key.Equals(TintKey,StringComparison.OrdinalIgnoreCase); }

    void DrawIntro() {
        introPage.Children.Clear();introFoot.Children.Clear();introScroll.ScrollToTop();
        introPage.Children.Add(new TextBlock { Text=T("Krok {0} ze {1}",introStep+1,introTitles.Length),FontSize=12.5,Foreground=PultDim });
        introPage.Children.Add(new TextBlock { Text=T(introTitles[introStep]),FontSize=23,Foreground=Tone("pult-titulek"),Margin=new Thickness(0,2,0,8),
            TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia") });
        new Action[]{IntroNameStep,IntroSkinStep,IntroTintStep,IntroHelpStep}[introStep]();
        var row=new WrapPanel();
        bool last=introStep==introTitles.Length-1;
        if(last) IntroButton(row,"Připojit Claude Code",true,delegate { FinishIntro(true); }).IsDefault=true;
        else IntroButton(row,"Další",true,delegate { IntroGo(true); }).IsDefault=true;
        if(last) IntroButton(row,"Dokončit",false,delegate { FinishIntro(false); });
        else IntroButton(row,"Přeskočit",false,delegate { IntroGo(false); });
        if(introStep>0) IntroButton(row,"Zpět",false,delegate { introStep--;DrawIntro(); });
        introFoot.Children.Add(row);
        bool restart=last && (IntroChanged() || Language!=introLanguage);
        if(restart) introFoot.Children.Add(new TextBlock { Text=T("Kvůli novému jazyku nebo vzhledu se na konci na chvilku restartuju."),FontSize=12.5,Foreground=PultDim,TextWrapping=TextWrapping.Wrap });
    }
    Button IntroButton(Panel row,string label,bool strong,Action act) {
        var b=HubButton(T(label),strong);
        b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(0,0,8,6);b.Padding=new Thickness(16,7,16,7);
        b.Background=Tone(strong?"pult-tlacitko-silne":"pult-tlacitko");
        b.Click+=delegate { act(); };
        row.Children.Add(b);
        return b;
    }
    void IntroText(string text,double size=14.5,Brush color=null) {
        introPage.Children.Add(new TextBlock { Text=T(text),FontSize=size,Foreground=color ?? Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,10) });
    }

    // Další = platí, co je vybrané; Přeskočit = krok zůstane, jak byl před otevřením dotazníku.
    void IntroGo(bool keep) {
        if(introStep==0) {
            if(keep && introName.Trim().Length>0) introNameKept=introName;
            else { introNameKept=null;introName=NameNow; }
        } else if(introStep==1) {
            var before=introKept;
            introWanted=introKept=keep?introWanted:introLooks.FirstOrDefault(IsCurrentLook) ?? CurrentLook;
            if(introKept.Key!=before.Key) introTint=introTintKept=TintCurrent(introKept);   // každá postava si pamatuje svou barvu
        } else if(introStep==2) introTint=introTintKept=keep?introTint:TintCurrent(introKept);
        introStep++;DrawIntro();
    }

    // ---- kroky ----
    void IntroNameStep() {
        // Název jazyka se nepřekládá, ať svůj pozná i ten, kdo tomu ostatnímu nerozumí.
        var languages=new WrapPanel { Margin=new Thickness(0,0,0,8) };
        System.Windows.Automation.AutomationProperties.SetName(languages,"Jazyk / Language");
        foreach(var one in Languages()) {
            string code=one.Key;
            languages.Children.Add(IntroCard(new TextBlock { Text=one.Value,FontSize=14,Foreground=Brushes.Ivory,Margin=new Thickness(0,0,22,0) },one.Value,code==Language,delegate {
                WriteSetting(languagePath,code);words=null;   // null = překlady se načtou znovu
                introWindow.Title=T("Abyssa · Úvodní dotazník");
            }));
        }
        introPage.Children.Add(languages);
        IntroText("Tohle jméno uvidí Claude ve zprávách z pultu a na kartách s otázkami.");
        var input=new TextBox { Text=introName,FontSize=18,Padding=new Thickness(8,6,8,6),MaxWidth=360,HorizontalAlignment=HorizontalAlignment.Left,Width=360,
            Background=PultCard,Foreground=Brushes.Ivory,CaretBrush=Brushes.Ivory,BorderBrush=PultRim };
        System.Windows.Automation.AutomationProperties.SetName(input,T(introTitles[0]));
        input.TextChanged+=delegate { introName=input.Text; };
        input.Loaded+=delegate { input.Focus();input.SelectAll(); };
        introPage.Children.Add(input);
    }
    void IntroSkinStep() {
        IntroText("Postava stojí na ploše a ukazuje, co Claude zrovna dělá. Technický vzhled je bez postavy, jen linky a barvy.");
        var row=new WrapPanel();
        foreach(var look in introLooks) {
            var one=look;
            var face=new StackPanel { Width=176 };
            face.Children.Add(IntroPicture(one,TintCurrent(one),190));
            face.Children.Add(new TextBlock { Text=T(one.Title),FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.Ivory,
                TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,8,0,0) });
            row.Children.Add(IntroCard(face,T(one.Title),one.Key==introWanted.Key,delegate { introWanted=one; }));
        }
        introPage.Children.Add(row);
    }
    void IntroTintStep() {
        IntroText("Obarví postavu, svitky i okna. Vlevo hned vidíš, jak to bude vypadat.");
        var both=new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(260) });both.ColumnDefinitions.Add(new ColumnDefinition());
        both.Children.Add(IntroPicture(introKept,introTint,270));
        var list=new StackPanel();Grid.SetColumn(list,1);both.Children.Add(list);
        bool known=false;
        foreach(var choice in TintChoices(introKept)) {
            string value=choice.Value;
            bool here=value.Equals(introTint,StringComparison.OrdinalIgnoreCase);known|=here;
            // Původní Abyssa je zelená a černofialová nemá jeden odstín; vzorek je jen pro orientaci. Cizí postava vzorek „původní“ nemá.
            string dot=value.StartsWith("#")?value:value=="violet"?"#7A4FB0":introKept.Foreign?null:"#3F7A68";
            list.Children.Add(IntroCard(IntroSwatch(T(choice.Key),dot),T(choice.Key),here,delegate { introTint=value; }));
        }
        list.Children.Add(IntroCard(IntroSwatch(T("Vlastní…"),known?null:introTint),T("Vlastní…"),!known,delegate {
            string picked=AskColor(introTint);if(picked!=null) introTint=picked; }));
        introPage.Children.Add(both);
    }
    void IntroHelpStep() {
        PaperPoint(introPage,T("Svitky"),T("Svitek je jedna otevřená session Claude Code. Visí u postavy nebo u klobouku, ve velínu leží v levém sloupci."));
        PaperPoint(introPage,T("Pult"),T("Pult je hlavní okno. Ukazuje, které session na tebe čekají a co potřebují, a hned v něm odpovíš."));
        PaperPoint(introPage,T("Otevřít a složit"),T("Klik na klobouk na spodním okraji obrazovky nebo {0}. Esc pult složí do lištičky.",pultHotkey));
        PaperPoint(introPage,T("Nabídka"),T("Pravý klik na postavu nebo na ikonu vedle hodin. Je v ní nápověda, nastavení i tenhle dotazník."));
        introPage.Children.Add(new Border { Height=10 });
        AddWslNotice(introPage,text => IntroText(text),(row,label,act) => IntroButton(row,label,false,act));
        IntroText("Teď zbývá připojit Claude Code, bez toho o sessions nevím. Zabere to pár minut a jde to udělat i později.");
        introPage.Children.Add(new TextBlock { Text=T("Co všechno jde připojit"),FontSize=19,Foreground=Tone("pult-titulek"),Margin=new Thickness(0,8,0,0),
            FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia") });
        IntroText("Nic z toho není povinné a nic se nezapne samo. Služby zapojíš s Claudem, takže až po připojení Claude Code. Najdeš je pak i v nabídce Nastavení a nástroje.",13,PultDim);
        introFeatures=new StackPanel();introPage.Children.Add(introFeatures);
        IntroFeatures();
    }

    // Všechno, co jde k Abysse připojit nebo zapnout (uživatel 30. 12. 2026: v posledním kroku mají být vidět všechny funkce; dřív se
    // nový člověk o hlasu, mobilu nebo ovládání plochy nedozvěděl). U každé je k čemu je, k čemu dostane přístup a jestli běží.
    // Tlačítka jen otevřou okno, kde se věc nastavuje; dotazník zůstane otevřený. Rovnou přepíná jen hlas.
    StackPanel introFeatures;
    void IntroFeatures() {
        introFeatures.Children.Clear();
        IntroTopic(0,"GitHub","Claude přečte pull requesty a úkoly.","Přístup k repozitářům, které mu povolíš.");
        IntroTopic(1,"Kalendář","Claude najde schůzku nebo volný termín.","Čte události, podle povolení je i mění.");
        IntroTopic(2,"Pošta","Claude najde e-mail, shrne vlákno a připraví odpověď.","Čte celou poštu.");
        IntroTopic(3,"Prohlížeč","Claude otevře stránku a zkontroluje ji.","Vidí jen stránky ve svém okně prohlížeče.");
        IntroTopic(4,"Slack","Claude najde, co se řešilo v kanálu.","Čte zprávy, podle povolení i píše tvým jménem.");
        LoadDesktopMode();
        IntroFeature("Ovládání plochy","Claude kliká a píše v aplikacích ve Windows.","Podle zvolené úrovně vidí okna, nebo je i ovládá.",
            desktopMode==DesktopMode.Off?"vypnuto":"zapnuto","Nastavit",delegate { OpenHubAt(desktopItem); });
        IntroTopic(setupPhone,"Pult v mobilu","Odpovíš Claudovi z telefonu.","Jen tvoje zařízení v soukromé síti Tailscale.",webPult!=null?"zapnuto":"vypnuto");
        IntroFeature("Hlas","Pult přečte otázku nahlas a zapíše, co nadiktuješ.","Čtení běží v počítači, zvuk při diktování jde do Microsoftu.",
            VoiceOn?"zapnuto":"vypnuto",VoiceOn?"Vypnout":"Zapnout",delegate { SetVoice(!VoiceOn);IntroFeatures(); });
        int accounts=ReadAccounts().Count;
        IntroFeature("Víc účtů Claude","Když jednomu dojde limit, pokračuješ na druhém.","Každý účet přihlásíš zvlášť u Claude.",
            accounts>1?T("účtů: {0}",accounts):null,"Přidat účet",AddAccount);
        IntroFeature("Koordinátor","Velký úkol rozdělí mezi víc Claudů najednou. Napiš Claudovi /koordinator.","Nic nového, pracuje s tím, co už Claude smí.",null,null,null);
    }
    void IntroTopic(int topic,string name,string use,string access,string state=null) {
        IntroFeature(name,use,access,state,"Nastavit",delegate { OpenSetup(topic); });
    }
    void IntroFeature(string name,string use,string access,string state,string label,Action act) {
        var words=new StackPanel();
        var head=new TextBlock { FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Tone("pult-titulek"),Text=T(name)+(state!=null?" · "+T(state):"") };
        words.Children.Add(head);
        words.Children.Add(new TextBlock { Text=T(use),FontSize=14,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap });
        words.Children.Add(new TextBlock { Text=T(access),FontSize=12.5,Foreground=PultDim,TextWrapping=TextWrapping.Wrap });
        var row=new DockPanel { Margin=new Thickness(0,0,0,10) };
        if(act!=null) {
            var side=new StackPanel { VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0) };
            var b=IntroButton(side,label,false,act);b.Margin=new Thickness(0);b.MinWidth=100;((TextBlock)b.Content).TextAlignment=TextAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(b,T(name)+": "+T(label));   // deset stejných „Nastavit“ by čtečka nerozlišila
            DockPanel.SetDock(side,Dock.Right);row.Children.Add(side);
        }
        row.Children.Add(words);
        introFeatures.Children.Add(row);
    }

    // ---- stavební kousky ----
    // Volba na klik; vybraná má fajfku a silnější podklad. Po volbě se krok překreslí (a s ním i náhled).
    Button IntroCard(UIElement content,string name,bool here,Action pick) {
        var card=HubButton("",false);
        var face=new Grid();face.Children.Add(content);
        if(here) face.Children.Add(new TextBlock { Text="✓",FontSize=17,FontWeight=FontWeights.Bold,Foreground=Tone("stav-hotovo"),
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top });
        card.Content=face;card.Margin=new Thickness(0,0,8,6);card.HorizontalAlignment=HorizontalAlignment.Stretch;
        card.Background=here?Tone("pult-tlacitko-silne"):Tone("pult-tlacitko");
        System.Windows.Automation.AutomationProperties.SetName(card,here?T("{0}, vybráno",name):name);
        card.Click+=delegate { pick();DrawIntro(); };
        return card;
    }
    UIElement IntroSwatch(string text,string hex) {
        var row=new StackPanel { Orientation=Orientation.Horizontal };
        row.Children.Add(new Border { Width=18,Height=18,CornerRadius=new CornerRadius(9),Margin=new Thickness(0,0,10,0),BorderThickness=new Thickness(1),
            BorderBrush=PultRim,Background=hex==null?Brushes.Transparent:new SolidColorBrush(ParseTone(hex) ?? Colors.Gray) });
        row.Children.Add(new TextBlock { Text=text,FontSize=14,Foreground=Brushes.Ivory,VerticalAlignment=VerticalAlignment.Center });
        return row;
    }
    // Postava v dané barvě (hodnota jako TintCurrent); technický vzhled nemá obrázek, ukáže svůj znak v rámečku z linek.
    FrameworkElement IntroPicture(SkinLook look,string tint,double height) {
        if(look.Tech) {
            var line=new SolidColorBrush(ParseTone(tint) ?? Colors.Crimson);
            return new Border { Height=height,Width=height*.8,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
                Background=Brushes.Black,BorderBrush=line,BorderThickness=new Thickness(1.5),Child=TechSigil(height*.4,line) };
        }
        var art=IntroArt(look,tint);
        var image=new Image { Source=art,Height=height,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top };
        ArtScaling(image,art);
        return image;
    }
    BitmapSource IntroArt(SkinLook look,string tint) {
        string file=Path.Combine(introFolder,"abyssa.png");
        if(look.Dirs.Count>0) {
            var names=SkinValue(look.Info,"abyssa","").Split(',').Select(n => n.Trim()).Where(n => n.Length>0).Concat(new[]{"abyssa.png"});
            file=names.SelectMany(n => look.Dirs.Select(d => Path.Combine(d,n))).FirstOrDefault(File.Exists);
        }
        if(file==null) return BlankArt(310,349);
        try {
            var art=TrimPose(LoadArtPlain(file));
            Color? color=tint.StartsWith("#")?ParseTone(tint):null;
            if(look.Foreign) return TintArt(art,file,look.Info,color);
            return color!=null || tint=="violet"?RecolorAbyssa(art,color):art;
        } catch(IOException) { return BlankArt(310,349); } catch(NotSupportedException) { return BlankArt(310,349); }
    }

    // ---- konec ----
    bool IntroChanged() { return !IsCurrentLook(introKept) || !introTintKept.Equals(TintCurrent(introKept),StringComparison.OrdinalIgnoreCase); }
    void FinishIntro(bool connect) {
        var window=introWindow;introWindow=null;window.Close();
        if(introNameKept!=null) SaveUserName(introNameKept);
        WriteSetting(introSeenPath,"1");
        bool restart=Language!=introLanguage;
        if(IntroChanged()) {
            bool saved=IsCurrentLook(introKept) || SaveSmall(skinChoicePath,introKept.Id);
            if(!introTintKept.Equals(TintCurrent(introKept),StringComparison.OrdinalIgnoreCase)) saved&=SaveTint(introKept,introTintKept);
            if(saved) restart=true;
            else Say("Vzhled se mi nepodařilo uložit. Zkus ho změnit v nabídce Vzhled.");
        }
        if(restart) {
            if(connect) WriteSetting(introNextPath,"pripojit");
            RestartForArt();return;
        }
        // Teprve teď začíná práce: pult, a připojení se otevře až nad ním.
        if(introFirst && PultAtStart && !PultOpen) ShowPult(true);
        if(connect) OpenSetup(-1,true);
    }
}
