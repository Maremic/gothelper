using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Kostěná ruka z okraje obrazovky (uživatel 28. 12. 2026: „kdyby lezly ruce a měly loketní kloub, tak se dá simulovat něco jako
// chapadla a sedělo by to líp“). Patří kostlivci: skin.txt „ramena = kosti“. Kdy vyleze, jak uhne myši a že propouští
// kliky, řídí dál EdgeTentacles.cs; tady je jen kresba a pohyb. Stejné ruce lezou i do kletby (Haunt.cs).
//  • Kosti jsou rovné a ohýbají se jen klouby: rameno (za okrajem) – loket – zápěstí – prsty.
//  • Zápěstí se pohupuje po klidné křivce a loket se dopočítá ze dvou známých délek (dvoukloubová inverzní kinematika:
//    trojúhelník o třech stranách má jen jeden možný tvar). Proto se ruka plazí jako chapadlo, ale nikdy se nenatáhne.
//  • Kresba je vlastní vektor, žádný cizí obrázek. Barvy z Tones.cs: „ruka-kost*“ zůstávají kostěné, „ruka-reminek“
//    (kožené řemínky) se řídí Barvou postavy.
partial class Abyssa {
    static bool BoneArms { get { return SkinActive && SkinValue("ramena","").Equals("kosti",StringComparison.OrdinalIgnoreCase); } }

    // Rozměry ve stovkách: plátno je 100 × 100, kořen nahoře uprostřed, ruka visí dolů.
    const double UpperBone=40,LowerBone=34;

    // Loket: průsečík dvou kružnic (kolem ramene a zápěstí). bend = na kterou stranu se láme. Moc daleké zápěstí se přitáhne.
    internal static Point Elbow(Point shoulder,ref Point wrist,double upper,double lower,double bend) {
        var line=wrist-shoulder;
        double d=line.Length;
        if(d<1e-6) { line=new Vector(0,1);d=1; }
        double near=Math.Abs(upper-lower)+.5,far=upper+lower-.5,held=Math.Max(near,Math.Min(far,d));
        line*=1/d;
        wrist=shoulder+line*held;
        double along=(upper*upper-lower*lower+held*held)/(2*held),aside=Math.Sqrt(Math.Max(0,upper*upper-along*along));
        return shoulder+line*along+new Vector(-line.Y,line.X)*(aside*bend);
    }

    sealed class BoneTones {
        internal Brush Bone,Shade,Strap;internal Pen Line,Thin;
        // Hotové tvary podle rozměrů: délka kosti se nemění, takže se spočítají jednou a pak se jen otáčejí (8 ms → zlomek).
        internal readonly Dictionary<string,Drawing> Ready=new Dictionary<string,Drawing>();
    }
    BoneTones boneTones;
    BoneTones BoneColors() {
        if(boneTones!=null) return boneTones;
        var line=new Pen(Tone("ruka-kost-obrys"),1.1) { LineJoin=PenLineJoin.Round };line.Freeze();
        var thin=new Pen(Tone("ruka-kost-obrys"),.7) { LineJoin=PenLineJoin.Round };thin.Freeze();
        return boneTones=new BoneTones { Bone=Tone("ruka-kost"),Shade=Tone("ruka-kost-stin"),Strap=Tone("ruka-reminek"),Line=line,Thin=thin };
    }

    // Jedna kost z a do b: štíhlý dřík, na koncích hlavice. Stín jde po jedné straně, ať není plochá.
    static void DrawBone(DrawingContext dc,BoneTones c,Point a,Point b,double wide,double head,bool small=false) {
        var way=b-a;double length=way.Length;
        if(length<.1) return;
        dc.PushTransform(new MatrixTransform(way.X/length,way.Y/length,-way.Y/length,way.X/length,a.X,a.Y));   // kost leží podél osy x
        dc.DrawDrawing(BoneShape(c,Math.Round(length,1),wide,head,small));
        dc.Pop();
    }
    static Drawing BoneShape(BoneTones c,double length,double wide,double head,bool small) {
        string key=length+"|"+wide+"|"+head+"|"+small;
        Drawing ready;
        if(c.Ready.TryGetValue(key,out ready)) return ready;
        double k=head*.55;
        Geometry shape=new RectangleGeometry(new Rect(0,-wide/2,length,wide));
        foreach(var end in new[]{0.0,length}) foreach(double side in new[]{-1.0,1.0})
            shape=Geometry.Combine(shape,new EllipseGeometry(new Point(end,side*k*.75),head*.62,k),GeometryCombineMode.Union,null);
        var shade=Geometry.Combine(shape,new RectangleGeometry(new Rect(-head,wide*.12,length+2*head,head*2)),GeometryCombineMode.Intersect,null);
        var group=new DrawingGroup();
        group.Children.Add(new GeometryDrawing(c.Bone,small?c.Thin:c.Line,shape));group.Children.Add(new GeometryDrawing(c.Shade,null,shade));
        group.Freeze();
        return c.Ready[key]=group;
    }
    static void DrawStrap(DrawingContext dc,BoneTones c,Point at,Vector way,double half,double thick) {
        way.Normalize();
        dc.PushTransform(new MatrixTransform(way.X,way.Y,-way.Y,way.X,at.X,at.Y));
        dc.DrawRoundedRectangle(c.Strap,c.Thin,new Rect(-thick/2,-half,thick,half*2),.8,.8);
        dc.Pop();
    }
    static Vector Turn(Vector v,double degrees) {
        double r=degrees*Math.PI/180,cos=Math.Cos(r),sin=Math.Sin(r);
        return new Vector(v.X*cos-v.Y*sin,v.X*sin+v.Y*cos);
    }

    // Celá ruka do plátna 100 × 100. t = čas (s), reach 0–1 = jak moc už je natažená, bend = strana lokte (−1 / 1).
    static void DrawBoneArm(DrawingContext dc,BoneTones c,double t,double reach,double bend) {
        var shoulder=new Point(50,-6);
        // Plazení: dvě pomalé vlny různé délky, ať se pohyb neopakuje; vysouvající se ruka je víc pokrčená.
        var wrist=new Point(50+bend*6+15*Math.Sin(t*.55)+5*Math.Sin(t*1.3+1),34+20*reach+6*Math.Sin(t*.8+2));
        var elbow=Elbow(shoulder,ref wrist,UpperBone,LowerBone,bend);
        Vector lower=wrist-elbow;lower.Normalize();
        var beside=new Vector(-lower.Y,lower.X);
        DrawBone(dc,c,shoulder,elbow,4.6,6.4);
        // Předloktí jsou dvě kosti vedle sebe.
        DrawBone(dc,c,elbow+beside*2.6+lower*2,wrist+beside*2.2,2.6,3.6);
        DrawBone(dc,c,elbow-beside*2.4+lower*2,wrist-beside*2.4,3,4);
        DrawStrap(dc,c,elbow+lower*9,lower,6.2,3.6);
        DrawStrap(dc,c,wrist-lower*5,lower,5.4,3);
        // Dlaň se drží směru předloktí a jen se kýve; prsty se jeden po druhém krčí, jako by hmataly.
        double nod=9*Math.Sin(t*.9+.6)-bend*8;
        Vector hand=Turn(lower,nod),across=new Vector(-hand.Y,hand.X);
        for(int i=0;i<3;i++) dc.DrawEllipse(c.Bone,c.Thin,wrist+hand*2.4+across*((i-1)*3.1),2.1,1.9);
        double[] fan={-15,-5,6,17},size={.9,1,.95,.78};
        for(int i=0;i<4;i++) {
            double curl=20+16*Math.Sin(t*1.15+i*.75);
            var knuckle=wrist+hand*4+across*((i-1.5)*2.9);
            var way=Turn(hand,fan[i]);
            var from=knuckle;
            double[] bones={9.6,7.2,5.4,3.8};
            for(int j=0;j<bones.Length;j++) {
                if(j>0) way=Turn(way,-bend*curl*(j==1?.55:.8));
                var to=from+way*(bones[j]*size[i]);
                DrawBone(dc,c,from,to,2-.25*j,2.4-.3*j,true);
                from=to;
            }
        }
        // Palec na straně, kam se ruka ohýbá.
        var thumb=Turn(hand,-bend*48);var root=wrist+hand*3-across*(-bend*4.2);
        for(int j=0;j<3;j++) {
            var to=root+thumb*(5.4-j);
            DrawBone(dc,c,root,to,1.8-.2*j,2.7-.3*j,true);
            root=to;thumb=Turn(thumb,bend*(16+10*Math.Sin(t*.95)));
        }
    }
    // Do čtverce size × size (pixely) u okraje side (0 nahoře, 1 dole, 2 vlevo, 3 vpravo). Překreslí se do stejné bitmapy, nic nového nevzniká.
    void PaintBoneArm(RenderTargetBitmap into,int side,double dpi,double t,double reach,double bend) {
        double s=into.PixelWidth/dpi;
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()) {
            dc.PushTransform(new RotateTransform(new[]{0.0,180,-90,90}[side],s/2,s/2));
            dc.PushTransform(new ScaleTransform(s/100,s/100));
            DrawBoneArm(dc,BoneColors(),t,reach,bend);
            // Tma u okraje: ruka z ní leze, místo aby byla u hrany useknutá.
            var dark=Tone("ruka-kost-obrys").Color;
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(0xE0,dark.R,dark.G,dark.B),Color.FromArgb(0,dark.R,dark.G,dark.B)),null,new Point(50,0),26,13);
            dc.Pop();dc.Pop();
        }
        into.Clear();into.Render(visual);
    }
    // Nehybné ruce pro kletbu (Haunt.cs): pár póz, obrázek 256 × 256 s rukou přes celý čtverec.
    List<BitmapSource> BoneArmStills() {
        var list=new List<BitmapSource>();
        foreach(var pose in new[]{new Point(2,1),new Point(6,-1),new Point(10,1)}) {
            var picture=new RenderTargetBitmap(256,256,96,96,PixelFormats.Pbgra32);
            PaintBoneArm(picture,0,1,pose.X,1,pose.Y);
            picture.Freeze();list.Add(picture);
        }
        return list;
    }
}
