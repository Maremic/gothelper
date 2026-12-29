using System;
using System.IO;

// Pro tests/velin_check.py. Vypnutí velínu dřív velin.txt smazalo a zapnutí ho založilo z výchozího (28. 12. 2026: terminály zmizely z pultu).
partial class Abyssa {
    internal static int VelinCheck() {
        string dir=Path.Combine(Path.GetTempPath(),"abyssa-velin-"+Guid.NewGuid().ToString("N")),file=Path.Combine(dir,"velin.txt");
        try {
            SwitchVelin(file,true);                                                   // první zapnutí: výchozí má terminál v pultu
            if(SettingIn(file,"stul-terminal","")!="vestaveny" || SettingIn(file,"nove-session","")!="tmux") return 1;
            SetSettingIn(file,"stul","70");SetSettingIn(file,"stul-terminal","okno");
            string mine=File.ReadAllText(file);
            SwitchVelin(file,false);
            if(!File.Exists(VelinOffMark(file)) || File.ReadAllText(file)!=mine) return 2;
            SwitchVelin(file,true);
            if(File.Exists(VelinOffMark(file)) || File.ReadAllText(file)!=mine) return 3;
            if(RepairVelin(file) || File.ReadAllText(file)!=mine) return 4;           // vlastní nastavení: nesahat
            File.WriteAllText(file,VelinDefault.Replace("stul-terminal = vestaveny","stul-terminal = okno").Replace("nastavení zůstává","starší poznámka"));
            if(!RepairVelin(file) || SettingIn(file,"stul-terminal","")!="vestaveny" || RepairVelin(file)) return 5;
            return 0;
        } finally { try { Directory.Delete(dir,true); } catch(IOException) {} }
    }
}
static class VelinCheckEntry { [STAThread] static int Main() { return Abyssa.VelinCheck(); } }
