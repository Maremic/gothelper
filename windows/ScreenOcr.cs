using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

// ČTENÍ TEXTU ZE SNÍMKU (quest:211, 21. 12. 2026). Proč: u aplikací, které nepopíšou své ovládání (WhatsApp = WebView2),
// má Claude jen obrázek a malé písmo v chatu na zmenšeném snímku špatně čte – hádal, kam kliknout. Windows mají vlastní
// rozpoznávání textu (OCR, Windows.Media.Ocr, stejné jako ve Výstřižkách): běží bez internetu, vrátí řádky textu i s polohou.
// Claude pak dostane text jako text (levnější než obrázek a bez překlepů) a může kliknout na „značku“ u řádku místo hádání bodů.
// Jazyk = jazyky v nastavení Windows uživatele (standard, nic natvrdo); čeština tam je, když ji má Windows nainstalovanou.
// Proč takhle a ne jinak: Tesseract by znamenal přibalit knihovnu a jazyková data; Windows OCR už v systému je.
// Překlad: Spustit.cmd přidává odkazy na WinMetadata\Windows.*.winmd a System.Runtime(.WindowsRuntime).dll. Rozšiřující
// metody .AsTask()/AsRandomAccessStream nejdou použít (chtějí souhrnná metadata Windows.winmd ze SDK) – proto vlastní Wait.
partial class Abyssa {
    sealed class OcrLine { public string Text; public System.Drawing.Rectangle Box; }

    static T WaitWinRt<T>(IAsyncOperation<T> op) {
        var until=DateTime.UtcNow.AddSeconds(15);
        while(op.Status==AsyncStatus.Started) {
            if(DateTime.UtcNow>until) { op.Cancel();throw new IOException("Windows: vypršel čas"); }
            System.Threading.Thread.Sleep(5);
        }
        if(op.Status!=AsyncStatus.Completed) throw new IOException("Windows: "+op.Status);
        return op.GetResults();
    }
    static void WaitWinRt<T>(IAsyncOperationWithProgress<T,T> op) {
        while(op.Status==AsyncStatus.Started) System.Threading.Thread.Sleep(5);
        if(op.Status!=AsyncStatus.Completed) throw new IOException("OCR: "+op.Status);
    }

    // Řádky textu v obrázku (v jeho pixelech). null = OCR není k dispozici (starší Windows, žádný jazyk).
    // Malé obrázky se před čtením zvětší: Windows OCR spolehlivě čte písmo od ~10 bodů výšky.
    static List<OcrLine> ReadText(System.Drawing.Bitmap image) {
        OcrEngine engine;
        try { engine=OcrEngine.TryCreateFromUserProfileLanguages(); } catch(Exception) { return null; }
        if(engine==null) return null;
        double up=image.Width*image.Height<1200*900?2.0:1.0;
        int max=(int)OcrEngine.MaxImageDimension;
        if(Math.Max(image.Width,image.Height)*up>max) up=(double)max/Math.Max(image.Width,image.Height);
        byte[] bytes;
        using(var work=new System.Drawing.Bitmap(Math.Max(1,(int)(image.Width*up)),Math.Max(1,(int)(image.Height*up))))
        using(var ms=new MemoryStream()) {
            using(var g=System.Drawing.Graphics.FromImage(work)) {
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(image,0,0,work.Width,work.Height);
            }
            work.Save(ms,System.Drawing.Imaging.ImageFormat.Bmp);
            bytes=ms.ToArray();
        }
        OcrResult result;
        using(var stream=new InMemoryRandomAccessStream()) {
            using(var writer=new DataWriter(stream)) {
                writer.WriteBytes(bytes);
                WaitWinRt(writer.StoreAsync());
                writer.DetachStream();
            }
            stream.Seek(0);
            var decoder=WaitWinRt(BitmapDecoder.CreateAsync(stream));
            using(var bitmap=WaitWinRt(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied)))
                result=WaitWinRt(engine.RecognizeAsync(bitmap));
        }
        var lines=new List<OcrLine>();
        foreach(var line in result.Lines) {
            // Řádek OCR někdy spojí dva sloupce (jméno vlevo a čas vpravo) – velká mezera mezi slovy = dva řádky.
            var part=new List<OcrWord>();
            foreach(var word in line.Words) {
                if(part.Count>0) {
                    var last=part[part.Count-1].BoundingRect;
                    if(word.BoundingRect.X-(last.X+last.Width)>Math.Max(40*up,last.Height*3)) { lines.Add(Line(part,up));part.Clear(); }
                }
                part.Add(word);
            }
            if(part.Count>0) lines.Add(Line(part,up));
        }
        return lines;
    }
    static OcrLine Line(List<OcrWord> words,double up) {
        double l=words.Min(w => w.BoundingRect.X),t=words.Min(w => w.BoundingRect.Y);
        double r=words.Max(w => w.BoundingRect.X+w.BoundingRect.Width),b=words.Max(w => w.BoundingRect.Y+w.BoundingRect.Height);
        return new OcrLine { Text=string.Join(" ",words.Select(w => w.Text)),
            Box=new System.Drawing.Rectangle((int)(l/up),(int)(t/up),Math.Max(1,(int)((r-l)/up)),Math.Max(1,(int)((b-t)/up))) };
    }
}
