using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameBoost {
    public sealed class SetupWizard : Form {
        readonly TextBox client;
        readonly ListBox libraries;
        readonly Panel accelerator,library,scanPage;
        readonly Label heading,hint,error,scanStatus;
        readonly Label[] stages;
        readonly Button back,next,scan,manualGame;
        readonly ListView games;
        readonly CancellationTokenSource cancellation=new CancellationTokenSource();
        int step;
        public string ClientPath { get { return GameLibrary.Normalize(client.Text); } }
        public List<string> LibraryPaths { get { return libraries.Items.Cast<string>().ToList(); } }
        public List<InstalledGame> SelectedGames { get { return games.CheckedItems.Cast<ListViewItem>().Select(row=>row.Tag).OfType<InstalledGame>().Where(game=>game.ReadyToImport).ToList(); } }
        internal IEnumerable<LaunchProfile> SelectedProfiles {
            get { return games.CheckedItems.Cast<ListViewItem>().Select(row=>row.Tag).OfType<LaunchProfile>().Concat(SelectedGames.Select(GameLibrary.Profile)); }
        }

        public SetupWizard(LauncherSettings source) {
            SuspendLayout();
            Text="首次设置";ClientSize=new Size(680,560);StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            Font=Theme.Font(9.5f);BackColor=Theme.Canvas;Icon=Theme.CreateIcon();
            var header=new Panel{Dock=DockStyle.Top,Height=124,BackColor=Theme.Rail,Padding=new Padding(24,12,24,8)};
            heading=Theme.Label("",18,true);heading.Dock=DockStyle.Top;heading.Height=42;heading.ForeColor=Theme.RailText;
            hint=Theme.Label("",10,false);hint.Dock=DockStyle.Bottom;hint.Height=28;hint.ForeColor=Theme.RailMuted;
            var steps=new TableLayoutPanel{Dock=DockStyle.Top,Height=30,ColumnCount=3,RowCount=1};
            stages=new[]{Theme.Label("1  雷神",10,true),Theme.Label("2  游戏库",10,true),Theme.Label("3  加入游戏",10,true)};
            for(int index=0;index<stages.Length;index++) {
                steps.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/stages.Length));
                stages[index].Dock=DockStyle.Fill;
                stages[index].Margin=Padding.Empty;
                steps.Controls.Add(stages[index],index,0);
            }
            header.Controls.Add(hint);header.Controls.Add(heading);header.Controls.Add(steps);
            var footer=Theme.Footer();
            next=Theme.Button("下一步",true);next.Dock=DockStyle.Right;next.Width=120;next.Click+=(s,e)=>Advance();
            back=Theme.Button("上一步",false);back.Dock=DockStyle.Left;back.Width=104;back.Click+=(s,e)=>ShowStep(Math.Max(0,step-1));
            var cancel=Theme.Button("稍后设置",false);cancel.Dock=DockStyle.Left;cancel.Width=104;cancel.DialogResult=DialogResult.Cancel;
            footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,back,next));footer.Controls.Add(Theme.ButtonGroup(DockStyle.Left,cancel));
            CancelButton=cancel;AcceptButton=next;
            error=Theme.Label("",9,false);error.Dock=DockStyle.Bottom;error.Height=42;error.Padding=new Padding(24,0,24,0);error.ForeColor=Theme.ErrorText;error.AccessibleName="向导提示";
            var body=new Panel{Dock=DockStyle.Fill,Padding=new Padding(24,16,24,8)};
            accelerator=new Panel{Dock=DockStyle.Fill};library=new Panel{Dock=DockStyle.Fill};scanPage=new Panel{Dock=DockStyle.Fill};
            body.Controls.Add(scanPage);body.Controls.Add(library);body.Controls.Add(accelerator);
            var clientLabel=Theme.Label("雷神程序（leigod.exe）",10,true);clientLabel.SetBounds(0,0,580,28);
            var pathBox=new Card{Bordered=true,Padding=new Padding(12,0,12,0)};pathBox.SetBounds(0,36,368,44);
            client=new TextBox{BorderStyle=BorderStyle.None,BackColor=Theme.Surface,ForeColor=Theme.Ink,Font=Theme.Font(10),Text=source.ClientPath??"",AccessibleName="向导雷神程序路径"};
            pathBox.Layout+=(s,e)=>client.SetBounds(pathBox.Padding.Left,(pathBox.ClientSize.Height-client.Height)/2,
                Math.Max(1,pathBox.ClientSize.Width-pathBox.Padding.Horizontal),client.Height);
            pathBox.Click+=(s,e)=>client.Focus();
            pathBox.Controls.Add(client);
            var choose=Theme.Button("手动选择",false);choose.SetBounds(512,36,120,44);
            choose.Click+=(s,e)=>{using(var picker=new OpenFileDialog{Title="选择雷神加速器",Filter="雷神程序|leigod.exe",CheckFileExists=true})if(picker.ShowDialog(this)==DialogResult.OK){client.Text=GameLibrary.Normalize(picker.FileName);error.Text="";}};
            var detect=Theme.Button("自动检测",false);detect.SetBounds(380,36,120,44);
            detect.Click+=(s,e)=>{string found=ClientDetection.FindLeigod();if(found!=""){client.Text=GameLibrary.Normalize(found);error.Text="";}else error.Text="未找到雷神，请点击“手动选择”。";};
            var help=Theme.Label("请先安装雷神加速器，并在雷神客户端登录账号。",9.5f,false);help.SetBounds(0,88,632,36);
            accelerator.Controls.AddRange(new Control[]{clientLabel,pathBox,detect,choose,help});
            var libraryLabel=Theme.Label("游戏库目录（可添加多个）",10,true);libraryLabel.SetBounds(0,56,580,28);
            libraries=new ListBox{BackColor=Theme.Surface,ForeColor=Theme.Ink,IntegralHeight=false,HorizontalScrollbar=true,AccessibleName="向导游戏库目录"};libraries.SetBounds(0,92,508,148);
            foreach(string value in (source.LibraryPaths??new List<string>()).Select(GameLibrary.Normalize).Distinct(StringComparer.OrdinalIgnoreCase))libraries.Items.Add(value);
            var detectLibraries=Theme.Button("自动检测",false);detectLibraries.SetBounds(520,92,112,44);detectLibraries.Click+=(s,e)=>DetectLibraries();
            var remove=Theme.Button("移除",false);remove.SetBounds(520,144,112,44);remove.Click+=(s,e)=>{if(libraries.SelectedIndex>=0)libraries.Items.RemoveAt(libraries.SelectedIndex);};
            var browse=Theme.Button("浏览",false);browse.SetBounds(520,196,112,44);
            browse.Click+=(s,e)=>{using(var picker=new FolderBrowserDialog{Description="选择 Steam 安装目录、SteamLibrary 或本地游戏文件夹"})if(picker.ShowDialog(this)==DialogResult.OK)AddLibrary(picker.SelectedPath);};
            var libraryHelp=Theme.Label("可自动检测 Steam 游戏库，也可手动添加本地游戏文件夹。",9,false);libraryHelp.SetBounds(0,4,632,36);
            library.Controls.AddRange(new Control[]{libraryLabel,libraries,detectLibraries,remove,browse,libraryHelp});
            library.Layout+=(s,e)=>libraries.Height=browse.Bottom-libraries.Top;
            var scanActions=new Panel{Dock=DockStyle.Right,Width=124,Padding=new Padding(12,0,0,0)};
            scan=Theme.Button("自动检测",false);scan.Dock=DockStyle.Top;scan.Click+=async(s,e)=>await Scan();
            manualGame=Theme.Button("手动选择",false);manualGame.Dock=DockStyle.Bottom;manualGame.Click+=async(s,e)=>await SelectGame();
            scanActions.Controls.AddRange(new Control[]{scan,manualGame});
            scanStatus=Theme.Label("从已选目录查找游戏。",10,false);scanStatus.Dock=DockStyle.Bottom;scanStatus.Height=34;scanStatus.AccessibleName="向导游戏扫描状态";
            games=new ListView{Dock=DockStyle.Fill,View=View.Details,CheckBoxes=true,FullRowSelect=true,HideSelection=false,ShowItemToolTips=true,AccessibleName="向导扫描发现的游戏"};
            Theme.ConfigureGameResults(games,g=>g.NeedsProcess,UpdateScanStatus);
            games.ItemCheck+=(s,e)=>{var game=games.Items[e.Index].Tag as InstalledGame;if(game!=null&&!game.ReadyToImport)e.NewValue=CheckState.Unchecked;};
            scanPage.Controls.Add(games);scanPage.Controls.Add(scanActions);scanPage.Controls.Add(scanStatus);
            Controls.Add(body);Controls.Add(error);Controls.Add(footer);Controls.Add(header);
            FormClosing+=(s,e)=>cancellation.Cancel();FormClosed+=(s,e)=>cancellation.Dispose();
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            ShowStep(0);ResumeLayout(true);
        }
        void ShowStep(int value) {
            step=value;accelerator.Visible=step==0;library.Visible=step==1;scanPage.Visible=step==2;back.Visible=step>0;
            for(int index=0;index<stages.Length;index++) {
                stages[index].ForeColor=index==step?Theme.Accent:Theme.RailMuted;
                stages[index].AccessibleDescription=index==step?"当前步骤":index<step?"已完成":"待完成";
            }
            heading.Text=step==0?"连接雷神加速器":step==1?"选择游戏安装目录":"扫描并加入游戏";
            hint.Text=step==0?"欢迎使用，先选择用来加速游戏的雷神程序。":step==1?"添加游戏库目录，下一步扫描目录中的游戏。":"自动检测或手动选择游戏，勾选要加入“我的游戏”的项目。";
            next.Text=step<2?"下一步":"完成设置";error.Text="";
            if(step==0)client.Select();else if(step==1)libraries.Select();else scan.Select();
        }
        void AddLibrary(string value) {
            try {
                if(String.IsNullOrWhiteSpace(value)||!Path.IsPathRooted(value)||!Directory.Exists(value))throw new InvalidOperationException("请选择存在的游戏库文件夹。");
                string normalized=GameLibrary.Normalize(value);
                if(!LibraryPaths.Contains(normalized,StringComparer.OrdinalIgnoreCase))libraries.Items.Add(normalized);
                error.Text="";
            }catch(Exception e){error.Text=e.Message;}
        }
        void DetectLibraries() {
            try {
                var found=GameLibrary.Discover();
                foreach(string value in found)if(!LibraryPaths.Contains(value,StringComparer.OrdinalIgnoreCase))libraries.Items.Add(value);
                error.Text=found.Count==0?"未找到含游戏的 Steam 游戏库，请手动添加目录。":"";
                if(found.Count>0)hint.Text="检测到 "+found.Count+" 个 Steam 游戏库，可继续添加其他目录。";
            }catch(Exception e){error.Text="检测未完成："+e.Message;}
        }
        void Advance() {
            string value=client.Text.Trim().Trim('"');
            if(!File.Exists(value)||!String.Equals(Path.GetFileName(value),"leigod.exe",StringComparison.OrdinalIgnoreCase)) {
                ShowStep(0);error.Text="请选择有效的雷神程序 leigod.exe。";return;
            }
            if(step==0){ShowStep(1);return;}
            if(libraries.Items.Count==0){error.Text="请至少添加一个游戏库目录。";return;}
            if(LibraryPaths.Any(x=>!Directory.Exists(x))){ShowStep(1);error.Text="有游戏库目录不存在，请移除或重新选择。";return;}
            if(step==1){ClearScannedGames();scanStatus.Text="从已选目录查找游戏。";ShowStep(2);return;}
            DialogResult=DialogResult.OK;
        }
        void ClearScannedGames() {
            foreach(var row in games.Items.Cast<ListViewItem>().Where(item=>item.Tag is InstalledGame).ToArray())row.Remove();
        }
        void AddManualGame(LaunchProfile profile) {
            foreach(var row in games.Items.Cast<ListViewItem>().Where(item=>{
                var scanned=item.Tag as InstalledGame;
                return scanned!=null?scanned.GameId==profile.GameId:((LaunchProfile)item.Tag).GameId==profile.GameId;
            }).ToArray())row.Remove();
            string platform=profile.TargetType=="Steam"?"Steam":profile.TargetType=="Exe"?"本地":"仅加速";
            var manual=new ListViewItem(new[]{profile.Name,platform,profile.WorkingDirectory,
                String.IsNullOrWhiteSpace(profile.ProcessName)?"未填写":profile.ProcessName}){Tag=profile,Checked=true};
            games.Items.Insert(0,manual);
            scanStatus.Text="已手动选择「"+profile.Name+"」。";
        }
        async Task SelectGame() {
            if(!manualGame.Enabled)return;
            scan.Enabled=manualGame.Enabled=back.Enabled=next.Enabled=false;
            try {
                string clientPath=ClientPath;
                var catalog=await Task.Run(()=>Catalog.Load(clientPath));
                if(IsDisposed||Disposing)return;
                using(var editor=new GameEditor(catalog,null))
                    if(editor.ShowDialog(this)==DialogResult.OK)AddManualGame(editor.Result);
            }catch(Exception e){if(!IsDisposed&&!Disposing)error.Text="无法选择游戏："+e.Message;}
            finally{if(!IsDisposed&&!Disposing)scan.Enabled=manualGame.Enabled=back.Enabled=next.Enabled=true;}
        }
        async Task Scan() {
            if(!scan.Enabled)return;
            scan.Enabled=manualGame.Enabled=back.Enabled=next.Enabled=false;ClearScannedGames();error.Text="";scanStatus.Text="正在扫描游戏…";
            try {
                var locations=LibraryPaths;string clientPath=ClientPath;var token=cancellation.Token;
                var found=await Task.Run(()=>GameLibrary.Scan(locations,Catalog.Load(clientPath),token),token);
                if(IsDisposed||Disposing||token.IsCancellationRequested)return;
                var manualIds=new HashSet<int>(games.Items.Cast<ListViewItem>().Select(row=>row.Tag).OfType<LaunchProfile>().Select(profile=>profile.GameId));
                foreach(var game in found.Where(game=>!manualIds.Contains(game.GameId))) {
                    var row=new ListViewItem(game.Name+(game.GameId<=0?"（未匹配雷神目录）":"")){Tag=game,ToolTipText=game.Name+"\n"+game.Folder};
                    row.SubItems.Add(game.Platform);row.SubItems.Add(game.Folder);Theme.SetScanProcess(row,game.NeedsProcess);
                    if(game.GameId<=0)row.ForeColor=Theme.Muted;games.Items.Add(row);
                }
                UpdateScanStatus();
            }catch(OperationCanceledException){}
            catch(Exception e){if(!IsDisposed&&!Disposing)error.Text="扫描未完成："+e.Message;}
            finally{if(!IsDisposed&&!Disposing)scan.Enabled=manualGame.Enabled=back.Enabled=next.Enabled=true;}
        }
        void UpdateScanStatus() {
            var scanned=games.Items.Cast<ListViewItem>().Select(row=>row.Tag).OfType<InstalledGame>().ToList();
            int missing=scanned.Count(game=>game.NeedsProcess);
            scanStatus.Text="发现 "+scanned.Count+" 款游戏，"+scanned.Count(game=>game.ReadyToImport)+" 款可添加。"+
                (missing>0?missing+" 款需手动添加游戏进程。":"");
        }
    }
}
