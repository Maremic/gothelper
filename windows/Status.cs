using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Abyssa {
    readonly TextBlock statusText=new TextBlock { FontSize=17, TextWrapping=TextWrapping.Wrap };
    readonly TextBlock windowCount=new TextBlock { Margin=new Thickness(0,6,0,16) };
    Window dashboard;
    string activity="Čekám na výběr pracovních oken.";
    int nextStatusTick;

    static BitmapSource Violet(BitmapSource original) {
        // Cizí postava (skin bez „prebarvovat = ano“) má svoje barvy – zelenou rampu Abyssy nemá.
        if(SkinForeign) return original;
        // Zvolená barva (SkinTint.cs): Abyssina zelená (odstín 120–220°, nesytá) dostane zvolený odstín, sytější, ať je barva
        // vidět; kůže, černá a jantarové oko zůstanou. Bez volby ručně vyladěná černofialová níž.
        if(SkinTint!=null) {
            double th,ts,tl;ToHsl(SkinTint.Value,out th,out ts,out tl);
            return RecolorHue(original,165,55,.06,th,ts<.15?ts/.15:1.8);
        }
        var src=new FormatConvertedBitmap(original,PixelFormats.Bgra32,null,0);
        int stride=src.PixelWidth*4;
        var px=new byte[stride*src.PixelHeight];
        src.CopyPixels(px,stride,0);
        for(int i=0;i<px.Length;i+=4) {
            int b=px[i],g=px[i+1],r=px[i+2];
            // Shift the cool green ramp. Keep neutral black, skin, silver and the amber eye.
            if(g-r<3 || b>g+6 || px[i+3]==0) continue;
            int accent=Math.Max(g-r,g-b);
            int light=(30*r+59*g+11*b)/100;
            px[i]=(byte)Math.Min(255,light+accent*5/4);
            px[i+1]=(byte)Math.Max(0,light-accent/2);
            px[i+2]=(byte)Math.Min(255,light+accent/2);
        }
        var result=BitmapSource.Create(src.PixelWidth,src.PixelHeight,src.DpiX,src.DpiY,PixelFormats.Bgra32,null,px,stride);
        result.Freeze();
        return result;
    }
    void CreateDashboard(string folder) {
        // Ikona: Abyssina tvář jen v oficiálním sestavení (prémiová grafika), jinak neutrální lucerna (gothelper.ico).
        string iconFile=System.IO.Path.Combine(folder,"abyssa.ico");
        if(!System.IO.File.Exists(iconFile)) iconFile=System.IO.Path.Combine(folder,"gothelper.ico");
        var icon=new Uri(iconFile);
        dashboard=new Window {
            Title="Gothelper · Abyssa", Icon=BitmapFrame.Create(icon),
            Width=360, SizeToContent=SizeToContent.Height, ResizeMode=ResizeMode.CanMinimize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen, ShowInTaskbar=true,
            ShowActivated=false, WindowState=WindowState.Minimized,
            Background=new SolidColorBrush(Color.FromRgb(22,33,30)),
            Foreground=new SolidColorBrush(Color.FromRgb(222,235,225))
        };
        var panel=new StackPanel { Margin=new Thickness(18) };
        panel.Children.Add(statusText); panel.Children.Add(windowCount);
        var settings=new Button { Content="Pracovní okna a nastavení…",Padding=new Thickness(8,5,8,5) };
        settings.Click+=delegate { Pick(); };
        panel.Children.Add(settings);
        var player=new Button { Content="YouTube nad prací…",Padding=new Thickness(8,5,8,5) };
        player.Click+=delegate { OpenMedia(); };panel.Children.Add(player);
        // Barva: stejné volby jako menu Barva postavy (SkinTint.cs) – Černozelená, Černofialová, předvolby, Vlastní….
        var tintChoices=TintChoices();
        var palette=new ComboBox { Margin=new Thickness(0,3,0,4), ItemsSource=tintChoices.Select(c => c.Key).Concat(new[]{"Vlastní…"}).ToArray(),IsEnabled=!TechMode };
        panel.Children.Add(new TextBlock { Text=SkinForeign?"Barva postavy (i kletba a mlha)":"Barva Abyssy (i kletba a mlha)",Margin=new Thickness(0,8,0,0) });
        panel.Children.Add(palette);
        string bodyFile=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(memory),"body-opacity.txt");
        int bodyPercent=100, savedBody;
        try {
            if(System.IO.File.Exists(bodyFile) && int.TryParse(System.IO.File.ReadAllText(bodyFile),out savedBody))
                bodyPercent=Math.Max(20,Math.Min(100,savedBody));
        } catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
        var bodyLabel=new TextBlock();
        var bodySlider=new Slider { Minimum=20,Maximum=100,Value=bodyPercent };
        Action applyBody=delegate {
            bodyPercent=(int)Math.Round(bodySlider.Value);
            witch.Opacity=shadow.Opacity=bodyPercent/100.0;
            bodyLabel.Text=T("Krytí postavy: ")+bodyPercent+" %";
        };
        applyBody();bodySlider.ValueChanged+=delegate { applyBody(); };
        Application.Current.Exit+=delegate {
            try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(bodyFile));System.IO.File.WriteAllText(bodyFile,bodyPercent.ToString()); }
            catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
        };
        panel.Children.Add(bodyLabel);panel.Children.Add(bodySlider);
        Image[] sprites={upper,tip,leap,portrait,feeler,vape,held,restPoses[0],restPoses[1],restPoses[2],dancers[0],dancers[1],laptop};
        var green=new ImageSource[sprites.Length];
        var purple=new ImageSource[sprites.Length];
        for(int i=0;i<sprites.Length;i++) green[i]=sprites[i].Source;
        string preference=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(memory),"palette.txt");
        bool violet=false;
        try { violet=System.IO.File.Exists(preference) && System.IO.File.ReadAllText(preference)=="violet"; }
        catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
        if(!SkinForeign && SkinTint!=null) violet=true;   // zvolená barva jde stejnou cestou jako fialová (Violet())
        Action<bool> applyPalette=delegate(bool useViolet) {
            for(int i=0;i<sprites.Length;i++) {
                if(useViolet && purple[i]==null)
                    purple[i]=(i==1 && green[1]==green[0]) ? purple[0] : Violet((BitmapSource)green[i]);
                sprites[i].Source=useViolet?purple[i]:green[i];
            }
            violetVisit=useViolet;
            eye.Iris=Tone("oko");
            var smoke=(Grid)shadow.Content;
            ((Border)smoke.Children[0]).Background=Tone("stin-kour");
            ((Border)smoke.Children[1]).Background=Tone("stin-zare");
        };
        string current=TintCurrent();
        int chosen=tintChoices.FindIndex(c => c.Value.Equals(current,StringComparison.OrdinalIgnoreCase));
        palette.SelectedIndex=chosen>=0?chosen:tintChoices.Count;   // vlastní barva mimo předvolby = „Vlastní…“
        applyPalette(violet);
        palette.SelectionChanged+=delegate {
            if(palette.SelectedIndex<0) return;
            string value=palette.SelectedIndex<tintChoices.Count?tintChoices[palette.SelectedIndex].Value:null;
            bool tinted=current.StartsWith("#");
            // Abyssa mezi zelenou a fialovou bez zvolené barvy: hned, bez restartu (jako dřív).
            if(!SkinForeign && !tinted && (value=="" || value=="violet")) {
                bool useViolet=value=="violet";current=value;
                applyPalette(useViolet);
                try {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(preference));
                    System.IO.File.WriteAllText(preference,useViolet?"violet":"green");
                } catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
                return;
            }
            if(value==null) PickCustomTint();       // restartuje, když se vybere barva
            else ApplyTintChoice(value);             // uloží a restartuje (barvy se zapékají do obrázků)
        };
        var mist=SavedSwitch("Kouřové efekty","smoke-enabled.txt",true,delegate(bool value) {fogEnabled=value;if(!value) RestFog();});
        panel.Children.Add(mist);
        EnableBridge(ReadSetting(SetupFile("claude-bridge"))=="on");
        var connectButton=new Button { Content=T("První nastavení a připojení…"),Margin=new Thickness(0,4,0,2) };
        connectButton.Click+=delegate { OpenSetup(); };
        panel.Children.Add(connectButton);
        panel.Children.Add(SavedSwitch("Vapík a výdech přes monitory","vape-enabled.txt",true,delegate(bool value) {vapeEnabled=value;if(!value) RestFog();}));
        panel.Children.Add(SavedSwitch("Tančit podle hlasitosti výstupu Windows (i Brave)","output-dance.txt",false,delegate(bool value) {
            systemDance=value;nextDevice=0;if(!value) ReleaseMeter();
        }));
        string opacityFile=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(memory),"fog-opacity.txt");
        try {
            int saved;
            if(System.IO.File.Exists(opacityFile) && int.TryParse(System.IO.File.ReadAllText(opacityFile),out saved))
                fogOpacity=Math.Max(0,Math.Min(100,saved));
        } catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
        var opacityLabel=new TextBlock { Text=T("Krytí mlhy: ")+fogOpacity+" %" };
        var opacitySlider=new Slider { Minimum=0,Maximum=100,Value=fogOpacity,SmallChange=1,LargeChange=10,IsEnabled=fogEnabled };
        panel.Children.Add(opacityLabel); panel.Children.Add(opacitySlider);
        mist.Checked+=delegate { opacitySlider.IsEnabled=true; };
        mist.Unchecked+=delegate { opacitySlider.IsEnabled=false; };
        Action saveOpacity=delegate {
            try {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(opacityFile));
                System.IO.File.WriteAllText(opacityFile,fogOpacity.ToString());
            } catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
        };
        var saveDelay=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
        saveDelay.Tick+=delegate { saveDelay.Stop(); saveOpacity(); };
        Application.Current.Exit+=delegate { if(saveDelay.IsEnabled) { saveDelay.Stop(); saveOpacity(); } };
        opacitySlider.ValueChanged+=delegate {
            fogOpacity=(int)Math.Round(opacitySlider.Value);
            opacityLabel.Text=T("Krytí mlhy: ")+fogOpacity+" %";
            if(fogLayer!=null) fogLayer.Opacity=fogOpacity/100.0;
            saveDelay.Stop(); saveDelay.Start();
        };
        var preview=new Button { Content="Ukázat kletbu (12 s)", Margin=new Thickness(0,6,0,0),Padding=new Thickness(8,5,8,5) };
        preview.Click+=delegate {
            if(faulted || filmFailed || (tickSteps!=null && tickSteps.OffList().Length>0)) { faulted=false; filmFailed=false; if(tickSteps!=null) tickSteps.Reset(); previous=Now; frames.Start(); }
            previewStart=Now;
        };
        panel.Children.Add(preview);
        VisitControls(panel,folder);
        var report=new Button { Content="Otevřít záznam chyby", Margin=new Thickness(0,6,0,0) };
        report.Click+=delegate {
            if(System.IO.File.Exists(errorPath)) System.Diagnostics.Process.Start("notepad.exe","\""+errorPath+"\"");
            else MessageBox.Show("Gothelper zatím žádnou chybu nezaznamenal.","Abyssa");
        };
        panel.Children.Add(report);
        dashboard.MaxHeight=SystemParameters.WorkArea.Height;
        dashboard.Content=new ScrollViewer { Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        dashboard.Closed+=delegate { Application.Current.Shutdown(); };
        dashboard.Show();
        UpdateDashboard();
    }
    void UpdateDashboard() {
        if((int)Now<nextStatusTick) return;
        nextStatusTick=(int)Now+1;
        statusText.Text=!focusMode?"Režim soustředění vypnutý – kletba spí.":work.Count==0?"Vyber pracovní okna, která má "+Jmeno(1)+" hlídat.":activity;
        string offSteps=tickSteps!=null?tickSteps.OffList():"";
        windowCount.Text=T("Počet pracovních oken: ")+work.Count+(filmFailed?" · Inkoust vypnut po chybě":"")+(offSteps.Length>0?" · Vypnuto po chybě: "+offSteps:"");
        dashboard.Title="Abyssa · "+(!focusMode?"Soustředění vypnuto":work.Count==0?"Čeká na výběr":activity);
    }
}
