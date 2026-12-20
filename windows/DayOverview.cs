using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// Přehled dne (rozhodnutí 7. 12. 2026, návrh 3): co která session dnes udělala – commity, pushe, nové a sloučené PR, zápisy
// kontextu. Píše to konektor (connect.py note_milestone) do %LOCALAPPDATA%\Gothelper\prehled\<datum>.tsv, řádek po kroku:
// čas, session, druh, podrobnost. Tady se to jen čte a seskupí podle session; ◀ ▶ přepíná dny, Kopírovat dá text do schránky
// (třeba do ZACNI-TU nebo úkolníčku). Nic se nikam neposílá.
// Pod tím sekce Telemetrie (K3, 14. 12. 2026): hotový text z connect.py analytika (<datum>-otel.txt) – cena session, čekání
// na povolení, chyby nástrojů, režie hooků. Okno nic nepočítá, jen ho připojí; „Načíst z historie“ ho přepočítá.
partial class Abyssa {
    static readonly string dayDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","prehled");
    Window dayWindow;
    static readonly string handoffPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Gothelper","predavka.txt");

    // Osobní postup z predavka.txt (stejný soubor čte konektor, connect.py handoff_file): „kde = paměť, předávka“ = kam se
    // zapisuje kontext, „úkoly do = úkolníčku“ = kam patří úkoly. Bez řádku platí obecné výchozí hodnoty kostry.
    static string HandoffSetting(string key,string fallback) {
        string found=fallback;
        try {
            if(!File.Exists(handoffPath)) return fallback;
            foreach(string raw in File.ReadAllLines(handoffPath,Encoding.UTF8)) {
                string line=raw.Split('#')[0];
                int eq=line.IndexOf('=');
                if(eq<0) continue;
                string name=line.Substring(0,eq).Trim().ToLowerInvariant(),value=line.Substring(eq+1).Trim();
                if((name==key || (key=="ukoly do" && name=="úkoly do")) && value.Length>0) found=value;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return found;
    }
    static string ContextPlaces() { return HandoffSetting("kde","paměť, předávka"); }

    void CreateDayMenu(Forms.ContextMenuStrip menu) {
        menu.Items.Add("Přehled dne – co session udělaly…",null,delegate { ShowDay(DateTime.Today); });
    }

    // Text přehledu pro jeden den (stejný pro okno i Kopírovat); null = ten den nic.
    string DayText(DateTime day) {
        string steps=DayStepsText(day),otel=null;
        try {
            string path=Path.Combine(dayDir,day.ToString("yyyy-MM-dd")+"-otel.txt");
            if(File.Exists(path)) otel=File.ReadAllText(path,Encoding.UTF8).TrimEnd();
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(string.IsNullOrEmpty(otel)) return steps;
        return (steps!=null?steps+"\n\n":"")+"── Telemetrie (cena, čekání, chyby) ──\n"+otel;
    }

    string DayStepsText(DateTime day) {
        string path=Path.Combine(dayDir,day.ToString("yyyy-MM-dd")+".tsv");
        string[] lines;
        try { if(!File.Exists(path)) return null;lines=File.ReadAllLines(path,Encoding.UTF8); }
        catch(IOException) { return null; } catch(UnauthorizedAccessException) { return null; }
        var rows=lines.Select(l => l.Split('\t')).Where(p => p.Length>=4).ToList();
        if(rows.Count==0) return null;
        var text=new StringBuilder();
        foreach(var session in rows.GroupBy(p => p[1].Length>0?p[1]:"session")) {
            var kinds=session.Where(p => p[2]!="kontext").GroupBy(p => p[2]).Select(g => g.Count()+"× "+g.Key);
            int saved=session.Count(p => p[2]=="kontext");
            text.AppendLine(session.Key+" — "+string.Join(", ",kinds)+(saved>0?", kontext zapsán "+saved+"×":", kontext nezapsán"));
            foreach(var p in session.Where(p => p[2]!="kontext")) text.AppendLine("   "+p[0]+"  "+p[2]+": "+p[3]);
            text.AppendLine();
        }
        return text.ToString().TrimEnd();
    }

    void ShowDay(DateTime day) {
        if(dayWindow!=null) dayWindow.Close();
        var dialog=new Window { Title="Abyssa · Přehled dne",Width=760,Height=600,MinWidth=420,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        dayWindow=dialog;
        dialog.Closed+=delegate { if(dayWindow==dialog) dayWindow=null; };
        var panel=new DockPanel { Margin=new Thickness(14) };
        dialog.Content=panel;
        var top=new WrapPanel { Margin=new Thickness(0,0,0,8) };
        DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        string text=DayText(day);
        Func<string,Action,Button> button=(label,act) => {
            var b=new Button { Content=label,Padding=new Thickness(9,2,9,2),Margin=new Thickness(0,0,6,0) };
            b.Click+=delegate { act(); };top.Children.Add(b);return b;
        };
        button("◀",delegate { ShowDay(day.AddDays(-1)); });
        top.Children.Add(new TextBlock { Text=day.ToString("dddd d. M. yyyy"),FontSize=16,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,10,0) });
        var next=button("▶",delegate { ShowDay(day.AddDays(1)); });next.IsEnabled=day<DateTime.Today;
        var copy=button("Kopírovat",null);
        copy.Click+=delegate {
            try { Clipboard.SetText(day.ToString("d. M. yyyy")+"\n"+text);copy.Content="Zkopírováno"; } catch(System.Runtime.InteropServices.ExternalException) { copy.Content="Nešlo"; }
        };
        copy.IsEnabled=text!=null;
        // Z historie: konektor poskládá den z přepisů session (i z doby před novým konektorem), pak se okno načte znovu.
        Button load=null;
        load=button("Načíst z historie",delegate {
            load.IsEnabled=false;load.Content="Načítám…";
            RunConnector("day-backfill "+day.ToString("yyyy-MM-dd"),delegate(List<string> lines,string error) {
                if(dayWindow!=dialog) return;
                if(error!=null) { load.Content="Nešlo";load.ToolTip=error;return; }
                // Telemetrie navíc; chybí-li sběrač (u kolegy bez OTel), přehled se ukáže i bez ní.
                RunConnector("analytika "+day.ToString("yyyy-MM-dd"),delegate(List<string> more,string otelError) {
                    if(dayWindow==dialog) ShowDay(day);
                });
            });
        });
        load.ToolTip="Projde uložené přepisy session a ten den z nich poskládá znovu (commity, pushe, PR, zápisy kontextu) a přepočítá telemetrii";
        button("Složka…",delegate { try { Directory.CreateDirectory(dayDir);Process.Start("explorer.exe","\""+dayDir+"\""); } catch(System.ComponentModel.Win32Exception) {} catch(IOException) {} });
        panel.Children.Add(new TextBox { Text=text??"Pro tenhle den zatím nic. „Načíst z historie“ ho poskládá z uložených přepisů session.",
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),FontSize=12.5,BorderThickness=new Thickness(0),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=new SolidColorBrush(Color.FromRgb(0xF7,0xF5,0xFA)),Padding=new Thickness(8) });
        dialog.Show();
    }
}
