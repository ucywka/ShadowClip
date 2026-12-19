using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Threading;
using System.Diagnostics;
using Player=System.Windows.Controls.MediaElement;
using State=System.Windows.Controls.MediaState;

namespace ShadowClip
{
    internal sealed partial class TrimWindow:Form
    {
        const double MinLength=0.034;
        readonly Player movie=new Player { LoadedBehavior=State.Manual,UnloadedBehavior=State.Manual,
            ScrubbingEnabled=true,IsMuted=true,Stretch=System.Windows.Media.Stretch.Uniform };
        readonly ElementHost display=new ElementHost();
        readonly ClipBar bar=new ClipBar();
        readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=33};
        readonly TextBox begin,finish;
        readonly TileButton choose,latest,play,watch,save,markIn,markOut,reset;
        readonly Label file,clock,length,status;
        readonly ComboBox speed=new ComboBox();
        double rate=1;
        readonly Panel tools=new Panel();
        string source="",recent="";
        bool ready,playing,selection,closeAfter;
        ClipExport job;
        int progress;
        double minimum {get{return Math.Min(MinLength,bar.Total);}}
        readonly Recorder recorder;
        readonly TileButton capture;
        string lastSuccess="";
        bool wasCapturing;
        public bool IsExporting {get{return job!=null;}}
        public void PauseForRecord(){Pause();}
        bool CurrentFile(string path)
        {
            return recorder!=null && recorder.Recording && String.Equals(recorder.FilePath,path,StringComparison.OrdinalIgnoreCase);
        }
        public void UpdateRecent()
        {
            recent="";
            try {
                FileInfo found=null;
                foreach(var f in new DirectoryInfo(Recorder.Target).EnumerateFiles("*.mp4")) {
                    if(!CurrentFile(f.FullName)&&f.Length>0&&!f.Name.StartsWith(".")&&(found==null||f.LastWriteTimeUtc>found.LastWriteTimeUtc))found=f;
                }
                if(found!=null)recent=found.FullName;
            }catch{}
            latest.Enabled=File.Exists(recent)&&job==null;
        }
        public void UpdateRecording(string elapsed)
        {
            if(recorder==null||IsDisposed)return;
            bool running=recorder.Recording;
            if(!running&&lastSuccess!=recorder.LastCompleted && !String.IsNullOrEmpty(recorder.LastCompleted)){
                recent=lastSuccess=recorder.LastCompleted;latest.Enabled=File.Exists(recent)&&job==null;
            }
            bool report=wasCapturing&&!running && recorder.Error!="";
            wasCapturing=running;
            if(report)MessageBox.Show(this,recorder.Error,"Ошибка записи");
            string action=recorder.Stopping?"Сохранение…":running?"■  "+elapsed:"Начать запись";
            capture.Text=capture.AccessibleName=action;
            capture.Enabled=!recorder.Stopping;
            capture.Active=running;
            Text=(running?"● Запись   ·   ":"")+"ShadowClip   ·   Обрезка клипа";
        }
        public TrimWindow(string last,Recorder active=null,Action toggle=null)
        {
            recorder=active;
            Theme.Dark(this); Text="ShadowClip   ·   Обрезка клипа"; ShowIcon=false;
            FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;
            StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(922,644);
            MinimumSize=SizeFromClientSize(new Size(922,624));
            DoubleBuffered=true; KeyPreview=true; AllowDrop=true;
            LabelAt("Обрезка клипа",24,14,187,38,Theme.Logo,Theme.White);
            file=LabelAt("Перетащите видео сюда",212,17,186,32,Theme.Body,Theme.Gray);
            capture=new TileButton("Начать запись",403,15,157,36,this){Visible=recorder!=null};
            capture.Click+=delegate {if(toggle!=null)toggle();};
            latest=new TileButton("Последняя запись",570,15,160,36,this);
            choose=new TileButton("Открыть видео",740,15,158,36,this){Active=true};
            file.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            capture.Anchor=latest.Anchor=choose.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            recent=lastSuccess=last;
            if(!File.Exists(recent)||CurrentFile(recent))UpdateRecent();
            latest.Enabled=File.Exists(recent);
            latest.Click+=delegate {LoadVideo(recent);};
            choose.Click+=delegate {Choose();};

            var empty=LabelAt("Выберите «Открыть видео» или «Последняя запись»",24,68,592,333,Theme.Title,Theme.Gray);
            empty.TextAlign=ContentAlignment.MiddleCenter;empty.BackColor=Color.FromArgb(8,10,14);
            display.Bounds=empty.Bounds;display.BackColor=Color.Black;
            display.TabStop=false;display.Child=movie;display.AccessibleName="Видео";Controls.Add(display);display.BringToFront();display.Visible=false;
            display.Anchor=empty.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            movie.MediaOpened+=delegate{
                if(movie.Source==null||job!=null||IsDisposed)return;
                movie.Pause();
                if(!movie.NaturalDuration.HasTimeSpan || movie.NaturalDuration.TimeSpan.TotalSeconds<0.034 || movie.NaturalVideoWidth<1){
                    Failed();return;
                }
                ready=true;movie.IsMuted=false;
                bar.Total=Math.Round(movie.NaturalDuration.TimeSpan.TotalSeconds,3);
                bar.LeftTime=0;bar.RightTime=bar.Total;
                EnableTools();Seek(0); ShowRange();Hint();
            };
            movie.MediaFailed+=delegate{if(!IsDisposed && movie.Source!=null)Failed();};
            movie.MediaEnded+=delegate {if(ready){Pause();Seek(selection?bar.RightTime:bar.Total);}};
            movie.MouseLeftButtonDown+=delegate {TogglePlay();};
            tools.Bounds=new Rectangle(636,68,262,333);tools.BackColor=Theme.Tile;
            Controls.Add(tools);
            // Keep the time fields together, vertically centred beside the preview.
            tools.Anchor=AnchorStyles.Right;
            LabelAt("Начало",16,9,215,26,Theme.Strong,Theme.Violet,tools);
            begin=TimeField(39,"Начало фрагмента");
            markIn=new TileButton("Задать начало   [ I ]",16,80,230,34,tools);
            LabelAt("Конец",16,122,215,26,Theme.Strong,Theme.Violet,tools);
            finish=TimeField(152,"Конец фрагмента");
            markOut=new TileButton("Задать конец   [ O ]",16,193,230,34,tools);
            LabelAt("Итог",16,240,110,26,Theme.Body,Theme.Gray,tools);
            length=LabelAt("—",126,240,120,26,Theme.Strong,Theme.Mint,tools);
            length.TextAlign=ContentAlignment.MiddleRight;
            reset=new TileButton("Весь ролик",16,282,230,33,tools);
            markIn.Click+=delegate{Mark(1);};markOut.Click+=delegate{Mark(2);};
            reset.Click+=delegate{Pause();bar.LeftTime=0;bar.RightTime=bar.Total;ShowRange();Seek(0);Hint();};
            play=new TileButton("▶   Пуск",24,417,111,37,this);
            play.Click+=delegate{TogglePlay();};
            clock=LabelAt("00:00:00.000  /  00:00:00.000",148,416,288,39,Theme.Strong,Theme.White);
            clock.TextAlign=ContentAlignment.MiddleCenter;
            watch=new TileButton("Смотреть отрезок",445,417,171,37,this){Active=true};
            watch.Click+=delegate {if(playing&&selection)Pause();else if(ApplyInputs()){Seek(bar.LeftTime);Play(true);}};
            var speedLabel=LabelAt("Скорость ×",636,417,108,37,Theme.Strong,Theme.White);
            speed.Bounds=new Rectangle(746,422,152,32);
            speed.Font=Theme.Title;speed.BackColor=Theme.Tile;speed.ForeColor=Theme.White;
            speed.FlatStyle=FlatStyle.Flat;speed.DropDownStyle=ComboBoxStyle.DropDown;
            speed.MaxDropDownItems=10;speed.MaxLength=12;speed.AccessibleName="Скорость от 0,25 до 8";
            speed.Items.AddRange(new object[]{"0,25","0,5","0,75","1","1,5","2","3","4","8"});
            speed.Text="1";Controls.Add(speed);
            speed.TextChanged+=delegate{if(ready && job==null){Pause();UpdateSpeed();Hint();}};
            speed.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter || (e.KeyCode==Keys.Escape && !speed.DroppedDown)){
                    e.SuppressKeyPress=true;
                    if(e.KeyCode==Keys.Escape)speed.Text="1";
                    if(UpdateSpeed())play.Focus();
                }
            };
            bar.Bounds=new Rectangle(24,465,874,83);Controls.Add(bar);
            bar.MoveTo=delegate(int action,double value){
                if(!ready||job!=null)return;
                Pause();
                if(action==1)bar.LeftTime=Math.Min(value,bar.RightTime-minimum);
                if(action==2)bar.RightTime=Math.Max(value,bar.LeftTime+minimum);
                ShowRange();Seek(action==1?bar.LeftTime:action==2?bar.RightTime:value);Hint();
            };
            status=LabelAt("Оригинал останется без изменений.",24,561,590,60,Theme.Body,Theme.Gray);
            save=new TileButton("Сохранить отрезок",636,566,262,50,this){Scene=-2};
            play.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
            watch.Anchor=speed.Anchor=speedLabel.Anchor=save.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
            clock.Anchor=bar.Anchor=status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            save.Click+=delegate {if(job!=null)CancelJob();else SaveClip();};
            tick.Tick+=delegate{
                if(job!=null){if(!closeAfter)Note("Сохранение видео   "+progress+" %",Theme.Mint);return;}
                if(!playing||!ready)return;
                double t=movie.Position.TotalSeconds;
                if(selection&&t>=bar.RightTime){Pause();Seek(bar.RightTime);}
                else Head(t);
            };
            DragEnter+=delegate(object sender,DragEventArgs e){
                if(job==null && e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;
            };
            DragDrop+=delegate(object sender,DragEventArgs e){
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files!=null && files.Length>0 && job==null)LoadVideo(files[0]);
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(job!=null){e.Cancel=true;closeAfter=true;CancelJob();}
                else {ready=false;tick.Stop();movie.Close();movie.Source=null;}
            };
            EnableTools();
        }
        Label LabelAt(string text,int x,int y,int w,int h,Font font,Color color,Control parent=null)
        {
            parent=parent??this;
            var l=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),AutoEllipsis=true,
                ForeColor=color,Font=font,TextAlign=ContentAlignment.MiddleLeft,BackColor=parent.BackColor};
            parent.Controls.Add(l);return l;
        }
        TextBox TimeField(int y,string name)
        {
            var field=new TextBox{AccessibleName=name,Bounds=new Rectangle(16,y,230,34),Font=Theme.Logo,
                TextAlign=HorizontalAlignment.Center,BorderStyle=BorderStyle.FixedSingle,
                ForeColor=Theme.White,BackColor=Theme.Bg,MaxLength=16};
            field.Enter+=delegate {Pause();field.SelectAll();};
            field.Leave+=delegate {if(ready && job==null)ApplyInputs();};
            field.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.KeyCode==Keys.Enter){
                    e.SuppressKeyPress=true;
                    if(ApplyInputs()){Seek(field==begin?bar.LeftTime:bar.RightTime);play.Focus();}
                }
                if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;ShowRange();Hint();play.Focus();}
            };
            tools.Controls.Add(field);return field;
        }
        void Note(string text,Color color){status.Text=text;status.ForeColor=color;}
        void Hint(){
            if(rate==0){Note("Введите скорость от 0,25 до 8, до трёх знаков после запятой.",Theme.Red);return;}
            Note("Выберите скорость или введите свою от 0,25 до 8×.\n← →   Шаг 0,1 с     ·     Пробел   Пауза     ·     I / O   Границы",Theme.Gray);}
        void EnableTools()
        {
            bool busy=job!=null;
            foreach(Control c in new Control[]{begin,finish,watch,play,bar,markIn,markOut,reset,speed})c.Enabled=ready&&!busy;
            save.Enabled=ready||busy;choose.Enabled=!busy;latest.Enabled=!busy&&File.Exists(recent);
            save.Text=save.AccessibleName=busy?"Отменить сохранение":"Сохранить отрезок";
        }
        void Failed()
        {
            ready=false;playing=false;tick.Stop();movie.Close();movie.Source=null;
            display.Visible=false;EnableTools();
            Note("Не удалось открыть видео. Проверьте файл и наличие видеокодека Windows. Поддерживаются записи ShadowClip в MP4.",Theme.Red);
        }
        void Choose()
        {
            Pause();
            using(var fd=new OpenFileDialog{Title="Выберите видео для обрезки",Filter="Видеофайлы|*.mp4;*.mov;*.m4v;*.mkv;*.webm;*.avi",
                CheckFileExists=true,RestoreDirectory=true,InitialDirectory=String.IsNullOrEmpty(source)?Recorder.Target:Path.GetDirectoryName(source)})
                if(fd.ShowDialog(this)==DialogResult.OK)LoadVideo(fd.FileName);
        }
        internal void LoadVideo(string path)
        {
            if(job!=null)return;
            if(CurrentFile(path)){Note("Этот файл ещё записывается. Откройте завершённый ролик.",Theme.Red);return;}
            try {
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if(!File.Exists(path) || path.StartsWith(@"\\") || Array.IndexOf(new[]{".mp4",".m4v",".mov",".avi",".mkv",".webm"},ext)<0){
                    Note("Выберите видео на локальном диске.",Theme.Red);return;
                }
                Pause();ready=false;movie.Close();movie.Source=null;
                speed.Text="1";rate=movie.SpeedRatio=1;
                source=Path.GetFullPath(path);file.Text=Path.GetFileName(source);
                bar.Total=bar.LeftTime=bar.Head=bar.RightTime=0;
                ShowRange();Head(0);EnableTools();
                display.Visible=true;Note("Открываю видео…",Theme.Gray);
                movie.IsMuted=true;movie.Source=new Uri(source,UriKind.Absolute);movie.Play();
            }catch{Failed();}
        }
        void ShowRange()
        {
            begin.Text=ClipTime.Print(bar.LeftTime);finish.Text=ClipTime.Print(bar.RightTime);
            UpdateSpeed();bar.Invalidate();
        }
        bool UpdateSpeed()
        {
            string value=speed.Text.Trim().Replace(',','.');
            bool valid=double.TryParse(value,System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,out rate) && rate>=.25 && rate<=8 &&
                (value.IndexOf('.')<0 || value.Length-value.IndexOf('.')<=4);
            speed.ForeColor=valid?Theme.White:Theme.Red;
            double span=bar.RightTime-bar.LeftTime;
            length.Text=valid?ClipTime.Print(span>0?Math.Max(1.0/30,span/rate):0):"—";
            if(!valid){rate=0;Hint();}
            return valid;
        }
        bool ApplyInputs()
        {
            if(!ready)return false;
            if(begin.Text==ClipTime.Print(bar.LeftTime)&&finish.Text==ClipTime.Print(bar.RightTime))return true;
            double a,b;
            if(!ClipTime.Parse(begin.Text,out a)||!ClipTime.Parse(finish.Text,out b)||b-a<minimum-0.00001||b>bar.Total+0.00001) {
                Note("Укажите начало раньше конца, в пределах ролика. Например, 00:01:20.500 или 80,5 секунды.",Theme.Red);
                return false;
            }
            bar.LeftTime=a;bar.RightTime=b;ShowRange();Hint();return true;
        }
        void Head(double t)
        {
            bar.Head=Math.Min(bar.Total,Math.Max(0,t));bar.Invalidate();
            clock.Text=ClipTime.Print(bar.Head)+"  /  "+ClipTime.Print(bar.Total);
        }
        void Seek(double t)
        {
            Pause();Head(t);movie.Position=TimeSpan.FromSeconds(Math.Min(bar.Head,Math.Max(0,bar.Total-.001)));
        }
        void Mark(int action)
        {
            Pause();
            if(action==1 && bar.Head<=bar.RightTime-minimum)bar.LeftTime=bar.Head;
            else if(action==2 && bar.Head>=bar.LeftTime+minimum)bar.RightTime=bar.Head;
            else {Note("Начало должно быть раньше конца. Измените позицию на шкале.",Theme.Red);return;}
            ShowRange();Hint();
        }
        void Pause()
        {
            if(!playing)return;
            playing=false;tick.Stop();movie.Pause();
            play.Text=play.AccessibleName="▶   Пуск";watch.Text=watch.AccessibleName="Смотреть отрезок";
        }
        void Play(bool part)
        {
            if(!ready||job!=null)return;
            if(!UpdateSpeed())return;
            selection=part;playing=true;movie.Play();movie.SpeedRatio=rate;
            movie.Position=TimeSpan.FromSeconds(bar.Head);
            tick.Interval=33;tick.Start();
            play.Text=play.AccessibleName="Ⅱ   Пауза";
            watch.Text=watch.AccessibleName=part?"Пауза отрезка":"Смотреть отрезок";
        }
        void TogglePlay()
        {
            if(!ready||job!=null)return;
            if(playing){Pause();return;}
            if(bar.Head>=bar.Total-.005)Seek(0);
            Play(false);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(job==null && ready && !speed.ContainsFocus && !begin.Focused && !finish.Focused) {
                if(key==Keys.Space){TogglePlay();return true;}
                if(key==Keys.I || key==Keys.O){Mark(key==Keys.I?1:2);return true;}
                if(key==Keys.Left || key==Keys.Right){Seek(bar.Head+(key==Keys.Left?-.1:.1));return true;}
            }
            return base.ProcessCmdKey(ref msg,key);
        }
        void CancelJob()
        {
            if(job==null)return;
            tick.Stop();Note("Отмена сохранения…",Theme.Gray);job.Cancel();
        }
        void SaveClip()
        {
            Pause();
            if(!ApplyInputs()||!UpdateSpeed())return;
            string dest;
            using(var sd=new SaveFileDialog { Filter="Видео MP4|*.mp4",AddExtension=true,DefaultExt="mp4",RestoreDirectory=true,
                Title="Сохранить отрезок в новый файл",InitialDirectory=Path.GetDirectoryName(source),OverwritePrompt=false,
                FileName=Path.GetFileNameWithoutExtension(source)+" — клип "+DateTime.Now.ToString("HH-mm-ss")+".mp4"}) {
                if(sd.ShowDialog(this)!=DialogResult.OK)return;
                dest=sd.FileName;
            }
            ExportTo(dest);
        }
        void ExportTo(string dest)
        {
            if(File.Exists(dest)||Path.GetExtension(dest).ToLowerInvariant()!=".mp4"||dest.StartsWith(@"\\"))
                {Note("Укажите новое имя с расширением .mp4 на локальном диске. Существующие файлы защищены.",Theme.Red);return;}
            string src=source;double start=bar.LeftTime,end=bar.RightTime,exportRate=rate;
            var worker=new ClipExport();job=worker;progress=0;
            EnableTools();tick.Interval=150;tick.Start();
            new Thread(delegate(){
                string error=null;bool cancelled=false;
                try {worker.Run(src,dest,start,end,delegate(int p){Interlocked.Exchange(ref progress,p);},exportRate);}
                catch(OperationCanceledException){cancelled=true;}
                catch(Exception ex){error=ex.Message;}
                BeginInvoke((Action)delegate{
                    tick.Stop();job=null;EnableTools();
                    if(closeAfter){Close();return;}
                    if(cancelled)Note("Сохранение отменено. Оригинал не изменён.",Theme.Gray);
                    else if(error!=null)Note(error,Theme.Red);
                    else Note("Клип сохранён\n"+dest,Theme.Mint);
                });
            }){IsBackground=false,Name="ShadowClip export"}.Start();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) {tick.Dispose();movie.Close();}
            base.Dispose(disposing);
        }
    }
}
