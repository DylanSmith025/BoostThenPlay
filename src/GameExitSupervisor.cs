using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace GameBoost {
    public sealed class PauseSupersededException : Exception {}
    public sealed class TotalTimeGuard : IDisposable {
        readonly Mutex mutex=new Mutex(false,@"Local\GameBoostLauncher.TotalTimePause"); bool held;
        public TotalTimeGuard() { try { held=mutex.WaitOne(45000); } catch(AbandonedMutexException) { held=true; } if(!held) {mutex.Dispose();throw new InvalidOperationException("另一个计时操作尚未结束，请稍后重试。");} }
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
        public static void Start(LaunchProfile profile) {
            if(!profile.PauseTimeOnExit) return;
            if(Names(profile).Length==0) { RunLog.Write("未配置游戏进程，未启用退出后自动暂停："+profile.Name); return; }
            using(new TotalTimeGuard()) using(var worker=Process.Start(new ProcessStartInfo(Program.Executable,"--watch "+profile.Id) { UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory })) {
                if(worker!=null) { WriteLease(LeaseFile(worker.Id),worker,profile.GameId,DateTime.UtcNow.AddSeconds(150).Ticks); RemoveIntents(profile.GameId); }
            }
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
            using(new TotalTimeGuard()) using(var process=Process.GetCurrentProcess()) { WriteLease(LeaseFile(process.Id),process,gameId,active?Int64.MaxValue:DateTime.UtcNow.AddSeconds(150).Ticks); RemoveIntents(gameId); }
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
            if(!Directory.Exists(root)) return -1;
            string file=Directory.GetFiles(root,"socket-*.log").Where(f=>Regex.IsMatch(Path.GetFileName(f),@"^socket-\d{4}-\d{2}-\d{2}\.log$")).OrderByDescending(f=>f,StringComparer.Ordinal).FirstOrDefault();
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
        static void Notice(string text,bool failed) {
            RunLog.Write(text);
            try { Directory.CreateDirectory(notices); File.WriteAllText(Path.Combine(notices,DateTime.UtcNow.Ticks+".json"),Json.New().Serialize(new Dictionary<string,object>{{"text",text},{"error",failed}})); } catch {}
        }
        public static int Run(SettingsStore store,LauncherSettings settings,LaunchProfile profile) {
            if(!profile.PauseTimeOnExit || Names(profile).Length==0) return 0;
            string clientPath=settings.ClientPath;
            try {
                AddLease(profile.GameId,false);
                var state=new GameExitState(TimeSpan.FromSeconds(5)); var names=Names(profile); DateTime deadline=DateTime.UtcNow.AddSeconds(150);
                RunLog.Write("后台检测游戏退出："+profile.Name);
                while(true) {
                    bool alive=Running(names);
                    if(alive && !state.Seen) {
                        AddLease(profile.GameId,true);
                        Notice("已检测到游戏进程；退出后将尝试暂停总时长："+profile.Name,false);
                    }
                    if(state.Observe(alive,DateTime.UtcNow)) {
                        try { using(new TotalTimeGuard()) {
                            RemoveLease();
                            var latest=store.Load(); var current=latest.Profiles.FirstOrDefault(p=>p.Id==profile.Id);
                            clientPath=latest.ClientPath;
                            if(current==null || !current.PauseTimeOnExit) { RunLog.Write("自动暂停已关闭，未更改总时长。"); return 0; }
                            if(!Names(current).SequenceEqual(names,StringComparer.OrdinalIgnoreCase)) {RunLog.Write("游戏进程配置已更改，跳过本次自动暂停。");return 0;}
                            Action checkActivity=()=>{
                                if(Running(names)||!MayPause(profile.GameId,ActiveGame(latest.ClientPath),OtherLeases()))throw new PauseSupersededException();
                            };
                            checkActivity();
                            RunLog.Write("游戏已退出 5 秒，正在识别雷神的暂停按钮："+profile.Name);
                            string result=AutoPausePrompt.Run(token=>{
                                checkActivity();token.ThrowIfCancellationRequested();
                                return VisualTimePause.Run(latest.ClientPath,RunLog.Write,token,checkActivity,
                                    foregroundRetryMs:2500,closeAds:latest.CloseLeiGodAds);
                            },RunLog.Write);
                            Notice(result,false);
                            return 0;
                        } } catch(PauseSupersededException) {
                            if(Running(names)) {state.Observe(true,DateTime.UtcNow);AddLease(profile.GameId,true);continue;}
                            RunLog.Write("检测到新的游戏活动，跳过总时长暂停。");return 0;
                        }
                    }
                    if(!state.Seen && DateTime.UtcNow>deadline) { RunLog.Write("未检测到游戏启动，未更改总时长："+profile.Name); return 0; }
                    Thread.Sleep(900);
                }
            } catch(OperationCanceledException e) {
                Notice(e.Message,false);return 0;
            } catch(Exception) {
                Notice(PauseFailureDialog.FailureText,true);
                PauseFailureDialog.ShowFailure(null,clientPath);
                return 1;
            }
            finally { try {using(new TotalTimeGuard()) RemoveLease();}catch{RemoveLease();} }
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
