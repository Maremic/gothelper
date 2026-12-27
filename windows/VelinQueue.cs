using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Fronta „kdo na tebe čeká“ sloučená se svitky session ve velínu (rozhodnutí 15. 12. 2026, varianta C z náhledu pult-v2.png).
// Proč: karty úplně dole pod stolem byly daleko a každá session byla na obrazovce dvakrát (svitek vlevo + karta dole).
//
// Jak to funguje:
//  • V levém sloupci je gotický rám (rohy, proužek a pečeť ze skinu, stejné obrázky jako lišta pultu). Nahoře v něm leží
//    karty těch, kdo na tebe čekají – na pergamenu jako svitky, s otázkou a tlačítky –, pod nimi svitky ostatních session.
//    Session s kartou už svitek nemá, takže je tu každá jen jednou.
//  • Je to TÝŽ seznam karet jako v pultu (pultList, Pult.cs), jen přenesený jinam. Rozepsaný text, povolení a „Odložit“
//    proto fungují stejně a svitky, které se přestavují dvakrát za sekundu, kurzor v kartě neruší.
//  • Vidět jsou všechny čekající („Po jednom“ tu nemá smysl: karta je krátká a fronta je celá na očích).
//  • Klik na kartu = session na stůl, stejně jako klik na svitek.
//  • Stůl dostane výšku, kterou dřív braly karty (velin.txt „stul-svitky“, procenta, výchozí 80).
// Platí jen s krátkými kartami, tedy když stůl opravdu nese terminál (CardsCompact, VelinBoard.cs). V režimech Obraz / Text /
// Přepis i mimo velín zůstává pult jako dřív: výpis se do úzkého sloupce nevejde.
// Nastavení bez programátora (velin.txt): „fronta = svitky | pod“ (pod = karty pod stolem jako dřív).
partial class Abyssa {
    StackPanel velinQueue;        // uvnitř rámu: nahoře karty (pultList), pod nimi svitky (reelStack)
    TextBlock velinQueueCount;
    Panel pultListHome;           // kde karty bydlí mimo velín (tělo pultu)
    int pultListAt;
    Border termSlot;              // místo hlavičky „Terminál“ uprostřed, když karty odešly doleva
    StackPanel termSlotBox;
    bool velinQueueWanted=true;
    double velinQueueRead=-10;

    bool QueueInScrolls {
        get {
            if(velinQueue==null || !CardsCompact) return false;
            if(Now-velinQueueRead>2) { velinQueueRead=Now;velinQueueWanted=VelinSetting("fronta","svitky")!="pod"; }
            return velinQueueWanted;
        }
    }

    // Gotický rám kolem karet a svitků. Volá VelinDock při prvním zapnutí velínu.
    UIElement BuildQueueFrame() {
        velinQueue=new StackPanel { Margin=new Thickness(8,8,8,8) };
        var head=new Grid { Height=32,Background=Tone("pult-hlubina") };
        var strip=DecorArt("pult-prouzek.png");
        if(strip!=null) head.Children.Add(new Border { IsHitTestVisible=false,Opacity=.38,Background=new ImageBrush(strip) {
            TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,256,34),Stretch=Stretch.Fill } });
        var line=new DockPanel { Margin=new Thickness(22,0,22,0),LastChildFill=true };
        var seal=DecorArt("pult-pecet.png");
        if(seal!=null) line.Children.Add(new Image { Source=seal,Width=22,Height=22,Margin=new Thickness(0,0,7,0),IsHitTestVisible=false });
        velinQueueCount=new TextBlock { Foreground=PultDim,FontSize=12,VerticalAlignment=VerticalAlignment.Center };
        DockPanel.SetDock(velinQueueCount,Dock.Right);line.Children.Add(velinQueueCount);
        line.Children.Add(new TextBlock { Text=T("Kdo na tebe čeká"),FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia"),FontSize=15,
            Foreground=Tone("pult-titulek"),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis });
        head.Children.Add(line);
        var stack=new StackPanel();
        stack.Children.Add(head);stack.Children.Add(new Border { Height=1,Background=PultRim });stack.Children.Add(velinQueue);
        var frame=new Grid();
        frame.Children.Add(stack);
        var corner=DecorArt("pult-roh.png");
        if(corner!=null) foreach(bool atLeft in new[]{true,false}) foreach(bool atTop in new[]{true,false})
            frame.Children.Add(new Image { Source=corner,Width=24,Height=24,Opacity=.8,IsHitTestVisible=false,
                HorizontalAlignment=atLeft?HorizontalAlignment.Left:HorizontalAlignment.Right,
                VerticalAlignment=atTop?VerticalAlignment.Top:VerticalAlignment.Bottom,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(atLeft?1:-1,atTop?1:-1) });
        return new Border { Child=frame,BorderBrush=PultRim,BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,10) };
    }

    // Z PultFrame a z VelinUndock: karty patří do rámu se svitky, nebo zpátky do těla pultu. Přenáší se jen při změně.
    void QueuePlace() {
        if(pultList==null) return;
        bool want=QueueInScrolls;
        QueueRest();
        var now=pultList.Parent as Panel;
        if(now==null || want==(now==velinQueue)) return;
        if(want) {
            pultListHome=now;pultListAt=now.Children.IndexOf(pultList);
            now.Children.Remove(pultList);
            velinQueue.Children.Insert(0,pultList);
            pultList.Margin=new Thickness(0);
            if(termSlot==null) { termSlotBox=new StackPanel();termSlot=new Border { Child=termSlotBox,Margin=new Thickness(10,4,10,4) }; }
            pultListHome.Children.Insert(pultListAt,termSlot);
        } else {
            TermDetach();   // hlavička „Terminál“ se vrátí do karty (PultTerminalFrame)
            velinQueue.Children.Remove(pultList);
            pultListHome.Children.Remove(termSlot);
            pultListHome.Children.Insert(Math.Min(pultListAt,pultListHome.Children.Count),pultList);
            pultList.Margin=new Thickness(10,6,10,6);
        }
        reelSignature=null;nextReelCheck=0;   // svitky hned přebrat (kdo má kartu, svitek nemá)
    }

    // ---- Klid pod rukama (uživatel 15. 12. 2026: „s větší prodlevou, aby to neskákalo pod rukama“) ----
    // Tlačítka karty se rozvinou až po chvíli klidu myši a sbalí 0,3 s po odjetí, stejně jako svitky na ploše (Sessions.cs).
    void QueueHover(PultRow row) {
        var open=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(VelinNumber("prodleva",800)) };
        var close=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
        open.Tick+=delegate { open.Stop();row.Hover=true;row.Buttons.Visibility=Visibility.Visible; };
        close.Tick+=delegate { close.Stop();if(row.View.IsMouseOver || row.View.IsKeyboardFocusWithin) return;row.Hover=false;row.Buttons.Visibility=Visibility.Collapsed; };
        row.View.MouseEnter+=delegate { close.Stop();if(!row.Hover) open.Start(); };
        row.View.MouseLeave+=delegate { open.Stop();close.Start(); };
    }

    // Nahoře ti, kdo něco chtějí, hotové pod nimi. Dokud je myš nad kartami, zůstanou na svých místech a nové přibudou dospod.
    System.Collections.Generic.List<PultItem> QueueOrder(System.Collections.Generic.List<PultItem> items) {
        var sorted=items.OrderBy(i => i.Order==3?1:0);
        if(!pultList.IsMouseOver) return sorted.ToList();
        var seen=pultList.Children.Cast<UIElement>().ToList();
        return sorted.ThenBy(i => { PultRow r;int at=pultRows.TryGetValue(i.Key,out r)?seen.IndexOf(r.View):-1;return at<0?int.MaxValue:at; }).ToList();
    }

    // Nadpisy skupin: co čeká na tebe, co je hotové, kdo pracuje.
    TextBlock queueWaitHead,queueDoneHead,queueRestHead;
    TextBlock QueueCaption(string text,string tone) {
        return new TextBlock { Text=text,FontSize=12.5,FontWeight=FontWeights.Bold,Foreground=Tone(tone),Margin=new Thickness(2,2,0,4) };
    }
    void QueueHeading(System.Collections.Generic.List<UIElement> order,PultItem item) {
        if(queueWaitHead==null) { queueWaitHead=QueueCaption(T("❗ Čeká na tebe"),"riziko-nebezpeci");queueDoneHead=QueueCaption(T("✓ Hotovo"),"stav-hotovo"); }
        var head=item.Order==3?queueDoneHead:queueWaitHead;
        if(!order.Contains(head)) order.Add(head);
    }
    void QueueRest() {
        if(velinQueue==null || !velinQueue.Children.Contains(reelStack)) return;
        if(queueRestHead==null) { queueRestHead=QueueCaption(T("⏳ Pracují a ostatní"),"stav-ceka");velinQueue.Children.Insert(velinQueue.Children.IndexOf(reelStack),queueRestHead); }
        queueRestHead.Visibility=QueueInScrolls && reelStack.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
    }

    // Karta session, která leží na stole, zlatě září – stejná barva jako dráha a okraj stolu.
    void QueueGlow(Border card,bool here) {
        if(glowFading.Contains(card) || here==(card.Effect!=null)) return;   // právě zhasíná záře „pracuje“ (PultAlarm.cs)
        card.Effect=here?new System.Windows.Media.Effects.DropShadowEffect { BlurRadius=16,ShadowDepth=0,Opacity=1,Color=Tone("spojnice").Color }:null;
    }

    // Sloupec bez posuvníku (uživatel 15. 12. 2026: „dát pryč, nesedí nám s okolím“): posouvá se kolečkem a kde obsah pokračuje,
    // tam se okraj vytrácí do ztracena.
    static ScrollViewer QuietScroller(UIElement content) {
        var view=new ScrollViewer { Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        int shown=0;   // 1 = pokračuje nahoře, 2 = pokračuje dole
        view.ScrollChanged+=delegate {
            int want=(view.VerticalOffset>2?1:0)+(view.VerticalOffset<view.ScrollableHeight-2?2:0);
            if(want==shown) return;
            shown=want;
            if(want==0) { view.OpacityMask=null;return; }
            var clear=Color.FromArgb(40,0,0,0);
            view.OpacityMask=new LinearGradientBrush(new GradientStopCollection { new GradientStop((want&1)!=0?clear:Colors.Black,0),new GradientStop(Colors.Black,.05),
                new GradientStop(Colors.Black,.94),new GradientStop((want&2)!=0?clear:Colors.Black,1) },90);
        };
        return view;
    }

    // ---- Ukončit ze svitku ----
    bool CanEnd(SessionInfo s) { IntPtr own;return EndableInTmux(s) || sessionHosts.TryGetValue(s.Key,out own) && IsWindow(own); }
    Button EndButton(string key,Func<string,string,Action,Button> make) {
        Button end=null;DateTime armed=DateTime.MinValue;
        end=make(T("Ukončit"),T("Ukončí session (rozhovor zůstane v /resume). Když ještě pracuje, nejdřív ji přeruší. Druhé klepnutí do 4 s potvrdí."),delegate {
            if(DateTime.Now-armed>TimeSpan.FromSeconds(4)) {
                armed=DateTime.Now;end.Content=T("Opravdu ukončit?");
                After(4000,delegate { end.Content=T("Ukončit"); });
                return;
            }
            EndSession(key,new PultRow());
        });
        return end;
    }

    // Kolik jich čeká: „hotovo“ se počítá zvlášť, ať číslo neplaší.
    void QueueCount(System.Collections.Generic.List<PultItem> items) {
        if(velinQueueCount==null) return;
        int done=items.Count(i => i.Order==3),wait=items.Count-done;
        velinQueueCount.Text=!QueueInScrolls || items.Count==0?"":
            (wait>0?T("čeká {0}",wait):"")+(wait>0 && done>0?" · ":"")+(done>0?T("hotovo {0}",done):"");
    }

    // Session má ve velínu kartu, takže ji RebuildReel mezi svitky vynechá.
    bool HasQueueCard(string key) { return QueueInScrolls && pultList.Parent==velinQueue && pultRows.ContainsKey(key); }

    // Karta na pergamenu: stejný papír jako svitek, vlevo proužek v barvě stavu. Klik mimo tlačítka a pole = session na stůl.
    Border QueueCard(UIElement body,Brush state,string sessionKey) {
        var card=new Border { BorderBrush=state,BorderThickness=new Thickness(6,0,0,0),Margin=new Thickness(0,0,0,6) };
        if(scrollBitmap!=null && !TechMode) card.Child=OnParchment(body);
        else { card.Child=body;card.Background=Tone("svitek-papir");card.Padding=new Thickness(9,5,9,4);card.CornerRadius=new CornerRadius(TechMode?1:3); }
        if(sessionKey!=null) {
            card.Cursor=Cursors.Hand;
            // Tlačítka a pole klik spotřebují samy (Handled), sem dojde jen klik do textu nebo papíru.
            card.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) { e.Handled=true;if(!DeskTake(sessionKey)) FocusSession(sessionKey); };
        }
        return card;
    }

    // „✎ připsat“: pole pro vlastní text je schované, dokud o něj nestojíš (rozhodnutí 15. 12. 2026: u povolení překáželo).
    // Rozepsaný text (i vrácený po přestavění karty) ho otevře sám, ať nikdy nezůstane schovaný. Esc prázdné pole sbalí.
    void FoldInput(TextBox input,UIElement box,Func<string,string,bool,Action,Button> button) {
        box.Visibility=Visibility.Collapsed;
        button(T("✎ připsat"),T("Napsat vlastní odpověď místo tlačítek (Enter odešle, Esc sbalí)"),false,delegate {
            bool open=box.Visibility!=Visibility.Visible;
            if(!open && input.Text.Trim().Length>0) { input.Focus();return; }
            box.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            if(open) input.Dispatcher.BeginInvoke(new Action(delegate { input.Focus(); }),System.Windows.Threading.DispatcherPriority.Input);
        });
        input.TextChanged+=delegate { if(input.Text.Length>0) box.Visibility=Visibility.Visible; };
        input.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key==Key.Escape && input.Text.Trim().Length==0) { e.Handled=true;box.Visibility=Visibility.Collapsed; }
        };
    }

    // Výška stolu v procentech prostředního sloupce: bez karet pod sebou může být vyšší.
    double DeskShare() { return QueueInScrolls?VelinNumberPercent("stul-svitky",80):VelinNumberPercent("stul",55); }
}
