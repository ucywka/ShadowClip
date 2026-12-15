using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// Two instances of this executable have distinct titles, colours and PIDs.
sealed class WindowFixture : Form
{
    protected override bool ShowWithoutActivation { get { return true; } }

    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=2 || (args[0]!="A" && args[0]!="B"))return 2;
        bool first=args[0]=="A";
        using(var stop=EventWaitHandle.OpenExisting(args[1]))
        using(var form=new WindowFixture())
        using(var tick=new System.Windows.Forms.Timer {Interval=50}) {
            form.StartPosition=FormStartPosition.Manual;
            form.Location=new Point(first?40:300,60);
            form.ClientSize=new Size(224,126);
            form.FormBorderStyle=FormBorderStyle.FixedSingle;
            form.Text="ShadowClip · Тест "+args[0];
            form.BackColor=first?Color.FromArgb(30,120,220):Color.FromArgb(100,235,200);
            // Also exit on our own if the test runner stops unexpectedly.
            int remaining=400;
            tick.Tick+=delegate {if(stop.WaitOne(0)||--remaining==0)form.Close();};
            form.Shown+=delegate {tick.Start();};
            Application.Run(form);
        }
        return 0;
    }
}
