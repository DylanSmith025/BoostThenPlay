using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameBoost {
    public static class Theme {
        public static readonly Color Rail=Color.FromArgb(17,25,38), RailText=Color.FromArgb(235,243,252), RailMuted=Color.FromArgb(166,185,207);
        public static readonly Color Canvas=Color.FromArgb(12,18,28), Surface=Color.FromArgb(22,33,50), Ink=Color.FromArgb(235,243,252), Muted=Color.FromArgb(171,190,212);
        public static readonly Color Accent=Color.FromArgb(117,223,247), Hover=Color.FromArgb(165,236,251), Pressed=Color.FromArgb(78,197,227);
        public static readonly Color Line=Color.FromArgb(103,126,153), Divider=Color.FromArgb(52,72,97), Soft=Color.FromArgb(34,51,74), Disabled=Color.FromArgb(27,39,57);
        public static readonly Color AccentInk=Color.FromArgb(9,29,42), Success=Color.FromArgb(136,228,182), ErrorText=Color.FromArgb(255,168,164);
        internal const string AddProcessText="手动添加游戏进程";
        public static void ConfigureGameResults(ListView list,Func<InstalledGame,bool> needsProcess,Action changed) {
            list.BackColor=Surface;
            list.ForeColor=Ink;
            list.OwnerDraw=true;
            list.DrawColumnHeader+=(s,e)=>{
                using(var fill=new SolidBrush(Soft)) e.Graphics.FillRectangle(fill,e.Bounds);
                var text=Rectangle.Inflate(e.Bounds,-6,0);
                TextRenderer.DrawText(e.Graphics,e.Header.Text,list.Font,text,Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            };
            list.DrawItem+=(s,e)=>e.DrawDefault=true;
            list.DrawSubItem+=(s,e)=>e.DrawDefault=true;
            list.Columns.Add("游戏",175);list.Columns.Add("平台",65);
            list.Columns.Add("安装位置",250);list.Columns.Add("游戏进程",180);
            Action<ListViewItem> chooseProcess=row=>{
                var game=row==null?null:row.Tag as InstalledGame;
                if(game==null||!needsProcess(game))return;
                using(var picker=new ProcessFileDialog(()=>game.Folder)) {
                    if(picker.ShowDialog(list.FindForm())!=DialogResult.OK)return;
                    game.ProcessName=picker.SelectedName;
                }
                SetScanProcess(row,false);
                row.Checked=true;
                changed();
            };
            list.MouseClick+=(s,e)=>{
                var hit=list.HitTest(e.Location);
                if(e.Button==MouseButtons.Left&&hit.Item!=null&&hit.Item.SubItems.Count>3&&hit.SubItem==hit.Item.SubItems[3])chooseProcess(hit.Item);
            };
            list.KeyDown+=(s,e)=>{
                var row=list.FocusedItem;
                if(e.KeyCode!=Keys.Enter||row==null||!(row.Tag is InstalledGame)||!needsProcess((InstalledGame)row.Tag))return;
                e.SuppressKeyPress=true;chooseProcess(row);
            };
            bool resizing=false;
            list.ClientSizeChanged+=(s,e)=>{
                int width=list.ClientSize.Width-4;
                if(resizing||width<160)return;
                resizing=true;
                try {
                    int platform=TextRenderer.MeasureText("Steam",list.Font).Width+16;
                    int game=(width-platform)/4;
                    int process=(width-platform)/3;
                    list.Columns[0].Width=game;list.Columns[1].Width=platform;
                    list.Columns[2].Width=width-game-platform-process;list.Columns[3].Width=process;
                } finally {resizing=false;}
            };
        }
        internal static void SetScanProcess(ListViewItem row,bool needsProcess) {
            var game=(InstalledGame)row.Tag;
            row.UseItemStyleForSubItems=false;
            var cell=row.SubItems.Count==3?row.SubItems.Add(""):row.SubItems[3];
            cell.Text=needsProcess?AddProcessText:game.ScannedProcessText;
            cell.ForeColor=needsProcess?Accent:Ink;
            row.ToolTipText=game.Name+"\n"+game.Folder+"\n游戏进程："+game.ScannedProcessText;
        }
        public static Panel Footer() {
            return new Panel { Dock=DockStyle.Bottom,Height=76,Padding=new Padding(24,16,24,16),BackColor=Surface };
        }
        public static FlowLayoutPanel ButtonGroup(DockStyle side,params Button[] buttons) {
            var group=new FlowLayoutPanel { Dock=side,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,Margin=Padding.Empty };
            for(int i=0;i<buttons.Length;i++) {
                var button=buttons[i];button.Dock=DockStyle.None;button.Height=44;
                button.Margin=new Padding(i==0?0:8,0,0,0);group.Controls.Add(button);
            }
            return group;
        }
        public static Font Font(float size) { return Font(size,false); }
        public static Font Font(float size,bool bold) { return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point); }
        public static Label Label(string text,float size,bool bold) { return new Label { Text=text,Font=Font(size,bold),ForeColor=bold?Ink:Muted,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent }; }
        public static Button Button(string text,bool primary) {
            var b=new SoftButton(primary) { Text=text,Font=Font(10),BackColor=primary?Accent:Surface,ForeColor=primary?AccentInk:Ink,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Size=new Size(120,44),Margin=new Padding(0,0,8,0),UseVisualStyleBackColor=false };
            b.FlatAppearance.BorderSize=primary?0:1; b.FlatAppearance.BorderColor=Line; b.FlatAppearance.MouseOverBackColor=primary?Hover:Soft; return b;
        }
        public static Icon CreateIcon() {
            using(var resource=typeof(Theme).Assembly.GetManifestResourceStream("launcher.ico"))
            using(var icon=new Icon(resource)) return (Icon)icon.Clone();
        }
        public static void Notice(IWin32Window owner,string title,string message) {
            using(var dialog=new LauncherAlert(title,message))dialog.ShowDialog(owner);
        }
        public static bool Confirm(IWin32Window owner,string title,string message,string action) {
            using(var dialog=new LauncherAlert(title,message,action))return dialog.ShowDialog(owner)==DialogResult.OK;
        }
        public static void Error(IWin32Window owner,Exception error) { RunLog.Write("错误："+error.Message); Notice(owner,"操作未完成",error.Message); }
    }
    public sealed class SoftButton : Button {
        readonly bool primary; bool hover,pressed;
        public SoftButton(bool primary) { this.primary=primary; SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true); }
        public static GraphicsPath Shape(RectangleF r,float radius) {
            float d=radius*2; var p=new GraphicsPath();
            p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90); p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
        }
        protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover=pressed=false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed=true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed=false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(Parent==null?Theme.Canvas:Parent.BackColor); e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            Color fill=!Enabled?Theme.Disabled:primary?(pressed?Theme.Pressed:hover?Theme.Hover:Theme.Accent):(pressed?Theme.Disabled:hover?Theme.Soft:BackColor);
            using(var shape=Shape(new RectangleF(.5f,.5f,Width-1,Height-1),8)) {
                using(var b=new SolidBrush(fill)) e.Graphics.FillPath(b,shape);
                if(!primary) using(var p=new Pen(Theme.Line)) e.Graphics.DrawPath(p,shape);
            }
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,!Enabled?Theme.Muted:ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if(Focused && ShowFocusCues) using(var shape=Shape(new RectangleF(3,3,Width-7,Height-7),4)) using(var p=new Pen(primary?Theme.AccentInk:Theme.Accent,2)) e.Graphics.DrawPath(p,shape);
        }
    }
    public sealed class Card : Panel {
        public bool Bordered;
        public Card() {
            DoubleBuffered=true;
            SetStyle(ControlStyles.ResizeRedraw,true);
            BackColor=Theme.Surface;
            Padding=new Padding(20);
            Margin=new Padding(0,0,0,16);
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e); e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            if(Bordered) { e.Graphics.Clear(Theme.Canvas); using(var shape=SoftButton.Shape(new RectangleF(.5f,.5f,Width-1,Height-1),10)) { using(var b=new SolidBrush(BackColor)) e.Graphics.FillPath(b,shape); using(var p=new Pen(Theme.Divider)) e.Graphics.DrawPath(p,shape); } }
            else using(var p=new Pen(Theme.Divider)) e.Graphics.DrawLine(p,0,0,Width,0);
        }
    }
    public sealed class GameListBox : ListBox {
        public bool Dark;
        int rowPadding=8,rowGap=2,horizontalPadding=15,accentWidth=3;
        public GameListBox(bool dark) { Dark=dark; DrawMode=DrawMode.OwnerDrawFixed; ItemHeight=58; BorderStyle=BorderStyle.None; IntegralHeight=false; BackColor=dark?Theme.Rail:Theme.Surface; ForeColor=dark?Color.White:Theme.Ink; }
        static int LineHeight(Graphics graphics,Font font) {
            return TextRenderer.MeasureText(graphics,"国Ag",font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Height+(int)Math.Ceiling(2*graphics.DpiY/96f);
        }
        void UpdateItemHeight() {
            using(var graphics=CreateGraphics())
            using(var titleFont=Theme.Font(9.5f,true))
            using(var subtitleFont=Theme.Font(9.5f)) {
                float scale=graphics.DpiY/96f;
                rowPadding=(int)Math.Ceiling(8*scale);rowGap=(int)Math.Ceiling(2*scale);
                horizontalPadding=(int)Math.Ceiling(15*scale);accentWidth=(int)Math.Ceiling(3*scale);
                ItemHeight=Math.Max((int)Math.Ceiling(58*scale),rowPadding*2+LineHeight(graphics,titleFont)+rowGap+LineHeight(graphics,subtitleFont));
            }
            Invalidate();
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e);UpdateItemHeight(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e);if(IsHandleCreated)UpdateItemHeight(); }
        protected override void OnDrawItem(DrawItemEventArgs e) {
            if(e.Index<0 || e.Index>=Items.Count) return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            var profile=Items[e.Index] as LaunchProfile; var game=Items[e.Index] as GameRecord;
            string title=profile!=null?profile.Name:game!=null?game.Title:Convert.ToString(Items[e.Index]);
            string subtitle=profile!=null?(profile.TargetType=="Steam"?"Steam 游戏":profile.TargetType=="Exe"?"本地程序":"只加速"):game!=null?game.Subtitle():"";
            Color background=selected?Theme.Soft:BackColor;
            using(var b=new SolidBrush(background)) e.Graphics.FillRectangle(b,e.Bounds);
            if(selected) using(var b=new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b,e.Bounds.X,e.Bounds.Y+rowPadding,accentWidth,e.Bounds.Height-rowPadding*2);
            using(var titleFont=Theme.Font(9.5f,true))
            using(var subtitleFont=Theme.Font(9.5f)) {
                int titleHeight=LineHeight(e.Graphics,titleFont),subtitleHeight=LineHeight(e.Graphics,subtitleFont);
                int top=e.Bounds.Y+Math.Max(0,(e.Bounds.Height-titleHeight-rowGap-subtitleHeight)/2);
                var titleBounds=new Rectangle(e.Bounds.X+horizontalPadding,top,Math.Max(1,e.Bounds.Width-horizontalPadding*2),titleHeight);
                var subtitleBounds=new Rectangle(titleBounds.X,titleBounds.Bottom+rowGap,titleBounds.Width,subtitleHeight);
                var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping;
                TextRenderer.DrawText(e.Graphics,title,titleFont,titleBounds,Dark&&!selected?Theme.RailText:Theme.Ink,flags);
                TextRenderer.DrawText(e.Graphics,subtitle,subtitleFont,subtitleBounds,Dark&&!selected?Theme.RailMuted:Theme.Muted,flags);
            }
        }
    }
    public sealed class MainForm : Form {
        const int HomeSpacing=12, ManagementButtonWidth=104;
        const float BodySize=10, SectionSize=12;
        readonly SettingsStore store; readonly LauncherSettings settings;
        bool openingEditor; readonly GameListBox profiles=new GameListBox(true);
        readonly Label clientState,statusTitle; readonly RichTextBox log;
        readonly TableLayoutPanel stack;
        readonly Button add,start,only,stop,edit,remove,steam,shortcut,settingsButton;
        readonly CheckBox closeLeiGodAds,minimizeLeiGodAfterPause;
        CancellationTokenSource running; bool busy,installingUpdate,settingsOpen;
        Task<StartupUpdate.Release> pendingUpdateCheck;
        readonly System.Windows.Forms.Timer noticesTimer=new System.Windows.Forms.Timer { Interval=1500 };
        public MainForm(SettingsStore store,LauncherSettings settings,bool checkOnOpen=false) {
            SuspendLayout();
            this.store=store; this.settings=settings;
            Text=Program.DisplayName; ClientSize=new Size(1080,590); MinimumSize=new Size(980,580); StartPosition=FormStartPosition.CenterScreen; BackColor=Theme.Canvas; Font=Theme.Font(10); Icon=Theme.CreateIcon();
            var sidebar=new Panel { Dock=DockStyle.Left,Width=224,BackColor=Theme.Rail,Padding=new Padding(19,9,19,24) };
            var brand=Theme.Label(Program.DisplayName,14,true); brand.Dock=DockStyle.Top; brand.Height=52;brand.ForeColor=Theme.RailText;brand.Padding=new Padding(8,0,0,0);
            var libraryGap=new Panel { Dock=DockStyle.Top,Height=31 };
            var versionLabel=Theme.Label(StartupUpdate.VersionLabel,BodySize,false);
            versionLabel.Dock=DockStyle.Bottom;
            versionLabel.Height=28;
            versionLabel.Padding=new Padding(8,0,0,0);
            versionLabel.ForeColor=Theme.RailMuted;
            clientState=Theme.Label("正在检测加速器…",BodySize,false);
            clientState.Dock=DockStyle.Bottom;clientState.Height=24;clientState.Padding=versionLabel.Padding;
            clientState.ForeColor=Theme.RailMuted;
            settingsButton=Theme.Button("设置",false);
            settingsButton.Click+=(s,e)=>OpenSettings();
            add=Theme.Button("添加游戏",false);
            add.Click+=async(s,e)=>await OpenEditor(null);
            const int libraryButtonGap=10;
            var libraryActions=new TableLayoutPanel {
                Dock=DockStyle.Top,ColumnCount=1,RowCount=3,
                Height=settingsButton.Height+add.Height+2*libraryButtonGap,
                Padding=new Padding(0,0,0,libraryButtonGap)
            };
            libraryActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            libraryActions.RowStyles.Add(new RowStyle(SizeType.Absolute,settingsButton.Height));
            libraryActions.RowStyles.Add(new RowStyle(SizeType.Absolute,libraryButtonGap));
            libraryActions.RowStyles.Add(new RowStyle(SizeType.Absolute,add.Height));
            settingsButton.Dock=add.Dock=DockStyle.Fill;
            settingsButton.Margin=add.Margin=Padding.Empty;
            libraryActions.Controls.Add(settingsButton,0,0);
            libraryActions.Controls.Add(add,0,2);
            profiles.Dock=DockStyle.Fill; profiles.SelectedIndexChanged+=(s,e)=>RefreshSelection();
            sidebar.Controls.Add(profiles); sidebar.Controls.Add(clientState); sidebar.Controls.Add(versionLabel); sidebar.Controls.Add(libraryActions); sidebar.Controls.Add(libraryGap); sidebar.Controls.Add(brand);
            var content=new Panel { Dock=DockStyle.Fill,Padding=new Padding(HomeSpacing) };
            stack=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=Padding.Empty,Padding=Padding.Empty };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); stack.RowStyles.Add(new RowStyle(SizeType.Percent,100)); stack.RowStyles.Add(new RowStyle(SizeType.Absolute,0)); stack.RowStyles.Add(new RowStyle(SizeType.Absolute,0)); stack.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
            var summary=new Card { Dock=DockStyle.Fill,Bordered=true,Padding=new Padding(HomeSpacing),Margin=Padding.Empty };
            var actions=new Panel { Dock=DockStyle.Top,Height=44 };
            start=Theme.Button("加速并启动",true); start.Width=168;start.Font=Theme.Font(11,true);
            start.Click+=async(s,e)=>{if(Selected==null) await OpenEditor(null); else await RunSelected(true);};
            only=Theme.Button("仅加速",false); only.Width=112;only.Click+=async(s,e)=>await RunSelected(false);
            stop=Theme.Button("停止加速",false); stop.Width=112;stop.Click+=async(s,e)=>await StopAcceleration();
            edit=Theme.Button("编辑游戏配置",false); edit.Width=ManagementButtonWidth; edit.Click+=async(s,e)=>await OpenEditor(Selected);
            remove=Theme.Button("移除游戏",false); remove.Width=ManagementButtonWidth; remove.Click+=(s,e)=>RemoveSelected();
            actions.Controls.Add(Theme.ButtonGroup(DockStyle.Left,start,only,stop));
            actions.Controls.Add(Theme.ButtonGroup(DockStyle.Right,edit,remove));
            summary.Controls.Add(actions);
            stack.RowStyles[3].Height=actions.Height+summary.Padding.Vertical;
            var integration=new Card { Dock=DockStyle.Fill,Bordered=true,Padding=new Padding(HomeSpacing),Margin=new Padding(0,0,0,HomeSpacing) };
            var integrationTitle=Theme.Label("启动入口",SectionSize,true); integrationTitle.Dock=DockStyle.Fill;integrationTitle.Margin=Padding.Empty;integrationTitle.TextAlign=ContentAlignment.TopLeft;
            var integrationHint=Theme.Label("Steam 启动项与桌面快捷方式任选其一。已用 Steam 加速时，Sunshine 勿再预加速。",9.5f,false);
            integrationHint.Dock=DockStyle.Fill;integrationHint.Margin=new Padding(0,HomeSpacing/2,0,0);
            var exports=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Margin=Padding.Empty,Padding=Padding.Empty };
            exports.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,160));
            exports.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            steam=Theme.Button("复制 Steam 启动项",false); steam.Click+=(s,e)=>CopySteam();
            shortcut=Theme.Button("创建桌面快捷方式",false); shortcut.Click+=(s,e)=>CreateShortcut();
            var exportButtons=new[]{steam,shortcut};
            var usage=new[]{
                "右键点击需要加速的Steam游戏，选择「属性 → 通用 → 启动选项」，粘贴进去即可。",
                "创建桌面快捷方式，先自动加速再启动游戏。"
            };
            for(int index=0;index<exportButtons.Length;index++) {
                int row=index*2;
                exports.RowStyles.Add(new RowStyle(SizeType.Absolute,35+HomeSpacing));
                var button=exportButtons[index];
                button.Dock=DockStyle.Fill;
                button.Margin=new Padding(0,HomeSpacing/2,19,HomeSpacing/2);
                exports.Controls.Add(button,0,row);
                var help=Theme.Label(usage[index],BodySize,false);
                help.Dock=DockStyle.Fill;
                help.Margin=new Padding(0,HomeSpacing/2,0,HomeSpacing/2);
                exports.Controls.Add(help,1,row);
                if(index==exportButtons.Length-1)continue;
                exports.RowStyles.Add(new RowStyle(SizeType.Absolute,1));
                var separator=new Panel { Dock=DockStyle.Fill,BackColor=Theme.Divider,Margin=new Padding(8,0,8,0) };
                exports.Controls.Add(separator,0,row+1);
                exports.SetColumnSpan(separator,2);
            }
            var exportNote=Theme.Label("移动启动器 EXE 后，请重新复制命令或创建快捷方式。",9.5f,false);exportNote.Dock=DockStyle.Fill;exportNote.Margin=Padding.Empty;
            var integrationLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=Padding.Empty,Margin=Padding.Empty};
            integrationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));integrationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));integrationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,exports.RowStyles.Cast<RowStyle>().Sum(row=>row.Height)));integrationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,22+HomeSpacing/2));integrationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
            integrationLayout.Controls.Add(integrationTitle,0,0);integrationLayout.Controls.Add(exports,0,1);integrationLayout.Controls.Add(integrationHint,0,2);integrationLayout.Controls.Add(exportNote,0,3);integration.Controls.Add(integrationLayout);
            stack.RowStyles[1].Height=integration.Padding.Vertical+integration.Margin.Vertical+integrationLayout.RowStyles.Cast<RowStyle>().Sum(row=>row.Height);

            var adOptions=new Card { Dock=DockStyle.Fill,Bordered=true,Padding=new Padding(HomeSpacing),Margin=new Padding(0,0,0,HomeSpacing) };
            var adLayout=new TableLayoutPanel { Dock=DockStyle.Top,ColumnCount=1,RowCount=5,Margin=Padding.Empty };
            adLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            adLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
            adLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
            adLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,HomeSpacing));
            adLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
            adLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
            closeLeiGodAds=new CheckBox { Text="自动关闭广告",Checked=settings.CloseLeiGodAds,AutoSize=true,
                Anchor=AnchorStyles.Left,ForeColor=Theme.Ink,Font=Theme.Font(BodySize),Margin=Padding.Empty };
            closeLeiGodAds.CheckedChanged+=(s,e)=>SavePauseOption(closeLeiGodAds,ref settings.CloseLeiGodAds);
            minimizeLeiGodAfterPause=new CheckBox { Text="暂停成功后最小化雷神",Checked=settings.MinimizeLeiGodAfterPause,AutoSize=true,
                Anchor=AnchorStyles.Left,ForeColor=Theme.Ink,Font=Theme.Font(BodySize),Margin=Padding.Empty };
            minimizeLeiGodAfterPause.CheckedChanged+=(s,e)=>SavePauseOption(minimizeLeiGodAfterPause,ref settings.MinimizeLeiGodAfterPause);
            var adHelp=Theme.Label("雷神开屏广告可能挡住「暂停时长」按钮。勾选后，启动器会尝试自动关闭广告。",BodySize,false);
            var minimizeHelp=Theme.Label("游戏退出后，确认计时已暂停才收起雷神。暂停失败时，保留窗口供手动操作。",BodySize,false);
            foreach(var help in new[]{adHelp,minimizeHelp}) {
                help.Dock=DockStyle.Fill;
                help.Margin=new Padding(17,0,0,0);
            }
            adLayout.Controls.Add(closeLeiGodAds,0,0);
            adLayout.Controls.Add(adHelp,0,1);
            adLayout.Controls.Add(minimizeLeiGodAfterPause,0,3);
            adLayout.Controls.Add(minimizeHelp,0,4);
            adLayout.Height=(int)adLayout.RowStyles.Cast<RowStyle>().Sum(row=>row.Height);
            adOptions.Controls.Add(adLayout);
            stack.RowStyles[2].Height=adOptions.Padding.Vertical+adOptions.Margin.Vertical+adLayout.Height;
            var status=new Card { Dock=DockStyle.Fill,Bordered=true,Margin=new Padding(0,0,0,HomeSpacing),Padding=new Padding(HomeSpacing) };
            statusTitle=Theme.Label("准备就绪",SectionSize,true); statusTitle.Dock=DockStyle.Top; statusTitle.Height=44; statusTitle.TextAlign=ContentAlignment.TopLeft;
            log=new RichTextBox { Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,BackColor=Theme.Surface,ForeColor=Theme.Muted,ReadOnly=true,Font=Theme.Font(BodySize),DetectUrls=false,WordWrap=true };
            status.Controls.Add(log); status.Controls.Add(statusTitle);
            stack.Controls.Add(status,0,0); stack.Controls.Add(integration,0,1); stack.Controls.Add(adOptions,0,2); stack.Controls.Add(summary,0,3);
            content.Controls.Add(stack); Controls.Add(content); Controls.Add(sidebar);
            Shown+=async(s,e)=>{
                Initialize();
                if(checkOnOpen && await CheckForUpdates(this,null))Close();
            };
            noticesTimer.Tick+=(s,e)=>{foreach(string message in GameExitSupervisor.ReadNotices()) { AddLog(message,false); statusTitle.Text=message; }}; noticesTimer.Start();
            FormClosed+=(s,e)=>noticesTimer.Dispose();
            FormClosing+=(s,e)=>{
                if(installingUpdate) {e.Cancel=true;return;}
                if(running!=null) { running.Cancel(); e.Cancel=true; AddLog("正在取消，请等待当前步骤结束。"); }
            };
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi; ResumeLayout(true);
        }
        LaunchProfile Selected { get { return profiles.SelectedItem as LaunchProfile; } }
        async Task<bool> CheckForUpdates(Form owner,Button trigger) {
            if(busy)return false;
            bool manual=trigger!=null;
            bool installing=false;
            if(manual) {trigger.Enabled=false;trigger.Text="检查中…";}
            var check=pendingUpdateCheck??(pendingUpdateCheck=Task.Run(()=>StartupUpdate.Check()));
            try {
                StartupUpdate.Release release;
                try { release=await check; }
                catch(Exception e) {
                    RunLog.Write("检查更新失败："+e.Message);
                    if(manual&&!owner.IsDisposed)Theme.Notice(owner,"检查更新失败","请稍后重试。");
                    return false;
                }
                if(IsDisposed||owner.IsDisposed||busy||(!manual&&settingsOpen))return false;
                if(release==null) {
                    if(manual)Theme.Notice(owner,"已是最新版本","当前无需更新。");
                    return false;
                }
                using(var dialog=new UpdateDialog(release))
                    if(dialog.ShowDialog(owner)!=DialogResult.OK)return false;

                busy=installingUpdate=installing=true;
                RefreshSelection();
                if(manual)trigger.Text="更新中…";
                FormClosingEventHandler waitForUpdate=(s,e)=>e.Cancel=true;
                if(owner!=this)owner.FormClosing+=waitForUpdate;
                try { await Task.Run(()=>StartupUpdate.StartInstall(Program.Executable,release)); }
                catch(Exception e) { Theme.Error(owner,e);return false; }
                finally { if(owner!=this)owner.FormClosing-=waitForUpdate; }
                return true;
            } finally {
                if(pendingUpdateCheck==check)pendingUpdateCheck=null;
                if(installing) {
                    busy=installingUpdate=false;
                    if(!IsDisposed)RefreshSelection();
                }
                if(manual&&!trigger.IsDisposed) {trigger.Text="检查更新";trigger.Enabled=true;}
            }
        }
        void SavePauseOption(CheckBox option,ref bool setting) {
            if(option.Checked==setting)return;
            bool previous=setting;
            setting=option.Checked;
            try { store.Save(settings); }
            catch(Exception e) {
                setting=previous;
                option.Checked=previous;
                Theme.Error(this,e);
            }
        }
        void Initialize() {
            add.Enabled=false;
            if(!settings.SetupCompleted&&!RunSetup()) {
                RefreshProfiles(null);UpdateClient();AddLog("首次设置尚未完成，点击“设置”继续。");return;
            }
            RefreshProfiles(null); UpdateClient();
            add.Enabled=true;
            if(settings.Profiles.Count==0) AddLog("点击「添加游戏」，搜索名称并保存。雷神账号请直接在雷神客户端登录。");
        }
        void UpdateClient() {
            bool found=File.Exists(settings.ClientPath);
            clientState.Text=found?"加速器已识别":"未识别到加速器";
            clientState.ForeColor=found?Theme.Success:Theme.RailMuted;
        }
        void AddLog(string text) { AddLog(text,true); }
        void AddLog(string text,bool persist) { if(IsDisposed) return; log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"   "+text+Environment.NewLine); log.SelectionStart=log.TextLength; log.ScrollToCaret(); if(persist) RunLog.Write(text); }
        void RefreshProfiles(string id) { profiles.BeginUpdate(); profiles.Items.Clear(); foreach(var p in settings.Profiles) profiles.Items.Add(p); profiles.EndUpdate(); int index=settings.Profiles.FindIndex(p=>p.Id==id); if(index<0 && profiles.Items.Count>0) index=0; profiles.SelectedIndex=index; RefreshSelection(); }
        void RefreshSelection() {
            var p=Selected; bool selected=p!=null;
            foreach(var button in new[]{only,edit,remove})button.Visible=selected;
            start.Text=selected?(p.TargetType=="None"?"开始加速":"加速并启动"):"添加第一款游戏";
            start.Enabled=!busy; foreach(var b in new[]{only,edit,remove,steam,shortcut}) b.Enabled=selected&&!busy;
            stop.Enabled=!busy; closeLeiGodAds.Enabled=minimizeLeiGodAfterPause.Enabled=!busy;
            add.Enabled=!busy; settingsButton.Enabled=!busy; profiles.Enabled=!busy;
        }
        async Task OpenEditor(LaunchProfile profile) {
            if(openingEditor)return;
            openingEditor=true;
            List<GameRecord> catalog;
            string clientPath=settings.ClientPath;
            try { catalog=await Task.Run(()=>Catalog.Load(clientPath)); }
            catch(Exception e) { if(!IsDisposed)Theme.Error(this,e);return; }
            finally { openingEditor=false; }
            if(IsDisposed||Disposing)return;
            using(var dialog=new GameEditor(catalog,profile,settings,AddLocalGames)) if(dialog.ShowDialog(this)==DialogResult.OK) {
                try { var result=dialog.Result; int at=settings.Profiles.FindIndex(p=>p.Id==result.Id); if(at<0) settings.Profiles.Add(result); else settings.Profiles[at]=result; store.Save(settings); RefreshProfiles(result.Id); AddLog("已保存："+result.Name); }
                catch(Exception e) { Theme.Error(this,e); }
            }
        }
        bool AddLocalGames(LocalGameScanPanel scanner) {
            var previousPaths=settings.LibraryPaths;
            var previousProfiles=settings.Profiles;
            var profiles=previousProfiles.ToList();
            foreach(var game in scanner.SelectedGames) {
                if(!GameLibrary.AlreadyAdded(game,profiles))
                    profiles.Add(GameLibrary.Profile(game));
            }
            settings.LibraryPaths=scanner.LibraryPaths;
            settings.Profiles=profiles;
            try { store.Save(settings); }
            catch(Exception e) {
                settings.LibraryPaths=previousPaths;
                settings.Profiles=previousProfiles;
                Theme.Error(scanner.FindForm(),e);
                return false;
            }
            int added=profiles.Count-previousProfiles.Count;
            if(added==0) {
                AddLog("游戏库目录已保存。");
                return true;
            }
            RefreshProfiles(Selected==null?null:Selected.Id);
            AddLog("已从扫描结果添加 "+added+" 款游戏。");
            return true;
        }
        void RemoveSelected() {
            var p=Selected; if(p==null) return;
            if(!Theme.Confirm(this,"移除游戏配置？","将从游戏库移除「"+p.Name+"」，已安装的游戏文件会保留。","移除配置"))return;
            try { settings.Profiles.Remove(p); store.Save(settings); RefreshProfiles(null); } catch(Exception e) { Theme.Error(this,e); }
        }
        void OpenSettings() {
            if(!settings.SetupCompleted){if(RunSetup())Initialize();return;}
            using(var dialog=new ClientSettingsDialog(settings,CheckForUpdates)) {
                DialogResult result;
                settingsOpen=true;
                try { result=dialog.ShowDialog(this); }
                finally { settingsOpen=false; }
                if(dialog.UpdateStaged) {Close();return;}
                if(result!=DialogResult.OK)return;
                settings.ClientPath=dialog.ClientPath; settings.TimeoutSeconds=dialog.Timeout;
                try { store.Save(settings);UpdateClient();AddLog("设置已保存。"); } catch(Exception e) { Theme.Error(this,e); }
            }
        }
        bool RunSetup() {
            using(var dialog=new SetupWizard(settings)) {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
                string previousClient=settings.ClientPath;var previousLibraries=settings.LibraryPaths;var previousProfiles=settings.Profiles;
                settings.ClientPath=dialog.ClientPath;settings.LibraryPaths=dialog.LibraryPaths;settings.SetupCompleted=true;
                settings.Profiles=settings.Profiles.ToList();
                foreach(var profile in dialog.SelectedProfiles)if(!settings.Profiles.Any(p=>p.GameId==profile.GameId||(profile.SteamAppId!=""&&p.SteamAppId==profile.SteamAppId)))settings.Profiles.Add(profile);
                try {store.Save(settings);return true;}
                catch(Exception e){settings.ClientPath=previousClient;settings.LibraryPaths=previousLibraries;settings.Profiles=previousProfiles;settings.SetupCompleted=false;Theme.Error(this,e);return false;}
            }
        }
        async Task StopAcceleration() {
            if(busy)return;
            busy=true;running=new CancellationTokenSource();RefreshSelection();
            try {
                AddLog("手动停止加速：通过图像识别点击雷神顶部“暂停时长”。");
                IProgress<string> progress=new Progress<string>(text=>{statusTitle.Text=text;AddLog(text);});
                string result=await AutoPausePrompt.ShowAsync(this,
                    token=>VisualTimePause.RunManual(settings.ClientPath,progress.Report,token,settings.CloseLeiGodAds),
                    progress.Report,running.Token);
                statusTitle.Text=result;AddLog(result);
            } catch(OperationCanceledException) {statusTitle.Text="手动停止已取消";AddLog("图像暂停已取消，结果未确认。");}
            catch(Exception) {
                statusTitle.Text=PauseFailureDialog.FailureText;
                AddLog(PauseFailureDialog.FailureText);
                PauseFailureDialog.ShowFailure(this,settings.ClientPath);
            }
            finally {running.Dispose();running=null;busy=false;RefreshSelection();}
        }
        async Task RunSelected(bool launch) {
            var p=Selected; if(p==null || busy) return;
            if(!File.Exists(settings.ClientPath)) { OpenSettings(); if(IsDisposed||!File.Exists(settings.ClientPath)) return; }
            busy=true; running=new CancellationTokenSource(); RefreshSelection(); statusTitle.Text="正在准备 · "+p.Name;
            var cancel=Theme.Button("取消启动",false); cancel.Dock=DockStyle.Right; cancel.Width=100; cancel.Click+=(s,e)=>running.Cancel(); statusTitle.Controls.Add(cancel);
            try {
                AddLog((launch?"加速并启动：":"仅加速：")+p.Name);
                var progress=new Progress<string>(text=>{statusTitle.Text=text;AddLog(text);});
                int activeId=await new LeigodProvider().AccelerateAsync(p.GameId,settings.ClientPath,settings.TimeoutSeconds,progress,running.Token,settings.CloseLeiGodAds,IntPtr.Zero);
                running.Token.ThrowIfCancellationRequested();
                bool watchReady=await GameExitSupervisor.PrepareAsync(this,p,activeId,running.Token,expectGame:launch&&p.TargetType!="None");
                running.Token.ThrowIfCancellationRequested();
                if(watchReady) AddLog("退出监控已就绪，游戏退出约 "+GameExitSupervisor.ExitConfirmationSeconds+" 秒后将尝试暂停雷神时长。");
                if(launch && p.TargetType!="None") {
                    GameLaunch.StartProfile(p); AddLog("游戏启动请求已发送，尚未确认游戏进程。");
                    statusTitle.Text="启动请求已发送，等待游戏进程";
                } else statusTitle.Text="加速已连接（仅加速）";
            } catch(OperationCanceledException) { statusTitle.Text="已取消启动"; AddLog("游戏启动已取消；雷神当前加速状态保留。"); }
            catch(Exception e) { statusTitle.Text="启动已停止"; AddLog(e.Message); Theme.Error(this,e); }
            finally { statusTitle.Controls.Remove(cancel); cancel.Dispose(); running.Dispose(); running=null; busy=false; RefreshSelection(); }
        }
        void CopySteam() {
            if(Selected==null) return;
            try { Clipboard.SetText(LaunchCommands.SteamOption(Program.Executable,Selected.Id)); AddLog("Steam 启动项已复制。粘贴到此游戏的「属性 → 通用 → 启动选项」。"); }
            catch(Exception e) { Theme.Error(this,e); }
        }
        void CreateShortcut() {
            var p=Selected;if(p==null)return;
            using(var save=new SaveFileDialog{Title="创建游戏快捷方式",Filter="Windows 快捷方式|*.lnk",FileName=GameShortcuts.FileName(p),InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)}) {
                if(save.ShowDialog(this)!=DialogResult.OK)return;
                try{GameShortcuts.Create(p,Program.Executable,save.FileName);AddLog("桌面快捷方式已创建。");}
                catch(Exception e){Theme.Error(this,e);}
            }
        }
    }
    public sealed class GameEditor : Form {
        readonly List<GameRecord> catalog; readonly LaunchProfile original; readonly GameListBox games=new GameListBox(false); readonly TextBox search,name,steamId,executable,arguments,working,processNames;
        readonly CheckBox pauseOnExit;
        readonly Button chooseRoute;
        readonly ComboBox target; readonly Label count,feedback; readonly Panel steamRow,exeRow,argsRow,workRow;
        bool loading=true; string previousTitle=""; readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer { Interval=220 };
        public LaunchProfile Result;
        public GameEditor(List<GameRecord> catalog,LaunchProfile profile):this(catalog,profile,null,null) {}
        internal GameEditor(List<GameRecord> catalog,LaunchProfile profile,LauncherSettings settings,Func<LocalGameScanPanel,bool> saveLocalGames) {
            SuspendLayout();
            this.catalog=new List<GameRecord>(catalog); original=profile==null?new LaunchProfile():Json.New().Deserialize<LaunchProfile>(Json.New().Serialize(profile));
            if(profile!=null && !this.catalog.Any(g=>g.MatchesId(profile.GameId))) this.catalog.Add(new GameRecord{Id=profile.GameId,Title=profile.GameTitle==""?profile.Name:profile.GameTitle,English=profile.English,SteamAppId=profile.SteamAppId,ProcessName=profile.ProcessName});
            Text=profile==null?"添加游戏":"编辑游戏配置"; ClientSize=new Size(960,656); MinimumSize=new Size(920,630); StartPosition=FormStartPosition.CenterParent; BackColor=Theme.Canvas; Font=Theme.Font(9.5f); Icon=Theme.CreateIcon();
            var footer=Theme.Footer();
            var save=Theme.Button(profile==null?"添加到我的游戏":"保存配置",true); save.Width=164; save.Dock=DockStyle.Right; save.Click+=(s,e)=>SaveProfile(); AcceptButton=save;
            var cancel=Theme.Button("取消",false);cancel.Width=88;cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            feedback=Theme.Label("可用游戏名、拼音或平台搜索。",10,false);
            feedback.Dock=DockStyle.Fill;feedback.AccessibleName="配置提示";
            footer.Controls.Add(feedback);
            var left=new Panel { Dock=DockStyle.Left,Width=344,Padding=new Padding(24,24,24,16),BackColor=Theme.Rail };
            var leftTitle=Theme.Label("选择游戏",18,true); leftTitle.Dock=DockStyle.Top; leftTitle.Height=44;
            search=new TextBox { BackColor=Theme.Surface,ForeColor=Theme.Ink,Dock=DockStyle.Top,Font=Theme.Font(11),AccessibleName="从加速器搜索" };
            var top=new Panel { Dock=DockStyle.Top,Height=88 }; top.Controls.Add(search); top.Controls.Add(leftTitle);
            count=Theme.Label("",10,false); count.Dock=DockStyle.Bottom; count.Height=30;
            games.Dock=DockStyle.Fill; games.SelectedIndexChanged+=(s,e)=>{if(!loading) ApplyGame(games.SelectedItem as GameRecord,true);};
            left.Controls.Add(games);left.Controls.Add(count);
            if(profile!=null) {
                chooseRoute=Theme.Button("去雷神选择区服和节点",false);
                chooseRoute.Name="chooseLeigodRoute";chooseRoute.Dock=DockStyle.Bottom;chooseRoute.Height=35;
                chooseRoute.Click+=(s,e)=>{
                    var game=games.SelectedItem as GameRecord;
                    if(game==null)return;
                    try {LeigodProvider.OpenGameDetail(settings==null?ClientDetection.FindLeigod():settings.ClientPath,game.Id);}
                    catch(Exception error){ShowValidation(error.Message,chooseRoute);}
                };
                left.Controls.Add(chooseRoute);
            }
            left.Controls.Add(top);
            var right=new Panel { Dock=DockStyle.Fill,Padding=new Padding(28,24,24,16) };
            var intro=Theme.Label("怎么启动这款游戏",18,true);intro.Dock=DockStyle.Top;intro.Height=55;
            var fields=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true };
            name=new TextBox(); fields.Controls.Add(Field("配置名称",name));
            target=new ComboBox{DrawMode=DrawMode.OwnerDrawFixed,DropDownStyle=ComboBoxStyle.DropDownList};
            target.DrawItem+=(s,e)=>{
                if(e.Index<0)return;
                bool editing=(e.State&DrawItemState.ComboBoxEdit)!=0;
                bool selected=!editing&&(e.State&DrawItemState.Selected)!=0;
                using(var fill=new SolidBrush(selected?Theme.Soft:Theme.Surface)) e.Graphics.FillRectangle(fill,e.Bounds);
                var text=Rectangle.Inflate(e.Bounds,-3,0);
                TextRenderer.DrawText(e.Graphics,target.GetItemText(target.Items[e.Index]),target.Font,text,Theme.Ink,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                if(!editing)e.DrawFocusRectangle();
            };
            target.Items.AddRange(new object[]{"Steam 游戏","本地程序","只加速，不启动游戏"}); target.SelectedIndex=0; fields.Controls.Add(Field("启动方式",target));
            steamId=new TextBox(); steamRow=Field("Steam App ID",steamId); fields.Controls.Add(steamRow);
            executable=new TextBox(); exeRow=Field("游戏程序",executable); executable.Width=300;
            var browse=Theme.Button("浏览",false); browse.SetBounds(325,24,80,44); browse.Click+=(s,e)=>{using(var open=new OpenFileDialog{Filter="可执行程序|*.exe",Title="选择游戏或启动器"}) if(open.ShowDialog(this)==DialogResult.OK) {executable.Text=open.FileName;working.Text=Path.GetDirectoryName(open.FileName);}}; exeRow.Controls.Add(browse); fields.Controls.Add(exeRow);
            arguments=new TextBox(); argsRow=Field("启动参数（可留空）",arguments); fields.Controls.Add(argsRow);
            working=new TextBox(); workRow=Field("工作目录（可留空）",working); fields.Controls.Add(workRow);
            var pauseRow=new Panel { Width=414,Height=62,Margin=new Padding(0,5,0,2) };
            pauseOnExit=new CheckBox { ForeColor=Theme.Ink, Text="游戏退出后暂停雷神总时长",Checked=original.PauseTimeOnExit,Font=Theme.Font(9.5f),AutoSize=true,Location=new Point(0,4) }; pauseRow.Controls.Add(pauseOnExit);
            var pauseNote=Theme.Label("退出游戏约 "+GameExitSupervisor.ExitConfirmationSeconds+" 秒后尝试暂停计时。",10,false);pauseNote.SetBounds(0,32,400,25);pauseRow.Controls.Add(pauseNote);fields.Controls.Add(pauseRow);
            processNames=new TextBox();var processRow=Field("游戏进程（用于退出检测）",processNames);
            fields.Controls.Add(processRow);processNames.Text=original.ProcessName;
            var detectProcess=Theme.Button("识别运行中游戏",false);
            var chooseProcess=Theme.Button("手动选择 EXE",false);
            var processInputs=new TableLayoutPanel { Location=new Point(0,27),Size=new Size(410,35),
                RowCount=1,ColumnCount=3,Margin=Padding.Empty,Padding=Padding.Empty };
            processInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            processInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,141));
            processInputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,149));
            processInputs.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            processNames.Anchor=AnchorStyles.Left|AnchorStyles.Right;processNames.Margin=new Padding(0,0,12,0);
            detectProcess.Dock=DockStyle.Fill;detectProcess.Margin=Padding.Empty;
            processInputs.Controls.Add(processNames,0,0);processInputs.Controls.Add(detectProcess,1,0);
            chooseProcess.Dock=DockStyle.Fill;chooseProcess.Margin=new Padding(8,0,0,0);
            processInputs.Controls.Add(chooseProcess,2,0);
            processRow.Controls.Add(processInputs);
            var libraries=settings==null||settings.LibraryPaths==null?new List<string>():settings.LibraryPaths.ToList();
            chooseProcess.Click+=(s,e)=>{
                bool local=target.SelectedIndex==1;
                string appId=local?"":steamId.Text.Trim(),exe=local?executable.Text.Trim().Trim('"'):"";
                var selected=local?null:games.SelectedItem as GameRecord;
                using(var picker=new ProcessFileDialog(()=>GameLibrary.InstallFolder(appId,exe,libraries,selected))) {
                    if(picker.ShowDialog(this)!=DialogResult.OK)return;
                    processNames.Text=picker.SelectedName;feedback.ForeColor=Theme.Muted;feedback.Text="已选择游戏进程："+picker.SelectedName;
                }
            };
            detectProcess.Click+=async(s,e)=>{
                var selected=games.SelectedItem as GameRecord;
                string appId=target.SelectedIndex==1?"":steamId.Text.Trim();
                string exe=target.SelectedIndex==1?executable.Text.Trim().Trim('"'):"";
                int mode=target.SelectedIndex;
                string previous=processNames.Text;
                detectProcess.Enabled=chooseProcess.Enabled=false;
                try {
                    string found=await Task.Run(()=>GameLibrary.DetectProcess(appId,exe,libraries,mode==1?null:selected));
                    if(IsDisposed||Disposing||selected!=games.SelectedItem||target.SelectedIndex!=mode||processNames.Text!=previous||
                        (mode==1?exe!=executable.Text.Trim().Trim('"'):appId!=steamId.Text.Trim()))return;
                    if(String.IsNullOrWhiteSpace(found)) {
                        ShowValidation("未能确定运行中的游戏进程。请进入游戏主菜单后重试，或手动选择 EXE。",processNames);
                        return;
                    }
                    processNames.Text=found;feedback.ForeColor=Theme.Muted;feedback.Text="已识别游戏进程："+found;
                } catch(Exception error) { if(!IsDisposed)ShowValidation("识别失败："+error.Message,processNames); }
                finally {if(!IsDisposed&&!Disposing)detectProcess.Enabled=chooseProcess.Enabled=true;}
            };
            bool sizingFields=false;
            Action sizeFields=()=>{
                if(sizingFields)return;
                int width=fields.Width-SystemInformation.VerticalScrollBarWidth-12;
                if(width<280)return;
                sizingFields=true;fields.SuspendLayout();fields.AutoScroll=false;
                foreach(Control field in fields.Controls) {
                    field.Width=width;
                    foreach(Control input in field.Controls) {
                        if(input==browse||input==executable)continue;
                        input.Width=Math.Max(60,width-input.Left-4);
                    }
                }
                browse.Left=width-browse.Width-4;
                executable.Width=browse.Left-12;
                fields.AutoScroll=true;fields.ResumeLayout(true);sizingFields=false;
            };
            fields.SizeChanged+=(s,e)=>sizeFields();
            Shown+=(s,e)=>sizeFields();
            target.SelectedIndexChanged+=(s,e)=>UpdateTargetFields();
            right.Controls.Add(fields); right.Controls.Add(intro);
            var searchPage=new Panel { Dock=DockStyle.Fill };
            searchPage.Controls.Add(right);searchPage.Controls.Add(left);
            var pages=new Panel { Dock=DockStyle.Fill };
            pages.Controls.Add(searchPage);
            Controls.Add(pages);
            if(profile==null&&saveLocalGames!=null) {
                var localSave=Theme.Button("添加到我的游戏",true);localSave.Width=164;localSave.Visible=false;
                var scanner=new LocalGameScanPanel(settings,this.catalog,localSave) { Visible=false };
                pages.Controls.Add(scanner);
                localSave.Click+=(s,e)=>{if(saveLocalGames(scanner))Close();};
                footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,cancel,save,localSave));

                var tabs=new TableLayoutPanel { Name="addGameTabs",Dock=DockStyle.Top,Height=60,ColumnCount=2,RowCount=1,
                    Padding=new Padding(24,10,24,8),BackColor=Theme.Rail };
                tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                tabs.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                var searchTab=AddGameTab("从加速器搜索",new Padding(0,0,4,0));
                var localTab=AddGameTab("扫描本地游戏",new Padding(4,0,0,0));
                tabs.Controls.Add(searchTab,0,0);
                tabs.Controls.Add(localTab,1,0);
                searchTab.Checked=true;
                localTab.CheckedChanged+=(s,e)=>{
                    bool local=localTab.Checked;
                    searchPage.Visible=feedback.Visible=save.Visible=!local;
                    scanner.Visible=localSave.Visible=local;
                    AcceptButton=local?localSave:save;
                };
                Controls.Add(tabs);
            } else footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,cancel,save));
            Controls.Add(footer);
            name.Text=original.Name; steamId.Text=original.SteamAppId; executable.Text=original.Executable; arguments.Text=original.Arguments; working.Text=original.WorkingDirectory; target.SelectedIndex=original.TargetType=="Exe"?1:original.TargetType=="None"?2:0;
            search.TextChanged+=(s,e)=>{debounce.Stop();debounce.Start();}; debounce.Tick+=(s,e)=>{debounce.Stop();FilterGames();}; FormClosed+=(s,e)=>debounce.Dispose();
            FilterGames();
            if(profile!=null) { var g=this.catalog.FirstOrDefault(x=>x.MatchesId(profile.GameId)); if(g!=null) { loading=true; games.Items.Clear(); games.Items.Add(g); games.SelectedIndex=0; ApplyGame(g,false); loading=false; count.Text="当前配置；搜索可切换游戏"; } }
            else { loading=false; if(games.Items.Count>0) {games.SelectedIndex=0;ApplyGame(games.SelectedItem as GameRecord,true);} }
            UpdateTargetFields();
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi; ResumeLayout(true);
        }
        static RadioButton AddGameTab(string text,Padding margin) {
            var tab=new RadioButton { Text=text,Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter,
                Dock=DockStyle.Fill,Margin=margin,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                BackColor=Theme.Rail,ForeColor=Theme.RailMuted,Cursor=Cursors.Hand };
            tab.FlatAppearance.BorderColor=Theme.Divider;
            tab.FlatAppearance.CheckedBackColor=tab.FlatAppearance.MouseOverBackColor=Theme.Soft;
            tab.CheckedChanged+=(s,e)=>tab.ForeColor=tab.Checked?Theme.Accent:Theme.RailMuted;
            return tab;
        }
        Panel Field(string text,Control field) {
            var panel=new Panel { Width=414,Height=73,Margin=new Padding(0,0,0,2) };
            var label=Theme.Label(text,10,true); label.SetBounds(0,0,390,25); field.AccessibleName=text; field.BackColor=Theme.Surface;field.ForeColor=Theme.Ink;field.Font=Theme.Font(10); field.SetBounds(0,29,389,28); panel.Controls.Add(field); panel.Controls.Add(label); return panel;
        }
        void UpdateTargetFields() {
            var fields=steamRow.Parent;
            fields.SuspendLayout();
            steamRow.Visible=target.SelectedIndex==0;
            exeRow.Visible=target.SelectedIndex==1;
            argsRow.Visible=target.SelectedIndex==1;
            workRow.Visible=target.SelectedIndex==1;
            fields.ResumeLayout(true);
        }
        void FilterGames() {
            string query=search.Text.Trim();
            bool showHot=query.Length==0;
            var matches=showHot
                ? catalog.Where(g=>g.IsHot).OrderBy(g=>g.CatalogOrder).ThenBy(g=>g.Id).ToList()
                : catalog.Where(g=>g.MatchesSearch(query)).ToList();
            var current=games.SelectedItem as GameRecord; bool wasLoading=loading; loading=true;
            games.BeginUpdate(); games.Items.Clear(); foreach(var g in showHot?matches:matches.Take(200)) games.Items.Add(g); games.EndUpdate();
            count.Text=showHot ? "热门游戏 · "+matches.Count+" 款" : "找到 "+matches.Count+" 款"+(matches.Count>200?" · 显示前 200 款，请继续输入":"");
            if(games.Items.Count>0) { int index=current==null?-1:games.Items.Cast<GameRecord>().ToList().FindIndex(g=>g.Id==current.Id); games.SelectedIndex=index<0?0:index; }
            loading=wasLoading;
            var selected=games.SelectedItem as GameRecord;
            if(selected!=null && !loading) ApplyGame(selected,current==null || current.Id!=selected.Id);
            else if(selected==null) count.Text=showHot?"暂无热门游戏，可输入名称搜索":"没有找到匹配游戏";
            if(chooseRoute!=null)chooseRoute.Enabled=selected!=null&&selected.Id>0;
        }
        void ApplyGame(GameRecord game,bool reset) {
            if(chooseRoute!=null)chooseRoute.Enabled=game!=null&&game.Id>0;
            if(game==null) return;
            if(reset) {
                if(String.IsNullOrWhiteSpace(name.Text)||name.Text==previousTitle)name.Text=game.Title;
                steamId.Text=game.RemotePlatform?"":game.SteamAppId;
                processNames.Text=game.RemotePlatform?"":game.ProcessName;
                target.SelectedIndex=String.IsNullOrWhiteSpace(steamId.Text)?2:0;
                pauseOnExit.Checked=!game.RemotePlatform&&original.PauseTimeOnExit;
            }
            previousTitle=game.Title;
        }
        void ShowValidation(string message,Control input) {
            feedback.Text=message;
            feedback.ForeColor=Theme.ErrorText;
            input.Focus();
        }
        void SaveProfile() {
            var game=games.SelectedItem as GameRecord;
            if(game==null) { ShowValidation("请先在左侧搜索并选择游戏。",search);return; }
            if(String.IsNullOrWhiteSpace(name.Text)) { ShowValidation("请填写配置名称。",name);return; }
            if(target.SelectedIndex==0 && !System.Text.RegularExpressions.Regex.IsMatch(steamId.Text.Trim(),@"^\d+$")) { ShowValidation("请输入 Steam App ID，或选择「只加速」。",steamId);return; }
            if(target.SelectedIndex==1 && !File.Exists(executable.Text.Trim().Trim('"'))) { ShowValidation("请选择存在的游戏程序。",executable);return; }
            if(pauseOnExit.Checked && String.IsNullOrWhiteSpace(processNames.Text)) { ShowValidation("请输入游戏本身的进程名，或取消退出后自动暂停。",processNames);return; }
            Result=original; Result.Name=name.Text.Trim(); Result.GameId=game.Id; Result.GameTitle=game.Title; Result.English=game.English; Result.ProcessName=processNames.Text.Trim(); Result.PauseTimeOnExit=pauseOnExit.Checked;
            Result.TargetType=target.SelectedIndex==0?"Steam":target.SelectedIndex==1?"Exe":"None"; Result.SteamAppId=steamId.Text.Trim(); Result.Executable=executable.Text.Trim().Trim('"'); Result.Arguments=arguments.Text; Result.WorkingDirectory=working.Text.Trim().Trim('"'); DialogResult=DialogResult.OK;
        }
    }
}
