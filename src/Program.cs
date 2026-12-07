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
using Microsoft.Win32;

namespace GameBoost {
    public static class RunLog {
        public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameBoostLauncher","logs");
        static readonly object gate=new object();
        public static void Write(string message) {
            try { lock(gate) { Directory.CreateDirectory(Folder); File.AppendAllText(Path.Combine(Folder,"launcher-"+DateTime.Now.ToString("yyyy-MM-dd")+".log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+message+Environment.NewLine); } } catch {}
        }
    }
    public static class GameLaunch {
        internal static void FocusSteamGame(LaunchProfile profile,string original) {
            var names=GameExitSupervisor.Names(profile);
            if(names.Length==0) {
                string fallback=String.IsNullOrWhiteSpace(profile.Executable)?original:profile.Executable;
                names=GameExitSupervisor.Names(new LaunchProfile { ProcessName=Path.GetFileName(fallback) });
            }
            if(names.Length==0)return;
            int session;
            using(var self=Process.GetCurrentProcess())session=self.SessionId;
            var elapsed=Stopwatch.StartNew();
            while(elapsed.ElapsedMilliseconds<60000) {
                foreach(string name in names) {
                    var candidates=Process.GetProcessesByName(name);
                    try {
                        foreach(var candidate in candidates) {
                            if(candidate.SessionId!=session)continue;
                            IntPtr window=candidate.MainWindowHandle;
                            if(window==IntPtr.Zero)continue;
                            if(GameBoost.Visual.Desktop.Front(window,true,"游戏")) {
                                RunLog.Write("游戏已在前台："+profile.Name);
                                return;
                            }
                            RunLog.Write("Windows 未将游戏切到前台："+profile.Name);
                            return;
                        }
                    } catch(InvalidOperationException) {
                        // A bootstrap process can exit while its windows are being enumerated.
                    } catch(Win32Exception e) {
                        RunLog.Write("无法读取游戏窗口："+e.Message);
                        return;
                    } finally {
                        foreach(var candidate in candidates)candidate.Dispose();
                    }
                }
                Thread.Sleep(400);
            }
            RunLog.Write("等待游戏主窗口超时："+profile.Name);
        }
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
        const string CompatibilityLayers=@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
        public static string Executable { get { return Application.ExecutablePath; } }
        [STAThread]
        public static int Main(string[] args) {
            bool administrator;
            using(var identity=WindowsIdentity.GetCurrent())
                administrator=new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            bool defaultAdministrator=administrator&&RequiresCompatibilitySetting(args)&&IsDefaultAdminConfigured(Executable);
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            return Run(args,administrator,defaultAdministrator,message=>ShowAdministratorNotice(message,30000));
        }
        internal static bool RequiresCompatibilitySetting(string[] args) {
            if(args.Length==2&&(args[0]==StartupUpdate.ApplyArgument||args[0]=="--accelerate"))return false;
            return !IsWatchRequest(args);
        }
        static bool IsWatchRequest(string[] args) { return args.Length>=2&&args.Length<=5&&(args[0]=="--watch"||args[0]==GameExitSupervisor.OptionalWatchArgument); }
        internal static bool HasRunAsAdminLayer(string value) {
            return value!=null&&Regex.IsMatch(value,@"(?:^|[\s~])RUNASADMIN(?:\s|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
        internal static bool IsDefaultAdminConfigured(string executable) {
            foreach(var root in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
                try {
                    using(var key=root.OpenSubKey(CompatibilityLayers))
                        if(key!=null&&HasRunAsAdminLayer(key.GetValue(executable) as string))return true;
                } catch(UnauthorizedAccessException) {}
                catch(System.Security.SecurityException) {}
                catch(IOException) {}
            }
            return false;
        }
        internal static void ShowAdministratorNotice(string message,int timeoutMs) {
            using(var dialog=new LauncherAlert("请设置为管理员运行",message,horizontalInset:47,headingGap:25,clientHeight:314,topInset:51,
                closePosition:new Point(343,253)) {
                StartPosition=FormStartPosition.CenterScreen,ShowInTaskbar=true
            })
            using(var timeout=new System.Windows.Forms.Timer { Interval=timeoutMs }) {
                timeout.Tick+=(sender,e)=>{
                    timeout.Stop();
                    dialog.Close();
                };
                timeout.Start();
                dialog.ShowDialog();
            }
        }
        internal static int Run(string[] args,bool administrator,bool defaultAdministrator,Action<string> showNotice) {
            bool requiresSetting=RequiresCompatibilitySetting(args);
            if(!administrator||(requiresSetting&&!defaultAdministrator)) {
                RunLog.Write(!administrator?"启动权限检查：当前没有管理员权限，显示设置提示。":"启动权限检查：未设置默认管理员运行，显示设置提示。");
                showNotice("1. 右键 BoostThenPlay.exe，选择「属性 → 兼容性」。\n"+
                    "2. 勾选「以管理员身份运行此程序」，点击「确定」。\n"+
                    "3. 再重新打开应用。");
                RunLog.Write("权限提示已关闭，程序退出。");
                return 2;
            }
            try {
                if(args.Length==2 && args[0]==StartupUpdate.ApplyArgument)
                    return StartupUpdate.Apply(Executable,args[1]);
                int identityResult=SetCurrentProcessExplicitAppUserModelID("BoostThenPlay.GameBoostLauncher");
                if(identityResult<0)RunLog.Write("未能设置启动器的任务栏标识："+identityResult.ToString("X8"));
                RunLog.Write(requiresSetting?"启动权限检查：已设置默认管理员运行且当前权限有效。":"启动权限检查：当前管理员权限有效，继续运行。");
                var store=SettingsStore.Default(); var settings=store.Load();
                if(args.Length==0 || (args.Length<=2 && args[0]==StartupUpdate.RestartArgument)) {
                    string stageId=args.Length==2?args[1]:null;
                    Task.Run(()=>StartupUpdate.CleanupOnStartup(Executable,stageId));
                    Application.Run(new MainForm(store,settings,checkOnOpen:args.Length==0)); return 0;
                }
                if(IsWatchRequest(args)) {
                    var watched=settings.Profiles.FirstOrDefault(p=>p.Id==args[1]);
                    if(watched==null) return 0;
                    int launchingPid=0;
                    Guid readyId=Guid.Empty;
                    if(args.Length>=3 && (!Int32.TryParse(args[2],out launchingPid) || launchingPid<=0))
                        throw new ArgumentException("退出监控启动参数无效。");
                    if(args.Length>=4 && (!Guid.TryParseExact(args[3],"N",out readyId) || readyId==Guid.Empty))
                        throw new ArgumentException("退出监控就绪参数无效。");
                    if(args.Length==5) {
                        int activeId;
                        if(!Int32.TryParse(args[4],out activeId)||activeId<=0)throw new ArgumentException("退出监控游戏 ID 无效。");
                        watched.GameId=activeId;
                    }
                    return GameExitSupervisor.Run(store,settings,watched,launchingPid,readyId,expectGame:args[0]=="--watch");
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
        internal static IntPtr AdActivationOwner(string mode,bool closeAds,IntPtr progressWindow) {
            return mode=="--launch" && closeAds ? progressWindow : IntPtr.Zero;
        }
        async Task RunAsync() {
            try {
                int resultCode=0;
                RunLog.Write("开始："+profile.Name);
                var progress=new Progress<string>(text=>{ state.Text=text; RunLog.Write(text); });
                // Closing ads brings LeiGod to the foreground and can interrupt Steam Remote Play.
                bool closeAds=mode!="--steam" && settings.CloseLeiGodAds;
                IntPtr adOwner=AdActivationOwner(mode,closeAds,Handle);
                int activeId=await new LeigodProvider().AccelerateAsync(profile.GameId,settings.ClientPath,settings.TimeoutSeconds,progress,cancel.Token,closeAds,adOwner);
                cancel.Token.ThrowIfCancellationRequested();
                await GameExitSupervisor.PrepareAsync(this,profile,activeId,cancel.Token,expectGame:mode!="--launch"||profile.TargetType!="None",steamLaunch:mode=="--steam");
                cancel.Token.ThrowIfCancellationRequested();
                if(mode=="--steam") {
                    state.Text="正在启动游戏…";
                    using(var process=GameLaunch.StartOriginal(original[0],original.Skip(1).ToArray(),Environment.CurrentDirectory)) {
                        Hide();
                        RunLog.Write("加速成功，已执行 Steam 游戏启动命令。");
                        Task focus=Task.Run(()=>GameLaunch.FocusSteamGame(profile,original[0]));
                        if(process!=null) {
                            RunLog.Write("等待 Steam 游戏启动进程退出，PID="+process.Id+"。");
                            await Task.Run(()=>process.WaitForExit());
                            resultCode=process.ExitCode;
                            RunLog.Write("Steam 游戏启动进程已退出，PID="+process.Id+"，退出码="+resultCode+"。");
                        }
                        await focus;
                    }
                } else if(mode=="--launch") { GameLaunch.StartProfile(profile); RunLog.Write("游戏启动请求已发送，尚未确认游戏进程。"); }
                ExitStatus=resultCode; Close();
            } catch(OperationCanceledException) { RunLog.Write("已取消启动；雷神当前状态保留。"); ExitStatus=2; Close(); }
            catch(Exception e) { RunLog.Write("错误："+e.Message); state.Text="启动已停止"; Theme.Notice(this,"未能完成加速启动",e.Message); ExitStatus=3; Close(); }
        }
    }
}
