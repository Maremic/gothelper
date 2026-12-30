using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Otázka od Clauda jako karta (rozhodnutí 3. 12. 2026): Claude se ptá v terminálu a uživatel je zrovna v jiném okně,
// takže otázku nevidí a session stojí. Konektor (connect.py, nástroj mcp__gothelper__ask) zapíše do mostu ask-<id>.txt
// a čeká na answer-<id>.txt. Karta ukáže otázku s tlačítky voleb, „Napsat jinak…“ (vlastní odpověď)
// a „Odpovím v terminálu“. Když Claude otázku zruší (Esc v terminálu) nebo vyprší čas, konektor soubor smaže
// a karta zmizí sama. Karta nekrade klávesnici (jen tlačítka); psaní otevře malé okénko jako u nového questu.
// Nula voleb = Claude žádá o snímek obrazovky (mcp__gothelper__screenshot, Shots.cs): tlačítka Vyfotit okno / Vybrat výřez / Nefotit.
// Návrh nového mailu (mcp__gothelper__mail_new, quest:182): vedle karty leží mail-<id>.json. Karta ukáže schránku, adresáty, předmět
// a celý text s volbami Odeslat / Zamítnout. Po „Odeslat“ mail pošle ABYSSA (Messages.cs MessagesSendNew), ne session,
// a Claudovi napíše, jak to dopadlo. Odejde přesně ten návrh, který tu byl při prvním zobrazení karty (pozdější přepsání
// souboru se nepočítá). „Napsat jinak…“ = vlastními slovy, co změnit; nic se neodešle.
partial class Abyssa {
    sealed class AskInfo { public string Key,Folder,Question; public string[] Options; public DateTime Created; }
    readonly HashSet<string> answeredAsks=new HashSet<string>();
    readonly Dictionary<string,Dictionary<string,object>> mailProposals=new Dictionary<string,Dictionary<string,object>>();
    Window askCard;
    string askShown;
    Window askInput;

    // Otevřené karty z mostu. Totéž čte pult na Macu (connector/pult_stav.py read_asks).
    List<AskInfo> ReadAsks() {
        var open=new List<AskInfo>();
        foreach(string file in Directory.GetFiles(bridgeDir,"ask-*.txt")) {
            string key=Path.GetFileNameWithoutExtension(file).Substring(4);
            try {
                if(new FileInfo(file).Length>8192) { File.Delete(file);continue; }
                string[] lines=File.ReadAllLines(file);
                long deadline;int count;
                if(lines.Length<4 || !long.TryParse(lines[0],out deadline) || !int.TryParse(lines[2],out count) || count<0 || count>4 || lines.Length<4+count) continue;
                // Leftover from a session that ended while asking (its connector never cleaned up): drop it.
                if(DateTimeOffset.FromUnixTimeSeconds(deadline)<DateTimeOffset.UtcNow) { File.Delete(file);continue; }
                if(answeredAsks.Contains(key)) continue;
                if(!mailProposals.ContainsKey(key)) {
                    string mail=Path.Combine(bridgeDir,"mail-"+key+".json");
                    if(File.Exists(mail) && new FileInfo(mail).Length<32768)
                        try { mailProposals[key]=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(mail,System.Text.Encoding.UTF8)); }
                        catch(ArgumentException) {} catch(InvalidOperationException) {}
                }
                open.Add(new AskInfo { Key=key,Folder=lines[1].Trim(),Options=lines.Skip(3).Take(count).ToArray(),
                    Question=string.Join("\n",lines.Skip(3+count)).Trim(),Created=File.GetCreationTimeUtc(file) });
            } catch(FileNotFoundException) {}
        }
        return open;
    }
    void PollAsks() {
        var open=ReadAsks();
        answeredAsks.RemoveWhere(k => !File.Exists(Path.Combine(bridgeDir,"ask-"+k+".txt")));
        foreach(string gone in mailProposals.Keys.Where(k => !File.Exists(Path.Combine(bridgeDir,"ask-"+k+".txt"))).ToList()) mailProposals.Remove(gone);
        openAsks=open;
        // Otevřený pult ukazuje otázky i povolení sám (s odpovědí přímo tam): velká karta by byla podruhé totéž.
        // Výjimka: nabídka převzetí po limitu účtu (connect.py takeover_card) nepatří žádné session, v pultu je to jen další řádek
        // ve frontě a při otevřeném terminálu session se přehlédne (28. 12. 2026) – tu ukázat velkou i nad pultem.
        if(PultOpen) open=open.Where(a => a.Folder=="limit účtu").ToList();
        var first=open.OrderBy(a => a.Created).FirstOrDefault();
        if(first==null) {
            if(askCard!=null && askCard.IsVisible) askCard.Hide();
            if(askInput!=null) askInput.Close();
            askShown=null;return;
        }
        string signature=first.Key+"|"+open.Count+"|"+violetVisit;
        if(signature==askShown && askCard.IsVisible) return;
        bool isNew=askShown==null || !askShown.StartsWith(first.Key+"|");
        askShown=signature;
        ShowAsk(first,open.Count-1);
        if(isNew && witch.IsVisible) Say(T("Claude se ptá."));
    }

    void Answer(string key,string kind,string text) {
        answeredAsks.Add(key);
        // Karta mezitím skončila (konektor ask-… smazal: odpověď v terminálu, Esc, konec session): odpověď by nikdo nepřečetl
        // a „Předáno.“ by lhalo (rozhodnutí 16. 12. 2026 – do té doby se tak ztratilo 9 kliknutí na povolení).
        if(!File.Exists(Path.Combine(bridgeDir,"ask-"+key+".txt"))) {
            if(askCard!=null) askCard.Hide();
            askShown=null;
            if(witch.IsVisible) Say(T("Karta už neplatí – odpověz v terminálu."));
            return;
        }
        Dictionary<string,object> mail;
        if(kind=="option" && text=="Odeslat" && mailProposals.TryGetValue(key,out mail)) {
            // Nový mail: odešle Abyssa po tomhle kliknutí; Claude dostane výsledek (odesláno / chyba), nic se neopakuje.
            if(askCard!=null) askCard.Hide();
            askShown=null;
            if(witch.IsVisible) Say(T("Odesílám mail…"));
            MessagesSendNew(mail,delegate(string error) {
                WriteAnswer(key,"option",error==null?"Odeslat – odesláno":"Odeslat – chyba: "+error);
                if(witch.IsVisible) Say(error==null?T("Mail odeslán."):T("Mail neodešel: {0}",error));
            });
            return;
        }
        WriteAnswer(key,kind,text);
        if(askCard!=null) askCard.Hide();
        askShown=null;
        if(witch.IsVisible) Say(kind=="terminal"?T("Dobře, v terminálu."):kind=="declined"?T("Dobře, bez snímku."):kind=="shot"?T("Snímek předán."):T("Předáno."));
    }

    void WriteAnswer(string key,string kind,string text) {
        try {
            string path=Path.Combine(bridgeDir,"answer-"+key+".txt"),temp=path+"."+ownPid+".tmp";
            File.WriteAllText(temp,kind+"\n"+text);
            File.Move(temp,path);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }

    // Same stage as the quest reminder and the "Hotovo" card (600 × 400 picture, sign on the right at 318,199, 252 × 118;
    // Uživatel 3. 12.: „mohla by to mít zase na cedulce“). On the sign: who asks + answer buttons; the question itself
    // sits in a bubble in the free space above the sign (a long question would not fit on the sign).
    Image askPortrait;
    System.Windows.Media.Imaging.BitmapSource askPortraitGreen;
    StackPanel askSign;
    TextBlock askQuestion;
    // Karta povolení (connect.py permission_question): 1. řádek lidsky, co to udělá; řádky „⚠ / • / ✓“ = rizika;
    // zbytek (příkaz, složka) drobně strojovým písmem. Uživatel: „stejně si to vždycky hledám“ – popis má být vidět první.
    void FillAskQuestion(string question) { FillQuestion(askQuestion,question); }
    // Also used by the pult (Pult.cs), which has the same dark background. Barvy rizik z Tones.cs.
    void FillQuestion(TextBlock askQuestion,string question) {
        askQuestion.Inlines.Clear();
        var lines=(question??"").Split('\n');
        bool risky=lines.Skip(1).Any(l => l.StartsWith("⚠") || l.StartsWith("•") || l.StartsWith("✓"));
        if(!risky) { askQuestion.Text=question;return; }
        for(int i=0;i<lines.Length;i++) {
            string l=lines[i];
            if(i>0) askQuestion.Inlines.Add(new System.Windows.Documents.LineBreak());
            if(i==0) askQuestion.Inlines.Add(new System.Windows.Documents.Run(l) { FontWeight=FontWeights.Bold,FontSize=askWide?22:18 });
            else if(l.StartsWith("⚠")) askQuestion.Inlines.Add(new System.Windows.Documents.Run(l) { Foreground=Tone("riziko-nebezpeci"),FontSize=askWide?18:15 });
            else if(l.StartsWith("✓")) askQuestion.Inlines.Add(new System.Windows.Documents.Run(l) { Foreground=Tone("riziko-cte"),FontSize=askWide?18:15 });
            else if(l.StartsWith("•")) askQuestion.Inlines.Add(new System.Windows.Documents.Run(l) { Foreground=Tone("riziko-zmena"),FontSize=askWide?18:15 });
            else askQuestion.Inlines.Add(new System.Windows.Documents.Run(l) { FontFamily=new FontFamily("Consolas"),FontSize=askWide?14:11.5,Foreground=Tone("riziko-prikaz") });
        }
    }
    Border askBubble;
    // Devítidílný rámeček z obrázku (rámeček karty povolení a otázky, uživatel 7. 12. 2026: „schvalovací rámečky ještě nemáme“).
    // Obrázek se rozdělí na 3 × 3 stejné díly: rohy zůstanou corner × corner, strany se natáhnou, střed je prázdný (text pod ním
    // zůstane čitelný). Rámeček přesahuje okraj bubliny o čtvrtinu rohu, ať ozdoba sedí na hraně, ne uvnitř textu.
    // Kliky jím propadají na bublinu (IsHitTestVisible=false).
    static Grid NineFrame(ImageSource art,double corner) {
        var grid=new Grid { IsHitTestVisible=false,Margin=new Thickness(-corner/4) };
        for(int i=0;i<3;i++) {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=i==1?new GridLength(1,GridUnitType.Star):new GridLength(corner) });
            grid.RowDefinitions.Add(new RowDefinition { Height=i==1?new GridLength(1,GridUnitType.Star):new GridLength(corner) });
        }
        for(int row=0;row<3;row++) for(int col=0;col<3;col++) {
            if(row==1 && col==1) continue;
            var piece=new System.Windows.Shapes.Rectangle { Fill=new ImageBrush(art) { Viewbox=new Rect(col/3.0,row/3.0,1/3.0,1/3.0),
                ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill } };
            Grid.SetRow(piece,row);Grid.SetColumn(piece,col);grid.Children.Add(piece);
        }
        return grid;
    }
    bool askWide;   // karta v technické verzi: text a tlačítka přes celou šířku, větší písmo
    void ShowAsk(AskInfo ask,int more) {
        if(askCard==null) {
            const double w=600,h=400;
            // Technická verze (bez postavy): karta má celou šířku pro text a tlačítka (uživatel 7. 12. 2026: „povolování
            // v technickém rozhraní je strašně malé … text velice malý“). S postavou je text jen v pravé půlce vedle obrázku
            // a dlouhé povolení se v ní zmenšilo (Viewbox jen zmenšuje); bez postavy byla levá půlka prázdná.
            askWide=TechMode;
            var stage=new Canvas { Width=w,Height=h };
            askPortrait=new Image { Width=w,Height=h };
            stage.Children.Add(askPortrait);
            askQuestion=new TextBlock { FontSize=askWide?20:17,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap,Width=askWide?546:262 };
            askBubble=new Border { Child=new Viewbox { Child=askQuestion,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxHeight=askWide?205:160 },
                CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(10,7,10,8),Width=askWide?570:286 };
            // Bublina roste nahoru od y=182 (široká od y=232): text max 160 (205) + okraje 19, jinak horní řádek uteče z karty (rozhodnutí 4. 12. 2026).
            // Rámeček (karta-ramec.png, volitelný): ozdoba přes okraj bubliny; tenký okraj v barvě rizika pod ní zůstává vidět.
            var bubbleBox=new Grid();bubbleBox.Children.Add(askBubble);
            var ornament=DecorArt("karta-ramec.png");
            if(ornament!=null) bubbleBox.Children.Add(NineFrame(ornament,askWide?26:22));
            Canvas.SetLeft(bubbleBox,askWide?15:300);Canvas.SetBottom(bubbleBox,h-(askWide?232:182));
            stage.Children.Add(bubbleBox);
            askSign=new StackPanel { Width=askWide?520:240 };
            var sign=new Viewbox { Width=askWide?560:244,Height=askWide?150:114,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=askSign };
            Canvas.SetLeft(sign,askWide?20:322);Canvas.SetTop(sign,askWide?242:201);
            stage.Children.Add(sign);
            TechCard(stage,askPortrait,askWide);
            askCard=Layer(new Viewbox { Child=stage,Stretch=Stretch.Uniform });
        }
        bool shot=ask.Options.Length==0;
        // Barvy z Tones.cs podle palety Abyssy; okraj karty povolení podle nejhoršího rizika (⚠ = oranžový).
        var rim=RiskTone(ask.Question,"karta-okraj");
        askBubble.Background=Tone("karta-bublina");
        askBubble.BorderBrush=rim;
        FillAskQuestion(ask.Question);
        askSign.Children.Clear();
        askSign.Children.Add(new TextBlock { Text=(shot?T("Claude chce vidět"):T("Claude se ptá"))+(ask.Folder.Length>0?" · "+ask.Folder:"")+(more>0?" (+"+more+")":""),
            FontSize=askWide?15:13,FontWeight=FontWeights.Bold,Foreground=Brushes.Ivory,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis });
        var choices=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,0) };
        Func<string,string,double,Action,Button> button=(text,tip,size,act) => {
            bool strong=size>12;
            if(askWide) size=strong?18:13.5;   // technická verze: Povolit / Zamítnout velké, ať se netrefuje do drobných
            var b=new Button { Content=text,ToolTip=tip,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                Padding=new Thickness(strong?(askWide?16:9):6,askWide && strong?4:1,strong?(askWide?16:9):6,askWide && strong?4:1),Margin=new Thickness(askWide?4:2),Cursor=Cursors.Hand,Focusable=false,
                Foreground=Brushes.Ivory,Background=Tone(strong?"karta-tlacitko":"karta-tlacitko-slabe"),BorderBrush=rim };
            b.Click+=delegate { act(); };
            return b;
        };
        string key=ask.Key;
        if(shot) {
            // The card never takes the keyboard, so the window in front is still the one you were working in.
            choices.Children.Add(button(T("Vyfotit okno"),T("Okno, ve kterém jsi naposledy pracoval (ne {0})",Jmeno(1)),14,delegate {
                string path=ShootWindow(lastForeign);
                if(path!=null) Answer(key,"shot",path);else Say(T("Okno vyfotit nešlo – zkus výřez."));
            }));
            choices.Children.Add(button(T("Výřez"),T("Táhni obdélník na obrazovce, Esc = zpět"),14,delegate {
                askCard.Hide();
                PickRegion(delegate(string path) { if(path!=null) Answer(key,"shot",path);else { askShown=null; } });
            }));
            choices.Children.Add(button(T("Nefotit"),T("Claude se obejde bez snímku"),14,delegate { Answer(key,"declined",""); }));
            askSign.Children.Add(choices);
        } else {
            foreach(string option in ask.Options) {
                string chosen=option;
                choices.Children.Add(button(option,null,14,delegate { Answer(key,"option",chosen); }));
            }
            askSign.Children.Add(choices);
            var rest=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center };
            rest.Children.Add(button(T("Napsat jinak…"),T("Vlastní odpověď, Enter odešle"),11,delegate { TypeAnswer(ask); }));
            rest.Children.Add(button(T("Odpovím v terminálu"),T("Claude se zeptá v terminálu"),11,delegate { Answer(key,"terminal",""); }));
            askSign.Children.Add(rest);
        }
        bool fresh=!askCard.IsVisible;
        // Obrázek se losuje jen u nové karty; přebarvuje se pokaždé (změna palety za běhu přepíše i otevřenou kartu).
        // Vlastní obrázek karty povolení/otázky (povoleni.png, povoleni-<cokoli>.png – Uživatel 8. 12. 2026: „ať mají vlastní
        // varianty“); bez něj jako dřív náhodně připomínka nebo Hotovo.
        if(fresh || askPortraitGreen==null) askPortraitGreen=RandomArt("povoleni","povoleni") ?? RandomArt("pripominka","finished");
        askPortrait.Source=PaletteArt(askPortraitGreen);
        if(askPortrait.Source!=null) ArtScaling(askPortrait,(System.Windows.Media.Imaging.BitmapSource)askPortrait.Source);
        if(fresh) { askCard.Show();PlaceAsk(); }
    }

    // Bottom middle of the screen with the mouse (where you are working), above the taskbar; same size as the quest card.
    void PlaceAsk() {
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(askCard).EnsureHandle()).CompositionTarget.TransformFromDevice;
        var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        double width=Math.Min(640,Math.Min(area.Width*scale.M11*.85,area.Height*scale.M22*.68));
        askCard.Width=width;askCard.Height=width*2/3;
        Place(askCard,(area.Left+area.Width*.5)*scale.M11-width*.5,area.Bottom*scale.M22-askCard.Height);
    }

    // Own words: a small window that takes the keyboard (the card itself never does). Enter sends, Esc goes back to the card.
    void TypeAnswer(AskInfo ask) {
        if(askInput!=null) { askInput.Activate();return; }
        IntPtr back=GetForegroundWindow();
        var input=new TextBox { FontSize=15,Margin=new Thickness(0,5,0,6),Padding=new Thickness(3,2,3,2),TextWrapping=TextWrapping.Wrap,AcceptsReturn=false };
        var panel=new StackPanel { Margin=new Thickness(12,8,12,10) };
        panel.Children.Add(new TextBlock { Text=ask.Question,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold });
        panel.Children.Add(input);
        panel.Children.Add(new TextBlock { FontSize=11,Foreground=Brushes.DimGray,Text=T("Enter odešle Claudovi, Esc zavře.") });
        var dialog=new Window { Title=T("Abyssa · odpověď Claudovi"),Width=460,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            WindowStyle=WindowStyle.ToolWindow,Topmost=true,ShowInTaskbar=false,Content=panel,WindowStartupLocation=WindowStartupLocation.Manual,
            Background=Tone("papir") };
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(askCard).EnsureHandle()).CompositionTarget.TransformFromDevice;
        var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        dialog.Left=(area.Left+area.Width*.5)*scale.M11-230;dialog.Top=(area.Top+area.Height*.35)*scale.M22;
        string key=ask.Key;
        input.KeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key==Key.Enter && input.Text.Trim().Length>0) { e.Handled=true;Answer(key,"text",input.Text.Trim());dialog.Close(); }
            else if(e.Key==Key.Escape) { e.Handled=true;dialog.Close(); }
        };
        dialog.ContentRendered+=delegate { input.Focus(); };
        dialog.Closed+=delegate { askInput=null;if(back!=IntPtr.Zero && IsWindow(back)) SetForegroundWindow(back); };
        askInput=dialog;
        dialog.Show();dialog.Activate();
    }
}
