using System;
using System.Drawing;
using System.Windows.Forms;
class ClipFixture:Form {
    protected override bool ShowWithoutActivation {get{return true;}}
    [STAThread] static void Main(string[] args) {
        var f=new ClipFixture();
        f.StartPosition=FormStartPosition.Manual;
        bool plain=Array.IndexOf(args,"borderless")>=0;
        f.FormBorderStyle=plain?FormBorderStyle.None:FormBorderStyle.FixedSingle;
        f.Location=Array.IndexOf(args,"offscreen")>=0?new Point(-23000,-23000):new Point(50,60);
        f.ClientSize=new Size(320,180);
        f.Text="Тест видеозахвата"; f.BackColor=plain?Color.FromArgb(100,235,200):Color.FromArgb(30,120,220);
        var t=new Timer{Interval=2300};
        t.Tick+=delegate { f.Close(); };
        f.Shown+=delegate { t.Start(); }; Application.Run(f);
    }
}
