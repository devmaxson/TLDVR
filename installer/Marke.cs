using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

partial class Setup {
    static readonly string HeadingFace=LocalFace();
    static string LocalFace(){
        using(var fonts=new InstalledFontCollection()){
            foreach(string family in new[]{"Bahnschrift Condensed","Arial Narrow","Segoe UI"})
                if(fonts.Families.Any(f=>f.Name==family))return family;
        }
        return "Arial";
    }
    static Font Display(float px){return Type(HeadingFace,px,FontStyle.Bold);}

    partial class Page {
        Bitmap wordmark,vrmark,emblem;
        static Bitmap TextMark(string text,Color color){
            int width;
            using(var sample=new Bitmap(1,1))using(var g=Graphics.FromImage(sample))using(var font=Display(43))
                width=(int)Math.Ceiling(g.MeasureString(text,font,int.MaxValue,StringFormat.GenericTypographic).Width)+4;
            var result=new Bitmap(width,67,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(result))
            using(var font=Display(43))
            using(var brush=new SolidBrush(color)){
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.DrawString(text,font,brush,new PointF(0,4));
            }
            return result;
        }
        void LoadMarks(){
            wordmark=TextMark("THE LONG DARK",Ice);
            vrmark=TextMark("VR",Gold);
            using(var stream=typeof(Setup).Assembly.GetManifestResourceStream("TLDVR.Icon"))
                if(stream!=null){using(var original=new Icon(stream)){Icon=(Icon)original.Clone();}}
            using(var stream=typeof(Setup).Assembly.GetManifestResourceStream("TLDVR.Emblem"))
                if(stream!=null)using(var original=Image.FromStream(stream))emblem=new Bitmap(original);
        }
        void PaintMarks(Graphics g){
            if(wordmark==null||vrmark==null)return;
            if(emblem!=null)g.DrawImage(emblem,21,17,94,94);
            g.DrawImageUnscaled(wordmark,111,24);
            g.DrawImageUnscaled(vrmark,111+wordmark.Width+5,24);
            using(var font=Type("Segoe UI",16))
            using(var brush=new SolidBrush(Pale)){
                g.DrawString(L("Inoffizielle Mod","Unofficial mod"),font,brush,114,91);
            }
        }
    }
}
