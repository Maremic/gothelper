using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Diagnostics;

partial class Abyssa {
    delegate bool EnumCallback(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback cb,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int count);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
    readonly uint ownPid=(uint)Process.GetCurrentProcess().Id;
    readonly Dictionary<IntPtr,uint> work=new Dictionary<IntPtr,uint>();
    Window pickWindow;
    // Výběr pracovních oken je otevřený a kletba zapnutá: Abyssa zatím nehlídá, ať neproklíná okna, která zrovna vybíráš.
    bool editing { get { return pickWindow!=null && focusMode; } }
    int limit=120;   // načte a uloží Focus.cs (soustredeni.txt)
    double away, homeTime, previous;
    IntPtr lastWork;
    static uint Owner(IntPtr h) { uint p; GetWindowThreadProcessId(h,out p); return p; }
    void Pick() {
        // Obyčejné okno, ne modální: ShowDialog do zavření zablokoval všechna okna Abyssy, a když zapadl za pult, vypadala zamrzlá.
        if(pickWindow!=null) { pickWindow.WindowState=WindowState.Normal;pickWindow.Activate();return; }
        {
            var dialog=pickWindow=new Window { Title="Abyssa · Pracovní okna", Width=560, Height=500, MinWidth=360, MinHeight=300, WindowStartupLocation=WindowStartupLocation.CenterScreen };
            dialog.Closed+=delegate { pickWindow=null;previous=Now; };
            var panel=new DockPanel { Margin=new Thickness(16) };
            dialog.Content=panel;
            var find=new TextBox { Margin=new Thickness(0,4,0,8) };
            var heading=new TextBlock { Text=T("Vyber pracovní okna. Hledat podle názvu:") };
            DockPanel.SetDock(heading,Dock.Top); panel.Children.Add(heading);
            DockPanel.SetDock(find,Dock.Top); panel.Children.Add(find);
            var footer=new StackPanel { Margin=new Thickness(0,8,0,0) };
            DockPanel.SetDock(footer,Dock.Bottom); panel.Children.Add(footer);
            var focusBox=new CheckBox { Content="Režim soustředění (kletba) – mimo pracovní okna tě "+Jmeno(1)+" po chvíli vyžene",IsChecked=focusMode,Margin=new Thickness(0,0,0,6) };
            footer.Children.Add(focusBox);
            footer.Children.Add(new TextBlock { Text=T("Za jak dlouho mimo práci se objeví první chapadlo?") });
            int[] limits={10,60,120,300,900};
            var duration=new ComboBox { ItemsSource=new string[] {"10 sekund (zkouška)","1 minuta","2 minuty","5 minut","15 minut"}, SelectedIndex=Array.IndexOf(limits,limit) };
            footer.Children.Add(duration);
            footer.Children.Add(new TextBlock { Text=T("Po úplném obrostění rámu (45 s)") });
            var endingBox=new ComboBox { ItemsSource=new string[] {"Běžně zavřít okno","Minimalizovat okno","Vynutit zavření • neuložená práce může zmizet"}, SelectedIndex=(int)ending };
            footer.Children.Add(endingBox);
            footer.Children.Add(new TextBlock { Text=T("Kletba vychladne po 30 sekundách na pracovních oknech.") });
            var row=new WrapPanel { Margin=new Thickness(0,8,0,0) }; footer.Children.Add(row);
            var reload=new Button { Content="Obnovit seznam",Padding=new Thickness(8,4,8,4) };
            var save=new Button { Content="Použít výběr",Padding=new Thickness(8,4,8,4) };
            var cancel=new Button { Content="Zrušit",IsCancel=true,Padding=new Thickness(8,4,8,4) };
            var appearance=new Button { Content="Vzhled, mlha a zjevení…",Padding=new Thickness(8,4,8,4) };
            appearance.Click+=delegate { dialog.Close();dashboard.WindowState=WindowState.Normal;dashboard.Show();dashboard.Activate(); };
            footer.Children.Add(appearance);
            row.Children.Add(reload);row.Children.Add(save);row.Children.Add(cancel);
            var list=new StackPanel();
            panel.Children.Add(new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            var draft=new Dictionary<IntPtr,uint>(work);
            Action fill=delegate {
                list.Children.Clear();
                EnumWindows(delegate(IntPtr h,IntPtr unused) {
                    uint pid=Owner(h);
                    if(pid==ownPid || !IsWindowVisible(h)) return true;
                    var title=new StringBuilder(512); GetWindowText(h,title,title.Capacity);
                    string label=title.ToString();
                    if(label.Length==0 || label=="Program Manager" || label.IndexOf(find.Text,StringComparison.CurrentCultureIgnoreCase)<0) return true;
                    uint savedPid;
                    var item=new CheckBox { Content=label,ToolTip=label,Margin=new Thickness(2,4,2,4),IsChecked=draft.TryGetValue(h,out savedPid) && savedPid==pid };
                    item.Checked+=delegate { draft[h]=pid; }; item.Unchecked+=delegate { draft.Remove(h); }; list.Children.Add(item);
                    return true;
                },IntPtr.Zero);
            };
            find.TextChanged+=delegate { fill(); }; reload.Click+=delegate { fill(); };
            save.Click+=delegate {
                work.Clear();
                foreach(var entry in draft) if(Owner(entry.Key)==entry.Value) work.Add(entry.Key,entry.Value);
                if(duration.SelectedIndex>=0) limit=limits[duration.SelectedIndex];
                ending=(Ending)endingBox.SelectedIndex;
                bool focus=focusBox.IsChecked==true;
                if(focus!=focusMode) SetFocusMode(focus); else SaveFocus();
                if(!work.ContainsKey(lastWork)) lastWork=IntPtr.Zero;
                SaveWork();
                dialog.Close();
            };
            cancel.Click+=delegate { dialog.Close(); };   // i Esc (IsCancel)
            fill(); dialog.Show();dialog.Activate();
        }
    }
}
