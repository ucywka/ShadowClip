using System;
using System.IO;
using System.Globalization;
namespace ShadowClip {
    internal static class SpeedTest {
        static void Main(string[] args) {
            // Pass a six-second video with audio and an empty output folder.
            foreach(double speed in new[]{.25,.5,.75,1,1.375,1.5,2,3,4,8}) {
                string name=speed.ToString(CultureInfo.InvariantCulture)+".mp4";
                new ClipExport().Run(Path.GetFullPath(args[0]),Path.GetFullPath(Path.Combine(args[1],name)),1,5,null,speed);
                Console.WriteLine(name);
            }
        }
    }
}
