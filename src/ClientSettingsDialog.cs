using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameBoost {
    public sealed class ClientSettingsDialog : Form {
        readonly TextBox path; readonly NumericUpDown wait; readonly ListBox paths;
        readonly ListView games; readonly Button scan,save; readonly Label status; readonly RadioButton connectionTab;
        readonly Panel library,accelerator;
        readonly CancellationTokenSource cancellation=new CancellationTokenSource();
        readonly List<string> libraryPaths=new List<string>();
        public string ClientPath { get { return path.Text.Trim().Trim('"'); } }
        public int Timeout { get { return (int)wait.Value; } }
        internal bool UpdateStaged { get; private set; }
        public List<string> LibraryPaths { get { return libraryPaths.ToList(); } }
        public List<InstalledGame> SelectedGames { get { return games.CheckedItems.Cast<ListViewItem>().Select(x=>(InstalledGame)x.Tag).Where(x=>x.GameId>0).ToList(); } }
        public ClientSettingsDialog(LauncherSettings source,Func<Form,Button,Task<bool>> checkForUpdates=null) {
            SuspendLayout();
            Text="启动器设置";ClientSize=new Size(780,650);MinimumSize=Size;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;Font=Theme.Font(9.5f);BackColor=Theme.Canvas;Icon=Theme.CreateIcon();
            var footer=Theme.Footer();
            save=Theme.Button("保存设置",true);save.Dock=DockStyle.Right;save.Width=120;save.Click+=(s,e)=>Save();
            var cancel=Theme.Button("取消",false);cancel.Dock=DockStyle.Right;cancel.Width=80;cancel.DialogResult=DialogResult.Cancel;
            footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,cancel,save));CancelButton=cancel;AcceptButton=save;
            var pages=new Panel { Dock=DockStyle.Fill };
            library=new Panel { Dock=DockStyle.Fill };
            accelerator=new Panel { Dock=DockStyle.Fill };
            var updates=new Panel { Dock=DockStyle.Fill };
            pages.Controls.Add(accelerator);
            pages.Controls.Add(library);
            pages.Controls.Add(updates);
            var navigation=new FlowLayoutPanel { Dock=DockStyle.Top,Height=48,Padding=new Padding(24,6,0,0),
                BackColor=Theme.Rail,WrapContents=false };
            var libraryTab=SectionButton("游戏库",library);
            connectionTab=SectionButton("雷神连接",accelerator);
            var updatesTab=SectionButton("检查更新",updates);
            navigation.Controls.Add(libraryTab);
            navigation.Controls.Add(connectionTab);
            navigation.Controls.Add(updatesTab);
            var currentVersion=Theme.Label("当前版本  "+StartupUpdate.VersionLabel,12,true);
            currentVersion.SetBounds(24,20,570,32);
            var check=Theme.Button("检查更新",true);
            check.SetBounds(24,72,120,44);
            check.Enabled=checkForUpdates!=null;
            check.Click+=async(s,e)=>{
                if(await checkForUpdates(this,check)) {
                    UpdateStaged=true;
                    Close();
                }
            };
            updates.Controls.Add(currentVersion);
            updates.Controls.Add(check);
            updatesTab.CheckedChanged+=(s,e)=>{
                save.Visible=!updatesTab.Checked;
                cancel.Text=updatesTab.Checked?"关闭":"取消";
                AcceptButton=updatesTab.Checked?check:save;
            };
            libraryTab.Checked=true;
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,16,24,16),ColumnCount=1,RowCount=6};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int height in new[]{36,104,36})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var heading=Theme.Label("从这些目录查找游戏",12,true);heading.Dock=DockStyle.Fill;
            paths=new ListBox{BackColor=Theme.Surface,ForeColor=Theme.Ink,Dock=DockStyle.Fill,IntegralHeight=false,HorizontalScrollbar=true,Font=Theme.Font(9.5f),AccessibleName="游戏库路径列表"};
            libraryPaths.AddRange((source.LibraryPaths??new List<string>()).Select(GameLibrary.Normalize).Distinct(StringComparer.OrdinalIgnoreCase));
            foreach(string value in libraryPaths)paths.Items.Add(value);
            var pathBox=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};var remove=Theme.Button("移除",false);remove.SetBounds(8,0,88,44);remove.Click+=(s,e)=>{if(paths.SelectedIndex>=0){libraryPaths.Remove((string)paths.SelectedItem);paths.Items.RemoveAt(paths.SelectedIndex);}};
            var pathActions=new TableLayoutPanel{Dock=DockStyle.Right,Width=104,ColumnCount=1,RowCount=2,Padding=new Padding(8,0,0,0),Margin=Padding.Empty};
            pathActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));pathActions.RowStyles.Add(new RowStyle(SizeType.Percent,50));pathActions.RowStyles.Add(new RowStyle(SizeType.Percent,50));
            remove.Dock=DockStyle.Fill;remove.Margin=new Padding(0,4,0,0);
            var add=Theme.Button("添加",false);add.Dock=DockStyle.Fill;add.Margin=new Padding(0,0,0,4);add.Click+=(s,e)=>{using(var picker=new FolderBrowserDialog{Description="选择游戏库或游戏文件夹"})if(picker.ShowDialog(this)==DialogResult.OK)AddPath(picker.SelectedPath,true);};
            pathActions.Controls.Add(add,0,0);pathActions.Controls.Add(remove,0,1);pathBox.Controls.Add(paths);pathBox.Controls.Add(pathActions);
            var actions=new Panel{Dock=DockStyle.Fill,Padding=Padding.Empty,Margin=Padding.Empty};
            scan=Theme.Button("扫描游戏",false);scan.Width=120;scan.Click+=async(s,e)=>await Scan();
            var detectLibraries=Theme.Button("查找 Steam 库",false);detectLibraries.Width=120;detectLibraries.Click+=(s,e)=>DetectLibraries();
            actions.Padding=new Padding(0,8,0,0);
            actions.Controls.Add(Theme.ButtonGroup(DockStyle.Right,detectLibraries,scan));
            var hint=Theme.Label("勾选扫描结果，保存后加入“我的游戏”。",9,false);hint.Dock=DockStyle.Fill;hint.Padding=new Padding(4,0,0,0);
            status=Theme.Label("只扫描已添加的游戏库目录。",9,false);status.Dock=DockStyle.Fill;status.AccessibleName="扫描结果状态";
            games=new ListView{Dock=DockStyle.Fill,View=View.Details,CheckBoxes=true,FullRowSelect=true,HideSelection=false,ShowItemToolTips=true,AccessibleName="扫描发现的游戏"};
            Theme.StyleResults(games);
            games.Columns.Add("游戏",195);games.Columns.Add("平台",65);games.Columns.Add("安装位置",350);
            games.Resize+=(s,e)=>{if(games.ClientSize.Width<100)return;games.Columns[0].Width=games.ClientSize.Width/3;games.Columns[1].Width=TextRenderer.MeasureText("Steam",games.Font).Width+16;games.Columns[2].Width=Math.Max(80,games.ClientSize.Width-games.Columns[0].Width-games.Columns[1].Width-4);};
            games.ItemCheck+=(s,e)=>{var game=games.Items[e.Index].Tag as InstalledGame;if(game!=null&&game.GameId<=0)e.NewValue=CheckState.Unchecked;};
            layout.Controls.Add(heading,0,0);layout.Controls.Add(pathBox,0,1);layout.Controls.Add(status,0,2);layout.Controls.Add(games,0,3);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28));layout.Controls.Add(hint,0,4);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));layout.Controls.Add(actions,0,5);library.Controls.Add(layout);
            var programLabel=Theme.Label("雷神客户端",12,true);programLabel.SetBounds(24,20,550,32);accelerator.Controls.Add(programLabel);
            var login=Theme.Label("选定客户端后，请在雷神里登录账号。",10,false);login.SetBounds(24,56,670,26);accelerator.Controls.Add(login);
            path=new TextBox{BackColor=Theme.Surface,ForeColor=Theme.Ink,Text=source.ClientPath,AccessibleName="雷神程序路径"};path.SetBounds(24,106,456,29);accelerator.Controls.Add(path);
            var choose=Theme.Button("选择文件",false);choose.SetBounds(492,96,116,44);choose.Click+=(s,e)=>{using(var picker=new OpenFileDialog{Filter="雷神程序|leigod.exe",Title="选择雷神程序"})if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.FileName;};accelerator.Controls.Add(choose);
            var detect=Theme.Button("自动检测",false);detect.SetBounds(616,96,116,44);detect.Click+=(s,e)=>{string found=ClientDetection.FindLeigod();if(found!="")path.Text=found;else Theme.Notice(this,"未找到雷神","请手动选择 leigod.exe。");};accelerator.Controls.Add(detect);
            var waitLabel=Theme.Label("等待加速连接的上限",12,true);waitLabel.SetBounds(24,176,600,32);accelerator.Controls.Add(waitLabel);
            wait=new NumericUpDown{BackColor=Theme.Surface,ForeColor=Theme.Ink,Minimum=15,Maximum=180,Increment=5,Value=Math.Max(15,Math.Min(180,source.TimeoutSeconds)),AccessibleName="加速连接等待上限"};wait.SetBounds(24,224,90,28);accelerator.Controls.Add(wait);
            var seconds=Theme.Label("秒（默认 90 秒）",10,false);seconds.SetBounds(128,220,420,30);accelerator.Controls.Add(seconds);
            var explanation=Theme.Label("在这段时间内连不上雷神时，本次启动会结束。",10,false);explanation.SetBounds(24,264,680,32);accelerator.Controls.Add(explanation);
            var exit=Theme.Label("已启用退出后暂停的游戏，会在退出 5 秒后尝试暂停雷神时长。",10,false);exit.SetBounds(24,320,680,48);accelerator.Controls.Add(exit);
            var header=new Panel{Dock=DockStyle.Top,Height=68,Padding=new Padding(24,8,24,8),BackColor=Theme.Rail};
            var title=Theme.Label("启动器设置",18,true);title.Dock=DockStyle.Fill;title.ForeColor=Theme.RailText;header.Controls.Add(title);
            Controls.Add(pages);Controls.Add(navigation);Controls.Add(header);Controls.Add(footer);
            FormClosed+=(s,e)=>{cancellation.Cancel();cancellation.Dispose();};
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ResumeLayout(true);
        }
        RadioButton SectionButton(string text,Panel page) {
            var choice=new RadioButton { Text=text,Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter,
                Width=118,Height=36,Margin=new Padding(0,0,8,0),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                BackColor=Theme.Rail,ForeColor=Theme.RailMuted,Cursor=Cursors.Hand };
            choice.FlatAppearance.BorderColor=Theme.Divider;
            choice.FlatAppearance.CheckedBackColor=Theme.Soft;
            choice.FlatAppearance.MouseOverBackColor=Theme.Soft;
            choice.CheckedChanged+=(s,e)=>{
                choice.ForeColor=choice.Checked?Theme.Accent:Theme.RailMuted;
                page.Visible=choice.Checked;
            };
            page.Visible=false;
            return choice;
        }
        void AddPath(string value,bool validate) {
            try {
                if(String.IsNullOrWhiteSpace(value)||!Path.IsPathRooted(value))throw new InvalidOperationException("请输入完整的文件夹路径。");
                string normalized=GameLibrary.Normalize(value);if(validate&&!Directory.Exists(normalized))throw new InvalidOperationException("这个文件夹不存在。");
                if(!libraryPaths.Contains(normalized,StringComparer.OrdinalIgnoreCase))libraryPaths.Add(normalized);
                if(!paths.Items.Cast<string>().Contains(normalized,StringComparer.OrdinalIgnoreCase))paths.Items.Add(normalized);
                status.Text="路径已加入，保存设置后生效。";
            }catch(Exception e){status.Text=e.Message;}
        }
        async Task Scan() {
            scan.Enabled=save.Enabled=false;status.Text="正在扫描游戏库…";games.Items.Clear();
            try {
                if(libraryPaths.Count==0){status.Text="请先添加游戏库目录。";return;}
                var locations=LibraryPaths;var token=cancellation.Token;
                string clientPath=ClientPath;
                var found=await Task.Run(()=>GameLibrary.Scan(locations,Catalog.Load(clientPath),token),token);
                if(IsDisposed||Disposing)return;
                paths.BeginUpdate();
                try {
                    paths.Items.Clear();
                    foreach(string root in locations)if(found.Any(game=>String.Equals(game.Folder,root,StringComparison.OrdinalIgnoreCase)||game.Folder.StartsWith(root.TrimEnd('\\','/')+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))paths.Items.Add(root);
                }finally{paths.EndUpdate();}
                foreach(var game in found){var row=new ListViewItem(game.Name+(game.GameId<=0?"（未匹配雷神目录）":"")){Tag=game,ToolTipText=game.Name+"\n"+game.Folder};row.SubItems.Add(game.Platform);row.SubItems.Add(game.Folder);if(game.GameId<=0)row.ForeColor=Theme.Muted;games.Items.Add(row);}
                status.Text="发现 "+found.Count+" 款游戏，匹配雷神目录 "+found.Count(g=>g.GameId>0)+" 款。";
            }catch(OperationCanceledException){}
            catch(Exception e){if(!IsDisposed)status.Text="扫描未完成："+e.Message;}
            finally{if(!IsDisposed&&!Disposing)scan.Enabled=save.Enabled=true;}
        }
        void DetectLibraries() {
            try {
                var found=GameLibrary.Discover();
                foreach(string value in found)AddPath(value,false);
                status.Text=found.Count==0?"未找到含游戏的 Steam 游戏库，请手动添加目录。":"检测到 "+found.Count+" 个 Steam 游戏库，可以开始扫描。";
            }catch(Exception e){status.Text="检测未完成："+e.Message;}
        }
        void Save() {
            if(ClientPath!=""&&(!File.Exists(ClientPath)||!String.Equals(Path.GetFileName(ClientPath),"leigod.exe",StringComparison.OrdinalIgnoreCase))){connectionTab.Checked=true;path.Focus();Theme.Notice(this,"雷神路径无效","请选择有效的 leigod.exe 文件。");return;}
            DialogResult=DialogResult.OK;
        }
    }
}
