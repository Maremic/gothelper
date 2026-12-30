using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

// Deska se shrnutím a spojnice ve velínu (rozhodnutí 15. 12. 2026, varianta A z náhledu pult-varianty.png):
// „shrnutí pod session bývá dobré, ale nevím, odkud je a jestli opravdu patří k session … propojit designem,
// spojnice jako dráhy na základní desce“ a „s terminálem na stole je asi zbytečné psát odpovědi do řádku u karet“.
//
// Jak to vypadá (vzor „seznam + detail“ jako schránky Linear nebo Front: vlevo/dole fronta k vyřízení, vedle detail vybrané):
//  • Stůl (VelinDesk.cs) = detail aktuální session: nahoře její terminál, hned pod ním DESKA se shrnutím poslední odpovědi.
//    Deska je přilepená ke spodní hraně stolu, takže je jasné, ke které session patří; hlavička říká, odkud shrnutí je
//    (poslední odpověď · čas · ✦ Haiku = lidské shrnutí od modelu Haiku, jinak začátek a konec odpovědi – connect.py).
//  • Karty v pultu jsou krátké (Pult.cs, CardsCompact): kdo · stav · čas · jeden řádek „na co se ptá / co udělala“.
//    Pole pro odpověď u karty session odpadá (píše se do terminálu na stole); zůstává u karet s otázkou a u session,
//    jejíž okno pult nezná. Tlačítka karty se ukážou u session na stole a při najetí myší.
//  • Zlaté dráhy (jako spoje na desce plošných spojů: rovné úseky, zkosené rohy, kulaté plošky na koncích) vedou od svitku
//    session vlevo k stolu a od její karty k desce. Kreslí se jen pro session na stole – „tohle k sobě patří“.
// Nastavení bez programátora (velin.txt): „karty = kratke | plne“ (plne = karty jako dřív, deska a dráhy zůstanou),
// „spojnice = ano | ne“. Barvy z Tones.cs: spojnice, spojnice-podklad, deska, deska-titulek (přepíše barvy.txt nebo skin).
// Mimo velín se nic nemění – tam stůl není a pole u karet je jediné místo, kam psát.
partial class Abyssa {
    const string ScrollTag="svitek:";   // Tag svitku session (Sessions.cs Scroll), podle něj se hledá začátek dráhy

    Border boardView;
    TextBlock boardHead,boardText,boardWhere;
    Canvas traceLayer;
    System.Windows.Threading.DispatcherTimer boardTimer;
    string boardShown,traceShown;
    bool velinCompactCards=true,velinTraces=true;
    double velinCardsRead=-10;

    // Krátké karty: jen ve velínu se sloupci (tam je stůl), velin.txt „karty“ (výchozí kratke). Soubor se čte nejvýš jednou za 2 s.
    bool CardsCompact {
        get {
            if(!VelinDocked) return false;
            if(Now-velinCardsRead>2) {
                velinCardsRead=Now;
                velinCompactCards=VelinSetting("karty","kratke")!="plne";
                velinTraces=VelinSetting("spojnice","ano")!="ne";
            }
            // Jen když stůl opravdu nese okno terminálu (přepínač Okno v hlavičce Terminál, velin.txt „nahled = zivy“);
            // v režimu Obraz/Text/Přepis se dál píše do pole u karty.
            return velinCompactCards && TermMode()=="okno" && velinLive;
        }
    }

    // Z PultFrame: deska a dráhy se srovnají hned a pak ještě 4× za sekundu (posouvání seznamu, rozvinutí svitku, nový stůl).
    void VelinBoardFrame() {
        if(boardTimer==null) {
            boardTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
            boardTimer.Tick+=delegate { VelinBoardTick(); };
            boardTimer.Start();
        }
        VelinBoardTick();
    }

    void VelinBoardTick() {
        bool on=DeskAvailable && pult!=null && pult.IsVisible;
        SessionInfo s=null;
        bool deskUsed=on && velinMiddle.RowDefinitions[0].Height.Value>0 && deskKey!=null && sessions.TryGetValue(deskKey,out s);
        BoardContent(on,deskUsed?s:null);
        CardsFollowDesk(on);
        Traces(on && deskUsed && TracesWanted);
    }
    // velin.txt „spojnice“ se čte spolu s „karty“ (CardsCompact), ať se soubor nečte v každém tiku.
    bool TracesWanted { get { bool unused=CardsCompact;return velinTraces; } }

    // ---- Deska pod stolem ----
    void BoardContent(bool on,SessionInfo s) {
        if(!on) { if(boardView!=null && boardView.Visibility==Visibility.Visible) BoardHide();return; }
        if(boardView==null) {
            boardHead=new TextBlock { FontSize=11,Foreground=Tone("deska-titulek"),TextTrimming=TextTrimming.CharacterEllipsis };
            boardText=new TextBlock { FontSize=13,Foreground=Tone("pult-kontext"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,0),MaxHeight=80 };
            boardWhere=new TextBlock { FontSize=11,Foreground=PultDim,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,3,0,0) };
            var stack=new StackPanel();
            stack.Children.Add(boardHead);stack.Children.Add(boardText);stack.Children.Add(boardWhere);
            boardView=new Border { Child=stack,Background=Tone("deska"),BorderBrush=Tone("spojnice"),BorderThickness=new Thickness(1,0,1,1),
                CornerRadius=new CornerRadius(0,0,4,4),Padding=new Thickness(10,5,10,6),VerticalAlignment=VerticalAlignment.Bottom,
                Margin=new Thickness(8,0,8,4),Visibility=Visibility.Collapsed,
                ToolTip=T("Shrnutí poslední odpovědi session na stole. Vypnout krátké karty: velin.txt „karty = plne“, dráhy „spojnice = ne“.") };
            // Stůl o desku nižší: okno terminálu se přizpůsobí místu stolu samo (DeskFrame měří deskSpot).
            boardView.SizeChanged+=delegate { BoardMakeRoom(); };
        }
        if(!velinMiddle.Children.Contains(boardView)) {
            var old=boardView.Parent as Panel;
            if(old!=null) old.Children.Remove(boardView);
            Grid.SetRow(boardView,0);velinMiddle.Children.Add(boardView);
        }
        string text=s==null?"":s.BriefContext.Length>0?s.BriefContext:s.BriefQuestion;
        if(s==null || text.Length==0) { BoardHide();return; }
        string sign=s.Key+"|"+s.BriefTime.Ticks+"|"+s.State+"|"+s.Context+"|"+StepPriceText(s)+"|"+s.BriefAi;
        if(sign!=boardShown) {
            boardShown=sign;
            string name=SessionName(s);
            string from=s.BriefAi?T("✦ Haiku"):T("z konce odpovědi");
            boardHead.Text=(s.State=="working"?T("SHRNUTÍ PŘEDCHOZÍ ODPOVĚDI (teď pracuje)"):T("SHRNUTÍ POSLEDNÍ ODPOVĚDI"))+
                " · "+s.BriefTime.ToLocalTime().ToString("HH:mm")+" · "+from+" · "+T("patří k: {0}",(ProjectOf(s)!=null?ProjectOf(s).Name+" / ":"")+name);
            boardText.Text=text;boardText.ToolTip=text;
            boardWhere.Text="📁 "+SessionWhere(s)+(s.Context>=0?" · "+T("kontext {0} %",s.Context):"")+(StepPriceText(s).Length>0?" · "+StepPriceText(s):"")+(s.Chain.Length>0?" · "+T("řetěz · {0}. díl",s.ChainPart):"");
        }
        if(boardView.Visibility!=Visibility.Visible) { boardView.Visibility=Visibility.Visible;BoardMakeRoom(); }
    }
    void BoardHide() {
        boardShown=null;
        if(boardView==null) return;
        boardView.Visibility=Visibility.Collapsed;
        BoardMakeRoom();
    }
    void BoardMakeRoom() {
        if(deskSpot==null || boardView==null) return;
        double below=boardView.Visibility==Visibility.Visible && velinMiddle!=null && velinMiddle.Children.Contains(boardView)?boardView.ActualHeight+4:4;
        var m=deskSpot.Margin;
        if(Math.Abs(m.Bottom-below)>.5) deskSpot.Margin=new Thickness(m.Left,m.Top,m.Right,below);
    }

    // ---- Karty: tlačítka jen u session na stole a pod myší, karta na stole s rámečkem ----
    void CardsFollowDesk(bool on) {
        foreach(var pair in pultRows) {
            var row=pair.Value;
            bool here=on && pair.Key==deskKey;
            if(row.Compact && row.Buttons!=null) {
                var want=here && !row.Paper || row.Hover?Visibility.Visible:Visibility.Collapsed;
                if(row.Buttons.Visibility!=want) row.Buttons.Visibility=want;
            }
            if(row.View!=null) {
                var edge=row.Paper?new Thickness(6,0,0,0):here?new Thickness(3,1,1,1):new Thickness(3,0,0,0);
                if(row.Paper) QueueGlow(row.View,here);
                if(row.View.BorderThickness!=edge) row.View.BorderThickness=edge;
            }
        }
    }

    // ---- Dráhy ----
    void Traces(bool on) {
        if(!on || velinGrid==null) { if(traceLayer!=null && traceLayer.Children.Count>0) { traceLayer.Children.Clear();traceShown=null; } if(deskSpot!=null) deskSpot.BorderBrush=PultRim;return; }
        if(traceLayer==null) traceLayer=new Canvas { IsHitTestVisible=false,ClipToBounds=true };
        if(!velinGrid.Children.Contains(traceLayer)) {
            var old=traceLayer.Parent as Panel;
            if(old!=null) old.Children.Remove(traceLayer);
            Grid.SetColumnSpan(traceLayer,3);Panel.SetZIndex(traceLayer,50);velinGrid.Children.Add(traceLayer);
        }
        var paths=new List<Point[]>();
        Rect desk,board,scroll,card;
        bool hasDesk=Place(deskSpot,out desk),hasBoard=boardView!=null && boardView.Visibility==Visibility.Visible && Place(boardView,out board);
        // Svitek session vlevo → levá hrana stolu.
        var paper=reelStack==null?null:reelStack.Children.OfType<FrameworkElement>().FirstOrDefault(e => (e.Tag as string)==ScrollTag+deskKey);
        // Session s kartou mezi svitky (VelinQueue.cs) svitek nemá: dráha vede od její karty.
        PultRow own;
        if(deskKey!=null && HasQueueCard(deskKey) && pultRows.TryGetValue(deskKey,out own)) paper=own.View;
        if(hasDesk && paper!=null && Place(paper,out scroll) && scroll.Right<desk.Left-8) {
            double y=scroll.Top+Math.Min(14,scroll.Height/2),ty=Math.Max(desk.Top+18,Math.Min(desk.Bottom-18,y)),mx=Math.Round((scroll.Right+desk.Left)/2);
            paths.Add(Math.Abs(ty-y)<1?new[] { new Point(scroll.Right,y),new Point(desk.Left,y) }:
                new[] { new Point(scroll.Right,y),new Point(mx,y),new Point(mx,ty),new Point(desk.Left,ty) });
        }
        // Karta session v pultu → deska (obě vlevo, dráha vede okrajem sloupce).
        PultRow row;
        if(hasBoard && !QueueInScrolls && pultRows.TryGetValue(deskKey,out row) && row.View!=null && Place(row.View,out card)) {
            Place(boardView,out board);
            double y=card.Top+Math.Min(14,card.Height/2),by=board.Top+board.Height/2,gx=Math.Min(card.Left,board.Left)-6;
            paths.Add(new[] { new Point(card.Left,y),new Point(gx,y),new Point(gx,by),new Point(board.Left,by) });
        }
        string sign=string.Join(";",paths.Select(p => string.Join(" ",p.Select(q => ((int)q.X)+","+((int)q.Y)))));
        if(sign==traceShown) return;
        traceShown=sign;
        traceLayer.Children.Clear();
        foreach(var p in paths) DrawTrace(p);
        deskSpot.BorderBrush=paths.Count>0?Tone("spojnice"):PultRim;   // stůl i svitek ve stejné zlaté = patří k sobě
    }

    // Kde prvek leží v souřadnicích velínu; false = není vidět (schovaný, odrolovaný mimo svůj posuvník).
    bool Place(FrameworkElement e,out Rect r) {
        r=Rect.Empty;
        if(e==null || !e.IsVisible || e.ActualWidth<1 || velinGrid==null) return false;
        try {
            r=e.TransformToVisual(velinGrid).TransformBounds(new Rect(0,0,e.ActualWidth,e.ActualHeight));
            DependencyObject up=VisualTreeHelper.GetParent(e);
            while(up!=null && !(up is ScrollViewer)) up=VisualTreeHelper.GetParent(up);
            var viewer=up as ScrollViewer;
            if(viewer!=null) {
                var seen=viewer.TransformToVisual(velinGrid).TransformBounds(new Rect(0,0,viewer.ViewportWidth,viewer.ViewportHeight));
                double y=r.Top+Math.Min(14,r.Height/2);
                if(y<seen.Top || y>seen.Bottom) return false;
            }
            return true;
        } catch(InvalidOperationException) { return false; }   // prvek právě vypadl ze stromu (přestavení pultu)
    }

    // Jedna dráha: tmavý podklad + zlatý spoj, rohy zkosené o 45°, na koncích plošky s dírkou.
    void DrawTrace(Point[] p) { DrawTraceOn(traceLayer,p,Tone("spojnice"),Tone("spojnice-podklad")); }
    // Statická část, ať ji jde vykreslit i v kontrole bez Abyssy (tests/TraceCheck.cs).
    public static void DrawTraceOn(Canvas layer,Point[] p,Brush gold,Brush dark) {
        var geo=new StreamGeometry();
        using(var g=geo.Open()) {
            g.BeginFigure(p[0],false,false);
            for(int i=1;i<p.Length;i++) {
                if(i<p.Length-1) {
                    Vector a=p[i]-p[i-1],b=p[i+1]-p[i];
                    double cut=Math.Min(9,Math.Min(a.Length,b.Length)/2);
                    if(a.Length>0) a.Normalize();
                    if(b.Length>0) b.Normalize();
                    g.LineTo(p[i]-a*cut,true,true);g.LineTo(p[i]+b*cut,true,true);
                } else g.LineTo(p[i],true,true);
            }
        }
        geo.Freeze();
        layer.Children.Add(new Path { Data=geo,Stroke=dark,StrokeThickness=9,StrokeLineJoin=PenLineJoin.Round });
        layer.Children.Add(new Path { Data=geo,Stroke=gold,StrokeThickness=4,StrokeLineJoin=PenLineJoin.Round });
        foreach(var end in new[] { p[0],p[p.Length-1] }) {
            var pad=new Ellipse { Width=15,Height=15,Fill=gold };
            Canvas.SetLeft(pad,end.X-7.5);Canvas.SetTop(pad,end.Y-7.5);layer.Children.Add(pad);
            var hole=new Ellipse { Width=6,Height=6,Fill=dark };
            Canvas.SetLeft(hole,end.X-3);Canvas.SetTop(hole,end.Y-3);layer.Children.Add(hole);
        }
    }
}
