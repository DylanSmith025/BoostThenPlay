using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameBoost {
    internal sealed class LocalGameScanPanel : Panel {
        readonly ListBox paths;
        readonly ListView games;
        readonly Panel pathBox;
        readonly Button scan,save,detectLibraries;
        readonly Label status;
        readonly List<GameRecord> catalog;
        readonly List<LaunchProfile> profiles;
        readonly CancellationTokenSource cancellation=new CancellationTokenSource();
        public List<string> LibraryPaths { get { return paths.Items.Cast<string>().ToList(); } }
        public List<InstalledGame> SelectedGames { get { return games.CheckedItems.Cast<ListViewItem>().Select(x=>(InstalledGame)x.Tag).Where(CanAdd).ToList(); } }

        public LocalGameScanPanel(LauncherSettings source,List<GameRecord> catalog,Button save) {
            this.catalog=catalog;
            this.save=save;
            profiles=source.Profiles;
            Dock=DockStyle.Fill;
            SuspendLayout();
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,16,24,16),ColumnCount=1,RowCount=6};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int height in new[]{36,104,36})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var heading=Theme.Label("从这些目录查找游戏",12,true);heading.Dock=DockStyle.Fill;
            paths=new ListBox{BackColor=Theme.Surface,ForeColor=Theme.Ink,Dock=DockStyle.Fill,IntegralHeight=false,HorizontalScrollbar=true,Font=Theme.Font(9.5f),AccessibleName="游戏库路径列表"};
            foreach(string value in (source.LibraryPaths??new List<string>()).Select(GameLibrary.Normalize).Distinct(StringComparer.OrdinalIgnoreCase))paths.Items.Add(value);
            pathBox=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8)};
            var remove=Theme.Button("移除",false);
            remove.Click+=(s,e)=>{
                if(paths.SelectedIndex<0)return;
                paths.Items.RemoveAt(paths.SelectedIndex);
                games.Items.Clear();
                save.Text="保存目录";
                status.Text="目录已移除，可以重新扫描。";
            };
            var pathActions=new TableLayoutPanel{Dock=DockStyle.Right,Width=104,ColumnCount=1,RowCount=2,Padding=new Padding(8,0,0,0),Margin=Padding.Empty};
            pathActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));pathActions.RowStyles.Add(new RowStyle(SizeType.Percent,50));pathActions.RowStyles.Add(new RowStyle(SizeType.Percent,50));
            remove.Dock=DockStyle.Fill;remove.Margin=new Padding(0,4,0,0);
            var add=Theme.Button("添加",false);add.Dock=DockStyle.Fill;add.Margin=new Padding(0,0,0,4);add.Click+=(s,e)=>{using(var picker=new FolderBrowserDialog{Description="选择游戏库或游戏文件夹"})if(picker.ShowDialog(this)==DialogResult.OK)AddPath(picker.SelectedPath,true);};
            pathActions.Controls.Add(add,0,0);pathActions.Controls.Add(remove,0,1);pathBox.Controls.Add(paths);pathBox.Controls.Add(pathActions);
            var actions=new Panel{Dock=DockStyle.Fill,Padding=Padding.Empty,Margin=Padding.Empty};
            scan=Theme.Button("开始扫描",false);scan.Width=120;scan.Click+=async(s,e)=>await Scan();
            detectLibraries=Theme.Button("查找 Steam 库",false);detectLibraries.Width=120;detectLibraries.Click+=(s,e)=>DetectLibraries();
            actions.Padding=new Padding(0,8,0,0);
            actions.Controls.Add(Theme.ButtonGroup(DockStyle.Right,detectLibraries,scan));
            var hint=Theme.Label("勾选扫描结果，确认后加入“我的游戏”。",9,false);hint.Dock=DockStyle.Fill;hint.Padding=new Padding(4,0,0,0);
            status=Theme.Label("只扫描已添加的游戏库目录。",9,false);status.Dock=DockStyle.Fill;status.AccessibleName="扫描结果状态";
            games=new ListView{Dock=DockStyle.Fill,View=View.Details,CheckBoxes=true,FullRowSelect=true,HideSelection=false,ShowItemToolTips=true,AccessibleName="扫描发现的游戏"};
            Theme.StyleResults(games);
            games.Columns.Add("游戏",195);games.Columns.Add("平台",65);games.Columns.Add("安装位置",350);
            games.Resize+=(s,e)=>{if(games.ClientSize.Width<100)return;games.Columns[0].Width=games.ClientSize.Width/3;games.Columns[1].Width=TextRenderer.MeasureText("Steam",games.Font).Width+16;games.Columns[2].Width=Math.Max(80,games.ClientSize.Width-games.Columns[0].Width-games.Columns[1].Width-4);};
            games.ItemCheck+=(s,e)=>{
                if(!CanAdd(games.Items[e.Index].Tag as InstalledGame))e.NewValue=CheckState.Unchecked;
            };
            games.ItemChecked+=(s,e)=>save.Text=games.CheckedItems.Count>0?"添加所选游戏":"保存目录";
            layout.Controls.Add(heading,0,0);layout.Controls.Add(pathBox,0,1);layout.Controls.Add(status,0,2);layout.Controls.Add(games,0,3);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28));layout.Controls.Add(hint,0,4);layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));layout.Controls.Add(actions,0,5);Controls.Add(layout);
            ResumeLayout(true);
        }
        bool CanAdd(InstalledGame game) { return game!=null&&game.GameId>0&&!GameLibrary.AlreadyAdded(game,profiles); }
        protected override void Dispose(bool disposing) {
            if(disposing&&!IsDisposed) {
                cancellation.Cancel();
                cancellation.Dispose();
            }
            base.Dispose(disposing);
        }
        void AddPath(string value,bool validate) {
            try {
                if(String.IsNullOrWhiteSpace(value)||!Path.IsPathRooted(value))throw new InvalidOperationException("请输入完整的文件夹路径。");
                string normalized=GameLibrary.Normalize(value);if(validate&&!Directory.Exists(normalized))throw new InvalidOperationException("这个文件夹不存在。");
                if(!paths.Items.Cast<string>().Contains(normalized,StringComparer.OrdinalIgnoreCase))paths.Items.Add(normalized);
                status.Text="路径已加入，确认后保存。";
            }catch(Exception e){status.Text=e.Message;}
        }
        async Task Scan() {
            var locations=LibraryPaths;
            if(locations.Count==0){status.Text="请先添加游戏库目录。";return;}
            scan.Enabled=save.Enabled=pathBox.Enabled=detectLibraries.Enabled=false;
            status.Text="正在扫描游戏库…";games.Items.Clear();save.Text="保存目录";
            try {
                var token=cancellation.Token;
                var found=await Task.Run(()=>GameLibrary.Scan(locations,catalog,token),token);
                if(IsDisposed||Disposing)return;
                int available=0,added=0;
                foreach(var game in found) {
                    string suffix="";
                    if(game.GameId<=0)suffix="（未匹配加速器游戏库）";
                    else if(GameLibrary.AlreadyAdded(game,profiles)){suffix="（已添加）";added++;}
                    else available++;
                    var row=new ListViewItem(game.Name+suffix){Tag=game,ToolTipText=game.Name+"\n"+game.Folder};
                    row.SubItems.Add(game.Platform);
                    row.SubItems.Add(game.Folder);
                    if(suffix!="")row.ForeColor=Theme.Muted;
                    games.Items.Add(row);
                }
                status.Text="发现 "+found.Count+" 款游戏，"+available+" 款可添加，"+added+" 款已添加。";
            }catch(OperationCanceledException){}
            catch(Exception e){if(!IsDisposed)status.Text="扫描未完成："+e.Message;}
            finally{if(!IsDisposed&&!Disposing)scan.Enabled=save.Enabled=pathBox.Enabled=detectLibraries.Enabled=true;}
        }
        void DetectLibraries() {
            try {
                var found=GameLibrary.Discover();
                foreach(string value in found)AddPath(value,false);
                status.Text=found.Count==0?"未找到含游戏的 Steam 游戏库，请手动添加目录。":"检测到 "+found.Count+" 个 Steam 游戏库，可以开始扫描。";
            }catch(Exception e){status.Text="检测未完成："+e.Message;}
        }
    }
}
