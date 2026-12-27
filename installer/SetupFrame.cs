using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
partial class Setup {
    static readonly Color Ink=Color.FromArgb(22,28,34),Pale=Color.FromArgb(196,207,211),
        Ice=Color.FromArgb(238,237,226),Gold=Color.FromArgb(253,193,111),Dim=Color.FromArgb(55,61,60);
    static Font Type(string name,float pixels,FontStyle s=FontStyle.Regular){return new Font(name,pixels,s,GraphicsUnit.Pixel);}
    static readonly Color PanelColor=Color.FromArgb(29,34,35);
    const int StatusCenterY=301;
    sealed class ProgressStrip:Control {
        readonly Timer timer=new Timer{Interval=20};
        int offset;
        public ProgressStrip(){
            DoubleBuffered=true;
            timer.Tick+=delegate{offset=(offset+7)%Math.Max(1,Width+Width/4);Invalidate();};
        }
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);
            if(!Disposing&&!IsDisposed)timer.Enabled=Visible;
        }
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(Dim);
            using(var fill=new SolidBrush(Gold))e.Graphics.FillRectangle(fill,offset-Width/4,0,Width/4,Height);
        }
        protected override void Dispose(bool disposing){
            if(disposing)timer.Dispose();
            base.Dispose(disposing);
        }
    }
    static GraphicsPath Rounded(Rectangle bounds,int radius){
        int d=radius*2;
        var path=new GraphicsPath();
        path.AddArc(bounds.X,bounds.Y,d,d,180,90);
        path.AddArc(bounds.Right-d,bounds.Y,d,d,270,90);
        path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
        path.AddArc(bounds.X,bounds.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    sealed class Caption:Label {
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using(var format=new StringFormat(StringFormat.GenericTypographic))
            using(var ink=new SolidBrush(Enabled?ForeColor:Pale)){
                format.FormatFlags=StringFormatFlags.LineLimit;
                format.Alignment=TextAlign==ContentAlignment.TopRight?StringAlignment.Far:StringAlignment.Near;
                format.LineAlignment=TextAlign==ContentAlignment.MiddleLeft?StringAlignment.Center:StringAlignment.Near;
                if(Height<=Font.GetHeight(g)*1.6f){
                    float measured=g.MeasureString(Text,Font,int.MaxValue,StringFormat.GenericTypographic).Width;
                    using(var fitted=Type(Font.FontFamily.Name,Math.Max(12f,Font.Size*Math.Min(1f,(Width-6)/Math.Max(1f,measured))),Font.Style))
                        g.DrawString(Text,fitted,ink,new RectangleF(3,0,Width-6,Height),format);
                }else g.DrawString(Text,Font,ink,new RectangleF(3,0,Width-6,Height),format);
            }
        }
    }
    sealed class FooterButton:Button {
        bool hot;
        public FooterButton(){
            DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            Font=Type("Segoe UI",15);BackColor=PanelColor;Cursor=Cursors.Hand;
            AccessibleRole=AccessibleRole.Link;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(PanelColor);g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            var color=!Enabled?Dim:hot?Gold:Pale;
            using(var fmt=new StringFormat(StringFormat.GenericTypographic))
            using(var ink=new SolidBrush(color)){
                fmt.Alignment=fmt.LineAlignment=StringAlignment.Center;fmt.FormatFlags=StringFormatFlags.NoWrap;
                float width=g.MeasureString(Text,Font,int.MaxValue,fmt).Width;
                using(var font=Type("Segoe UI",Math.Min(15f,15f*(Width-6)/Math.Max(1f,width)),hot?FontStyle.Underline:FontStyle.Regular))
                    g.DrawString(Text,font,ink,ClientRectangle,fmt);
            }
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-2,-4),color,PanelColor);
        }
    }
    sealed class PaperButton:Button {
        bool hot,held;
        readonly bool primary;
        public PaperButton(bool action){
            primary=action;DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            SetStyle(ControlStyles.SupportsTransparentBackColor,true);BackColor=Ink;Cursor=Cursors.Hand;
            Font=Display(action?23:20);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=held=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);held=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);held=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Parent==null?Ink:PanelColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            int w=Width,h=Height;
            using(var edge=Rounded(new Rectangle(1,1,w-3,h-3),5)){
                using(var brush=new SolidBrush(primary?(!Enabled?Dim:held?Pale:hot?Gold:Ice):hot?Color.FromArgb(57,70,72):Color.FromArgb(38,45,50)))g.FillPath(brush,edge);
                if(!primary)using(var pen=new Pen(Color.FromArgb(109,120,117),1.1f))g.DrawPath(pen,edge);
            }
            var col=!Enabled?Pale:primary?Ink:Ice;
            var rect=new Rectangle(6,1,w-(primary?40:12),h-2);
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using(var format=new StringFormat(StringFormat.GenericTypographic))
            using(var brush=new SolidBrush(col)){
                format.Alignment=StringAlignment.Center;format.LineAlignment=StringAlignment.Center;
                format.FormatFlags=StringFormatFlags.NoWrap;
                string text=Text.ToUpperInvariant();
                float measured=g.MeasureString(text,Font,int.MaxValue,StringFormat.GenericTypographic).Width;
                using(var fitted=Type(Font.FontFamily.Name,Math.Max(12f,Font.Size*Math.Min(1f,(rect.Width-4)/Math.Max(1f,measured))),FontStyle.Bold))
                    g.DrawString(text,fitted,brush,rect,format);
            }
            if(primary)using(var pen=new Pen(col,2.1f)){
                g.DrawLine(pen,w-39,h/2,w-21,h/2);
                g.DrawLines(pen,new[]{new Point(w-28,h/2-7),new Point(w-20,h/2),new Point(w-28,h/2+7)});
            }
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(7,6,w-14,h-12),col,primary?Ice:Ink);
        }
    }
    partial class Page {
        Image scene;
        Stream source;
        Point drag;
        bool moving;
        int hover;
        ToolTip help=new ToolTip();
        void Header(){
            DoubleBuffered=true;KeyPreview=true;LoadMarks();
            source=typeof(Setup).Assembly.GetManifestResourceStream("TLDVR.Banner");
            if(source!=null)scene=Image.FromStream(source);
            MouseDown+=delegate(object o,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left||e.Y>=155 || hover!=0)return;
                Capture=moving=true;drag=e.Location;
            };
            MouseMove+=delegate(object o,MouseEventArgs e){
                if(moving){var p=PointToScreen(e.Location);Location=new Point(p.X-drag.X,p.Y-drag.Y);return;}
                int before=hover;
                hover=e.Y<45 && e.X>Width-84 ? (e.X>Width-45?2:1):0;
                if(before!=hover){Cursor=hover==0?Cursors.Default:Cursors.Hand;Invalidate(new Rectangle(Width-90,0,90,50));}
            };
            MouseLeave+=delegate{if(!moving){hover=0;Cursor=Cursors.Default;Invalidate();}};
            MouseUp+=delegate(object o,MouseEventArgs e){
                bool was=moving;Capture=moving=false;
                if(was||e.Button!=MouseButtons.Left)return;
                if(hover==2)Close();
                else if(hover==1)WindowState=FormWindowState.Minimized;
            };
            KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Escape&&!busy){e.SuppressKeyPress=true;if(removing)close.PerformClick();else Close();}};
            FormClosed+=delegate{wordmark.Dispose();vrmark.Dispose();if(emblem!=null)emblem.Dispose();if(scene!=null)scene.Dispose();if(source!=null)source.Dispose();help.Dispose();};
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;int w=ClientSize.Width,h=ClientSize.Height;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            var band=new Rectangle(0,0,w,160);
            if(scene!=null){
                float scale=(float)scene.Width/w;
                float cropHeight=Math.Min(scene.Height,band.Height*scale);
                g.DrawImage(scene,band,0,Math.Max(0,(scene.Height-cropHeight)*.91f),scene.Width,cropHeight,GraphicsUnit.Pixel);
                using(var fade=new LinearGradientBrush(band,Ink,Color.Transparent,0f)){
                    fade.InterpolationColors=new ColorBlend{Positions=new float[]{0,.34f,.65f,1},Colors=new[]{Color.FromArgb(205,Ink),Color.FromArgb(145,Ink),Color.FromArgb(15,Ink),Color.FromArgb(0,Ink)}};
                    g.FillRectangle(fade,band);
                }
            }
            PaintMarks(g);
            using(var panel=new SolidBrush(PanelColor))
            using(var edge=new Pen(Dim)){
                using(var box=Rounded(new Rectangle(39,202,w-78,70),6)){g.FillPath(panel,box);g.DrawPath(edge,box);}
                using(var box=Rounded(new Rectangle(39,338,w-78,130),6)){g.FillPath(panel,box);g.DrawPath(edge,box);}
                g.FillRectangle(panel,0,480,w,h-480);
            }
            bool ready=go!=null&&go.Enabled;
            using(var badge=new SolidBrush(ready?Color.FromArgb(89,144,133):Dim))g.FillEllipse(badge,44,StatusCenterY-13,26,26);
            using(var pen=new Pen(ready?Ice:Gold,2.2f)){
                if(ready)g.DrawLines(pen,new[]{new Point(51,301),new Point(55,305),new Point(63,296)});
                else{g.DrawLine(pen,57,295,57,302);g.DrawLine(pen,57,305,57,307);}
            }
            using(var badge=new SolidBrush(Color.FromArgb(61,89,95)))g.FillEllipse(badge,50,removing?407:392,22,22);
            using(var font=Type("Segoe UI",16,FontStyle.Bold))using(var brush=new SolidBrush(Ice))g.DrawString("i",font,brush,57,removing?407:392);
            using(var pen=new Pen(hover==1?Gold:Ice,1.8f))g.DrawLine(pen,w-70,25,w-56,25);
            using(var pen=new Pen(hover==2?Gold:Ice,1.8f)){
                g.DrawLine(pen,w-31,18,w-19,30);g.DrawLine(pen,w-19,18,w-31,30);
            }
            using(var pen=new Pen(Color.FromArgb(87,92,88)))g.DrawRectangle(pen,0,0,w-1,h-1);
        }
    }
}
