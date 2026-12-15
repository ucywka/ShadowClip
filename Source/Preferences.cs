using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
namespace ShadowClip
{
    internal static class Preferences
    {
#if TEST_PORTABLE
        static readonly string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"profiles",Guid.NewGuid().ToString("N"));
#else
        static readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ShadowClip");
#endif
        internal static string SettingsDirectory {get{return root;}}
        static readonly string file=Path.Combine(root,"devices.ini");
        static string directory=DefaultFolder();
        internal static string Folder {get{return directory;}}
        internal static string Microphone="";
        internal static string Warning="";
        internal static string DefaultFolder()
        {
            string v=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if(String.IsNullOrEmpty(v))v=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Videos");
            return Path.Combine(v,"ShadowClip");
        }
        static Preferences()
        {
            try {
                if(File.Exists(file)){
                    string[] lines=File.ReadAllLines(file);
                    if(lines.Length<2)throw new FormatException();
                    Microphone=lines[1];
                    if(IsLocal(lines[0]))directory=lines[0];
                    else Warning="Папка недоступна. Записи будут сохранены в "+directory;
                } else if(File.Exists(Path.Combine(root,"keys.ini")) && Directory.Exists(@"D:\demo") &&
                    Directory.GetFiles(@"D:\demo","ShadowClip_*.mp4").Length>0){
                    // Retain legacy choices only when upgrading an existing recorder.
                    directory=@"D:\demo";
                    foreach(string name in SoundCapture.Microphones())
                        if(name.IndexOf("GM7",StringComparison.OrdinalIgnoreCase)>=0){Microphone=name;break;}
                    Save(directory,Microphone);
                }
            } catch {Warning="Проверьте папку и микрофон в настройках.";}
        }
        internal static bool IsLocal(string path)
        {
            try {
                if(String.IsNullOrWhiteSpace(path)||path.Length<3||path[1]!=':'||path[2]!='\\')return false;
                var d=new DriveInfo(Path.GetPathRoot(path));
                return d.IsReady && (d.DriveType==DriveType.Fixed||d.DriveType==DriveType.Removable||d.DriveType==DriveType.Ram);
            } catch{return false;}
        }
        internal static void Save(string path,string mic)
        {
            if(!IsLocal(path))throw new IOException("Выберите доступную папку на локальном диске.");
            path=Path.GetFullPath(path);
            Directory.CreateDirectory(path);
            string test=Path.Combine(path,".sc-"+Guid.NewGuid().ToString("N")+".tmp");
            using(FileStream stream=new FileStream(test,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
            Directory.CreateDirectory(root);
            File.WriteAllLines(file,new[]{path,mic});
            directory=path;Microphone=mic;Warning="";
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool GetDiskFreeSpaceEx(string path,out ulong available,out ulong total,out ulong free);
        internal static long Space(string path){
            try {
                while(!Directory.Exists(path)){
                    path=Path.GetDirectoryName(path);
                    if(String.IsNullOrEmpty(path))return 0;
                }
                ulong a,b,c;return GetDiskFreeSpaceEx(path,out a,out b,out c)?(long)a:0;
            }catch{return 0;}
        }
    }

    internal sealed class DevicesDialog:Form
    {
        public DevicesDialog(Keys voiceKey){
            Theme.Dark(this);ShowIcon=false;MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;
            Text="Папка и микрофон";ClientSize=new Size(530,329);
            Controls.Add(new Label{Text="Куда сохранять записи",Font=Theme.Title,Bounds=new Rectangle(23,21,455,28)});
            var path=new TextBox{Text=Recorder.Target,ReadOnly=true,Font=Theme.Body,BackColor=Theme.Tile,ForeColor=Theme.White,
                BorderStyle=BorderStyle.FixedSingle,Bounds=new Rectangle(24,62,362,30),AccessibleName="Папка записей"};
            Controls.Add(path);
            new TileButton("Выбрать…",396,55,110,36,this).Click+=delegate{
                using(var fd=new FolderBrowserDialog{Description="Выберите папку для видеозаписей",SelectedPath=path.Text,ShowNewFolderButton=true})
                    if(fd.ShowDialog(this)==DialogResult.OK)path.Text=fd.SelectedPath;
            };
            var standard=new LinkLabel{Bounds=new Rectangle(23,97,475,23),LinkColor=Theme.Violet,ActiveLinkColor=Theme.Mint,Text="Вернуть папку «Видео\\ShadowClip»"};
            standard.LinkClicked+=delegate{path.Text=Preferences.DefaultFolder();};Controls.Add(standard);
            Controls.Add(new Label{Text="Микрофон",Font=Theme.Title,Bounds=new Rectangle(23,139,446,26)});
            var mic=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,Font=Theme.Strong,BackColor=Theme.Tile,
                ForeColor=Theme.White,Bounds=new Rectangle(24,174,482,36),AccessibleName="Микрофон"};
            Controls.Add(mic);mic.Items.Add("По умолчанию в Windows");
            string selected=Preferences.Microphone;
            try {foreach(var name in SoundCapture.Microphones())mic.Items.Add(name);} catch{}
            if(selected!=""&&!mic.Items.Contains(selected))mic.Items.Add(selected);
            mic.SelectedIndex=selected==""?0:mic.Items.IndexOf(selected);
            Controls.Add(new Label{Text="В режиме «Окно игры» удерживайте "+PushToTalk.Name(voiceKey)+" для записи голоса.\nИзменить кнопку можно в разделе «Горячие клавиши».",ForeColor=Theme.Gray,Font=Theme.Small,Bounds=new Rectangle(23,213,483,44)});
            var cancel=new TileButton("Отмена",234,266,120,40,this){DialogResult=DialogResult.Cancel};
            CancelButton=cancel;
            var save=new TileButton("Сохранить",364,266,142,40,this){Scene=-2};AcceptButton=save;
            save.Click+=delegate{
                try {Preferences.Save(path.Text,mic.SelectedIndex>0?mic.SelectedItem.ToString():"");DialogResult=DialogResult.OK;}
                catch(Exception e){MessageBox.Show(this,e.Message,"Не удалось сохранить настройки");}
            };
        }
    }
}
