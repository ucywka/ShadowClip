using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ShadowClip
{
    internal static class Theme
    {
        public static Color Bg = Color.FromArgb(17,19,25), Tile = Color.FromArgb(29,32,41),
            Border = Color.FromArgb(51,55,67), Hover = Color.FromArgb(40,44,55),
            White = Color.FromArgb(241,243,250), Gray = Color.FromArgb(172,179,199),
            Violet = Color.FromArgb(177,159,255), Selected = Color.FromArgb(48,41,76),
            Red = Color.FromArgb(255,109,119), Mint = Color.FromArgb(89,221,180);
        public static Font Font(int px, bool strong)
        {
            return new Font(strong ? "Segoe UI Semibold" : "Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel);
        }
        public static readonly Font Small=Font(13,false), Body=Font(14,false), Strong=Font(15,true),
            Title=Font(17,true), Logo=Font(22,true), Time=new Font("Consolas",31,FontStyle.Bold,GraphicsUnit.Pixel);
        public static void Text(Graphics g,string value,Font f,Color c,int x,int y,int w,int h, bool center=false)
        {
            TextRenderer.DrawText(g,value,f,new Rectangle(x,y,w,h),c,TextFormatFlags.NoPadding |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.VerticalCenter | (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
        public static void Round(Graphics g,Rectangle rect,int r,Color fill,Color edge)
        {
            int d=r*2, x=rect.X,y=rect.Y, u=rect.Right-1-d,v=rect.Bottom-1-d;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(GraphicsPath path=new GraphicsPath())
            {
                path.AddArc(x,y,d,d,180,90); path.AddArc(u,y,d,d,270,90);
                path.AddArc(u,v,d,d,0,90); path.AddArc(x,v,d,d,90,90); path.CloseFigure();
                using(Brush b=new SolidBrush(fill))g.FillPath(b,path);
                using(Pen p=new Pen(edge))g.DrawPath(p,path);
            }
        }
        public static void DrawIcon(Graphics g,int id,int x,int y,Color color)
        {
            GraphicsState old=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(x,y);
            using(Pen p=new Pen(color,1.9f))
            {
                p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                if(id==1 || id==5)
                {
                    g.DrawRectangle(p,1,3,24,16);
                    g.DrawLine(p,13,19,13,23);g.DrawLine(p,8,23,18,23);
                    if(id==1)using(Brush b=new SolidBrush(color))g.FillEllipse(b,10,8,6,6);
                }
                else if(id==2 || id==6)
                {
                    using(GraphicsPath path=new GraphicsPath())
                    {
                        path.AddBezier(1,18,2,7,5,4,9,6);path.AddLine(9,6,17,6);
                        path.AddBezier(17,6,21,4,24,7,25,18);
                        path.AddBezier(25,18,25,24,21,23,17,17);
                        path.AddLine(17,17,9,17);path.AddBezier(9,17,5,23,1,24,1,18);g.DrawPath(p,path);
                    }
                    g.DrawLine(p,6,12,10,12); g.DrawLine(p,8,10,8,14);
                    g.DrawEllipse(p,16,12,1,1);g.DrawEllipse(p,19,9,1,1);
                }
                else if(id==3)
                {
                    g.DrawRectangle(p,1,4,24,18);
                    g.DrawLine(p,3,25,23,1);
                }
                else if(id==4)
                {
                    for(int i=0;i<5;i++){int a=new int[]{3,7,11,6,3}[i];g.DrawLine(p,3+i*5,13-a,3+i*5,13+a);}
                }
                else
                {
                    g.DrawEllipse(p,2,2,22,22);
                    using(Brush b=new SolidBrush(color))g.FillEllipse(b,7,7,12,12);
                }
            }
            g.Restore(old);
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        public static void Dark(Form f)
        {
            f.BackColor=Bg;f.ForeColor=White;f.Font=Body;f.FormBorderStyle=FormBorderStyle.FixedSingle;
            f.AutoScaleMode=AutoScaleMode.None;f.MaximizeBox=false;
            f.HandleCreated+=delegate { int on=1;DwmSetWindowAttribute(f.Handle,20,ref on,4); };
        }
        public static Icon MakeIcon(Color c)
        {
            using(Bitmap b=new Bitmap(32,32))
            {
                using(Graphics g=Graphics.FromImage(b))
                {
                    Round(g,new Rectangle(0,0,32,32),8,Tile,Tile);DrawIcon(g,0,3,3,c);
                }
                IntPtr h=b.GetHicon();
                try { using(Icon i=Icon.FromHandle(h))return (Icon)i.Clone(); }
                finally{ DestroyIcon(h); }
            }
        }
    }

    // One keyboard-accessible native button per scene, with owner-drawn visuals.
    internal class TileButton : Button
    {
        bool hover;
        public int Scene;
        public string Sub="", Key="";
        public bool Active;
        public TileButton(string title,int x,int y,int width,int h,Control owner)
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            Text=title; AccessibleName=title;Bounds=new Rectangle(x,y,width,h);Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Font=Theme.Strong;
            owner.Controls.Add(this);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;g.Clear(Theme.Bg);
            Color bg=Active?Theme.Selected:hover?Theme.Hover:Theme.Tile;
            Color edge=Active?Theme.Violet:hover?Theme.Gray:Theme.Border;
            if(Scene==-2)bg=!Enabled?Theme.Border:hover?Color.FromArgb(200,190,255):Theme.Violet;
            if(Scene==-1)
            {
                bg=!Enabled?Theme.Border:hover?Color.FromArgb(255,132,142):Theme.Red;
                edge=bg;
            }
            Theme.Round(g,ClientRectangle,Scene>0?13:10,bg,Focused&&ShowFocusCues?Theme.White:edge);
            if(Scene>0)
            {
                Color accent=Active?Theme.Violet:Theme.Gray;
                Theme.DrawIcon(g,Scene,20,Height/2-13,accent);
                int y=(Height-77)/2;
                Theme.Text(g,Text,Theme.Title,Theme.White,63,y+14,Width-168,25);
                Theme.Text(g,Sub,Theme.Small,Active?Theme.White:Theme.Gray,63,y+41,Width-72,22);
                if(Key.Length>0)
                {
                    int w=Math.Min(102,TextRenderer.MeasureText(Key,Theme.Small).Width+10);
                    Theme.Round(g,new Rectangle(Width-w-13,y+14,w,24),6,Theme.Bg,Theme.Border);
                    Theme.Text(g,Key,Theme.Small,accent,Width-w-13,y+14,w,24,true);
                }
            }
            else if(Scene==-1)
            {
                Color fg=Enabled?Theme.Bg:Theme.Gray;
                int left=(Width-TextRenderer.MeasureText(Text,Theme.Title).Width-20)/2;
                using(Brush b=new SolidBrush(fg))
                {
                    if(Active)g.FillRectangle(b,left,Height/2-7,14,14);
                    else g.FillEllipse(b,left,Height/2-7,14,14);
                }
                Theme.Text(g,Text,Theme.Title,fg,left+24,0,Width-left-24,Height);
                Theme.Text(g,Key,Theme.Strong,fg,Width-138,0,130,Height,true);
            }
            else if(Scene==-2)Theme.Text(g,Text,Theme.Strong,Enabled?Theme.Bg:Theme.Gray,0,0,Width,Height,true);
            else Theme.Text(g,Text,Theme.Body,!Enabled?Theme.Gray:Active?Theme.Violet:Theme.White,0,0,Width,Height,true);
        }
    }

    internal sealed class MainWindow : Form
    {
        internal static readonly string[] Titles={"Запись и остановка","Основной экран","Окно игры","Чёрный экран","Только звук","Только экран","Только окно"};
        static readonly string[] Descriptions={"","Системный звук и микрофон","","Без изображения и звука",
            "Системный звук и микрофон","Без звука и микрофона","Без звука и микрофона"};
        const int W=780,H=608;
        readonly Recorder rec;
        readonly TileButton[] buttons=new TileButton[7];
        readonly bool[] bound=new bool[7];
        readonly ToolStripMenuItem[] items=new ToolStripMenuItem[7];
        readonly TileButton previewToggle,trim,devices,openFolder,hotkeys,chooseWindow;
        readonly string windowFile=Path.Combine(Preferences.SettingsDirectory,"window.ini");
        readonly ToolStripMenuItem chooseFromTray=new ToolStripMenuItem("Выбрать окно…");
        bool WindowMode {get{return rec.Mode==2||rec.Mode==6;}}
        int PanelWidth {get{return preview?W:Math.Max(W,ClientSize.Width);}}
        TrimWindow editor;
        string codec="";
        readonly TileButton resolution;
        readonly ContextMenuStrip sizes=new ContextMenuStrip();
        readonly ToolStripMenuItem fit=new ToolStripMenuItem("Вписать целиком с полями");
        readonly ToolStripMenuItem fill=new ToolStripMenuItem("Заполнить с обрезкой краёв");
        string SizeFile {get{return Path.Combine(Path.GetDirectoryName(file),"resolution.ini");}}
        readonly Icon normal=Theme.MakeIcon(Theme.Violet),live=Theme.MakeIcon(Theme.Red);
        readonly NotifyIcon tray=new NotifyIcon();
        readonly Timer timer=new Timer();
        readonly ToolTip hint=new ToolTip();
        readonly string file=Path.Combine(Preferences.SettingsDirectory,"keys.ini");
        readonly Label notice=new Label();
        readonly PictureBox picture=new PictureBox();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        Keys[] keys=DefaultKeys();
        bool preview,exitPending,editing,wasRecording;
        string warning="",saveError="";
        int lastMode;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);

        internal static Keys[] DefaultKeys()
        {
            Keys[] defaults=new Keys[7];defaults[0]=Keys.F6;
            for(int i=1;i<7;i++)defaults[i]=Keys.Control|(Keys)((int)Keys.F1+i-1);
            return defaults;
        }
        internal static string NameOf(Keys k)
        {
            if(k==Keys.None)return "";
            Keys key=k&Keys.KeyCode;
            string name=key>=Keys.D0&&key<=Keys.D9?((int)key-(int)Keys.D0).ToString():key.ToString();
            return ((k&Keys.Control)!=0?"Ctrl+": "")+((k&Keys.Shift)!=0?"Shift+": "")+((k&Keys.Alt)!=0?"Alt+": "")+name;
        }
        public MainWindow(Recorder recorder)
        {
            rec=recorder;Theme.Dark(this);DoubleBuffered=true;StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;ResizeRedraw=true;
            Text="ShadowClip";Icon=normal;ClientSize=new Size(W,H);
            MinimumSize=SizeFromClientSize(ClientSize);
            LoadOptions();
            rec.WindowSource=ShadowClip.WindowTarget.Load(windowFile);
            try {
                bool crop;
                rec.Format=VideoFormat.Load(SizeFile,out crop);
                rec.CropToFill=crop;
            }
            catch {saveError="Не удалось загрузить разрешение.";}
            resolution=new TileButton("",193,20,123,36,this){Active=true};
            sizes.ShowImageMargin=true;sizes.Font=Theme.Body;sizes.RenderMode=ToolStripRenderMode.System;
            var wide=new ToolStripMenuItem("16:9    Широкий");
            var classic=new ToolStripMenuItem("4:3      Классический");
            sizes.Items.Add(wide);sizes.Items.Add(classic);
            foreach(var format in VideoFormat.All) {
                var choice=new ToolStripMenuItem(format.Dimensions){Tag=format};
                choice.Click+=delegate(object sender,EventArgs e) {
                    ChangeResolution((VideoFormat)((ToolStripMenuItem)sender).Tag,rec.CropToFill,true);
                };
                (format.IsClassic?classic:wide).DropDownItems.Add(choice);
            }
            sizes.Items.Add(new ToolStripSeparator());
            sizes.Items.Add(fit);sizes.Items.Add(fill);
            fit.Click+=delegate {ChangeResolution(rec.Format,false,true);};
            fill.Click+=delegate {ChangeResolution(rec.Format,true,true);};
            ChangeResolution(rec.Format,rec.CropToFill,false);
            resolution.Click+=delegate {if(!rec.Recording)sizes.Show(resolution,new Point(0,resolution.Height+3));};
            openFolder=new TileButton("Открыть папку",446,20,136,36,this);
            openFolder.Click+=delegate { OpenFolder(); };
            hotkeys=new TileButton("Горячие клавиши",592,20,164,36,this);
            hotkeys.Click+=delegate { Configure(); };
            devices=new TileButton("Папка и микрофон",257,179,176,34,this);
            devices.Click+=delegate {ConfigureDevices();};
            trim=new TileButton("Обрезать клип",443,179,152,34,this){Active=true};
            trim.Click+=delegate { OpenTrim(); };
            previewToggle=new TileButton("Предпросмотр",605,179,151,34,this);
            previewToggle.Click+=delegate { SetPreview(!preview);Save(); };
            for(int i=1;i<=6;i++)
            {
                int n=i;
                buttons[i]=new TileButton(Titles[i],24+((i-1)%2)*372,226+((i-1)/2)*87,360,77,this);
                buttons[i].Scene=i;buttons[i].Sub=Descriptions[i];
                buttons[i].Click+=delegate {
                    bool again=rec.Mode==n;
                    SelectMode(n);
                    if(WindowMode && (again || (!rec.Recording && rec.WindowSource.Handle==IntPtr.Zero)))
                        PickWindow();
                };
            }
            UpdateVoiceLabel();
            chooseWindow=new TileButton("Выбрать окно…",24,486,156,35,this){Active=true};
            chooseWindow.Click+=delegate {PickWindow();};
            notice.Bounds=new Rectangle(25,486,730,38);notice.TextAlign=ContentAlignment.MiddleLeft;
            notice.ForeColor=Theme.Gray;notice.Font=Theme.Small;notice.AutoEllipsis=true;notice.UseMnemonic=false;
            Controls.Add(notice);
            buttons[0]=new TileButton("Начать запись",24,531,732,53,this);buttons[0].Scene=-1;
            buttons[0].Click+=delegate { Toggle(); };
            picture.Bounds=new Rectangle(782,163,384,216);
            picture.BackColor=Color.Black;picture.SizeMode=PictureBoxSizeMode.Zoom;Controls.Add(picture);
            menu.Items.Add("Открыть ShadowClip",null,delegate { Restore(); });
            menu.Items.Add(new ToolStripSeparator());
            for(int i=0;i<=6;i++)
            {
                int n=i;items[i]=new ToolStripMenuItem(Titles[i]);
                items[i].Click+=delegate { if(n==0)Toggle();else SelectMode(n); };
                menu.Items.Add(items[i]);if(i==0)menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add(new ToolStripSeparator());
            chooseFromTray.Click+=delegate {Restore();PickWindow();};
            menu.Items.Add(chooseFromTray);
            menu.Items.Add("Папка записей",null,delegate { OpenFolder(); });
            menu.Items.Add("Выход",null,delegate { Close(); });
            tray.Icon=normal;tray.Text="ShadowClip";tray.ContextMenuStrip=menu;
            tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)Restore();};
            timer.Tick+=delegate {
                if(Program.Reopen!=null && Program.Reopen.WaitOne(0) && !editing)Restore();
                if(rec.Recording||wasRecording||exitPending)RefreshInfo();
            };
            Shown+=delegate {
                tray.Visible=true;Bind();SetPreview(preview);RefreshInfo();timer.Start();
            };
            Resize+=delegate {
                bool minimized=WindowState==FormWindowState.Minimized;
                rec.PreviewEnabled=preview&&!minimized;
                if(minimized)ClearPicture();
                else {ArrangeRecording();RefreshInfo();}
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(rec.Recording || (editor!=null && editor.IsExporting))
                {
                    e.Cancel=true;exitPending=true;
                    if(rec.Recording&&!rec.Stopping)rec.Stop();
                    if(editor!=null && editor.IsExporting)Text="Завершение экспорта…   ·   ShadowClip";
                }
                else if(editor!=null)editor.Close();
            };
            FormClosed+=delegate { Unbind(); };
            SelectMode(rec.Mode);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                timer.Dispose();tray.Visible=false;tray.Dispose();menu.Dispose();sizes.Dispose();
                hint.Dispose();ClearPicture();normal.Dispose();live.Dispose();
            }
            base.Dispose(disposing);
        }
        void Restore(){Show();WindowState=FormWindowState.Normal;Activate();rec.PreviewEnabled=preview;RefreshInfo();}
        void ChangeResolution(VideoFormat format,bool crop,bool persist)
        {
            if(rec.Recording)return;
            rec.Format=format;rec.CropToFill=crop;
            resolution.Text=format.Aspect+"  ·  "+format.Height+"p  ▾";
            resolution.AccessibleName="Формат записи "+format.Aspect+", "+format.Dimensions;
            fit.Checked=!crop;fill.Checked=crop;
            hint.SetToolTip(resolution,resolution.AccessibleName+"\n"+(crop?fill.Text:fit.Text));
            for(int i=0;i<2;i++) {
                var group=(ToolStripMenuItem)sizes.Items[i];
                group.Checked=format.IsClassic==(i==1);
                foreach(ToolStripMenuItem item in group.DropDownItems)item.Checked=item.Tag==format;
            }
            if(persist) {
                try {format.Save(SizeFile,crop);}
                catch {MessageBox.Show(this,"Формат выбран до закрытия программы. Не удалось сохранить настройки.","ShadowClip");}
                ClearPicture();ArrangeRecording();
            }
            Invalidate();
        }
        void OpenFolder()
        {
            try { Directory.CreateDirectory(Recorder.Target);Process.Start(new ProcessStartInfo(Recorder.Target){UseShellExecute=true}); }
            catch(Exception e){MessageBox.Show(this,e.Message,"Папка записей");}
        }
        void ClearPicture()
        {
            Image old=picture.Image;picture.Image=null;if(old!=null)old.Dispose();
        }
        void ArrangeRecording()
        {
            if(WindowState==FormWindowState.Minimized)return;
            int w=PanelWidth,h=Math.Max(H,ClientSize.Height),extra=w-W;
            SuspendLayout();
            try {
                openFolder.Left=446+extra;hotkeys.Left=592+extra;
                devices.Left=257+extra;trim.Left=443+extra;previewToggle.Left=605+extra;
                int column=(w-60)/2;
                for(int i=1;i<=6;i++){
                    int row=(i-1)/2,y=226+row*(h-347)/3;
                    int bottom=226+(row+1)*(h-347)/3-10;
                    buttons[i].Bounds=new Rectangle(24+(i-1)%2*(column+12),y,column,bottom-y);
                }
                ArrangeSource(w,h);
                buttons[0].Bounds=new Rectangle(24,h-77,w-48,53);
                if(preview){
                    int width=Math.Max(1,ClientSize.Width-W-26);
                    int height=Math.Min(h-188,Math.Max(1,width*rec.OutputHeight/rec.OutputWidth));
                    picture.Bounds=new Rectangle(W+2,(h-height)/2-25,width,height);
                }
            } finally { ResumeLayout(false); }
            Invalidate();
        }
        void ArrangeSource(int w,int h)
        {
            bool show=WindowMode;
            chooseWindow.Visible=show;chooseFromTray.Available=show;
            chooseWindow.Bounds=new Rectangle(24,h-122,156,35);
            int x=show?193:25;
            notice.Bounds=new Rectangle(x,h-122,w-x-25,35);
        }
        void SetPreview(bool on)
        {
            preview=on;previewToggle.Active=on;previewToggle.Text=on?"Скрыть просмотр":"Предпросмотр";
            rec.PreviewEnabled=on&&Visible&&WindowState!=FormWindowState.Minimized;picture.Visible=on;
            Rectangle work=Screen.FromControl(this).WorkingArea;
            int maxWidth=Math.Max(W,work.Width-24);
            int oldWidth=ClientSize.Width;
            MinimumSize=SizeFromClientSize(new Size(on?Math.Min(1060,maxWidth):W,H));
            if(WindowState==FormWindowState.Normal) {
                if(on&&oldWidth<1190)ClientSize=new Size(Math.Min(1190,maxWidth),ClientSize.Height);
                if(!on&&oldWidth==Math.Min(1190,maxWidth))ClientSize=new Size(W,ClientSize.Height);
                if(Right>work.Right)Left=Math.Max(work.Left,work.Right-Width);
            }
            ArrangeRecording();
            if(!on)ClearPicture();Invalidate();
        }
        void LoadOptions()
        {
            rec.Mode=1;
            try {
                if(!File.Exists(file))return;
                string[] lines=File.ReadAllLines(file);if(lines.Length<9)return;
                int m=int.Parse(lines[0]);rec.Mode=Math.Max(1,Math.Min(6,m));preview=lines[1]=="1";
                Keys[] k=new Keys[7];for(int i=0;i<7;i++)k[i]=(Keys)int.Parse(lines[i+2]);keys=k;
                int voice;
                if(lines.Length>=10&&int.TryParse(lines[9],out voice))rec.VoiceKey=(Keys)voice;
            }catch{saveError="Не удалось загрузить настройки.";}
        }
        void Save()
        {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string[] lines=new string[10];lines[0]=rec.Mode.ToString();lines[1]=preview?"1":"0";
                for(int i=0;i<7;i++)lines[i+2]=((int)keys[i]).ToString();
                lines[9]=((int)rec.VoiceKey).ToString();
                File.WriteAllLines(file,lines);saveError="";
            }catch{saveError="Не удалось сохранить настройки.";}
        }
        void Unbind()
        {
            for(int i=0;i<7;i++)if(bound[i]){UnregisterHotKey(Handle,510+i);bound[i]=false;}
        }
        void Bind()
        {
            var failed=new List<string>();
            for(int i=0;i<7;i++)
            {
                Keys k=keys[i];
                uint mods=0x4000u|((k&Keys.Alt)!=0?1u:0)|((k&Keys.Control)!=0?2u:0)|((k&Keys.Shift)!=0?4u:0);
                if(k!=Keys.None)
                {
                    bound[i]=RegisterHotKey(Handle,510+i,mods,(uint)(k&Keys.KeyCode));
                    if(!bound[i])failed.Add(NameOf(k));
                }
                buttons[i].Key=bound[i]?NameOf(k):"";buttons[i].Invalidate();
                hint.SetToolTip(buttons[i],Titles[i]+"   "+buttons[i].Key);
                items[i].ShortcutKeyDisplayString=buttons[i].Key;
            }
            warning=failed.Count==0?"":"Заняты клавиши "+string.Join(", ",failed)+". Назначьте другие.";
        }
        void OpenTrim()
        {
            if(editing||exitPending)return;
            if(editor!=null){
                if(editor.WindowState==FormWindowState.Minimized)editor.WindowState=FormWindowState.Normal;
                editor.Activate();return;
            }
            try{
                editor=new TrimWindow(rec.LastCompleted,rec,Toggle);
                editor.FormClosed+=delegate {editor=null;};
                editor.Show();RefreshInfo();
            }catch(Exception e){if(editor!=null)editor.Dispose();editor=null;MessageBox.Show(this,e.Message,"Обрезка клипа");}
        }
        void PickWindow()
        {
            if(!WindowMode||rec.Stopping||editing||exitPending)return;
            editing=true;
            try{
                var target=rec.ConnectedWindow??rec.WindowSource;
                if(!target.IsCurrent())target=target.Reconnect()??target;
                using(var dialog=new WindowPicker(target)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK || dialog.Selected==null)return;
                    rec.WindowSource=dialog.Selected;
                    ClearPicture();
                    try{rec.WindowSource.Save(windowFile);saveError="";}
                    catch{saveError="Выбор окна действует до закрытия программы. Не удалось сохранить настройки.";}
                }
            }catch(Exception e){MessageBox.Show(this,e.Message,"Выбор окна");}
            finally{editing=false;RefreshInfo();Invalidate();}
        }
        void ConfigureDevices()
        {
            if(rec.Recording||editing||exitPending)return;
            editing=true;
            try{
                using(var dialog=new DevicesDialog(rec.VoiceKey)){
                    if(dialog.ShowDialog(this)==DialogResult.OK && editor!=null)editor.UpdateRecent();
                }
            }catch(Exception e){MessageBox.Show(this,e.Message,"Папка и микрофон");}
            finally{editing=false;RefreshInfo();Invalidate();}
        }
        void UpdateVoiceLabel()
        {
            buttons[2].Sub="Звук приложения и голос по "+PushToTalk.Name(rec.VoiceKey);
            buttons[2].Invalidate();
        }
        void Configure()
        {
            editing=true;Unbind();
            try{
                using(var dialog=new KeyDialog(keys,rec.VoiceKey))
                {
                    if(dialog.ShowDialog(this)==DialogResult.OK){
                        keys=dialog.KeysList;rec.VoiceKey=dialog.VoiceKey;UpdateVoiceLabel();Save();
                    }
                }
            }finally{editing=false;Bind();RefreshInfo();}
        }
        protected override void WndProc(ref Message msg)
        {
            if(msg.Msg==0x312&&!editing)
            {
                int n=msg.WParam.ToInt32()-510;
                if(n>=0&&n<7){if(n==0)Toggle();else SelectMode(n);return;}
            }
            base.WndProc(ref msg);
        }
        void Toggle()
        {
            if(rec.Stopping||exitPending||editing)return;
            try{
                if(rec.Recording)rec.Stop();else {ClearPicture();if(editor!=null)editor.PauseForRecord();rec.Start();}
            }catch(Exception e){MessageBox.Show(this,e.Message,"Запись");}
            RefreshInfo();
        }
        void SelectMode(int m)
        {
            if(rec.Mode!=m){rec.Mode=m;ClearPicture();Save();}
            ArrangeSource(PanelWidth,Math.Max(H,ClientSize.Height));
            for(int i=1;i<=6;i++){buttons[i].Active=items[i].Checked=i==m;buttons[i].Invalidate();}
            RefreshInfo();
        }
        static string SizeText(long n)
        {
            if(n<0)return "—";
            if(n>=1073741824L)return (n/1073741824.0).ToString("0.#")+" ГБ";
            return (n/1048576.0).ToString("0.#")+" МБ";
        }
        string Elapsed()
        {
            TimeSpan t=rec.Duration;
            return ((int)t.TotalHours).ToString("00")+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");
        }
        string Mic()
        {
            int mode=rec.Mode;
            if(mode==2)return rec.Recording&&rec.MicActive?"Микрофон включён":"Голос по "+PushToTalk.Name(rec.VoiceKey);
            if(mode==1||mode==4)return rec.Recording?(rec.MicActive?"Микрофон включён":"Микрофон неактивен"):"С микрофоном";
            return "Без микрофона";
        }
        void RefreshInfo()
        {
            bool recording=rec.Recording,stopping=rec.Stopping;
            trim.Enabled=!exitPending;
            chooseWindow.Enabled=chooseFromTray.Enabled=!stopping&&!exitPending;
            devices.Enabled=!recording&&!exitPending;
            resolution.Enabled=!recording;
            if(editor!=null)editor.UpdateRecording(Elapsed());
            if(exitPending&&!recording&&(editor==null||!editor.IsExporting)){timer.Stop();Close();return;}
            if(codec!=rec.EncoderLabel){codec=rec.EncoderLabel;Invalidate(new Rectangle(320,12,124,50));}
            timer.Interval=(Visible && recording)?(preview?175:300):500;
            string action=stopping?"Сохранение…":recording?"Остановить запись":"Начать запись";
            buttons[0].Active=recording;buttons[0].Text=items[0].Text=action;buttons[0].Enabled=items[0].Enabled=!stopping;
            if(buttons[0].AccessibleName!=action)buttons[0].AccessibleName=action;
            if(wasRecording!=recording||lastMode!=rec.Mode)
            {
                Icon=tray.Icon=recording?live:normal;
                wasRecording=recording;lastMode=rec.Mode;
                Text=(recording?"● Запись   ·   ":"")+"ShadowClip";
            }
            string issue=!string.IsNullOrEmpty(rec.Error)?rec.Error:!string.IsNullOrEmpty(rec.Status)?rec.Status:warning!=""?warning:saveError;
            string tip=(recording?"Запись  "+Elapsed():"ShadowClip")+"   ·   "+Titles[rec.Mode];
            if(tray.Text!=tip)tray.Text=tip;
            if(!Visible||WindowState==FormWindowState.Minimized)return;
            if(issue=="")issue=Preferences.Warning;
            string path=rec.FilePath;
            string message=!string.IsNullOrEmpty(issue)?issue:!recording&&!string.IsNullOrEmpty(path)?"Сохранено в "+path:
                WindowMode?"":
                recording?"Режим можно сменить во время записи. Видео сохранится в одном файле.":"Папка записей   "+Recorder.Target;
            if(WindowMode) {
                var source=rec.ConnectedWindow??rec.WindowSource;
                string label=source.ToString();
                if(hint.GetToolTip(chooseWindow)!=label)hint.SetToolTip(chooseWindow,label);
                if(label.Length>58)label=label.Substring(0,57)+"…";
                message="Источник   ·   "+label+(String.IsNullOrEmpty(message)?"":"\n"+message);
            }
            if(notice.Text!=message){notice.Text=message;hint.SetToolTip(notice,message.Length>60?message:"");}
            notice.ForeColor=string.IsNullOrEmpty(issue)?Theme.Gray:Theme.Red;
            if(preview&&recording)
            {
                Bitmap pic=rec.TakePreview();
                if(pic!=null){ClearPicture();picture.Image=pic;}
            }
            else if(picture.Image!=null)ClearPicture();
            Invalidate(new Rectangle(20,72,PanelWidth-40,106));
            if(preview)Invalidate(new Rectangle(picture.Left,picture.Bottom,picture.Width,91));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            int w=PanelWidth;
            if(e.ClipRectangle.Top<72)
            {
                Theme.DrawIcon(g,0,24,26,Theme.Violet);
                Theme.Text(g,"ShadowClip",Theme.Logo,Theme.White,60,17,145,40);
                Theme.Text(g,"30 FPS / "+rec.EncoderLabel,Theme.Small,Theme.Gray,323,18,120,40,true);
            }
            if(e.ClipRectangle.IntersectsWith(new Rectangle(20,72,w-40,96)))
            {
                Theme.Round(g,new Rectangle(24,73,w-48,94),14,Theme.Tile,Theme.Border);
                bool active=rec.Recording;Color state=active?Theme.Red:Theme.Mint;
                using(Brush b=new SolidBrush(state))g.FillEllipse(b,45,95,9,9);
                Theme.Text(g,active?(rec.Stopping?"Сохранение":"Идёт запись"):"Готово",Theme.Body,state,62,86,142,24);
                Theme.Text(g,Elapsed(),Theme.Time,Theme.White,42,110,156,40);
                string[] values={SizeText(rec.FileSize),SizeText(rec.FreeBytes),rec.Dropped.ToString()};
                string[] captions={"Размер","Свободно","Пропуски"};
                for(int i=0;i<3;i++)
                {
                    int pos=214+i*110+(w-W)*(i+1)/5;
                    Theme.Text(g,captions[i],Theme.Small,Theme.Gray,pos,87,107,24);
                    Theme.Text(g,values[i],Theme.Title,i==2&&rec.Dropped>0?Theme.Red:Theme.White,pos,112,107,36);
                }
                Color mic=active&&rec.MicActive?Theme.Mint:Theme.Gray;
                int micX=554+(w-W)*4/5;
                Theme.Text(g,Preferences.Microphone==""?"Микрофон Windows":Preferences.Microphone,Theme.Small,Theme.Gray,micX,87,w-micX-36,24);
                using(Brush b=new SolidBrush(mic))g.FillEllipse(b,micX,126,8,8);
                Theme.Text(g,Mic(),Theme.Body,mic,micX+16,112,w-micX-36,36);
            }
            if(e.ClipRectangle.Bottom>178)
                Theme.Text(g,"Режим записи",Theme.Title,Theme.White,24,179,300,35);
            if(preview)
            {
                Rectangle p=picture.Bounds;
                Theme.Text(g,"Предпросмотр",Theme.Title,Theme.White,p.Left,p.Top-59,p.Width,42,true);
                Theme.Text(g,rec.Recording?Titles[rec.Mode]:"Появится во время записи",Theme.Strong,Theme.Gray,p.Left,p.Bottom+9,p.Width,44,true);
                Theme.Text(g,rec.OutputWidth+" × "+rec.OutputHeight+"    ·    30 FPS    ·    H.264",Theme.Body,Theme.Gray,p.Left,p.Bottom+57,p.Width,29,true);
            }
        }
    }
    internal sealed class KeyDialog : Form
    {
        public readonly Keys[] KeysList;
        public Keys VoiceKey {get; private set;}
        readonly TextBox[] fields=new TextBox[8];
        readonly Label error=new Label();
        public KeyDialog(Keys[] keys,Keys voiceKey=PushToTalk.Default)
        {
            Theme.Dark(this); Text="Горячие клавиши"; MinimizeBox=false; ShowIcon=false;
            StartPosition=FormStartPosition.CenterParent; ClientSize=new Size(536,555);
            KeysList=(Keys[])keys.Clone();
            VoiceKey=PushToTalk.IsValid(voiceKey)?voiceKey:PushToTalk.Default;
            var intro=new Label();
            intro.Bounds=new Rectangle(24,18,488,45);intro.ForeColor=Theme.Gray;
            intro.Text="Выберите поле и нажмите новое сочетание. Delete снимает привязку для записи или смены режима.";
            Controls.Add(intro);
            for(int i=0;i<fields.Length;i++)
            {
                int n=i;
                bool voice=i==7;
                int y=66+42*i+(voice?12:0);
                Label label=new Label();
                label.Text=voice?"Голос в «Окне игры»":MainWindow.Titles[i];
                label.Font=Theme.Strong;label.TextAlign=ContentAlignment.MiddleLeft;
                label.Bounds=new Rectangle(24,y,256,32);Controls.Add(label);
                TextBox t=fields[i]=new TextBox();
                t.ReadOnly=true;t.TextAlign=HorizontalAlignment.Center;t.BorderStyle=BorderStyle.FixedSingle;
                t.ForeColor=Theme.Violet;t.BackColor=Theme.Tile;t.Font=Theme.Title;t.AccessibleName=label.Text;
                t.Bounds=new Rectangle(291,y+2,221,32);Controls.Add(t);
                if(voice)
                {
                    t.MouseDown+=delegate(object sender,MouseEventArgs e)
                    {
                        if(e.Button==MouseButtons.XButton1)VoiceKey=Keys.XButton1;
                        else if(e.Button==MouseButtons.XButton2)VoiceKey=Keys.XButton2;
                        else if(e.Button==MouseButtons.Middle)VoiceKey=Keys.MButton;
                        else return;
                        t.Focus();UpdateFields();
                    };
                    t.KeyDown+=delegate(object sender,KeyEventArgs e)
                    {
                        if(e.KeyCode==Keys.Tab||e.KeyCode==Keys.Escape)return;
                        e.SuppressKeyPress=true;
                        if(e.KeyCode==Keys.Delete||e.KeyCode==Keys.Back)VoiceKey=PushToTalk.Default;
                        else if(PushToTalk.IsValid(e.KeyData))VoiceKey=e.KeyData;
                        else {error.Text="Выберите одну клавишу без Ctrl, Shift и Alt.";return;}
                        UpdateFields();
                    };
                    continue;
                }
                t.KeyDown+=delegate(object sender,KeyEventArgs e)
                {
                    if(e.KeyCode==Keys.Tab||e.KeyCode==Keys.Escape)return;
                    e.SuppressKeyPress=true;e.Handled=true;
                    Keys k=e.KeyCode;
                    if(k==Keys.Menu||k==Keys.ControlKey||k==Keys.ShiftKey||k==Keys.LWin||k==Keys.RWin)return;
                    if(k==Keys.Delete||k==Keys.Back)KeysList[n]=Keys.None;
                    else if(k==Keys.F12||k==Keys.Return||(k==Keys.F4&&e.Alt))
                    {error.Text="Эта клавиша зарезервирована.";return;}
                    else if(e.Modifiers==Keys.None&&(k<Keys.F1||k>Keys.F24))
                    {error.Text="Выберите F-клавишу или сочетание с Ctrl, Shift или Alt.";return;}
                    else KeysList[n]=e.KeyData;
                    UpdateFields();
                };
            }
            Controls.Add(new Label{Bounds=new Rectangle(24,409,488,44),ForeColor=Theme.Gray,Font=Theme.Small,
                Text="Для голоса нажмите одну клавишу или кликните в поле боковой кнопкой мыши либо колёсиком. Delete вернёт X (Ч)."});
            error.ForeColor=Theme.Red;error.Bounds=new Rectangle(24,453,488,40);Controls.Add(error);
            new TileButton("Сбросить",24,494,125,40,this).Click+=delegate {
                Array.Copy(MainWindow.DefaultKeys(),KeysList,7);VoiceKey=PushToTalk.Default;UpdateFields();
            };
            TileButton cancel=new TileButton("Отмена",242,494,126,40,this);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            TileButton ok=new TileButton("Сохранить",380,494,132,40,this);ok.Active=true;
            ok.Click+=delegate {if(UpdateFields())DialogResult=DialogResult.OK;};
            UpdateFields();
        }
        bool UpdateFields()
        {
            error.Text="";HashSet<Keys> used=new HashSet<Keys>();
            fields[7].Text=PushToTalk.Name(VoiceKey);
            for(int i=0;i<7;i++)
            {
                Keys k=KeysList[i];fields[i].Text=k==Keys.None?"—":MainWindow.NameOf(k);
                if(k!=Keys.None&&!used.Add(k))error.Text="Выберите разные сочетания. Повторяется "+MainWindow.NameOf(k)+".";
                if(PushToTalk.Conflicts(VoiceKey,k))error.Text="Клавиша голоса уже используется для действия «"+MainWindow.Titles[i]+"».";
            }
            return error.Text=="";
        }
    }
}
