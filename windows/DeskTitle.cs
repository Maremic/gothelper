using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

// Lišta s názvem nad terminálem v pultu (uživatel 30. 12. 2026: „na svitcích nevidím celý název, pomohla by mi lišta nad terminálem“).
// Co to dělá pro uživatele: svitek je úzký a dlouhý název ořízne. Nad terminálem na stole velínu je proto pořád vidět celý
// název session, i když je člověk uvnitř a píše v ní: dlouhý se zalomí na další řádek, nikdy se neořízne. Vedle něj stav a složka.
// Proč ne plaketa (VelinPlaque.cs): ta je okénko položené nad CIZÍM oknem terminálu a dlouhý název ořezává. Vestavěný terminál
// je součást pultu, takže stačí obyčejný řádek nad ním; okna na stole mají dál plaketu.
// Vypnutí: velin.txt „nazev-nad-terminalem = ne“ (čte se při zapnutí velínu / otevření pultu).
partial class Abyssa {
    internal sealed class DeskTitleBar {
        internal readonly Border Root;
        readonly TextBlock name,side;
        readonly Ellipse dot;
        string shown;

        internal DeskTitleBar() {
            dot=new Ellipse { Width=10,Height=10,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center };
            name=new TextBlock { FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center };
            // Zkrátit se smí jen složka (celá je v bublině), ať na název zbude místo.
            side=new TextBlock { FontSize=12,Margin=new Thickness(14,0,0,0),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center };
            var row=new DockPanel { LastChildFill=true };
            DockPanel.SetDock(dot,Dock.Left);DockPanel.SetDock(side,Dock.Right);
            row.Children.Add(dot);row.Children.Add(side);row.Children.Add(name);
            Root=new Border { Child=row,Padding=new Thickness(10,4,10,5),Margin=new Thickness(8,8,8,0),BorderThickness=new Thickness(1,1,1,0),
                CornerRadius=new CornerRadius(4,4,0,0),VerticalAlignment=VerticalAlignment.Top,Visibility=Visibility.Collapsed };
            Root.SizeChanged+=delegate { side.MaxWidth=System.Math.Max(120,Root.ActualWidth*.4); };
        }

        // Volá se v každém snímku pultu, překresluje se jen při změně.
        internal void Fill(string title,string state,string where,SolidColorBrush stateTone,Brush ground,Brush rim,Brush ink,Brush dim) {
            Root.Visibility=Visibility.Visible;
            string sign=title+"|"+state+"|"+where+"|"+stateTone.Color+"|"+ground+"|"+ink;
            if(sign==shown) return;
            shown=sign;
            Root.Background=ground;Root.BorderBrush=rim;
            name.Text=title;name.Foreground=ink;
            dot.Fill=stateTone;
            side.Foreground=dim;side.Inlines.Clear();
            side.Inlines.Add(new Run(state) { Foreground=stateTone,FontWeight=FontWeights.Bold });
            if(!string.IsNullOrEmpty(where)) side.Inlines.Add(new Run("  ·  📁 "+where));
            Root.ToolTip=title+"\n"+state+(string.IsNullOrEmpty(where)?"":"\n📁 "+where);
        }
        // Kolik místa si lišta bere nad terminálem (s vlastním horním okrajem); schovaná nic.
        internal double Room { get { return Root.Visibility==Visibility.Visible?Root.ActualHeight+Root.Margin.Top:0; } }
    }

    DeskTitleBar deskTitle;
    bool deskTitleOn=true;   // velin.txt „nazev-nad-terminalem“, čte ApplyVelin

    // Z DeskEmbedded: session s leží na stole ve vestavěném terminálu.
    void DeskTitleShow(SessionInfo s) {
        if(!deskTitleOn) { DeskTitleHide();DeskTop(8);return; }
        if(deskTitle==null) {
            deskTitle=new DeskTitleBar();
            Grid.SetRow(deskTitle.Root,0);velinMiddle.Children.Add(deskTitle.Root);
            // Název přes dva řádky = terminál začíná o řádek níž.
            deskTitle.Root.SizeChanged+=delegate { if(deskShowsTerm) DeskTop(deskTitle.Room); };
        }
        deskTitle.Fill(SessionName(s),SessionStateText(s),SessionWhere(s),StateTone(s),Tone("deska"),PultRim,Tone("pult-titulek"),PultDim);
        DeskTop(deskTitle.Room>0?deskTitle.Room:8);
    }
    void DeskTitleHide() { if(deskTitle!=null) deskTitle.Root.Visibility=Visibility.Collapsed; }
    // Klik na lištu nesmí terminál ze stolu poslat pryč (jinak platí „klik jinam do pultu = stůl se uvolní“, DeskClickInPult).
    bool OnDeskTitle(DependencyObject at) { return deskTitle!=null && at is Visual && (at==deskTitle.Root || deskTitle.Root.IsAncestorOf(at)); }
}
