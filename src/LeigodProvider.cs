using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameBoost.Visual;

namespace GameBoost {
    public interface IAccelerationProvider {
        string Name { get; }
        Task AccelerateAsync(int gameId,string clientPath,int timeout,IProgress<string> progress,CancellationToken cancellation,bool closeAds=false);
    }
    public sealed class LogTail {
        string current; long offset; string pending="";
        public LogTail(string path) { current=path; offset=File.Exists(path)?new FileInfo(path).Length:0; }
        public string[] Read(string path) {
            if(!File.Exists(path)) return new string[0];
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(path!=current || file.Length<offset) { current=path; offset=0; pending=""; }
                file.Position=offset; string text;
                using(var reader=new StreamReader(file,Encoding.UTF8,true,4096,true)) { text=reader.ReadToEnd(); offset=file.Position; }
                string[] pieces=(pending+text).Split('\n'); pending=pieces[pieces.Length-1];
                if(pending.Length>1024*1024) pending="";
                var lines=new string[pieces.Length-1]; for(int i=0;i<lines.Length;i++) lines[i]=pieces[i].TrimEnd('\r'); return lines;
            }
        }
    }
    public sealed class LeigodProvider : IAccelerationProvider {
        public string Name { get { return "雷神"; } }
        public static bool? ParseState(IEnumerable<string> lines,int gameId) {
            bool? result=null;
            foreach(string line in lines) {
                const string marker="[socket]: receive "; int index=line.IndexOf(marker,StringComparison.Ordinal); if(index<0) continue;
                Dictionary<string,object> evt;
                try { evt=Json.Obj(Json.New().DeserializeObject(line.Substring(index+marker.Length))); } catch { continue; }
                var data=Json.Obj(Json.Get(evt,"data")); if(Json.Number(evt,"code",0)!=200 || data==null) continue;
                int method=Json.Number(evt,"method",0), game=Json.Number(data,"game_id",0), notify=Json.Number(evt,"notify",0);
                if(method==100007 && (game==-1 || game==gameId)) result=false;
                else if(method==100008 && notify==1) result=game==gameId && Json.Number(data,"acc_result",-1)==0;
                else if(method==100008 && notify==7) result=game==gameId && Json.Get(data,"delay")!=null;
            }
            return result;
        }
        public Task AccelerateAsync(int gameId,string clientPath,int timeout,IProgress<string> progress,CancellationToken cancellation,bool closeAds=false) {
            return Task.Run(()=>Accelerate(gameId,clientPath,timeout,progress,cancellation,closeAds),cancellation);
        }
        static void Report(IProgress<string> progress,string text) { if(progress!=null) progress.Report(text); }
        static string TodayLog(string folder,string prefix) { return Path.Combine(folder,prefix+DateTime.Now.ToString("yyyy-MM-dd")+".log"); }
        static void Invoke(string client,string uri,bool showWindow=false) { using(Process.Start(new ProcessStartInfo(client,uri) { UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(client),WindowStyle=showWindow?ProcessWindowStyle.Normal:ProcessWindowStyle.Hidden })) {} }
        internal static void OpenHome(string client,bool showWindow=false) { Invoke(client,"leigod://open/jump?path=home",showWindow); }
        static void Pause(int milliseconds,CancellationToken cancellation) { if(cancellation.WaitHandle.WaitOne(milliseconds)) cancellation.ThrowIfCancellationRequested(); }
        static bool CloseAd(IProgress<string> progress,CancellationToken cancellation) {
            IntPtr window;
            try { window=Desktop.FindWindow(); }
            catch(InvalidOperationException) { return false; }
            if(window==IntPtr.Zero || !LeiGodAd.TryClose(window,cancellation))return false;
            Report(progress,"已点击雷神广告关闭按钮。");
            return true;
        }
        void Accelerate(int gameId,string clientPath,int timeout,IProgress<string> progress,CancellationToken cancellation,bool closeAds) {
            if(gameId<=0) throw new InvalidOperationException("请先选择一款游戏。");
            if(!File.Exists(clientPath) || !String.Equals(Path.GetFileName(clientPath),"leigod.exe",StringComparison.OrdinalIgnoreCase)) throw new FileNotFoundException("没有找到雷神，请在设置中选择 leigod.exe。");
            string logs=Path.Combine(Path.GetDirectoryName(clientPath),"resources","llogs");
            DateTime deadline=DateTime.UtcNow.AddSeconds(timeout);
            using(var mutex=new Mutex(false,@"Local\GameBoostLauncher.Leigod")) {
                bool held=false;
                try {
                    try { held=mutex.WaitOne(0); } catch(AbandonedMutexException) { held=true; }
                    if(!held) throw new InvalidOperationException("另一个加速任务正在运行，请稍后重试。");
                    cancellation.ThrowIfCancellationRequested();
                    GameExitSupervisor.RegisterIntent(gameId);
                    var clientTail=new LogTail(TodayLog(logs,"log-"));
                    Report(progress,"正在打开雷神…"); OpenHome(clientPath,showWindow:closeAds);
                    bool ready=false;
                    while(DateTime.UtcNow<deadline) {
                        cancellation.ThrowIfCancellationRequested();
                        foreach(string line in clientTail.Read(TodayLog(logs,"log-"))) if(line.Contains("[deepLink] dispatch notify-renderer:") && line.Contains("jump:path=home")) { ready=true; break; }
                        if(ready) break; Pause(350,cancellation);
                    }
                    if(!ready) throw new TimeoutException("雷神没有就绪。请确认雷神已登录，并处理 Windows 显示的权限提示；游戏尚未启动。");
                    Pause(1500,cancellation);
                    bool checkAdAgain=closeAds && !CloseAd(progress,cancellation);
                    var socketTail=new LogTail(TodayLog(logs,"socket-"));
                    Report(progress,"正在连接加速线路…"); Invoke(clientPath,"leigod://open/jump?path=gameDetail/"+gameId+"&auto_speed=1");
                    var nextAdCheck=DateTime.UtcNow.AddMilliseconds(650);
                    while(DateTime.UtcNow<deadline) {
                        cancellation.ThrowIfCancellationRequested();
                        bool connected=ParseState(socketTail.Read(TodayLog(logs,"socket-")),gameId)==true;
                        if(checkAdAgain && (connected || DateTime.UtcNow>=nextAdCheck)) {
                            checkAdAgain=false;
                            CloseAd(progress,cancellation);
                        }
                        if(connected) { Report(progress,"加速已连接"); return; }
                        Pause(450,cancellation);
                    }
                    throw new TimeoutException("未能在等待时间内确认加速成功，已停止启动游戏。请查看雷神是否需要登录、选择区服或处理提示。");
                } catch { if(held) GameExitSupervisor.CancelIntent(gameId); throw; }
                finally { if(held) mutex.ReleaseMutex(); }
            }
        }
    }
}
