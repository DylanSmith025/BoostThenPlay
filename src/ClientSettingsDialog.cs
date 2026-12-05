using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameBoost {
    public sealed class ClientSettingsDialog : Form {
        readonly TextBox path; readonly NumericUpDown wait; readonly RadioButton connectionTab;
        public string ClientPath { get { return path.Text.Trim().Trim('"'); } }
        public int Timeout { get { return (int)wait.Value; } }
        internal bool UpdateStaged { get; private set; }
        public ClientSettingsDialog(LauncherSettings source,Func<Form,Button,Task<bool>> checkForUpdates=null) {
            SuspendLayout();
            Text="启动器设置";ClientSize=new Size(780,650);MinimumSize=Size;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;Font=Theme.Font(9.5f);BackColor=Theme.Canvas;Icon=Theme.CreateIcon();
            var footer=Theme.Footer();
            var save=Theme.Button("保存设置",true);save.Dock=DockStyle.Right;save.Width=120;save.Click+=(s,e)=>Save();
            var cancel=Theme.Button("取消",false);cancel.Dock=DockStyle.Right;cancel.Width=80;cancel.DialogResult=DialogResult.Cancel;
            footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,cancel,save));CancelButton=cancel;AcceptButton=save;
            var pages=new Panel { Dock=DockStyle.Fill };
            var accelerator=new Panel { Dock=DockStyle.Fill };
            var updates=new Panel { Dock=DockStyle.Fill };
            pages.Controls.Add(accelerator);
            pages.Controls.Add(updates);
            var navigation=new FlowLayoutPanel { Dock=DockStyle.Top,Height=48,Padding=new Padding(24,6,0,0),
                BackColor=Theme.Rail,WrapContents=false };
            connectionTab=SectionButton("雷神连接",accelerator);
            var updatesTab=SectionButton("检查更新",updates);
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
            connectionTab.Checked=true;
            var programLabel=Theme.Label("雷神客户端",12,true);programLabel.SetBounds(24,20,550,32);accelerator.Controls.Add(programLabel);
            var login=Theme.Label("选定客户端后，请在雷神里登录账号。",10,false);login.SetBounds(24,56,670,26);accelerator.Controls.Add(login);
            path=new TextBox{BackColor=Theme.Surface,ForeColor=Theme.Ink,Text=source.ClientPath,AccessibleName="雷神程序路径"};path.SetBounds(24,106,456,29);accelerator.Controls.Add(path);
            var choose=Theme.Button("选择文件",false);choose.SetBounds(492,96,116,44);choose.Click+=(s,e)=>{using(var picker=new OpenFileDialog{Filter="雷神程序|leigod.exe",Title="选择雷神程序"})if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.FileName;};accelerator.Controls.Add(choose);
            var detect=Theme.Button("自动检测",false);detect.SetBounds(616,96,116,44);detect.Click+=(s,e)=>{string found=ClientDetection.FindLeigod();if(found!="")path.Text=found;else Theme.Notice(this,"未找到雷神","请手动选择 leigod.exe。");};accelerator.Controls.Add(detect);
            var waitLabel=Theme.Label("等待加速连接的上限",12,true);waitLabel.SetBounds(24,176,600,32);accelerator.Controls.Add(waitLabel);
            wait=new NumericUpDown{BackColor=Theme.Surface,ForeColor=Theme.Ink,Minimum=15,Maximum=180,Increment=5,Value=Math.Max(15,Math.Min(180,source.TimeoutSeconds)),AccessibleName="加速连接等待上限"};wait.SetBounds(24,224,90,28);accelerator.Controls.Add(wait);
            var seconds=Theme.Label("秒（默认 90 秒）",10,false);seconds.SetBounds(128,220,420,30);accelerator.Controls.Add(seconds);
            var explanation=Theme.Label("在这段时间内连不上雷神时，本次启动会结束。",10,false);explanation.SetBounds(24,264,680,32);accelerator.Controls.Add(explanation);
            var exit=Theme.Label("已启用退出后暂停的游戏，会在退出约 "+GameExitSupervisor.ExitConfirmationSeconds+" 秒后尝试暂停雷神时长。",10,false);exit.SetBounds(24,320,680,48);accelerator.Controls.Add(exit);
            var header=new Panel{Dock=DockStyle.Top,Height=68,Padding=new Padding(24,8,24,8),BackColor=Theme.Rail};
            var title=Theme.Label("启动器设置",18,true);title.Dock=DockStyle.Fill;title.ForeColor=Theme.RailText;header.Controls.Add(title);
            Controls.Add(pages);Controls.Add(navigation);Controls.Add(header);Controls.Add(footer);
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
        void Save() {
            if(ClientPath!=""&&(!File.Exists(ClientPath)||!String.Equals(Path.GetFileName(ClientPath),"leigod.exe",StringComparison.OrdinalIgnoreCase))){connectionTab.Checked=true;path.Focus();Theme.Notice(this,"雷神路径无效","请选择有效的 leigod.exe 文件。");return;}
            DialogResult=DialogResult.OK;
        }
    }
}
