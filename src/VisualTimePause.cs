using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using GameBoost.Visual;

namespace GameBoost {
    public static class VisualTimePause {
        static Bitmap Template(string name) {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                if(stream==null)throw new InvalidOperationException("缺少暂停按钮识别模板。");
                using(var image=new Bitmap(stream))return new Bitmap(image);
            }
        }
        public static Task<string> RunAsync(string clientPath,Action<string> report,CancellationToken cancellation,bool closeAds=false) {
            return Task.Run(()=>{
                using(new TotalTimeGuard())return Run(clientPath,report,cancellation,closeAds:closeAds);
            },cancellation);
        }
        static void Wait(int milliseconds,CancellationToken cancellation) {
            if(cancellation.WaitHandle.WaitOne(milliseconds))cancellation.ThrowIfCancellationRequested();
        }
        internal static IntPtr WakeWindow(string clientPath,Action<string> report,CancellationToken cancellation,Action checkActivity=null) {
            IntPtr window=Desktop.FindWindow();
            if(window!=IntPtr.Zero)return window;
            using(var current=Process.GetCurrentProcess()) {
                int session=current.SessionId;
                bool running=false;
                foreach(var process in Process.GetProcessesByName("leigod"))using(process) {
                    if(process.SessionId==session)running=true;
                }
                if(!running)throw new InvalidOperationException("雷神未运行，无法从托盘唤出。");
            }
            if(!File.Exists(clientPath)||!String.Equals(Path.GetFileName(clientPath),"leigod.exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("请在设置中选择雷神程序 leigod.exe。");
            report("正在从托盘唤出雷神…");
            cancellation.ThrowIfCancellationRequested();
            if(checkActivity!=null)checkActivity();
            LeigodProvider.OpenHome(clientPath);
            var elapsed=Stopwatch.StartNew();
            while(elapsed.ElapsedMilliseconds<5000) {
                Wait(200,cancellation);
                window=Desktop.FindWindow();
                if(window!=IntPtr.Zero)return window;
            }
            throw new InvalidOperationException("未能从托盘唤出雷神主窗口。");
        }
        static Bitmap CaptureFirst(IntPtr window,Action<string> report,CancellationToken cancellation,
            Action checkActivity,int foregroundRetryMs,out Point origin) {
            Desktop.Front(window,foregroundRetryMs>0);
            Wait(800,cancellation);
            try {return Desktop.Capture(window,out origin);}
            catch(ForegroundUnavailableException) {
                if(foregroundRetryMs<=0)throw;
                var elapsed=Stopwatch.StartNew();
                report("雷神尚未切到前台，正在重试。");
                while(true) {
                    int remaining=foregroundRetryMs-(int)elapsed.ElapsedMilliseconds;
                    if(remaining<=0)throw;
                    Wait(Math.Min(500,remaining),cancellation);
                    if(checkActivity!=null)checkActivity();
                    Desktop.Front(window);
                    try {return Desktop.Capture(window,out origin);}
                    catch(ForegroundUnavailableException) {}
                }
            }
        }
        static Match ReadPauseButton(Bitmap image,Bitmap pause,Bitmap resume) {
            return Recognition.Find(image,resume,true)??Recognition.Find(image,pause,false);
        }
        internal static string Run(string clientPath,Action<string> report,CancellationToken cancellation,
            Action beforeClick=null,int foregroundRetryMs=0,bool closeAds=false) {
            cancellation.ThrowIfCancellationRequested();
            using(var pause=Template("pause.png"))using(var resume=Template("resume.png")) {
                IntPtr window=WakeWindow(clientPath,report,cancellation,beforeClick);Point origin;
                report("正在显示雷神并识别顶部“暂停时长”…");
                Match button;
                using(var first=CaptureFirst(window,report,cancellation,beforeClick,foregroundRetryMs,out origin)) {
                    if(closeAds && LeiGodAd.TryClose(window,cancellation,beforeClick)) {
                        report("已点击雷神广告关闭按钮。");
                        Wait(400,cancellation);
                        using(var revealed=Desktop.Capture(window,out origin))button=ReadPauseButton(revealed,pause,resume);
                    } else button=ReadPauseButton(first,pause,resume);
                }
                if(button==null)throw new InvalidOperationException("未识别到顶部“暂停时长”。");
                if(button.Paused)return "识别到“开启时长”：雷神界面显示已暂停，未点击。";
                report("已识别“暂停时长”，正在复核按钮位置。");
                Wait(250,cancellation);
                using(var current=Desktop.Capture(window,out origin)) {
                    var target=Recognition.Find(current,pause,false);
                    if(target==null||Math.Abs(target.Bounds.X-button.Bounds.X)>3||Math.Abs(target.Bounds.Y-button.Bounds.Y)>3)throw new InvalidOperationException("按钮状态或位置已改变，未点击。");
                    cancellation.ThrowIfCancellationRequested();
                    if(beforeClick!=null)beforeClick();
                    Desktop.Click(window,origin,target.Bounds);
                }
                report("Windows 已接收“暂停时长”的鼠标按下和抬起事件，正在核对雷神按钮状态。");
                for(int i=0;i<12;i++) {
                    Wait(500,cancellation);
                    using(var after=Desktop.Capture(window,out origin)) {
                        if(Recognition.Find(after,resume,true)!=null) {
                            Wait(1800,cancellation);
                            using(var check=Desktop.Capture(window,out origin)) {
                                if(Recognition.Find(check,resume,true)!=null)return "已两次识别到“开启时长”：暂停已确认。";
                            }
                            throw new InvalidOperationException("按钮状态再次改变，暂停未确认。");
                        }
                    }
                }
                throw new InvalidOperationException("已提交鼠标事件，但未识别到“开启时长”。");
            }
        }
    }
}
