using System;
using System.IO;

namespace ShadowClip
{
    // One list for the menu, NV12 buffers, preview and FFmpeg.
    internal sealed class VideoFormat
    {
        public readonly int Width,Height;
        private VideoFormat(int width,int height) {Width=width;Height=height;}
        public bool IsClassic {get{return Width*3==Height*4;}}
        public string Aspect {get{return IsClassic?"4:3":"16:9";}}
        public string Dimensions {get{return Width+" × "+Height;}}
        public int PreviewHeight {get{return IsClassic?240:180;}}
        public static readonly VideoFormat[] All={
            new VideoFormat(1280,720),new VideoFormat(1600,900),new VideoFormat(1920,1080),
            new VideoFormat(640,480),new VideoFormat(800,600),new VideoFormat(960,720),
            new VideoFormat(1024,768),new VideoFormat(1152,864),new VideoFormat(1200,900),
            new VideoFormat(1280,960),new VideoFormat(1440,1080),new VideoFormat(1600,1200)
        };
        public static VideoFormat Find(int width,int height) {
            foreach(var f in All)if(f.Width==width&&f.Height==height)return f;
            throw new ArgumentOutOfRangeException("width","Такое разрешение записи не поддерживается.");
        }
        public static VideoFormat Load(string file,out bool crop) {
            crop=false;
            if(!File.Exists(file))return All[0];
            string[] lines=File.ReadAllLines(file);
            if(lines.Length==0)throw new FormatException();
            string[] dims=lines[0].Split('x');
            if(dims.Length==1) {
                // Older versions saved only the height and always used 16:9.
                int height=int.Parse(dims[0]);
                return Find(height*16/9,height);
            }
            if(dims.Length!=2)throw new FormatException();
            var value=Find(int.Parse(dims[0]),int.Parse(dims[1]));
            crop=lines.Length>1 && lines[1]=="crop";
            return value;
        }
        public void Save(string file,bool crop) {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            File.WriteAllLines(file,new[]{Width+"x"+Height,crop?"crop":"fit"});
        }
    }
}
