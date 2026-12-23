using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// Výrazné potvrzení odeslání z pultu (uživatel 7. 12. 2026: „i když dám Enter, úkol v pultu jen problikne a občas nemám
// moc pocit, že se to stalo“). Řádek pultu po doručení zmizí (session začne pracovat) a malá hláška dole se přehlédne.
// Proto samostatné okénko nad horním okrajem pultu, které řádek přežije: „Odesílám…“ → zelené „✓ Doručeno do X“ se začátkem
// textu (zmizí za 4 s) nebo oranžové „nepřevzala – mrkni do okna“ (drží 10 s). Neruší psaní: nebere fokus (WS_EX_NOACTIVATE),
// klik ho zavře. Stav doručení rozhoduje ConfirmDelivery v Pult.cs (podle času zadání z hooku UserPromptSubmit).
partial class Abyssa {
    Window sentToast;
    TextBlock sentToastTitle,sentToastText;
    Border sentToastFrame;
    DispatcherTimer sentToastTimer;

    // kind: "sending" / "ok" / "fail"
    // open = co udělá klik na okénko (výsledek kontroly, PultSkeptik.cs); takové okénko drží 20 s, ať se klik stihne.
    Action sentToastOpen;
    void SentToast(string kind,string title,string text,Action open=null) {
        if(sentToast==null) {
            sentToastTitle=new TextBlock { FontSize=17,FontWeight=FontWeights.Bold,Foreground=Brushes.Ivory,TextWrapping=TextWrapping.Wrap };
            sentToastText=new TextBlock { FontSize=13,Foreground=PultDim,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0),
                TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=40 };
            var stack=new StackPanel();stack.Children.Add(sentToastTitle);stack.Children.Add(sentToastText);
            sentToastFrame=new Border { Child=stack,Background=PultPaper,BorderThickness=new Thickness(2,2,2,2),CornerRadius=new CornerRadius(8),
                Padding=new Thickness(14,10,14,10) };
            sentToast=new Window { WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,
                ShowInTaskbar=false,Topmost=true,ShowActivated=false,Width=420,SizeToContent=SizeToContent.Height,Content=sentToastFrame,
                Cursor=System.Windows.Input.Cursors.Hand };
            sentToast.MouseLeftButtonUp+=delegate { var act=sentToastOpen;sentToastOpen=null;sentToast.Hide();if(act!=null) act(); };
            var handle=new WindowInteropHelper(sentToast).EnsureHandle();
            WriteStyle(handle,-20,ReadStyle(handle,-20)|0x08000000|0x80);   // GWL_EXSTYLE: WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            sentToastTimer=new DispatcherTimer();
            sentToastTimer.Tick+=delegate { sentToastTimer.Stop();sentToast.Hide(); };
        }
        sentToastOpen=open;
        sentToastTitle.Text=title;
        sentToastText.Text=text;sentToastText.Visibility=text.Length>0?Visibility.Visible:Visibility.Collapsed;
        sentToastFrame.BorderBrush=kind=="ok"?Tone("stav-hotovo"):kind=="fail"?Tone("riziko-nebezpeci"):PultRim;
        sentToastTitle.Foreground=kind=="ok"?Tone("stav-hotovo"):kind=="fail"?Tone("riziko-nebezpeci"):Brushes.Ivory;
        // Nad pultem (uprostřed jeho horního okraje), když je vidět; jinak nahoře uprostřed obrazovky.
        if(PultOpen) {
            sentToast.Width=Math.Max(320,Math.Min(480,pult.ActualWidth-40));
            sentToast.Left=pult.Left+(pult.ActualWidth-sentToast.Width)/2;sentToast.Top=pult.Top+48;
        } else {
            var area=SystemParameters.WorkArea;
            sentToast.Width=420;sentToast.Left=area.Left+(area.Width-sentToast.Width)/2;sentToast.Top=area.Top+24;
        }
        if(!sentToast.IsVisible) sentToast.Show();
        sentToastTimer.Stop();
        sentToastTimer.Interval=TimeSpan.FromSeconds(open!=null?20:kind=="ok"?4:kind=="fail"?10:8);
        sentToastTimer.Start();
    }

    static string SentPreview(string text) {
        string one=string.Join(" ",(text??"").Split(new[]{' ','\n','\r','\t'},StringSplitOptions.RemoveEmptyEntries));
        return one.Length>90?one.Substring(0,90)+"…":one;
    }
}
