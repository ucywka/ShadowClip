using System;
using System.Drawing;
using System.Windows.Forms;
class ClipFixture:Form {
    protected override bool ShowWithoutActivation {get{return true;}}
    [STAThread] static void Main(string[] args) {
        var f=new ClipFixture();
        f.StartPosition=FormStartPosition.Manual;
        f.FormBorderStyle=args.Length==0?FormBorderStyle.FixedSingle:FormBorderStyle.None;
        f.Location=new Point(50,60); f.ClientSize=new Size(320,180);
        f.Text="Тест видеозахвата"; f.BackColor=args.Length==0?Color.FromArgb(30,120,220):Color.FromArgb(100,235,200);
        var t=new Timer{Interval=2300};
        t.Tick+=delegate { f.Close(); };
        f.Shown+=delegate { t.Start(); }; Application.Run(f);
    }
}
