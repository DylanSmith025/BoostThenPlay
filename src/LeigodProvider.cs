using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
        public LogTail(string path) : this(path,true) {}
        internal LogTail(string path,bool skipExisting) { current=path; offset=skipExisting && File.Exists(path)?new FileInfo(path).Length:0; }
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
    internal sealed class LeiGodLogTail {
        static readonly string[] DateFormats={"yyyy-MM-dd","yyyy-M-d","yyyy-MM-d","yyyy-M-dd"};
        readonly string folder,prefix;
        readonly Dictionary<string,LogTail> tails=new Dictionary<string,LogTail>(StringComparer.OrdinalIgnoreCase);
        DateTime date;

        public LeiGodLogTail(string folder,string prefix,DateTime date) {
            this.folder=folder; this.prefix=prefix;
            if(Directory.Exists(folder)) {
                // LeiGod can keep writing to the file named for the day its process started.
                foreach(string path in Directory.EnumerateFiles(folder,prefix+"*.log")) {
                    DateTime fileDate=FileDate(path,prefix);
                    if(fileDate!=DateTime.MinValue && fileDate<=date.Date) tails.Add(path,new LogTail(path));
                }
            }
            TrackDate(date,true);
        }

        void TrackDate(DateTime now,bool skipExisting) {
            date=now.Date;
            foreach(string format in DateFormats) {
                string path=Path.Combine(folder,prefix+date.ToString(format,CultureInfo.InvariantCulture)+".log");
                if(!tails.ContainsKey(path)) tails.Add(path,new LogTail(path,skipExisting));
            }
        }

        public IEnumerable<string> Read(DateTime now) {
            if(now.Date!=date) TrackDate(now,false);
            return tails.Where(entry=>File.Exists(entry.Key)).OrderBy(entry=>File.GetLastWriteTimeUtc(entry.Key))
                .SelectMany(entry=>entry.Value.Read(entry.Key));
        }


        static DateTime FileDate(string path,string prefix) {
            string name=Path.GetFileNameWithoutExtension(path);
            DateTime parsed;
            return DateTime.TryParseExact(name.Substring(prefix.Length),DateFormats,CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)
                ? parsed : DateTime.MinValue;
        }

        public static string Latest(string folder,string prefix) {
            if(!Directory.Exists(folder)) return null;
            return Directory.EnumerateFiles(folder,prefix+"*.log")
                .Select(path=>new { Path=path, Date=FileDate(path,prefix) })
                .Where(file=>file.Date!=DateTime.MinValue)
                .OrderByDescending(file=>file.Date).ThenByDescending(file=>File.GetLastWriteTimeUtc(file.Path))
                .Select(file=>file.Path).FirstOrDefault();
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
            return AccelerateAsync(gameId,clientPath,timeout,progress,cancellation,closeAds,IntPtr.Zero);
        }
        internal Task<int> AccelerateAsync(int gameId,string clientPath,int timeout,IProgress<string> progress,CancellationToken cancellation,
            bool closeAds,IntPtr adOwner) {
            return Task.Run(()=>{
                int activeId=Catalog.ResolveGameId(clientPath,gameId);
                if(activeId!=gameId)Report(progress,"已按雷神当前地区匹配游戏 ID："+gameId+" → "+activeId);
                cancellation.ThrowIfCancellationRequested();
                Accelerate(activeId,clientPath,timeout,progress,cancellation,closeAds,adOwner);
                return activeId;
            },cancellation);
        }
        static void Report(IProgress<string> progress,string text) { if(progress!=null) progress.Report(text); }
        static void Invoke(string client,string uri,bool showWindow=false) { using(Process.Start(new ProcessStartInfo(client,uri) { UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(client),WindowStyle=showWindow?ProcessWindowStyle.Normal:ProcessWindowStyle.Hidden })) {} }
        internal static void OpenHome(string client,bool showWindow=false) { Invoke(client,"leigod://open/jump?path=home",showWindow); }
        internal static string GameDetailUri(int gameId) {
            if(gameId<=0)throw new InvalidOperationException("请先选择一款游戏。");
            return "leigod://open/jump?path=gameDetail/"+gameId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        internal static void OpenGameDetail(string client,int gameId) {
            if(!File.Exists(client)||!String.Equals(Path.GetFileName(client),"leigod.exe",StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("没有找到雷神，请在设置中选择 leigod.exe。");
            Invoke(client,GameDetailUri(gameId),true);
        }
        static void Pause(int milliseconds,CancellationToken cancellation) { if(cancellation.WaitHandle.WaitOne(milliseconds)) cancellation.ThrowIfCancellationRequested(); }
        static bool CloseAd(IProgress<string> progress,CancellationToken cancellation,IntPtr adOwner) {
            IntPtr window;
            try { window=Desktop.FindWindow(); }
            catch(InvalidOperationException) { return false; }
            if(window==IntPtr.Zero)return false;
            cancellation.ThrowIfCancellationRequested();
            bool activated=adOwner!=IntPtr.Zero && Desktop.FrontFrom(window,adOwner);
            try {
                if(activated)Pause(150,cancellation);
                if(!LeiGodAd.TryClose(window,cancellation))return false;
                Report(progress,"已点击雷神广告关闭按钮。");
                return true;
            } finally {
                if(activated)Desktop.FrontFrom(adOwner,window);
            }
        }
        void Accelerate(int gameId,string clientPath,int timeout,IProgress<string> progress,CancellationToken cancellation,bool closeAds,IntPtr adOwner) {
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
                    var clientTail=new LeiGodLogTail(logs,"log-",DateTime.Now);
                    Report(progress,"正在打开雷神…"); OpenHome(clientPath,showWindow:closeAds);
                    bool ready=false;
                    while(DateTime.UtcNow<deadline) {
                        cancellation.ThrowIfCancellationRequested();
                        ready=clientTail.Read(DateTime.Now).Any(line=>line.Contains("[deepLink] dispatch notify-renderer:") && line.Contains("jump:path=home"));
                        if(ready) break; Pause(350,cancellation);
                    }
                    if(!ready) throw new TimeoutException("雷神没有就绪。请确认雷神已登录，并处理 Windows 显示的权限提示；游戏尚未启动。");
                    Pause(1500,cancellation);
                    bool checkAdAgain=closeAds && !CloseAd(progress,cancellation,adOwner);
                    var socketTail=new LeiGodLogTail(logs,"socket-",DateTime.Now);
                    Report(progress,"正在连接加速线路…"); Invoke(clientPath,GameDetailUri(gameId)+"&auto_speed=1");
                    var nextAdCheck=DateTime.UtcNow.AddMilliseconds(650);
                    while(DateTime.UtcNow<deadline) {
                        cancellation.ThrowIfCancellationRequested();
                        bool connected=ParseState(socketTail.Read(DateTime.Now),gameId)==true;
                        if(checkAdAgain && (connected || DateTime.UtcNow>=nextAdCheck)) {
                            checkAdAgain=false;
                            if(!CloseAd(progress,cancellation,adOwner) && adOwner!=IntPtr.Zero)
                                RunLog.Write("桌面快捷方式：未识别到可安全点击的雷神广告关闭按钮。");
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
