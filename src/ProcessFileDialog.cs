using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameBoost {
    internal sealed class ProcessFileDialog : Form {
        readonly ListView files;
        readonly Label status;
        readonly Button select,folder;
        readonly CancellationTokenSource closed=new CancellationTokenSource();
        string directory;
        public string SelectedName { get; private set; }

        public ProcessFileDialog(Func<string> locate) {
            SuspendLayout();
            Text="选择游戏进程";ClientSize=new Size(690,410);MinimumSize=new Size(620,330);
            StartPosition=FormStartPosition.CenterParent;BackColor=Theme.Canvas;Font=Theme.Font(10);Icon=Theme.CreateIcon();
            Padding=new Padding(12);
            status=Theme.Label("正在定位游戏目录…",10,false);status.Dock=DockStyle.Top;status.Height=38;
            files=new ListView { View=View.Details,Dock=DockStyle.Fill,FullRowSelect=true,MultiSelect=false,
                HideSelection=false,BackColor=Theme.Surface,ForeColor=Theme.Ink,ShowItemToolTips=true,AccessibleName="游戏程序列表" };
            files.Columns.Add("程序文件名");files.Columns.Add("相对路径");files.Columns.Add("用途");
            files.HandleCreated+=(s,e)=>FitColumns();
            files.FontChanged+=(s,e)=>FitColumns();
            files.ClientSizeChanged+=(s,e)=>FitPathColumn();
            folder=Theme.Button("选择目录",false);
            var browse=Theme.Button("选择程序 EXE 文件",false);browse.Width=150;
            select=Theme.Button("使用此程序",true);select.Enabled=false;
            var cancel=Theme.Button("取消",false);cancel.Width=78;cancel.DialogResult=DialogResult.Cancel;
            var footer=new TableLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                ColumnCount=5,RowCount=1,Padding=new Padding(0,10,0,4),Margin=Padding.Empty };
            for(int i=0;i<5;i++)footer.ColumnStyles.Add(i==2?new ColumnStyle(SizeType.Percent,100):new ColumnStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            folder.Margin=cancel.Margin=new Padding(0,0,8,0);browse.Margin=select.Margin=Padding.Empty;
            footer.Controls.Add(folder,0,0);footer.Controls.Add(browse,1,0);footer.Controls.Add(cancel,3,0);footer.Controls.Add(select,4,0);
            Controls.Add(files);Controls.Add(status);Controls.Add(footer);
            files.SelectedIndexChanged+=(s,e)=>select.Enabled=files.SelectedItems.Count==1;
            files.DoubleClick+=(s,e)=>SelectRow();select.Click+=(s,e)=>SelectRow();
            browse.Click+=(s,e)=>{
                using(var picker=new OpenFileDialog { Title="选择游戏进程",Filter="可执行程序 (*.exe)|*.exe",InitialDirectory=directory??"",RestoreDirectory=true })
                    if(picker.ShowDialog(this)==DialogResult.OK)UseFile(picker.FileName);
            };
            folder.Click+=async(s,e)=>{
                using(var picker=new FolderBrowserDialog { Description="选择游戏安装目录",SelectedPath=directory??"",ShowNewFolderButton=false }) {
                    if(picker.ShowDialog(this)!=DialogResult.OK)return;
                    string chosen=picker.SelectedPath;
                    await LoadDirectory(()=>chosen);
                }
            };
            AcceptButton=select;CancelButton=cancel;Shown+=async(s,e)=>await LoadDirectory(locate);
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ResumeLayout(true);
        }
        int pathHeaderWidth;
        void FitColumns() {
            if(!files.IsHandleCreated)return;
            using(var graphics=files.CreateGraphics()) {
                int padding=(int)Math.Ceiling(14*graphics.DpiX/96);
                Func<string,int> measure=text=>TextRenderer.MeasureText(graphics,text,files.Font,System.Drawing.Size.Empty,
                    TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width+padding;
                int nameWidth=measure(files.Columns[0].Text),roleWidth=measure(files.Columns[2].Text);
                foreach(ListViewItem row in files.Items) {
                    nameWidth=Math.Max(nameWidth,measure(row.Text));
                    roleWidth=Math.Max(roleWidth,measure(row.SubItems[2].Text));
                }
                files.Columns[0].Width=nameWidth;files.Columns[2].Width=roleWidth;
                pathHeaderWidth=measure(files.Columns[1].Text);
            }
            FitPathColumn();
        }
        void FitPathColumn() {
            if(pathHeaderWidth==0||!files.IsHandleCreated)return;
            int width=Math.Max(pathHeaderWidth,files.ClientSize.Width-files.Columns[0].Width-files.Columns[2].Width);
            if(files.Columns[1].Width!=width)files.Columns[1].Width=width;
        }
        async Task LoadDirectory(Func<string> locate) {
            var token=closed.Token;
            folder.Enabled=false;files.Items.Clear();select.Enabled=false;
            FitColumns();
            status.Text="正在查找游戏程序…";
            try {
                string root=await Task.Run(locate,token);
                if(token.IsCancellationRequested)return;
                if(!Directory.Exists(root)) {status.Text="请选择游戏目录或程序 EXE 文件。";return;}
                directory=Path.GetFullPath(root);
                var paths=await Task.Run(()=>GameLibrary.ProcessFiles(root,token),token);
                if(token.IsCancellationRequested)return;
                int prefix=directory.TrimEnd(Path.DirectorySeparatorChar).Length+1;
                files.BeginUpdate();
                try {
                    foreach(string path in paths) {
                        var row=new ListViewItem(new[]{Path.GetFileName(path),path.Substring(prefix),GameLibrary.ProcessRole(path)});
                        row.Tag=path;row.ToolTipText=path;files.Items.Add(row);
                    }
                } finally {files.EndUpdate();}
                FitColumns();
                status.Text=paths.Count==0?"目录中没有找到 EXE，请重新选择目录或浏览文件。":directory;
            } catch(OperationCanceledException) {}
            catch(Exception error) {if(!token.IsCancellationRequested)status.Text="查找失败："+error.Message;}
            finally {if(!token.IsCancellationRequested)folder.Enabled=true;}
        }
        void SelectRow() {
            if(files.SelectedItems.Count==1)UseFile((string)files.SelectedItems[0].Tag);
        }
        void UseFile(string path) {
            if(!File.Exists(path)||!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)) {
                status.Text="请选择存在的 EXE 文件。";return;
            }
            SelectedName=Path.GetFileName(path);DialogResult=DialogResult.OK;
        }
        protected override void Dispose(bool disposing) {
            if(disposing&&!IsDisposed){closed.Cancel();closed.Dispose();}
            base.Dispose(disposing);
        }
    }
}
