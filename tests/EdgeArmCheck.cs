using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kontrola ramen postavy kolem monitoru (EdgeTentacles.cs EdgeImageArm) bez Abyssy: pokusné rameno (kořen nahoře uprostřed,
// visí do půlky) natočí ke všem čtyřem okrajům a ověří, že kořen leží u okraje a protější okraj zůstal prázdný.
partial class Abyssa {
    public static int EdgeArmCheckMain() {
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()) dc.DrawRectangle(Brushes.White,null,new Rect(44,0,40,64));   // 128 × 128, sloupek nahoře uprostřed
        var arm=new RenderTargetBitmap(128,128,96,96,PixelFormats.Pbgra32);arm.Render(v);arm.Freeze();
        string[] names={"nahoře","dole","vlevo","vpravo"};
        for(int side=0;side<4;side++) foreach(bool mirror in new[]{false,true}) {
            var b=EdgeImageArm(arm,side,100,1,mirror);
            Func<int,int,byte> alpha=(x,y) => { var px=new byte[4];b.CopyPixels(new Int32Rect(x,y,1,1),px,4,0);return px[3]; };
            int[][] root={new[]{50,2},new[]{50,97},new[]{2,50},new[]{97,50}};
            int[][] far={new[]{50,97},new[]{50,2},new[]{97,50},new[]{2,50}};
            if(alpha(root[side][0],root[side][1])<200) throw new Exception("EdgeArmCheck: kořen chybí u okraje "+names[side]);
            if(alpha(far[side][0],far[side][1])>0) throw new Exception("EdgeArmCheck: rameno přesahuje na opačný okraj ("+names[side]+")");
        }
        Console.WriteLine("EDGE-OK");
        return 0;
    }
}
static class EdgeArmCheckEntry { [STAThread] static int Main() { return Abyssa.EdgeArmCheckMain(); } }
