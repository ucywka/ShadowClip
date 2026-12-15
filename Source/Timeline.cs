using System;
using System.Windows.Forms;
using System.Drawing;
using System.Globalization;

namespace ShadowClip
{
    internal static class ClipTime
    {
        public static string Print(double value)
        {
            long t=(long)Math.Round(Math.Max(0,value)*1000);
            return String.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}:{2:00}.{3:000}",t/3600000,t/60000%60,t/1000%60,t%1000);
        }
        // Accept seconds alone, M:SS or H:MM:SS with optional fractional seconds.
        public static bool Parse(string text, out double value)
        {
            value=0;
            string[] parts=text.Trim().Replace(',','.').Split(':');
            if(parts.Length>3)return false;
            for(int i=0;i<parts.Length;++i){
                double n;
                if(!Double.TryParse(parts[i],i+1==parts.Length?NumberStyles.AllowDecimalPoint:NumberStyles.None,
                    CultureInfo.InvariantCulture,out n)||n<0||n>8640000||Double.IsNaN(n)||(i>0&&n>=60))return false;
                value=value*60+n;
            }
            return true;
        }
    }

    // Drag the two coloured edges; clicking elsewhere only moves the playhead.
    internal sealed class ClipBar:Control
    {
        public double Total,LeftTime,RightTime,Head;
        public Action<int,double> MoveTo;
        int grab;
        public ClipBar()
        {
            DoubleBuffered=true;ResizeRedraw=true;BackColor=Theme.Bg;Cursor=Cursors.Hand;
            AccessibleName="Шкала видео";TabStop=false;
        }
        int Pixel(double t){return 12+(int)Math.Round((Width-24)*Math.Min(1,Math.Max(0,t/Total)));}
        int Hit(int x,int y)
        {
            if(y>=16 && y<=58) {
                int a=Pixel(LeftTime),b=Pixel(RightTime);
                if(Math.Min(Math.Abs(a-x),Math.Abs(b-x))<=10)
                    return (x<=(a+b)/2)?1:2;
            }
            return 3;
        }
        void Drag(int x)
        {
            if(grab!=0&&Total>0)MoveTo(grab,Total*Math.Max(0,Math.Min(1,(x-12.0)/(Width-24))));
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(Total<=0||e.Button!=MouseButtons.Left)return;
            Capture=true;grab=Hit(e.X,e.Y);
            if(grab==3)Drag(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(Total<=0)return;
            if(grab!=0)Drag(e.X);
            else Cursor=Hit(e.X,e.Y)==3?Cursors.Hand:Cursors.SizeWE;
        }
        protected override void OnMouseUp(MouseEventArgs e){grab=0;Capture=false;}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)grab=0;}
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            Theme.Round(g,new Rectangle(5,19,Width-10,32),7,Theme.Tile,Theme.Border);
            if(Total<=0)return;
            int a=Pixel(LeftTime), b=Pixel(RightTime), t=Pixel(Head);
            using(var brush=new SolidBrush(Theme.Selected))g.FillRectangle(brush,a,20,b-a+1,30);
            using(var p=new Pen(Theme.Violet,1)){
                g.DrawLine(p,a,19,b,19);g.DrawLine(p,a,50,b,50);
                for(int n=0;n<=50;n++){
                    int x=Pixel(Total*n/50);
                    p.Color=x>=a && x<=b?Color.FromArgb(141,122,221):Theme.Border;
                    g.DrawLine(p,x,48,x,n%5==0?31:41);
                }
            }
            foreach(int x in new[]{a,b}) {
                Theme.Round(g,new Rectangle(x-6,14,13,42),5,Theme.Violet,Theme.Violet);
                using(var p=new Pen(Theme.Bg,2))g.DrawLine(p,x,29,x,40);
            }
            using(var p=new Pen(Theme.White,2))g.DrawLine(p,t,7,t,58);
            using(var pen=new SolidBrush(Theme.White))g.FillPolygon(pen,new[]{new Point(t-6,3),new Point(t+6,3),new Point(t,11)});
            for(int i=0;i<=4;i++) {
                string time=ClipTime.Print(Total*i/4).Substring(0,8);
                Theme.Text(g,time,Theme.Small,Theme.Gray,Math.Max(0,Math.Min(Width-70,Pixel(Total*i/4)-35)),59,70,21,true);
            }
        }
    }
}
