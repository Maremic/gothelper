using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Okno „Nastavení a nástroje“ (uživatel 28. 12. 2026: „nabídka má pořád moc nástrojů, nový člověk by se v tom ztratil“).
// V nabídce u klobouku zůstaly jen denní věci; všechno ostatní je tady: vlevo skupiny, vpravo jejich položky, nahoře hledání.
// Nic se tu nepíše podruhé: okno kreslí TYTÉŽ položky, které si jednotlivé soubory přidaly do nabídky (skupiny z MenuPlan, Menu.cs).
// Zaškrtnutí, zašedlost i popisek se čtou z položky a klik ji „zmáčkne“, takže nová položka nabídky se tu objeví sama.
// Změna platí hned, žádné Uložit. Hledá se bez ohledu na diakritiku a velikost písmen, i uvnitř podnabídek.
partial class Abyssa {
    Window hubWindow;
    StackPanel hubGroups,hubPage;
    TextBox hubSearch;
    ScrollViewer hubScroll;
    string hubGroup;   // vybraná skupina (český název z MenuPlan)
    readonly HashSet<Forms.ToolStripMenuItem> hubOpen=new HashSet<Forms.ToolStripMenuItem>();   // rozbalené podnabídky

    // find = rovnou vyhledat (nápověda tak vede přímo k věci), group = otevřít na skupině.
    void OpenHub(string find=null,string group=null) {
        if(group!=null) hubGroup=group;
        if(hubGroup==null || !toolGroups.Any(g => g.Name==hubGroup)) hubGroup=toolGroups.Select(g => g.Name).FirstOrDefault();
        if(hubWindow==null) BuildHub();
        hubSearch.Text=find??"";
        RefreshHubItems(true);DrawHub();
        ShowPaper(hubWindow);hubSearch.Focus();
    }
    // Otevře nastavení rovnou na jedné položce a rozbalí ji.
    void OpenHubAt(Forms.ToolStripMenuItem item) {
        OpenHub(item.Text);
        hubOpen.Add(item);MainMenu.PrepareSub(item);TranslateItems(new Forms.ToolStripItem[]{item});DrawHub();
    }
    // Okno v barvách pultu, společné pro nastavení a nápovědu (Help.cs).
    Window PaperWindow(string title,UIElement content) {
        var window=new Window { Title=title,Width=820,Height=640,MinWidth=560,MinHeight=360,
            MaxWidth=SystemParameters.WorkArea.Width,MaxHeight=SystemParameters.WorkArea.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=PultPaper,Content=content };
        // Pult mimo velín drží navrchu; okno by se otevřelo pod ním.
        if(PultOpen) window.Owner=pult;
        return window;
    }
    static void ShowPaper(Window window) {
        window.Show();
        if(window.WindowState==WindowState.Minimized) window.WindowState=WindowState.Normal;
        window.Activate();
    }

    void BuildHub() {
        hubSearch=new TextBox { FontSize=15,Padding=new Thickness(8,5,8,5),Background=PultCard,Foreground=Brushes.Ivory,CaretBrush=Brushes.Ivory,
            BorderBrush=PultRim,VerticalContentAlignment=VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(hubSearch,T("Hledat v nastavení a nástrojích"));
        var hint=new TextBlock { Text=T("Hledat, třeba „velín“ nebo „barva“"),Foreground=PultDim,FontSize=14,IsHitTestVisible=false,
            Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center };
        var searchBox=new Grid { Margin=new Thickness(16,14,16,10) };
        searchBox.Children.Add(hubSearch);searchBox.Children.Add(hint);
        hubGroups=new StackPanel { Width=190,Margin=new Thickness(12,0,0,12) };
        hubPage=new StackPanel { Margin=new Thickness(16,0,18,18) };
        hubScroll=new ScrollViewer { Content=hubPage,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        var whole=new DockPanel();
        DockPanel.SetDock(searchBox,Dock.Top);whole.Children.Add(searchBox);
        DockPanel.SetDock(hubGroups,Dock.Left);whole.Children.Add(hubGroups);
        whole.Children.Add(hubScroll);
        hubWindow=PaperWindow(T("Abyssa · Nastavení a nástroje"),whole);
        hubSearch.TextChanged+=delegate {
            hint.Visibility=hubSearch.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            DrawHub();hubScroll.ScrollToTop();
        };
        hubWindow.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.Key!=Key.Escape) return;
            e.Handled=true;
            if(hubSearch.Text.Length>0) hubSearch.Text="";else hubWindow.Close();
        };
        // Stav se mohl změnit jinde (velín z pultu, režim z jiného okna): po návratu do okna načíst znovu.
        hubWindow.Activated+=delegate { if(hubWindow!=null && hubWindow.IsLoaded) { RefreshHubItems(false);DrawHub(); } };
        hubWindow.Closed+=delegate { hubWindow=null;hubOpen.Clear(); };
    }

    // Položky se před otevřením nabídky doplňují (zaškrtnutí, seznamy). Tady nabídku nikdo neotevírá, proto se totéž spustí ručně.
    // deep = i všechny podnabídky (při otevření okna, aby v nich šlo hledat).
    void RefreshHubItems(bool deep) {
        ((MainMenu)mainMenu).Prepare();
        foreach(var item in toolGroups.SelectMany(g => g.Items).OfType<Forms.ToolStripMenuItem>())
            if(item.HasDropDownItems && (deep || hubOpen.Contains(item))) MainMenu.PrepareSub(item);
        foreach(var g in toolGroups) TranslateItems(g.Items);
    }

    void DrawHub() {
        if(hubWindow==null) return;
        string find=Fold(hubSearch.Text.Trim());
        hubGroups.Children.Clear();hubPage.Children.Clear();
        foreach(var g in toolGroups) {
            string name=g.Name;bool here=find.Length==0 && name==hubGroup;
            var pick=HubButton(T(name),here);
            pick.FontSize=15;pick.Margin=new Thickness(0,0,0,3);
            if(here) pick.Background=Tone("pult-tlacitko-silne");
            pick.Click+=delegate { hubGroup=name;if(hubSearch.Text.Length>0) hubSearch.Text="";else { DrawHub();hubScroll.ScrollToTop(); } };
            hubGroups.Children.Add(pick);
        }
        foreach(var g in toolGroups) {
            if(find.Length==0 && g.Name!=hubGroup) continue;
            var rows=new List<UIElement>();
            foreach(var item in g.Items) HubRow(rows,item,find,Fold(T(g.Name)).Contains(find),0);
            if(rows.Count==0) continue;
            hubPage.Children.Add(new TextBlock { Text=T(g.Name),FontSize=19,Foreground=Tone("pult-titulek"),Margin=new Thickness(0,2,0,8),
                FontFamily=new FontFamily("Palatino Linotype, Constantia, Georgia") });
            foreach(var row in rows) hubPage.Children.Add(row);
        }
        if(hubPage.Children.Count==0) hubPage.Children.Add(new TextBlock { Text=T("Nic takového tu není. Zkus jiné slovo."),Foreground=PultDim,FontSize=14 });
    }

    Button HubButton(string text,bool strong) {
        return new Button { Template=HubFace(),Content=new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal },
            HorizontalAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,6,10,6),Cursor=Cursors.Hand,
            Foreground=Brushes.Ivory,Background=Brushes.Transparent,BorderThickness=new Thickness(0),FontSize=14 };
    }
    // Tlačítko v barvách pultu, které je pod myší a při výběru klávesnicí vidět (běžné by Windows zesvětlily).
    static ControlTemplate HubFace() {
        var text=new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetValue(FrameworkElement.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var shine=new FrameworkElementFactory(typeof(Border),"lesk");
        shine.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));
        var both=new FrameworkElementFactory(typeof(Grid));both.AppendChild(shine);both.AppendChild(text);
        var face=new FrameworkElementFactory(typeof(Border));face.AppendChild(both);
        face.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));
        face.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var t=new ControlTemplate(typeof(Button)) { VisualTree=face };
        foreach(var when in new[]{UIElement.IsMouseOverProperty,UIElement.IsKeyboardFocusedProperty}) {
            var on=new Trigger { Property=when,Value=true };
            on.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(0x26,255,255,255)),"lesk"));
            t.Triggers.Add(on);
        }
        return t;
    }

    static bool HubMatch(Forms.ToolStripItem item,string find) {
        return Fold(item.Text).Contains(find) || Fold(item.ToolTipText).Contains(find);
    }
    // Řádek jedné položky. Při hledání zůstane jen to, co se shoduje (whole = shodla se nadřazená, ukázat všechno pod ní).
    void HubRow(List<UIElement> rows,Forms.ToolStripItem item,string find,bool whole,int depth) {
        if(item is Forms.ToolStripSeparator) {
            if(find.Length==0 && rows.Count>0) rows.Add(new Border { Height=1,Background=PultRim,Opacity=.45,Margin=new Thickness(10+depth*22,6,10,6) });
            return;
        }
        var menu=item as Forms.ToolStripMenuItem;
        if(menu==null || !menu.Available || string.IsNullOrEmpty(menu.Text)) return;
        bool sub=menu.HasDropDownItems,match=whole || HubMatch(menu,find);
        var inside=new List<UIElement>();
        bool open=sub && (hubOpen.Contains(menu) || find.Length>0);
        if(open) foreach(Forms.ToolStripItem child in menu.DropDownItems.Cast<Forms.ToolStripItem>().ToList()) HubRow(inside,child,find,match,depth+1);
        if(!match && inside.Count==0) return;
        // Podnabídka nalezená podle svého jména se při hledání neroztahuje, dokud ji nerozklikneš.
        if(find.Length>0 && match && !hubOpen.Contains(menu)) { open=false;inside.Clear(); }

        string text=menu.Text.Replace("&&","&");
        string mark=sub?(open?"▾":"▸"):menu.CheckOnClick?(menu.Checked?"☑":"☐"):menu.Checked?"✓":"";
        var line=new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(24) });line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(new TextBlock { Text=mark,FontSize=15,Foreground=Tone("pult-titulek") });
        var words=new StackPanel();Grid.SetColumn(words,1);line.Children.Add(words);
        var name=new StackPanel { Orientation=Orientation.Horizontal };
        var swatch=menu.Image as System.Drawing.Bitmap;   // vzorek barvy (SkinTint.cs Swatch)
        if(swatch!=null) {
            var c=swatch.GetPixel(swatch.Width/2,swatch.Height/2);
            name.Children.Add(new Border { Width=14,Height=14,CornerRadius=new CornerRadius(3),Margin=new Thickness(0,0,8,0),Background=new SolidColorBrush(Color.FromRgb(c.R,c.G,c.B)) });
        }
        if(swatch!=null) name.Children.Add(new TextBlock { Text=text });
        words.Children.Add(swatch!=null?(UIElement)name:new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap });
        // Popisek nabídky je tu vidět rovnou, nový člověk nemusí hádat ani čekat na bublinu.
        if(!string.IsNullOrEmpty(menu.ToolTipText)) words.Children.Add(new TextBlock { Text=menu.ToolTipText,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=PultDim });
        var row=HubButton("",false);
        row.Content=line;row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Margin=new Thickness(depth*22,0,0,1);
        row.IsEnabled=menu.Enabled;row.Opacity=menu.Enabled?1:.5;
        System.Windows.Automation.AutomationProperties.SetName(row,text);
        row.Click+=delegate {
            if(sub) {
                if(!hubOpen.Remove(menu)) { hubOpen.Add(menu);MainMenu.PrepareSub(menu);TranslateItems(new Forms.ToolStripItem[]{menu}); }
                DrawHub();return;
            }
            menu.PerformClick();
            // Klik mohl okno zavřít (jazyk a postava Abyssu restartují) nebo změnit i jiné položky.
            if(hubWindow!=null) { RefreshHubItems(false);DrawHub(); }
        };
        rows.Add(row);rows.AddRange(inside);
    }
}
