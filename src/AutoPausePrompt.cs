using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using GameBoost.Visual;

namespace GameBoost {
    public sealed class PauseInputGuard : IDisposable {
        public const uint AutomationMarker=0x47425041;
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [StructLayout(LayoutKind.Sequential)] struct MouseData { public Point Point;public uint Data,Flags,Time;public UIntPtr Extra; }
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,Hook callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Auto)] static extern IntPtr GetModuleHandle(string name);
        readonly CancellationTokenSource cancellation;
        readonly Hook mouseCallback,keyboardCallback;
        readonly System.Threading.Timer timeout;
        IntPtr mouseHook,keyboardHook;
        public bool TimedOut;
        public static bool SuppressMouse(int message,ulong marker) {
            return marker!=AutomationMarker && (message==0x201||message==0x202||message==0x204||message==0x205||message==0x207||message==0x208||message==0x20B||message==0x20C);
        }
        public PauseInputGuard(CancellationTokenSource cancellation,int milliseconds=10000) {
            this.cancellation=cancellation;
            mouseCallback=Mouse;keyboardCallback=Keyboard;
            timeout=new System.Threading.Timer(_=>{TimedOut=true;Release();try{cancellation.Cancel();}catch(ObjectDisposedException){}},null,Timeout.Infinite,Timeout.Infinite);
            var module=GetModuleHandle(null);
            mouseHook=SetWindowsHookEx(14,mouseCallback,module,0);
            keyboardHook=SetWindowsHookEx(13,keyboardCallback,module,0);
            if(mouseHook==IntPtr.Zero||keyboardHook==IntPtr.Zero){int error=Marshal.GetLastWin32Error();Dispose();throw new InvalidOperationException("无法开启鼠标点击保护："+error);}
            timeout.Change(milliseconds,Timeout.Infinite);
        }
        IntPtr Mouse(int code,IntPtr message,IntPtr data) {
            if(code>=0 && SuppressMouse(message.ToInt32(),((MouseData)Marshal.PtrToStructure(data,typeof(MouseData))).Extra.ToUInt64()))return new IntPtr(1);
            return CallNextHookEx(IntPtr.Zero,code,message,data);
        }
        IntPtr Keyboard(int code,IntPtr message,IntPtr data) {
            if(code>=0 && Marshal.ReadInt32(data)==27) {
                if(message.ToInt32()==0x100||message.ToInt32()==0x104){Release();cancellation.Cancel();}
                return new IntPtr(1);
            }
            return CallNextHookEx(IntPtr.Zero,code,message,data);
        }
        public void Release() {
            var mouse=Interlocked.Exchange(ref mouseHook,IntPtr.Zero);if(mouse!=IntPtr.Zero)UnhookWindowsHookEx(mouse);
            var keyboard=Interlocked.Exchange(ref keyboardHook,IntPtr.Zero);if(keyboard!=IntPtr.Zero)UnhookWindowsHookEx(keyboard);
        }
        public void Dispose(){timeout.Dispose();Release();GC.KeepAlive(mouseCallback);GC.KeepAlive(keyboardCallback);}
    }
    public sealed class AutoPausePrompt : Form {
        readonly Func<CancellationToken,string> operation;readonly Action<string> report;
        readonly CancellationTokenSource cancellation=new CancellationTokenSource();
        readonly Label detail;PauseInputGuard guard;bool finished;
        public string Result;public Exception Error;
        public AutoPausePrompt(Func<CancellationToken,string> operation,Action<string> report) {
            this.operation=operation;this.report=report;
            Text="暂停雷神时长";ClientSize=new Size(446,152);FormBorderStyle=FormBorderStyle.FixedToolWindow;
            ControlBox=false;ShowInTaskbar=false;TopMost=true;BackColor=Theme.Surface;ForeColor=Theme.Ink;Font=Theme.Font(9.5f);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20,12,20,16),Margin=Padding.Empty,ColumnCount=1,RowCount=4};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var title=Theme.Label("正在暂停雷神时长",15,true);title.Dock=DockStyle.Fill;title.Margin=Padding.Empty;layout.Controls.Add(title,0,0);
            detail=Theme.Label("正在准备切换到雷神。",10,false);detail.Dock=DockStyle.Fill;detail.Margin=Padding.Empty;layout.Controls.Add(detail,0,1);
            var hint=Theme.Label("按 Esc 可取消。鼠标点击最多暂停 10 秒。",10,false);hint.Dock=DockStyle.Fill;hint.Margin=Padding.Empty;layout.Controls.Add(hint,0,2);
            var progress=new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=24,Dock=DockStyle.Bottom,Height=5,Margin=Padding.Empty};layout.Controls.Add(progress,0,3);
            Controls.Add(layout);AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.Manual;
            Shown+=async(s,e)=>{var area=Screen.PrimaryScreen.WorkingArea;Location=new Point(area.Right-Width-24,area.Bottom-Height-24);await Execute();};
            FormClosing+=(s,e)=>{if(!finished){cancellation.Cancel();if(guard!=null)guard.Release();e.Cancel=true;}};
        }
        async Task Execute() {
            try {
                guard=new PauseInputGuard(cancellation);
                report("显示自动暂停提示；鼠标点击保护已开启，Esc 可取消，10 秒自动解除。");
                await Task.Delay(650,cancellation.Token);
                detail.Text="正在雷神窗口查找暂停按钮…";
                Result=await Task.Run(()=>operation(cancellation.Token),cancellation.Token);
            }catch(OperationCanceledException){
                if(guard!=null&&guard.TimedOut)Error=new TimeoutException();
                else Error=new OperationCanceledException("已取消自动暂停，鼠标点击已恢复。");
            }
            catch(Exception e){Error=e;}
            finally {
                if(guard!=null){guard.Dispose();guard=null;}
                report("自动暂停鼠标点击保护已解除。");
                finished=true;Close();
            }
        }
        protected override void Dispose(bool disposing){if(disposing){if(guard!=null)guard.Dispose();cancellation.Dispose();}base.Dispose(disposing);}
        public static string Run(Func<CancellationToken,string> operation,Action<string> report) {
            string result=null;Exception error=null;
            var thread=new Thread(()=>{
                try{using(var prompt=new AutoPausePrompt(operation,report)){prompt.ShowDialog();result=prompt.Result;error=prompt.Error;}}
                catch(Exception e){error=e;}
            });
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();thread.Join();
            if(error!=null)throw error;return result;
        }
    }
    internal sealed class PauseFailureDialog : Form {
        internal const string FailureText="自动关闭失败，请手动关闭";

        public PauseFailureDialog() {
            Text=Program.DisplayName;
            ClientSize=new Size(408,154);
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            MinimizeBox=false;
            ShowInTaskbar=false;
            BackColor=Theme.Canvas;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;

            var title=Theme.Label(FailureText,15,true);
            title.SetBounds(24,18,360,44);
            Controls.Add(title);

            var open=Theme.Button("去关闭",true);
            open.Width=128;
            open.DialogResult=DialogResult.OK;
            var dismiss=Theme.Button("关闭",false);
            dismiss.Width=76;
            dismiss.DialogResult=DialogResult.Cancel;
            var footer=Theme.Footer();
            footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,dismiss,open));
            Controls.Add(footer);
            AcceptButton=open;
            CancelButton=dismiss;
        }

        internal static void ShowFailure(IWin32Window owner,string clientPath) {
            using(var dialog=new PauseFailureDialog()) {
                dialog.StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent;
                dialog.TopMost=owner==null;
                if(dialog.ShowDialog(owner)!=DialogResult.OK)return;
            }
            try { LeigodProvider.OpenHome(clientPath,showWindow:true); }
            catch { Theme.Notice(owner,"无法打开雷神主页","请直接打开雷神客户端。"); }
        }
    }
}
