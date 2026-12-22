using System;
using System.Diagnostics;
using System.Linq;

// Kontrola čtení textu ze snímku (windows/ScreenOcr.cs, quest:211) bez Abyssy: obrázek s českou větou a dvěma sloupci
// (jméno vlevo, čas vpravo) → OCR Windows musí vrátit text s diakritikou a sloupce rozdělit na dva řádky; poloha řádku
// musí sedět s místem, kam byl text nakreslen (na tom stojí klik na značku).
// Volitelně „ScreenOcrCheck.exe živě <program>“: vyfotí okno programu (PrintWindow, bez myši a klávesnice) a vypíše jen
// počet řádků a délku textu – obsah okna (zprávy) se nevypisuje.
// Překlad (z windows\, stejné odkazy jako Spustit.cmd): csc /target:exe /main:ScreenOcrCheckEntry /out:ScreenOcrCheck.exe *.cs ..\tests\ScreenOcrCheck.cs
// ScreenOcrCheck.exe → OCR-OK
partial class Abyssa {
    public static int ScreenOcrCheckMain(string[] args) {
        using(var image=new System.Drawing.Bitmap(900,200)) {
            using(var g=System.Drawing.Graphics.FromImage(image)) {
                g.Clear(System.Drawing.Color.White);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                using(var font=new System.Drawing.Font("Segoe UI",11f)) {
                    g.DrawString("Příliš žluťoučký kůň úpěl ďábelské ódy",font,System.Drawing.Brushes.Black,20,30);
                    g.DrawString("Jana Nováková",font,System.Drawing.Brushes.Black,20,120);
                    g.DrawString("včera",font,System.Drawing.Brushes.Black,780,120);
                }
            }
            var lines=ReadText(image);
            if(lines==null) throw new Exception("ScreenOcrCheck: OCR Windows není k dispozici (žádný jazyk?)");
            var first=lines.FirstOrDefault(l => l.Text.Contains("žluťoučký"));
            if(first==null) throw new Exception("ScreenOcrCheck: věta s diakritikou nepřečtena: "+string.Join(" | ",lines.Select(l => l.Text)));
            if(first.Box.Y<20 || first.Box.Y>50 || first.Box.X<10 || first.Box.X>40) throw new Exception("ScreenOcrCheck: poloha řádku nesedí "+first.Box);
            if(!lines.Any(l => l.Text.Contains("Nováková") && !l.Text.Contains("včera")) || !lines.Any(l => l.Text.Trim()=="včera"))
                throw new Exception("ScreenOcrCheck: sloupce se nerozdělily: "+string.Join(" | ",lines.Select(l => l.Text)));
        }
        if(args.Length==2 && args[0]=="živě") {
            var p=Process.GetProcessesByName(args[1]).FirstOrDefault(x => x.MainWindowHandle!=IntPtr.Zero);
            if(p==null) { Console.WriteLine("okno "+args[1]+" nenalezeno");return 1; }
            Bounds frame;
            if(!WindowFrame(p.MainWindowHandle,out frame)) { Console.WriteLine("rám okna nenalezen");return 1; }
            var watch=Stopwatch.StartNew();
            using(var shot=CaptureWindow(p.MainWindowHandle,frame)) {
                if(shot==null) { Console.WriteLine("snímek se nepovedl (okno vzadu?)");return 1; }
                var lines=ReadText(shot);
                Console.WriteLine("okno "+shot.Width+"×"+shot.Height+": "+(lines==null?"OCR nedostupné":lines.Count+" řádků, "+
                    lines.Sum(l => l.Text.Length)+" znaků")+", "+watch.ElapsedMilliseconds+" ms");
            }
        }
        Console.WriteLine("OCR-OK");
        return 0;
    }
}
static class ScreenOcrCheckEntry {
    [STAThread] static int Main(string[] args) { return Abyssa.ScreenOcrCheckMain(args); }
}
