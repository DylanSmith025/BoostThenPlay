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
        readonly Func<CancellationToken,Action,string> operation;readonly Action<string> report;
        readonly CancellationTokenSource cancellation;
        readonly Label detail,hint;
        readonly bool automatic;
        PauseInputGuard guard;bool finished;
        public string Result;public Exception Error;
        public AutoPausePrompt(Func<CancellationToken,string> operation,Action<string> report)
            :this((token,keepPromptAbove)=>operation(token),report) {}
        AutoPausePrompt(Func<CancellationToken,Action,string> operation,Action<string> report,
            CancellationToken cancellationToken=default(CancellationToken),bool automatic=true) {
            this.operation=operation;this.report=report;
            this.automatic=automatic;
            cancellation=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,CancellationToken.None);
            SuspendLayout();
            Text="暂停雷神时长";ClientSize=new Size(446,152);FormBorderStyle=FormBorderStyle.FixedToolWindow;
            ControlBox=false;ShowInTaskbar=false;TopMost=true;BackColor=Theme.Surface;ForeColor=Theme.Ink;Font=Theme.Font(9.5f);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20,12,20,16),Margin=Padding.Empty,ColumnCount=1,RowCount=4};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var title=Theme.Label("正在暂停雷神时长",15,true);title.Dock=DockStyle.Fill;title.Margin=Padding.Empty;layout.Controls.Add(title,0,0);
            detail=Theme.Label("正在准备切换到雷神。",10,false);detail.Dock=DockStyle.Fill;detail.Margin=Padding.Empty;layout.Controls.Add(detail,0,1);
            hint=Theme.Label("按 Esc 可取消。鼠标点击最多暂停 10 秒。",10,false);hint.Dock=DockStyle.Fill;hint.Margin=Padding.Empty;layout.Controls.Add(hint,0,2);
            var progress=new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=24,Dock=DockStyle.Bottom,Height=5,Margin=Padding.Empty};layout.Controls.Add(progress,0,3);
            Controls.Add(layout);AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ResumeLayout(true);
            StartPosition=FormStartPosition.CenterScreen;
            Shown+=async(s,e)=>await Execute();
            FormClosing+=(s,e)=>{if(!finished){cancellation.Cancel();if(guard!=null)guard.Release();e.Cancel=true;}};
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        async Task<string> RunAttempt() {
            using(var attempt=CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token)) {
                guard=new PauseInputGuard(attempt);
                try {
                    hint.Text="按 Esc 可取消。鼠标点击最多暂停 10 秒。";
                    report("鼠标点击保护已开启，Esc 可取消，10 秒自动解除。");
                    await Task.Delay(650,attempt.Token);
                    detail.Text="正在识别雷神按钮并确认暂停结果…";
                    IntPtr promptWindow=Handle;
                    return await Task.Run(()=>operation(attempt.Token,()=>Desktop.SetTopMost(promptWindow,true)),attempt.Token);
                } catch(OperationCanceledException) {
                    if(guard.TimedOut)throw new TimeoutException();
                    throw;
                } finally {
                    guard.Dispose();guard=null;
                    report("鼠标点击保护已解除。");
                }
            }
        }
        async Task Execute() {
            try {
                report(automatic?"显示自动暂停提示。":"显示手动暂停提示。");
                cancellation.Token.ThrowIfCancellationRequested();
                Result=await RetryUnconfirmed(RunAttempt,failure=>{
                    detail.Text="首次未确认暂停，3 秒后重试。";
                    hint.Text="鼠标点击已恢复，正在等待重试。";
                    report("首次未确认暂停，3 秒后重新检查雷神按钮。原因："+failure.Message);
                    return Task.Delay(3000,cancellation.Token);
                });
            }catch(OperationCanceledException){
                Error=new OperationCanceledException(automatic?"已取消自动暂停，鼠标点击已恢复。":"已取消手动暂停，鼠标点击已恢复。");
            }
            catch(Exception e){Error=e;}
            finally {
                finished=true;Close();
            }
        }
        protected override void Dispose(bool disposing){if(disposing&&!IsDisposed){if(guard!=null)guard.Dispose();cancellation.Dispose();}base.Dispose(disposing);}
        internal static async Task<string> RetryUnconfirmed(Func<Task<string>> attempt,Func<PauseNotConfirmedException,Task> beforeRetry) {
            PauseNotConfirmedException failure;
            try { return await attempt(); }
            catch(PauseNotConfirmedException e) { failure=e; }
            await beforeRetry(failure);
            return await attempt();
        }

        internal static async Task<string> ShowAsync(Form owner,Func<CancellationToken,string> operation,
            Action<string> report,CancellationToken cancellation) {
            using(var prompt=new AutoPausePrompt((token,keepPromptAbove)=>operation(token),report,cancellation,automatic:false)) {
                var closed=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                prompt.FormClosed+=(s,e)=>closed.TrySetResult(true);
                prompt.Show(owner);
                await closed.Task;
                if(prompt.Error!=null)throw prompt.Error;
                return prompt.Result;
            }
        }

        public static string Run(Func<CancellationToken,string> operation,Action<string> report) {
            return Run((token,keepPromptAbove)=>operation(token),report);
        }
        internal static string Run(Func<CancellationToken,Action,string> operation,Action<string> report) {
            string result=null;Exception error=null;
            var thread=new Thread(()=>{
                try{using(var prompt=new AutoPausePrompt(operation,report)){Application.Run(prompt);result=prompt.Result;error=prompt.Error;}}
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

        internal static void ShowFailure(IWin32Window owner,string clientPath,int autoCloseMs=0) {
            using(var dialog=new PauseFailureDialog())
            using(var timeout=new System.Windows.Forms.Timer()) {
                dialog.StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent;
                dialog.TopMost=owner==null;
                if(autoCloseMs>0) {
                    timeout.Interval=autoCloseMs;
                    timeout.Tick+=(sender,e)=>{timeout.Stop();dialog.Close();};
                    dialog.Shown+=(sender,e)=>timeout.Start();
                }
                if(dialog.ShowDialog(owner)!=DialogResult.OK)return;
            }
            try { LeigodProvider.OpenHome(clientPath,showWindow:true); }
            catch { Theme.Notice(owner,"无法打开雷神主页","请直接打开雷神客户端。"); }
        }
    }
}
