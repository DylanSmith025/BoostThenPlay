using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace GameBoost {
    public sealed class PauseSupersededException : Exception {}
    public sealed class TotalTimeGuard : IDisposable {
        readonly Mutex mutex=new Mutex(false,@"Local\GameBoostLauncher.TotalTimePause"); bool held;
        public TotalTimeGuard():this(CancellationToken.None) {}
        internal TotalTimeGuard(CancellationToken cancellation) {
            try {
                held=cancellation.CanBeCanceled
                    ? WaitHandle.WaitAny(new WaitHandle[]{mutex,cancellation.WaitHandle},45000)==0
                    : mutex.WaitOne(45000);
            } catch(AbandonedMutexException) { held=true; }
            if(held)return;
            mutex.Dispose();
            cancellation.ThrowIfCancellationRequested();
            throw new InvalidOperationException("另一个计时操作尚未结束，请稍后重试。");
        }
        public void Dispose() { if(held) {held=false;mutex.ReleaseMutex();}mutex.Dispose(); }
    }
    public sealed class GameExitState {
        readonly TimeSpan grace; bool seen; DateTime? missing;
        public GameExitState(TimeSpan grace) { this.grace=grace; }
        public bool Seen { get { return seen; } }
        public bool Observe(bool running,DateTime now) {
            if(running) { seen=true;missing=null;return false; }
            if(!seen) return false;
            if(!missing.HasValue) missing=now;
            return now-missing.Value>=grace;
        }
    }
    public static class GameExitSupervisor {
        internal const int ExitConfirmationSeconds=2;
        const int ProcessDetectionSeconds=150, WatchReadyTimeoutMs=3000;
        static readonly string leases=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameBoostLauncher","watchers");
        static readonly string notices=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameBoostLauncher","notices");
        public static bool MayPause(int expectedGame,int activeGame,int otherWatchers) { return otherWatchers==0 && (activeGame==0 || activeGame==expectedGame); }
        public static string[] Names(LaunchProfile profile) {
            string value=profile.ProcessName??"";
            return Regex.Split(value,@"[;,|\r\n]+").Select(x=>x.Trim().Trim('"')).Where(x=>x!="").Select(Path.GetFileNameWithoutExtension).Where(x=>x!="" && !String.Equals(x,"steam",StringComparison.OrdinalIgnoreCase) && !String.Equals(x,"leigod",StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public static bool Running(string[] names) {
            foreach(string name in names) try { var processes=Process.GetProcessesByName(name); try { if(processes.Length>0) return true; } finally { foreach(var p in processes) p.Dispose(); } } catch {}
            return false;
        }
        internal const string OptionalWatchArgument="--watch-optional";
        internal static async Task<bool> PrepareAsync(Form owner,LaunchProfile profile,int activeId,CancellationToken cancellation,bool expectGame=true,bool steamLaunch=false) {
            if(!profile.PauseTimeOnExit)return false;
            string reason;
            try {
                if(Names(profile).Length==0)reason="未配置游戏进程。";
                else if(await Task.Run(()=>StartAndWait(profile,activeId,cancellation,expectGame,steamLaunch),cancellation))return true;
                else reason="未收到退出监控的就绪确认。";
            } catch(OperationCanceledException) { throw; }
            catch(Exception e) {
                RunLog.Write("退出监控启动失败："+e.Message);
                reason="无法启动退出监控。";
            }
            cancellation.ThrowIfCancellationRequested();
            string message=reason+"退出「"+profile.Name+"」后，请手动暂停雷神时长。";
            Notice(message,true);
            LauncherAlert.ShowTimed(owner,"本次需手动暂停",message);
            return false;
        }
        static string ReadyEventName(Guid id) { return @"Local\GameBoostLauncher.WatchReady."+id.ToString("N"); }
        static Process StartSteamWatcher(string arguments) {
            // Steam can terminate its launcher's descendants when the player presses Stop.
            // Ask local Windows management to start only the monitor, in this user's desktop.
            using(var processClass=new ManagementClass("Win32_Process"))
            using(var startupClass=new ManagementClass("Win32_ProcessStartup"))
            using(var startup=startupClass.CreateInstance())
            using(var input=processClass.GetMethodParameters("Create")) {
                startup["WinstationDesktop"]=@"WinSta0\Default";
                input["ProcessStartupInformation"]=startup;
                input["CommandLine"]=WinArguments.Quote(Program.Executable)+" "+arguments;
                input["CurrentDirectory"]=AppDomain.CurrentDomain.BaseDirectory;
                using(var output=processClass.InvokeMethod("Create",input,null)) {
                    uint code=Convert.ToUInt32(output["ReturnValue"]);
                    if(code!=0)throw new InvalidOperationException("Windows 未能启动独立 Steam 退出监控，错误码 "+code+"。");
                    return Process.GetProcessById(Convert.ToInt32(output["ProcessId"]));
                }
            }
        }
        static bool StartAndWait(LaunchProfile profile,int activeId,CancellationToken cancellation,bool expectGame,bool steamLaunch) {
            cancellation.ThrowIfCancellationRequested();
            var id=Guid.NewGuid();
            string processId;
            using(var current=Process.GetCurrentProcess())processId=current.Id.ToString();
            string args=WinArguments.Join(new[]{expectGame?"--watch":OptionalWatchArgument,profile.Id,processId,id.ToString("N"),activeId.ToString()});
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,ReadyEventName(id)))
            using(var worker=steamLaunch?StartSteamWatcher(args):Process.Start(new ProcessStartInfo(Program.Executable,args) { UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory })) {
                if(worker==null)return false;
                bool confirmed=false;
                try {
                    confirmed=WaitForReady(ready,()=>worker.HasExited,cancellation,WatchReadyTimeoutMs);
                    if(confirmed&&steamLaunch)RunLog.Write("独立 Steam 退出监控已就绪，PID="+worker.Id+"。");
                    return confirmed;
                } finally {
                    if(!confirmed)try {
                        if(!worker.HasExited)worker.Kill();
                        if(worker.WaitForExit(500))File.Delete(LeaseFile(worker.Id));
                    } catch(Exception e) { RunLog.Write("未能清理未就绪的退出监控："+e.Message); }
                }
            }
        }
        internal static bool WaitForReady(WaitHandle ready,Func<bool> hasExited,CancellationToken cancellation,int timeoutMs) {
            var elapsed=Stopwatch.StartNew();
            int remaining;
            while((remaining=timeoutMs-(int)elapsed.ElapsedMilliseconds)>0) {
                cancellation.ThrowIfCancellationRequested();
                if(hasExited())return false;
                if(ready.WaitOne(Math.Min(50,remaining))) {
                    cancellation.ThrowIfCancellationRequested();
                    return !hasExited();
                }
            }
            cancellation.ThrowIfCancellationRequested();
            return false;
        }
        static string LeaseFile(int pid) { return Path.Combine(leases,pid+".json"); }
        static void WriteLease(string file,Process process,int gameId,long expires) {
            Directory.CreateDirectory(leases);
            File.WriteAllText(file,Json.New().Serialize(new Dictionary<string,object>{{"pid",process.Id},{"started",process.StartTime.ToUniversalTime().Ticks.ToString()},{"game",gameId},{"expires",expires.ToString()}}));
        }
        static string IntentFile(int gameId) { return Path.Combine(leases,Process.GetCurrentProcess().Id+"."+gameId+".intent.json"); }
        public static void RegisterIntent(int gameId) { using(new TotalTimeGuard()) using(var current=Process.GetCurrentProcess()) WriteLease(IntentFile(gameId),current,gameId,DateTime.UtcNow.AddSeconds(180).Ticks); }
        public static void CancelIntent(int gameId) { using(new TotalTimeGuard()) {try{File.Delete(IntentFile(gameId));}catch{}} }
        static void RemoveIntents(int gameId) {
            try { File.Delete(IntentFile(gameId)); } catch {}
        }
        static void AddLease(int gameId,bool active) {
            using(new TotalTimeGuard()) using(var process=Process.GetCurrentProcess()) { WriteLease(LeaseFile(process.Id),process,gameId,active?Int64.MaxValue:DateTime.UtcNow.AddSeconds(ProcessDetectionSeconds).Ticks); RemoveIntents(gameId); }
        }
        static void RemoveLease() { try { File.Delete(LeaseFile(Process.GetCurrentProcess().Id)); } catch {} }
        static int OtherLeases() {
            if(!Directory.Exists(leases)) return 0;
            int total=0;
            foreach(string file in Directory.GetFiles(leases,"*.json")) try {
                var data=Json.Obj(Json.New().DeserializeObject(File.ReadAllText(file))); int pid=Json.Number(data,"pid",0); long ticks;
                long expires; if(pid<=0 || !Int64.TryParse(Json.Text(data,"started"),out ticks) || (Int64.TryParse(Json.Text(data,"expires"),out expires) && expires<DateTime.UtcNow.Ticks)) continue;
                using(var process=Process.GetProcessById(pid)) if(process.StartTime.ToUniversalTime().Ticks==ticks && !process.HasExited) total++;
            } catch {}
            return total;
        }
        public static int ActiveGame(string clientPath) {
            string root=Path.Combine(Path.GetDirectoryName(clientPath),"resources","llogs");
            string file=LeiGodLogTail.Latest(root,"socket-");
            if(file==null) return -1;
            string[] lines=NativeTimeSession.ReadTail(file,512*1024).Split('\n');
            for(int i=lines.Length-1;i>=0;i--) {
                const string marker="[socket]: receive "; int at=lines[i].IndexOf(marker,StringComparison.Ordinal);if(at<0) continue;
                try {
                    var evt=Json.Obj(Json.New().DeserializeObject(lines[i].Substring(at+marker.Length))); if(Json.Number(evt,"code",0)!=200) continue;
                    var data=Json.Obj(Json.Get(evt,"data")); int method=Json.Number(evt,"method",0),notify=Json.Number(evt,"notify",0);
                    if(method==100007) return 0;
                    if(method==100008 && (notify==1 || notify==7)) return Json.Number(data,"game_id",-1);
                } catch {}
            }
            return -1;
        }
        internal static void Notice(string text,bool failed) {
            RunLog.Write(text);
            try { Directory.CreateDirectory(notices); File.WriteAllText(Path.Combine(notices,DateTime.UtcNow.Ticks+".json"),Json.New().Serialize(new Dictionary<string,object>{{"text",text},{"error",failed}})); } catch {}
        }
        internal static string StopEventName(int pid) { return @"Local\GameBoostLauncher.WatchStop."+pid; }
        internal static void NotifyManualPause(string leaseDirectory=null) {
            try {
                string folder=leaseDirectory??leases;
                if(!Directory.Exists(folder))return;
                foreach(string file in Directory.GetFiles(folder,"*.json")) {
                    int pid;
                    if(!Int32.TryParse(Path.GetFileNameWithoutExtension(file),out pid))continue;
                    EventWaitHandle signal;
                    if(EventWaitHandle.TryOpenExisting(StopEventName(pid),out signal))using(signal)signal.Set();
                }
            } catch(Exception e) { RunLog.Write("手动暂停已确认，但未能通知退出监控："+e.Message); }
        }
        public static int Run(SettingsStore store,LauncherSettings settings,LaunchProfile profile,int launchingPid=0,Guid readyId=default(Guid),bool expectGame=true) {
            if(!profile.PauseTimeOnExit || Names(profile).Length==0) return 0;
            string clientPath=settings.ClientPath;
            bool initialized=false;
            EventWaitHandle stopped=null;
            try {
                using(new TotalTimeGuard()) {
                    using(var current=Process.GetCurrentProcess())
                        stopped=new EventWaitHandle(false,EventResetMode.ManualReset,StopEventName(current.Id));
                    AddLease(profile.GameId,false);
                    if(launchingPid>0) File.Delete(Path.Combine(leases,launchingPid+"."+profile.GameId+".intent.json"));
                    if(readyId!=Guid.Empty)using(var ready=EventWaitHandle.OpenExisting(ReadyEventName(readyId)))ready.Set();
                }
                initialized=true;
                var state=new GameExitState(TimeSpan.FromSeconds(ExitConfirmationSeconds)); var names=Names(profile); DateTime deadline=DateTime.UtcNow.AddSeconds(ProcessDetectionSeconds);
                RunLog.Write("后台检测游戏退出："+profile.Name);
                while(true) {
                    if(stopped.WaitOne(0))return 0;
                    bool alive=Running(names);
                    if(alive && !state.Seen) {
                        AddLease(profile.GameId,true);
                        Notice("已检测到游戏进程；退出后将尝试暂停总时长："+profile.Name,false);
                    }
                    if(state.Observe(alive,DateTime.UtcNow)) {
                        try { using(new TotalTimeGuard()) {
                            if(stopped.WaitOne(0))return 0;
                            RemoveLease();
                            var latest=store.Load(); var current=latest.Profiles.FirstOrDefault(p=>p.Id==profile.Id);
                            clientPath=latest.ClientPath;
                            if(current==null || !current.PauseTimeOnExit) { RunLog.Write("自动暂停已关闭，未更改总时长。"); return 0; }
                            if(!Names(current).SequenceEqual(names,StringComparer.OrdinalIgnoreCase)) {RunLog.Write("游戏进程配置已更改，跳过本次自动暂停。");return 0;}
                            Action checkActivity=()=>{
                                if(Running(names)||!MayPause(profile.GameId,ActiveGame(latest.ClientPath),OtherLeases()))throw new PauseSupersededException();
                            };
                            checkActivity();
                            RunLog.Write("游戏已退出 "+ExitConfirmationSeconds+" 秒，正在识别雷神的暂停按钮："+profile.Name);
                            Func<CancellationToken,Action,string> attempt=(token,keepPromptAbove)=>{
                                checkActivity();token.ThrowIfCancellationRequested();
                                return VisualTimePause.Run(latest.ClientPath,RunLog.Write,token,checkActivity,
                                    foregroundRetryMs:2500,closeAds:latest.CloseLeiGodAds,keepPromptAbove:keepPromptAbove,
                                    minimizeAfterPause:latest.MinimizeLeiGodAfterPause);
                            };
                            string result=AutoPausePrompt.Run(attempt,RunLog.Write);
                            Notice(result,false);
                            return 0;
                        } } catch(PauseSupersededException) {
                            if(Running(names)) {state.Observe(true,DateTime.UtcNow);AddLease(profile.GameId,true);continue;}
                            RunLog.Write("检测到新的游戏活动，跳过总时长暂停。");return 0;
                        }
                    }
                    if(!state.Seen && DateTime.UtcNow>deadline) {
                        if(!expectGame||stopped.WaitOne(0))return 0;
                        string message="在 "+ProcessDetectionSeconds+" 秒内未检测到「"+profile.Name+"」的游戏进程。请检查配置中的进程名，本次退出游戏后请手动暂停雷神时长。";
                        Notice(message,true);
                        LauncherAlert.ShowTimed(null,"未检测到游戏进程",message);
                        return 0;
                    }
                    if(stopped.WaitOne(state.Seen?250:900))return 0;
                }
            } catch(OperationCanceledException e) {
                Notice(e.Message,false);return 0;
            } catch(Exception e) {
                RunLog.Write("自动暂停失败："+e.GetType().Name+"，"+e.Message);
                if(!initialized&&readyId!=Guid.Empty)return 1;
                Notice(PauseFailureDialog.FailureText,true);
                PauseFailureDialog.ShowFailure(null,clientPath,autoCloseMs:5000);
                return 1;
            }
            finally { try {using(new TotalTimeGuard()) RemoveLease();}catch{RemoveLease();} if(stopped!=null)stopped.Dispose(); }
        }
        public static string[] ReadNotices() {
            if(!Directory.Exists(notices)) return new string[0]; var messages=new List<string>();
            foreach(string file in Directory.GetFiles(notices,"*.json").OrderBy(x=>x,StringComparer.Ordinal).Take(20)) try {
                var data=Json.Obj(Json.New().DeserializeObject(File.ReadAllText(file))); messages.Add(Json.Text(data,"text")); File.Delete(file);
            } catch {}
            return messages.ToArray();
        }
    }
}
