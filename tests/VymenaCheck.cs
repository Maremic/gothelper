using System;
using System.IO;

// Pro tests/vymena_check.py: skutečný kód Vymena.cs bez zbytku Abyssy, řízený z příkazové řádky.
static class VymenaCheck {
    static int Main(string[] a) {
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        switch(a[0]) {
            case "vymenit": return Vymena.Spust(a[1]);
            case "prerusena": Console.WriteLine(Vymena.Prerusena(a[1]));return 0;
            case "porovnej": Console.WriteLine(Vydani.Porovnej(a[1],a[2]));return 0;
            case "vyber": var n=Vydani.Vyber(File.ReadAllText(a[1]),a[2],a[3]=="ano");Console.WriteLine(n==null?"-":n.Verze);return 0;
            case "over": Console.WriteLine(Vydani.Over(a[1],File.ReadAllText(a[2]),File.ReadAllBytes(a[3]),new[]{File.ReadAllText(a[4])})??"ok");return 0;
            case "rozbal": Console.WriteLine(Vydani.Rozbal(a[1],a[2],a[3],a[4])??"ok");return 0;
            case "ikona":
                Vydani.Ikona(a[1],a[2]);
                using(var i=System.Drawing.Icon.ExtractAssociatedIcon(a[1])) using(var b=i.ToBitmap()) { var c=b.GetPixel(16,16);Console.WriteLine(c.R+","+c.G+","+c.B); }
                return 0;
        }
        return 9;
    }
}
