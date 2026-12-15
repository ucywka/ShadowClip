using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ShadowClip
{
    internal sealed class WindowPicker : Form
    {
        readonly WindowTarget active;
        readonly TextBox search=new TextBox();
        readonly ListBox windows=new ListBox();
        readonly Label count=new Label(),empty=new Label(),note=new Label();
        readonly TileButton choose;
        List<WindowTarget> available=new List<WindowTarget>();
        const string AudioHint="В режиме «Окно игры» записывается звук всего приложения, включая другие вкладки.\nВ режиме «Только окно» звук и микрофон отключены.";
        public WindowTarget Selected {get; private set;}

        public WindowPicker(WindowTarget active)
        {
            this.active=active;
            Theme.Dark(this);Text="Окно игры";ShowIcon=false;MinimizeBox=false;
            StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(654,552);
            Controls.Add(new Label{Text="Выберите окно",Font=Theme.Logo,Bounds=new Rectangle(23,16,391,37)});
            count.Bounds=new Rectangle(426,16,204,34);count.TextAlign=ContentAlignment.MiddleRight;
            count.ForeColor=Theme.Gray;Controls.Add(count);
            const string filter="Поиск по заголовку, программе или PID";
            Controls.Add(new Label{Text=filter,Bounds=new Rectangle(23,59,464,22),ForeColor=Theme.Gray});
            search.AccessibleName=filter;search.BackColor=Theme.Tile;search.ForeColor=Theme.White;
            search.Font=Theme.Title;search.BorderStyle=BorderStyle.FixedSingle;
            search.Bounds=new Rectangle(24,87,448,32);Controls.Add(search);
            var reload=new TileButton("Обновить   F5",484,83,146,36,this);

            windows.AccessibleName="Открытые окна";windows.BorderStyle=BorderStyle.None;
            windows.BackColor=Theme.Bg;windows.ForeColor=Theme.White;
            windows.DrawMode=DrawMode.OwnerDrawFixed;windows.IntegralHeight=false;windows.ItemHeight=49;
            windows.Bounds=new Rectangle(24,130,606,294);windows.FormattingEnabled=true;
            windows.Format+=delegate(object sender,ListControlConvertEventArgs e) {
                var target=(WindowTarget)e.ListItem;
                e.Value=target.Title+" · "+Details(target);
            };
            windows.DrawItem+=DrawWindow;
            Controls.Add(windows);
            empty.Bounds=windows.Bounds;empty.TextAlign=ContentAlignment.MiddleCenter;
            empty.ForeColor=Theme.Gray;empty.BackColor=Theme.Tile;Controls.Add(empty);empty.BringToFront();
            note.Bounds=new Rectangle(23,431,607,49);note.Font=Theme.Small;
            note.TextAlign=ContentAlignment.MiddleLeft;Controls.Add(note);
            var cancel=new TileButton("Отмена",314,490,132,40,this){DialogResult=DialogResult.Cancel};
            choose=new TileButton("Выбрать окно",458,490,172,40,this){Scene=-2,Enabled=false};
            CancelButton=cancel;AcceptButton=choose;
            choose.Click+=delegate {Confirm();};
            reload.Click+=delegate {RefreshWindows();};
            windows.SelectedIndexChanged+=delegate {
                choose.Enabled=windows.SelectedIndex>=0;
                if(choose.Enabled){note.Text=AudioHint;note.ForeColor=Theme.Gray;}
            };
            windows.MouseDoubleClick+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left&&windows.IndexFromPoint(e.Location)==windows.SelectedIndex)Confirm();
            };
            search.TextChanged+=delegate {Filter(windows.SelectedItem as WindowTarget);};
            search.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if((e.KeyCode!=Keys.Down&&e.KeyCode!=Keys.Up)||windows.Items.Count==0)return;
                int index=windows.SelectedIndex;
                windows.SelectedIndex=index<0?0:Math.Min(windows.Items.Count-1,Math.Max(0,index+(e.KeyCode==Keys.Up?-1:1)));
                e.SuppressKeyPress=true;
            };
            RefreshWindows();
            ActiveControl=search;
        }

        static bool Same(WindowTarget a,WindowTarget b)
        {
            return a!=null&&b!=null&&a.Handle!=IntPtr.Zero&&a.Handle==b.Handle&&a.Pid==b.Pid;
        }

        static string Details(WindowTarget target)
        {
            return target.Exe+"   ·   PID "+target.Pid+(target.IsMinimized?"   ·   Свёрнуто":"");
        }

        void DrawWindow(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0||e.Index>=windows.Items.Count)return;
            var target=(WindowTarget)windows.Items[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0,current=Same(target,active);
            var g=e.Graphics;var r=e.Bounds;
            Theme.Round(g,new Rectangle(r.X,r.Y+1,r.Width,r.Height-3),8,
                selected?Theme.Selected:Theme.Tile,selected?Theme.Violet:Theme.Border);
            using(var pen=new Pen(selected?Theme.Violet:Theme.Gray,1.5f))g.DrawEllipse(pen,r.X+15,r.Y+16,14,14);
            if(selected)using(var b=new SolidBrush(Theme.Violet))g.FillEllipse(b,r.X+18,r.Y+19,8,8);
            int width=r.Width-(current?149:58);
            Theme.Text(g,target.Title,Theme.Strong,Theme.White,r.X+43,r.Y+3,width,22);
            Theme.Text(g,Details(target),Theme.Small,Theme.Gray,r.X+43,r.Y+24,width,20);
            if(current)Theme.Text(g,"Текущее",Theme.Small,Theme.Mint,r.Right-98,r.Y,88,46,true);
        }

        void RefreshWindows()
        {
            var previous=windows.SelectedItem as WindowTarget;
            try {available=ShadowClip.WindowTarget.ListWindows();}
            catch {
                available.Clear();Filter(null);
                empty.Text="Не удалось получить список окон. Нажмите «Обновить».";
                return;
            }
            Filter(previous??active);
        }

        void Filter(WindowTarget previous)
        {
            string query=search.Text.Trim();
            windows.BeginUpdate();
            try {
                windows.Items.Clear();
                int index=-1;
                foreach(WindowTarget target in available) {
                    if(query.Length>0&&target.Title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0&&
                        target.Exe.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0&&
                        !target.Pid.ToString().Contains(query))continue;
                    if(Same(target,previous))index=windows.Items.Count;
                    windows.Items.Add(target);
                }
                if(index<0&&query.Length>0&&windows.Items.Count==1)index=0;
                windows.SelectedIndex=index;
            } finally { windows.EndUpdate(); }
            count.Text="Найдено окон   "+windows.Items.Count;
            empty.Text=available.Count==0?"Откройте игру или программу и нажмите «Обновить».":"Ничего не найдено. Измените запрос.";
            empty.Visible=windows.Items.Count==0;windows.Enabled=windows.Items.Count>0;
            choose.Enabled=windows.SelectedIndex>=0;
            note.Text=AudioHint;note.ForeColor=Theme.Gray;
        }

        void Confirm()
        {
            var target=windows.SelectedItem as WindowTarget;
            if(target==null)return;
            if(!target.IsCurrent()){
                RefreshWindows();
                windows.ClearSelected();
                note.ForeColor=Theme.Red;note.Text="Окно больше недоступно. Выберите другое окно из обновлённого списка.";
                return;
            }
            Selected=target;DialogResult=DialogResult.OK;
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(keyData==Keys.F5){RefreshWindows();return true;}
            if(keyData==(Keys.Control|Keys.F)){search.Focus();search.SelectAll();return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
    }
}
