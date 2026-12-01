using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace GameBoost {
    public enum ElevationResult { Continue,Relaunched,Cancelled }
    public static class StartupElevation {
        public static ProcessStartInfo Request(string executable,string[] arguments,string workingDirectory) {
            return new ProcessStartInfo(executable,WinArguments.Join(arguments)) {
                UseShellExecute=true,Verb="runas",WorkingDirectory=workingDirectory
            };
        }
        public static ElevationResult Check(bool administrator,Action requestElevation,string[] arguments=null) {
            // Steam's wrapper must keep the client token and inherited launch context.
            if(arguments!=null && arguments.Length>0 && arguments[0]=="--steam")return ElevationResult.Continue;
            if(administrator)return ElevationResult.Continue;
            try {requestElevation();return ElevationResult.Relaunched;}
            catch(Win32Exception e) {if(e.NativeErrorCode==1223)return ElevationResult.Cancelled;throw;}
        }
        public static ElevationResult EnsureAdministrator(string[] arguments) {
            bool administrator;
            using(var identity=WindowsIdentity.GetCurrent())administrator=new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            return Check(administrator,()=>{
                using(var process=Process.Start(Request(Program.Executable,arguments,Environment.CurrentDirectory))) {
                    if(process==null)throw new InvalidOperationException("未能启动管理员权限的启动器。");
                }
            },arguments);
        }
    }
    public static class RunLog {
        public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameBoostLauncher","logs");
        static readonly object gate=new object();
        public static void Write(string message) {
            try { lock(gate) { Directory.CreateDirectory(Folder); File.AppendAllText(Path.Combine(Folder,"launcher-"+DateTime.Now.ToString("yyyy-MM-dd")+".log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+message+Environment.NewLine); } } catch {}
        }
    }
    public static class GameLaunch {
        public static Process StartOriginal(string executable,string[] arguments,string workingDirectory) {
            if(String.IsNullOrWhiteSpace(executable) || !Path.IsPathRooted(executable) || !File.Exists(executable)) throw new FileNotFoundException("没有找到游戏启动文件："+executable);
            using(new TotalTimeGuard()) return Process.Start(new ProcessStartInfo(executable,WinArguments.Join(arguments)) { UseShellExecute=false,WorkingDirectory=String.IsNullOrWhiteSpace(workingDirectory)?Path.GetDirectoryName(executable):workingDirectory });
        }
        public static Process StartProfile(LaunchProfile profile) {
            if(profile.TargetType=="None") return null;
            if(profile.TargetType=="Steam") {
                if(!Regex.IsMatch(profile.SteamAppId??"",@"^\d+$")) throw new InvalidOperationException("请为此配置填写有效的 Steam App ID。");
                using(new TotalTimeGuard()) return Process.Start(new ProcessStartInfo("steam://rungameid/"+profile.SteamAppId) { UseShellExecute=true });
            }
            if(!File.Exists(profile.Executable)) throw new FileNotFoundException("没有找到游戏程序，请编辑配置重新选择。");
            using(new TotalTimeGuard()) return Process.Start(new ProcessStartInfo(profile.Executable,profile.Arguments??"") { UseShellExecute=true,WorkingDirectory=Directory.Exists(profile.WorkingDirectory)?profile.WorkingDirectory:Path.GetDirectoryName(profile.Executable) });
        }
    }
    public static class Program {
        public const string DisplayName="BoostThenPlay";
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
        public static string Executable { get { return Application.ExecutablePath; } }
        [STAThread]
        public static int Main(string[] args) {
            try {
                if(args.Length==2 && args[0]==StartupUpdate.ApplyArgument)
                    return StartupUpdate.Apply(Executable,args[1]);
                var elevation=StartupElevation.EnsureAdministrator(args);
                if(elevation!=ElevationResult.Continue) {
                    if(elevation==ElevationResult.Cancelled)RunLog.Write("已取消管理员授权，程序退出。");
                    return elevation==ElevationResult.Cancelled?2:0;
                }
                int identityResult=SetCurrentProcessExplicitAppUserModelID("BoostThenPlay.GameBoostLauncher");
                if(identityResult<0)RunLog.Write("未能设置启动器的任务栏标识："+identityResult.ToString("X8"));
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                RunLog.Write(args.Length>0&&args[0]=="--steam"?"Steam 启动：保留 Steam 的权限和启动环境。":"启动权限检查：已是管理员，继续运行。");
                var store=SettingsStore.Default(); var settings=store.Load();
                if(args.Length==0 || (args.Length==1 && args[0]==StartupUpdate.RestartArgument)) {
                    Application.Run(new MainForm(store,settings,checkOnOpen:args.Length==0)); return 0;
                }
                if(args.Length==2 && args[0]=="--watch") {
                    var watched=settings.Profiles.FirstOrDefault(p=>p.Id==args[1]);
                    if(watched==null) return 0;
                    return GameExitSupervisor.Run(store,settings,watched);
                }
                if(args.Length<2 || !(new[]{"--steam","--accelerate","--launch"}).Contains(args[0])) throw new ArgumentException("启动参数无效。直接打开程序即可管理游戏配置。");
                var profile=settings.Profiles.FirstOrDefault(p=>p.Id==args[1]);
                if(profile==null) throw new InvalidOperationException("没有找到这款游戏的配置。请打开启动器重新生成启动命令；分享给别人时，对方需要先添加自己的配置。");
                string[] original=new string[0];
                if(args[0]=="--steam") {
                    if(args.Length<4 || args[2]!="--") throw new ArgumentException("Steam 启动命令不完整，请重新复制启动项，并保留 %command%。");
                    original=args.Skip(3).ToArray();
                    if(!Path.IsPathRooted(original[0]) || !File.Exists(original[0])) throw new FileNotFoundException("Steam 传入的游戏启动文件不存在："+original[0]);
                }
                if(!File.Exists(settings.ClientPath)) settings.ClientPath=ClientDetection.FindLeigod();
                using(var window=new ProgressWindow(settings,profile,args[0],original)) { Application.Run(window); return window.ExitStatus; }
            } catch(Exception e) { RunLog.Write("错误："+e.Message); Theme.Notice(null,"无法打开启动器",e.Message); return 1; }
        }
    }
    public sealed class ProgressWindow : Form {
        readonly LauncherSettings settings; readonly LaunchProfile profile; readonly string mode; readonly string[] original;
        readonly CancellationTokenSource cancel=new CancellationTokenSource(); readonly Label state; readonly Button cancelButton;
        public int ExitStatus=1;
        public ProgressWindow(LauncherSettings settings,LaunchProfile profile,string mode,string[] original) {
            SuspendLayout();
            this.settings=settings; this.profile=profile; this.mode=mode; this.original=original;
            Text=mode=="--accelerate"?"正在加速":"正在准备启动"; ClientSize=new Size(520,240); StartPosition=FormStartPosition.CenterScreen; FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false;
            BackColor=Theme.Canvas; Font=Theme.Font(10); Icon=Theme.CreateIcon();
            var body=new Card { Dock=DockStyle.Fill,Padding=new Padding(24,15,24,16),Margin=Padding.Empty };
            var title=Theme.Label(profile.Name,20,true);
            title.Dock=DockStyle.Top;title.Height=50;
            state=Theme.Label("正在准备加速…",12,false);
            state.Dock=DockStyle.Fill;state.AccessibleName="启动状态";
            var bar=new ProgressBar { Dock=DockStyle.Bottom,Height=6,Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=26 };
            body.Controls.Add(state);body.Controls.Add(bar);body.Controls.Add(title);
            cancelButton=Theme.Button("取消",false);
            cancelButton.Click+=(s,e)=>{state.Text="正在取消…";cancelButton.Enabled=false;cancel.Cancel();};
            var footer=Theme.Footer();
            footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,cancelButton));
            Controls.Add(body);Controls.Add(footer);
            KeyPreview=true;
            KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape && cancelButton.Enabled){cancelButton.PerformClick();e.SuppressKeyPress=true;}};
            FormClosing+=(s,e)=> { if(ExitStatus==1 && !cancel.IsCancellationRequested) cancel.Cancel(); };
            Shown+=async (s,e)=>await RunAsync();
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi; ResumeLayout(true);
        }
        async Task RunAsync() {
            try {
                int resultCode=0;
                RunLog.Write("开始："+profile.Name);
                var progress=new Progress<string>(text=>{ state.Text=text; RunLog.Write(text); });
                await new LeigodProvider().AccelerateAsync(profile.GameId,settings.ClientPath,settings.TimeoutSeconds,progress,cancel.Token,settings.CloseLeiGodAds);
                cancel.Token.ThrowIfCancellationRequested();
                if(mode=="--steam") {
                    state.Text="正在启动游戏…"; RunLog.Write("加速成功，交还 Steam 游戏启动命令。");
                    using(var process=GameLaunch.StartOriginal(original[0],original.Skip(1).ToArray(),Environment.CurrentDirectory)) {
                        Hide();
                        Task watch=profile.PauseTimeOnExit?Task.Run(()=>GameExitSupervisor.Run(SettingsStore.Default(),settings,profile)):Task.FromResult(0);
                        if(process!=null) { await Task.Run(()=>process.WaitForExit()); resultCode=process.ExitCode; }
                        await watch;
                    }
                } else if(mode=="--launch") { GameExitSupervisor.Start(profile); GameLaunch.StartProfile(profile); RunLog.Write("游戏启动请求已发送，尚未确认游戏进程。"); }
                else if(mode=="--accelerate") GameExitSupervisor.Start(profile);
                ExitStatus=resultCode; Close();
            } catch(OperationCanceledException) { RunLog.Write("已取消启动；雷神当前状态保留。"); ExitStatus=2; Close(); }
            catch(Exception e) { RunLog.Write("错误："+e.Message); state.Text="启动已停止"; Theme.Notice(this,"未能完成加速启动",e.Message); ExitStatus=3; Close(); }
        }
    }
}
