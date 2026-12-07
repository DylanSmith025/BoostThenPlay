using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace GameBoost {
    public static class Tests {
        static int count;
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); Console.WriteLine("PASS " + label); count++; }
        static byte[] UpdateZip(byte[] payload,params string[] names) {
            using(var output=new MemoryStream()) {
                using(var zip=new System.IO.Compression.ZipArchive(output,System.IO.Compression.ZipArchiveMode.Create,true))
                    foreach(string name in names)using(var entry=zip.CreateEntry(name).Open())entry.Write(payload,0,payload.Length);
                return output.ToArray();
            }
        }
        static string Event(int method, int notify, int game, string extra) {
            return "[socket]: receive {\"code\":200,\"method\":"+method+",\"notify\":"+notify+",\"data\":{\"game_id\":"+game+extra+"}}";
        }
        [DllImport("shell32.dll", SetLastError=true)] static extern IntPtr CommandLineToArgvW([MarshalAs(UnmanagedType.LPWStr)] string s, out int count);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        [STAThread]
        public static int Main() {
            try {
                using(var card=new Card { Bordered=true }) {
                    card.Size=new System.Drawing.Size(300,100);
                    card.CreateControl();
                    var dirty=System.Drawing.Rectangle.Empty;
                    card.Invalidated+=(sender,e)=>dirty=System.Drawing.Rectangle.Union(dirty,e.InvalidRect);
                    card.Height=160;
                    Check(dirty.Contains(card.ClientRectangle),"resizing a card invalidates its full face and old border position");
                }
                var adType=typeof(Tests).Assembly.GetType("GameBoost.Visual.LeiGodAd");
                Check(adType!=null,"ad close recognition is available");
                var activationOwner=typeof(ProgressWindow).GetMethod("AdActivationOwner",BindingFlags.Static|BindingFlags.NonPublic);
                var mayHandoff=typeof(Visual.Desktop).GetMethod("CanHandOffForeground",BindingFlags.Static|BindingFlags.NonPublic);
                var progressWindow=new IntPtr(41);
                var otherWindow=new IntPtr(42);
                Check(activationOwner!=null && mayHandoff!=null &&
                    (IntPtr)activationOwner.Invoke(null,new object[]{"--launch",true,progressWindow})==progressWindow &&
                    (IntPtr)activationOwner.Invoke(null,new object[]{"--launch",false,progressWindow})==IntPtr.Zero &&
                    (IntPtr)activationOwner.Invoke(null,new object[]{"--steam",true,progressWindow})==IntPtr.Zero &&
                    (IntPtr)activationOwner.Invoke(null,new object[]{"--accelerate",true,progressWindow})==IntPtr.Zero &&
                    (bool)mayHandoff.Invoke(null,new object[]{progressWindow,progressWindow}) &&
                    !(bool)mayHandoff.Invoke(null,new object[]{otherWindow,progressWindow}) &&
                    !(bool)mayHandoff.Invoke(null,new object[]{IntPtr.Zero,IntPtr.Zero}),
                    "shortcut ad dismissal can hand off only its own foreground window");
                var findAd=adType.GetMethod("FindClose",BindingFlags.Static|BindingFlags.NonPublic);
                using(var stream=typeof(Tests).Assembly.GetManifestResourceStream("ad-close.png"))
                using(var icon=new System.Drawing.Bitmap(stream))
                using(var frame=new System.Drawing.Bitmap(580,420,System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using(var graphics=System.Drawing.Graphics.FromImage(frame)) {
                    var original=new System.Drawing.Rectangle(376,121,icon.Width,icon.Height);
                    var moved=new System.Drawing.Rectangle(110,263,55,55);
                    graphics.Clear(System.Drawing.Color.FromArgb(35,28,32));
                    using(var pen=new System.Drawing.Pen(System.Drawing.Color.White,2)) {
                        graphics.DrawLine(pen,540,10,556,26);graphics.DrawLine(pen,556,10,540,26);
                        graphics.DrawEllipse(pen,225,140,36,36);
                        graphics.DrawLine(pen,243,150,243,166);graphics.DrawLine(pen,235,158,251,158);
                    }
                    Check(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,96})).IsEmpty,"window close and circled plus are ignored");
                    graphics.DrawImage(icon,original);
                    Check(original.Contains(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,96})).Location) &&
                        !((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,96})).IsEmpty,"recognizes the popup close sample");
                    graphics.DrawImage(icon,moved);
                    Check(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,96})).IsEmpty,"ambiguous popup close matches are ignored");
                    graphics.FillRectangle(System.Drawing.Brushes.Black,original);
                    var matched=(System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,96});
                    Check(!matched.IsEmpty && moved.Contains(matched.Location),"recognizes a moved and scaled popup close icon");
                    var resized=new System.Drawing.Rectangle(382,226,67,65);
                    var insideScaledTitle=new System.Drawing.Rectangle(485,66,67,65);
                    graphics.Clear(System.Drawing.Color.FromArgb(35,28,32));
                    graphics.DrawImage(icon,resized);
                    graphics.DrawImage(icon,insideScaledTitle);
                    Check(resized.Contains(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,168})).Location),
                        "175 percent ad recognition excludes the scaled title area and locates the popup close button");
                    graphics.FillRectangle(System.Drawing.Brushes.Black,resized);
                    Check(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame,168})).IsEmpty,
                        "175 percent title area is never clicked by ad recognition");
                    var screenshot=Environment.GetEnvironmentVariable("BOOST_AD_TEST_SCREENSHOT");
                    if(!String.IsNullOrEmpty(screenshot)) using(var realFrame=new System.Drawing.Bitmap(screenshot)) {
                        var realMatch=(System.Drawing.Rectangle)findAd.Invoke(null,new object[]{realFrame,96});
                        Check(realMatch.Contains(1083,244),"recognizes the close button in the supplied LeiGod screenshot");
                    }
                }
                using(var poster=new System.Drawing.Bitmap(960,600,System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using(var graphics=System.Drawing.Graphics.FromImage(poster))
                using(var pen=new System.Drawing.Pen(System.Drawing.Color.Gainsboro,2)) {
                    var popup=new System.Drawing.Rectangle(240,155,480,290);
                    var close=new System.Drawing.Point(699,176);
                    graphics.Clear(System.Drawing.Color.FromArgb(24,22,26));
                    graphics.FillRectangle(System.Drawing.Brushes.LightPink,popup);
                    graphics.FillEllipse(System.Drawing.Brushes.DimGray,close.X-11,close.Y-11,22,22);
                    graphics.DrawEllipse(pen,close.X-11,close.Y-11,22,22);
                    graphics.DrawLine(pen,close.X-5,close.Y-5,close.X+5,close.Y+5);
                    graphics.DrawLine(pen,close.X-5,close.Y+5,close.X+5,close.Y-5);
                    var recognized=Visual.LeiGodAd.FindClose(poster,96);
                    Check(recognized.Contains(close),"recognizes a modal close icon even when the poster touches its ring");
                    graphics.FillRectangle(System.Drawing.Brushes.LightPink,0,155,239,290);
                    Check(Visual.LeiGodAd.FindClose(poster,96).IsEmpty,"bright page content without a centered masked popup cannot trigger ad dismissal");
                }
                var anniversaryScreenshot=Environment.GetEnvironmentVariable("BOOST_ANNIVERSARY_AD_TEST_SCREENSHOT");
                if(!String.IsNullOrEmpty(anniversaryScreenshot)) using(var original=new System.Drawing.Bitmap(anniversaryScreenshot))
                using(var frame=new System.Drawing.Bitmap(1799,1124,System.Drawing.Imaging.PixelFormat.Format24bppRgb)) {
                    using(var graphics=System.Drawing.Graphics.FromImage(frame))
                        graphics.DrawImage(original,new System.Drawing.Rectangle(System.Drawing.Point.Empty,frame.Size),
                            new System.Drawing.Rectangle(20,18,1799,1124),System.Drawing.GraphicsUnit.Pixel);
                    var found=Visual.LeiGodAd.FindClose(frame,144);
                    Check(!found.IsEmpty && Math.Abs(found.Left+found.Width/2-1311)<=3 && Math.Abs(found.Top+found.Height/2-291)<=3,"recognizes the close button in the supplied anniversary advertisement");
                    using(var scaled=new System.Drawing.Bitmap(2099,1311,System.Drawing.Imaging.PixelFormat.Format24bppRgb)) {
                        using(var graphics=System.Drawing.Graphics.FromImage(scaled))
                            graphics.DrawImage(frame,new System.Drawing.Rectangle(System.Drawing.Point.Empty,scaled.Size));
                        Check(Visual.LeiGodAd.FindClose(scaled,168).Contains(1530,340),
                            "recognizes the supplied anniversary advertisement at simulated 175 percent");
                    }
                }
                using(var progress=new ProgressWindow(new LauncherSettings(),new LaunchProfile { Name="游戏" },"--launch",null)) {
                    var dpiScale=new System.Drawing.SizeF(168/progress.CurrentAutoScaleDimensions.Width,168/progress.CurrentAutoScaleDimensions.Height);
                    progress.Scale(dpiScale);
                    progress.PerformLayout();
                    var client=progress.ClientRectangle;
                    var progressFlags=BindingFlags.Instance|BindingFlags.NonPublic;
                    var stateLabel=(Label)typeof(ProgressWindow).GetField("state",progressFlags).GetValue(progress);
                    var cancelButton=(Button)typeof(ProgressWindow).GetField("cancelButton",progressFlags).GetValue(progress);
                    var cancelBounds=cancelButton.Bounds;
                    for(Control parent=cancelButton.Parent;parent!=progress;parent=parent.Parent)
                        cancelBounds.Offset(parent.Location);
                    Check(client.Width==910 && client.Height==420 && client.Contains(cancelBounds) && stateLabel.Height>0,
                        "desktop shortcut progress window fits its status and cancel button at 175 percent");
                }
                var pauseFailureType=typeof(Tests).Assembly.GetType("GameBoost.PauseFailureDialog");
                Check(pauseFailureType!=null,"pause failure has a dedicated dialog");
                using(var failure=(Form)Activator.CreateInstance(pauseFailureType)) {
                    Check(failure.Controls.OfType<Label>().Single().Text=="自动关闭失败，请手动关闭" &&
                        ((Button)failure.AcceptButton).Text=="去关闭" &&
                        ((Button)failure.AcceptButton).DialogResult==DialogResult.OK &&
                        ((Button)failure.CancelButton).DialogResult==DialogResult.Cancel,
                        "pause failure offers a concise message and an optional LeiGod home action");
                }
                using(var watchdog=new Timer { Interval=2000 }) {
                    bool timedOut=false;
                    watchdog.Tick+=(sender,e)=>{
                        timedOut=true;
                        foreach(var dialog in Application.OpenForms.OfType<PauseFailureDialog>().ToArray())dialog.Close();
                    };
                    watchdog.Start();
                    PauseFailureDialog.ShowFailure(null,"",100);
                    Check(!timedOut&&!Application.OpenForms.OfType<PauseFailureDialog>().Any(),
                        "a background pause failure dialog closes without user input");
                }
                var update=typeof(Tests).Assembly.GetType("GameBoost.StartupUpdate");
                Check(update!=null,"startup updater is available");
                var verify=update.GetMethod("Verify",BindingFlags.Static|BindingFlags.NonPublic);
                using(var rsa=new RSACryptoServiceProvider(2048) { PersistKeyInCsp=false }) {
                    var payload=Encoding.UTF8.GetBytes("release payload");
                    var signature=rsa.SignData(payload,CryptoConfig.MapNameToOID("SHA256"));
                    string publicKey=rsa.ToXmlString(false);
                    Check((bool)verify.Invoke(null,new object[]{payload,signature,publicKey}),"updater accepts the signed executable bytes");
                    var fromZip=StartupUpdate.ReadExecutable(UpdateZip(payload,"BoostThenPlay.exe"),"BoostThenPlay-v0.2.6.zip");
                    Check(fromZip.SequenceEqual(payload)&&StartupUpdate.Verify(fromZip,signature,publicKey),"ZIP installation verifies the original signed executable bytes");
                    foreach(var invalid in new[]{new[]{"../BoostThenPlay.exe"},new[]{"BoostThenPlay.exe","GameBoostLauncher.settings.json"},new[]{"BoostThenPlay.exe","BoostThenPlay.exe"}}) {
                        try { StartupUpdate.ReadExecutable(UpdateZip(payload,invalid),"BoostThenPlay-v0.2.6.zip");throw new Exception("Invalid update ZIP was accepted."); }
                        catch(InvalidDataException) {}
                    }
                    Check(StartupUpdate.ReadExecutable(payload,"GameBoostLauncher.exe").SequenceEqual(payload),"legacy signed EXE updates keep their original payload");
                    payload[0]^=1;
                    Check(!(bool)verify.Invoke(null,new object[]{payload,signature,publicKey}),"updater rejects altered executable bytes");
                }
                var version=update.GetMethod("NewerVersion",BindingFlags.Static|BindingFlags.NonPublic);
                var current=new Version(0,2,1,0);
                var metadata=new Dictionary<string,object>{{"tag_name","v0.2.2"},{"body","## 更新说明\r\n- 修复暂停\r\n\r\n<!--\r\nGameBoostUpdate: "+new String('A',512)+"\r\n-->"},{"draft",false},{"prerelease",false}};
                metadata["assets"]=new[]{new Dictionary<string,object>{{"name","GameBoostLauncher.exe"}},new Dictionary<string,object>{{"name","BoostThenPlay-v0.2.2.zip"}}};
                var available=StartupUpdate.ParseRelease(metadata,current);
                Check(available.AssetName=="BoostThenPlay-v0.2.2.zip","updater prefers the versioned ZIP when both release formats are available");
                Check(available!=null && available.Notes=="## 更新说明\r\n- 修复暂停" && available.Signature.Length==384,
                    "the update dialog receives release notes without the signature comment");
                using(var updateDialog=new UpdateDialog(available)) {
                    var notes=updateDialog.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<RichTextBox>().Single();
                    Check(notes.ReadOnly && !notes.DetectUrls && notes.Text.Contains("修复暂停") &&
                        ((Button)updateDialog.AcceptButton).Enabled && ((Button)updateDialog.CancelButton).DialogResult==DialogResult.Cancel,
                        "the update prompt displays notes and offers install or defer");
                }
                metadata["assets"]=new[]{new Dictionary<string,object>{{"name","GameBoostLauncher.exe"}}};
                Check(StartupUpdate.ParseRelease(metadata,current).AssetName=="GameBoostLauncher.exe","older GitHub releases remain installable");
                metadata["body"]="";
                using(var unsignedDialog=new UpdateDialog(StartupUpdate.ParseRelease(metadata,current))) {
                    Check(!((Button)unsignedDialog.AcceptButton).Enabled,"an unsigned release cannot be installed from the dialog");
                }
                metadata["prerelease"]=true;
                Check(StartupUpdate.ParseRelease(metadata,current)==null,"prerelease notes do not trigger an update prompt");
                Check((Version)version.Invoke(null,new object[]{"v0.2.2",current})==new Version(0,2,2,0),"updater accepts a newer stable version");
                Check(version.Invoke(null,new object[]{"v0.2.1",current})==null &&
                      version.Invoke(null,new object[]{"v0.2.0",current})==null &&
                      version.Invoke(null,new object[]{"v0.3.0-beta",current})==null,"updater rejects equal, older and prerelease tags");
                string success = Event(100008,1,4120,",\"acc_result\":0");
                string stop = Event(100007,0,4120,"");
                Check(LeigodProvider.ParseState(new[]{success},4120)==true,"target game connected");
                Check(LeigodProvider.ParseState(new[]{success},777)==false,"other game cannot open the launch gate");
                Check(LeigodProvider.ParseState(new[]{Event(100006,0,4120,",\"acc_result\":0")},4120)==null,"initial acknowledgement is not connection success");
                Check(LeigodProvider.ParseState(new[]{success,stop},4120)==false,"stop after success blocks launch");
                Check(LeigodProvider.ParseState(new[]{stop,success},4120)==true,"successful retry opens gate");
                Check(LeigodProvider.ParseState(new[]{Event(100008,7,4120,",\"delay\":0")},4120)==true,"zero-delay active telemetry is valid");
                Check(LeigodProvider.ParseState(new[]{"heartbeat","[socket]: receive {"},4120)==null,"partial records ignored");
                var argv = new[]{"game.exe","","D:\\game folder\\","a\"b","Chinese 中文","ends\\","a\\\"b"};
                var command = String.Join(" ",argv.Select(WinArguments.Quote)); int n; var p=CommandLineToArgvW(command,out n);
                try { Check(n==argv.Length && argv.Select((x,i)=>x==Marshal.PtrToStringUni(Marshal.ReadIntPtr(p,i*IntPtr.Size))).All(x=>x),"Windows argument round-trip, quotes and spaces"); }
                finally { LocalFree(p); }
                var startupArguments=new[]{new string[0],new[]{"--steam","profile-id","--",@"D:\Game\game.exe"},
                    new[]{"--launch","profile-id"},new[]{"--accelerate","profile-id"},new[]{"--watch","profile-id"},
                    new[]{StartupUpdate.ApplyArgument,"1"},new[]{StartupUpdate.RestartArgument},
                    new[]{StartupUpdate.RestartArgument,Guid.NewGuid().ToString("N")}};
                foreach(var args in startupArguments) {
                    var notices=new List<string>();
                    int result=Program.Run(args,false,true,notices.Add);
                    Check(result==2 && notices.SequenceEqual(new[]{"1. 右键 BoostThenPlay.exe，选择「属性 → 兼容性」。\n2. 勾选「以管理员身份运行此程序」，点击「确定」。\n3. 再重新打开应用。"}),
                        (args.FirstOrDefault()??"direct startup")+" shows one notice and exits without administrator rights");
                }
                foreach(var args in new[]{startupArguments[0],startupArguments[1],startupArguments[2],startupArguments[6]}) {
                    var notices=new List<string>();
                    Check(Program.Run(args,true,false,notices.Add)==2&&notices.Count==1,
                        (args.FirstOrDefault()??"direct startup")+" rejects administrator rights without a saved compatibility setting");
                }
                Check(new[]{startupArguments[3],startupArguments[4],startupArguments[5]}.All(args=>!Program.RequiresCompatibilitySetting(args)),
                    "automation, exit monitor, and staged update still accept inherited administrator rights");
                Check(!Program.RequiresCompatibilitySetting(new[]{"--watch","profile-id","1",Guid.NewGuid().ToString("N")}),
                    "a watcher request with a readiness signal accepts inherited administrator rights");
                using(var ready=new System.Threading.ManualResetEvent(false))
                using(var cancelWatch=new System.Threading.CancellationTokenSource()) {
                    var signal=Task.Run(()=>{System.Threading.Thread.Sleep(25);ready.Set();});
                    Check(GameExitSupervisor.WaitForReady(ready,()=>false,cancelWatch.Token,2000),
                        "a running watcher must signal before its startup is confirmed");
                    signal.GetAwaiter().GetResult();
                    Check(!GameExitSupervisor.WaitForReady(ready,()=>true,cancelWatch.Token,100)&&
                        ready.Reset()&&!GameExitSupervisor.WaitForReady(ready,()=>false,cancelWatch.Token,75),
                        "an exited watcher or one that never replies is unavailable");
                    cancelWatch.Cancel();
                    try {
                        GameExitSupervisor.WaitForReady(ready,()=>false,cancelWatch.Token,100);
                        throw new Exception("Watcher readiness ignored cancellation.");
                    } catch(OperationCanceledException) {}
                }
                Check(Program.HasRunAsAdminLayer("~ RUNASADMIN")&&Program.HasRunAsAdminLayer("~ WIN8RTM runasadmin  HIGHDPIAWARE")&&
                    !Program.HasRunAsAdminLayer("~ HIGHDPIAWARE NOTRUNASADMIN RUNASADMINEX")&&!Program.HasRunAsAdminLayer(null),
                    "Windows compatibility flag requires an exact RUNASADMIN layer");
                using(var watchdog=new Timer { Interval=2000 }) {
                    bool timedOut=false;
                    watchdog.Tick+=(sender,e)=>{
                        timedOut=true;
                        foreach(var alert in Application.OpenForms.OfType<LauncherAlert>().ToArray())alert.Close();
                    };
                    watchdog.Start();
                    Program.ShowAdministratorNotice("权限提示",100);
                    Check(!timedOut&&!Application.OpenForms.OfType<LauncherAlert>().Any(),"unattended administrator notice closes on its own");
                }
                var steam=LaunchCommands.SteamOption("C:\\Tool Folder\\Launcher.exe","abc");
                Check(steam.StartsWith("\"C:\\Tool Folder\\Launcher.exe\" --steam abc -- ") && steam.EndsWith("%command%"),"Steam wraps original executable directly, no cmd.exe lookup");
                Check(Catalog.SteamId("steam://rungameid/553850")=="553850" && Catalog.SteamId("steam://rungameid/553850 & evil")=="","catalog cannot inject a command");
                string folder=Path.Combine(Path.GetTempPath(),"btp-"+Guid.NewGuid().ToString("N").Substring(0,16)); Directory.CreateDirectory(folder);
                Check(!Program.RequiresCompatibilitySetting(new[]{GameExitSupervisor.OptionalWatchArgument,"profile-id","1",Guid.NewGuid().ToString("N")}),
                    "accelerate-only monitoring accepts inherited elevation");
                using(var testProcess=System.Diagnostics.Process.GetCurrentProcess())
                using(var stopped=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,GameExitSupervisor.StopEventName(testProcess.Id))) {
                    string registered=Path.Combine(folder,testProcess.Id+".json");
                    File.WriteAllText(registered,"{}");
                    GameExitSupervisor.NotifyManualPause(folder);
                    Check(stopped.WaitOne(0),"confirmed manual pause signals an existing watcher");
                    File.Delete(registered);
                    stopped.Reset();
                    GameExitSupervisor.NotifyManualPause(folder);
                    Check(!stopped.WaitOne(0),"manual pause does not signal an unregistered watcher");
                }
                var cleanupOnStartup=update.GetMethod("CleanupOnStartup",BindingFlags.Static|BindingFlags.NonPublic);
                Check(cleanupOnStartup!=null,"startup has an update stage cleanup path");
                string installExe=Path.Combine(folder,"BoostThenPlay.exe");
                string updateId=Guid.NewGuid().ToString("N");
                string currentStage=installExe+".updating-"+updateId+".exe";
                string oldStage=installExe+".updating-"+Guid.NewGuid().ToString("N")+".exe";
                string otherStage=installExe+".updating-"+Guid.NewGuid().ToString("N")+".exe";
                string settingsBackup=Path.Combine(folder,"GameBoostLauncher.settings.json.bak");
                foreach(string path in new[]{installExe,currentStage,oldStage,otherStage,settingsBackup})File.WriteAllText(path,"fixture");
                File.SetLastWriteTimeUtc(oldStage,DateTime.UtcNow.AddDays(-2));
                cleanupOnStartup.Invoke(null,new object[]{installExe,"../not-a-stage"});
                Check(!File.Exists(oldStage) && File.Exists(currentStage) && File.Exists(otherStage) &&
                    File.Exists(installExe) && File.Exists(settingsBackup),
                    "startup cleans only expired matching update stages when the restart ID is invalid");
                using(var lockedStage=new FileStream(currentStage,FileMode.Open,FileAccess.Read,FileShare.None)) {
                    var releaseLock=Task.Run(()=>{
                        System.Threading.Thread.Sleep(150);
                        lockedStage.Dispose();
                    });
                    cleanupOnStartup.Invoke(null,new object[]{installExe,updateId});
                    releaseLock.Wait();
                }
                Check(!File.Exists(currentStage) && File.Exists(otherStage) && File.Exists(installExe) && File.Exists(settingsBackup),
                    "restart retries a locked update stage and deletes only its own temporary executable");
                var shortcutProfile=new LaunchProfile{Name="游戏:测试",Id="shortcut-test",TargetType="Exe",Executable=typeof(Tests).Assembly.Location};
                Check(GameShortcuts.FileName(shortcutProfile)=="游戏_测试 自动加速版.lnk","game shortcuts use the requested suffix and sanitize invalid filename characters");
                Check(GameShortcuts.IconLocation(shortcutProfile,"fallback.exe")==shortcutProfile.Executable+",0","local game shortcut uses the game executable icon");
                Check(GameShortcuts.IconLocation(new LaunchProfile{TargetType="Exe",Executable=Path.Combine(folder,"missing.exe")},"fallback.exe")=="fallback.exe,0","missing game icon safely falls back to launcher");
                string shortcutFile=Path.Combine(folder,GameShortcuts.FileName(shortcutProfile));GameShortcuts.Create(shortcutProfile,typeof(Tests).Assembly.Location,shortcutFile);
                object shortcutShell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")),savedShortcut=null;
                try{
                    savedShortcut=shortcutShell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shortcutShell,new object[]{shortcutFile});
                    string shortcutTarget=Convert.ToString(savedShortcut.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,savedShortcut,null));
                    string shortcutArguments=Convert.ToString(savedShortcut.GetType().InvokeMember("Arguments",BindingFlags.GetProperty,null,savedShortcut,null));
                    string shortcutIcon=Convert.ToString(savedShortcut.GetType().InvokeMember("IconLocation",BindingFlags.GetProperty,null,savedShortcut,null));
                    Check(File.Exists(shortcutFile)&&String.Equals(shortcutTarget,typeof(Tests).Assembly.Location,StringComparison.OrdinalIgnoreCase)&&shortcutArguments=="--launch shortcut-test"&&String.Equals(shortcutIcon,shortcutProfile.Executable+",0",StringComparison.OrdinalIgnoreCase),"saved Windows shortcut retains game icon and automatic acceleration launch command");
                }finally{if(savedShortcut!=null)Marshal.ReleaseComObject(savedShortcut);Marshal.ReleaseComObject(shortcutShell);}
                string file=Path.Combine(folder,"tail.log"); File.WriteAllText(file,"old record\n"); var tail=new LogTail(file);
                Check(tail.Read(file).Length==0,"existing log data cannot open launch gate");
                File.AppendAllText(file,"new "); Check(tail.Read(file).Length==0,"incomplete log line buffered");
                File.AppendAllText(file,"record\n"); Check(tail.Read(file).Single()=="new record","split log record reassembled");
                File.WriteAllText(file,"rotated\n"); Check(tail.Read(file).Single()=="rotated","truncated log recovered");
                string leigodLogs=Path.Combine(folder,"resources","llogs");
                Directory.CreateDirectory(leigodLogs);
                File.WriteAllText(Path.Combine(leigodLogs,"socket-2026-11-30.log"),"[socket]: receive {\"code\":200,\"method\":100007,\"data\":{}}\n");
                File.WriteAllText(Path.Combine(leigodLogs,"socket-2026-12-1.log"),"[socket]: receive {\"code\":200,\"method\":100008,\"notify\":7,\"data\":{\"game_id\":4120,\"delay\":20}}\n");
                Check(GameExitSupervisor.ActiveGame(Path.Combine(folder,"leigod.exe"))==4120,"exit monitor reads the latest unpadded LeiGod socket log");
                var shortDate=new DateTime(2026,12,1);
                string padded=Path.Combine(leigodLogs,"log-2026-12-01.log"), unpadded=Path.Combine(leigodLogs,"log-2026-12-1.log");
                File.WriteAllText(padded,"old padded\n");
                File.WriteAllText(unpadded,"old unpadded\n");
                var leigodTail=new LeiGodLogTail(leigodLogs,"log-",shortDate);
                Check(!leigodTail.Read(shortDate).Any(),"both LeiGod log names skip existing records");
                File.AppendAllText(unpadded,"[deepLink] dispatch notify-renderer: jump:path=home\n");
                Check(leigodTail.Read(shortDate).Single().Contains("jump:path=home"),"fresh home signal from unpadded LeiGod log is visible");
                File.AppendAllText(padded,"new padded\n");
                Check(leigodTail.Read(shortDate).Single()=="new padded","padded LeiGod logs remain supported");
                File.WriteAllText(Path.Combine(leigodLogs,"log-2026-12-2.log"),"after midnight\n");
                Check(leigodTail.Read(shortDate.AddDays(1)).Single()=="after midnight","new LeiGod log is read from its start after midnight");
                var runningClientLog=Path.Combine(leigodLogs,"log-2026-11-28.log");
                File.WriteAllText(runningClientLog,"[deepLink] dispatch notify-renderer: jump:path=home\n");
                var overnightClient=new LeiGodLogTail(leigodLogs,"log-",shortDate);
                Check(!overnightClient.Read(shortDate).Any(),"old home events are not replayed by a new acceleration request");
                const string homeAfterMidnight="[deepLink] dispatch notify-renderer: jump:path=home after midnight";
                File.AppendAllText(runningClientLog,homeAfterMidnight+"\n");
                Check(overnightClient.Read(shortDate).SingleOrDefault()==homeAfterMidnight,
                    "fresh home events in a log named for an earlier day open the ready gate");
                File.AppendAllText(runningClientLog,"still on the old file\n");
                File.AppendAllText(Path.Combine(leigodLogs,"log-2026-12-2.log"),"second file\n");
                var crossedMidnight=overnightClient.Read(shortDate.AddDays(1)).ToArray();
                Check(crossedMidnight.Length==3 && crossedMidnight.Contains("still on the old file") &&
                    crossedMidnight.Contains("after midnight") && crossedMidnight.Contains("second file"),
                    "a request spanning midnight keeps existing offsets and picks up the new day file");

                var overnightSocket=new LeiGodLogTail(leigodLogs,"socket-",shortDate.AddDays(1));
                Check(!overnightSocket.Read(shortDate.AddDays(1)).Any(),"old connection events are not replayed");
                File.AppendAllText(Path.Combine(leigodLogs,"socket-2026-12-1.log"),
                    "[socket]: receive {\"code\":200,\"method\":100008,\"notify\":7,\"data\":{\"game_id\":4120,\"delay\":20}}\n");
                Check(LeigodProvider.ParseState(overnightSocket.Read(shortDate.AddDays(1)),4120)==true,
                    "fresh connection events in the previous day's socket log are recognized");
                var store=new SettingsStore(Path.Combine(folder,"settings.json")); var settings=new LauncherSettings(); settings.ClientPath="C:\\Example\\leigod.exe";
                settings.Profiles.Add(new LaunchProfile { Id="test",Name="游戏 中文",GameId=4120,TargetType="Steam",SteamAppId="553850" }); store.Save(settings);
                Check(store.Load().Profiles.Single().Name=="游戏 中文","portable settings round-trip");
                Check(store.Load().LibraryPaths.Count==0,"old settings keep profiles and default to an empty library path list");
                string library=Path.Combine(folder,"SteamLibrary");string steamapps=Path.Combine(library,"steamapps");
                string install=Path.Combine(steamapps,"common","Helldivers 2");Directory.CreateDirectory(install);Directory.CreateDirectory(Path.Combine(install,"bin"));
                File.WriteAllText(Path.Combine(install,"bin","helldivers2.exe"),"test fixture, never execute");
                File.WriteAllText(Path.Combine(steamapps,"appmanifest_553850.acf"),"\"AppState\" { \"appid\" \"553850\" \"name\" \"HELLDIVERS 2\" \"installdir\" \"Helldivers 2\" }");
                var libraryCatalog=new List<GameRecord>{new GameRecord{Id=4120,Title="绝地潜兵2",SteamAppId="553850",ProcessName="helldivers2.exe"}};
                var installed=GameLibrary.Scan(new[]{library,library},libraryCatalog,System.Threading.CancellationToken.None);
                Check(installed.Count==1 && installed[0].GameId==4120 && installed[0].SteamAppId=="553850","Steam library scan matches by app ID and deduplicates paths");
                Check(installed[0].Executable==Path.Combine(install,"bin","helldivers2.exe"),"known real game process is found inside installation directory");
                var imported=GameLibrary.Profile(installed[0]);
                Check(imported.TargetType=="Steam" && imported.PauseTimeOnExit && imported.ProcessName=="helldivers2.exe","scan import preserves Steam launch and verified process metadata");
                string projectBin=Directory.CreateDirectory(Path.Combine(install,"Project","Binaries","Win64")).FullName;
                File.WriteAllText(Path.Combine(projectBin,"Project-Win64-Shipping.exe"),"fixture");
                var withoutNames=new GameRecord{Id=4120,Title="绝地潜兵2",SteamAppId="553850"};
                var detected=GameLibrary.Scan(new[]{library},new List<GameRecord>{withoutNames},System.Threading.CancellationToken.None).Single();
                Check(detected.ProcessName=="Project-Win64-Shipping.exe","Steam import infers a unique packaged game client when catalog process metadata is missing");
                string fixtureLauncher=Path.Combine(install,"GameLauncher.exe");File.WriteAllText(fixtureLauncher,"fixture");
                Check(GameLibrary.DetectProcess("",fixtureLauncher,new string[0])=="",
                    "running detection leaves an inactive game unrecognized");
                var unityRoot=Directory.CreateDirectory(Path.Combine(folder,"Probably Stolen")).FullName;
                File.WriteAllText(Path.Combine(unityRoot,"Probably Stolen.exe"),"fixture");
                var toolsDir=Directory.CreateDirectory(Path.Combine(unityRoot,"tools")).FullName;
                File.WriteAllText(Path.Combine(toolsDir,"UnityCrashHandler64.exe"),"fixture");
                var choices=GameLibrary.ProcessFiles(unityRoot,System.Threading.CancellationToken.None);
                Check(choices.Select(Path.GetFileName).SequenceEqual(new[]{"Probably Stolen.exe","UnityCrashHandler64.exe"})
                    &&GameLibrary.ProcessRole(choices[1])=="崩溃报告工具","manual selection includes nested EXEs and sorts crash tools after game candidates");
                var longName="UbisoftConnectInstaller-for-Steam-Win64.exe";
                File.WriteAllText(Path.Combine(toolsDir,longName),"fixture");
                using(var picker=new ProcessFileDialog(()=>unityRoot)) {
                    picker.Scale(new System.Drawing.SizeF(168/picker.CurrentAutoScaleDimensions.Width,168/picker.CurrentAutoScaleDimensions.Height));
                    picker.PerformLayout();
                    var list=picker.Controls.OfType<ListView>().Single();
                    var handle=list.Handle;
                    var load=(Task)typeof(ProcessFileDialog).GetMethod("LoadDirectory",BindingFlags.Instance|BindingFlags.NonPublic)
                        .Invoke(picker,new object[]{new Func<string>(()=>unityRoot)});
                    var wait=System.Diagnostics.Stopwatch.StartNew();
                    while(!load.IsCompleted&&wait.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(5);}
                    if(!load.IsCompleted)throw new TimeoutException("Process picker fixture timed out.");
                    load.GetAwaiter().GetResult();
                    Check(list.Items.Count==3&&list.Columns[0].Width>=TextRenderer.MeasureText(longName,list.Font).Width
                        &&list.Columns[2].Width>=TextRenderer.MeasureText("启动或维护工具",list.Font).Width,
                        "process picker fits the longest executable name and role");
                    int oldPath=list.Columns[1].Width;picker.Width+=96;picker.PerformLayout();
                    Check(list.Columns[1].Width==oldPath+96&&Math.Abs(list.Columns.Cast<ColumnHeader>().Sum(c=>c.Width)-list.ClientSize.Width)<=2,
                        "resizing the process picker gives the remaining width to the relative path");
                    var footer=picker.Controls.OfType<TableLayoutPanel>().Single();
                    var buttons=footer.Controls.OfType<Button>().ToList();
                    Check(buttons.Count==4&&picker.ClientRectangle.Contains(footer.Bounds)&&buttons.All(b=>footer.ClientRectangle.Contains(b.Bounds)&&b.Bottom<footer.ClientSize.Height),
                        "all four picker buttons have bottom clearance at simulated 175 percent");
                }
                File.WriteAllText(Path.Combine(projectBin,"Alternate-Win64-Shipping.exe"),"fixture");
                Check(GameLibrary.ShippingExecutable(install)==null,"ambiguous client executables require manual identification");
                var ambiguous=GameLibrary.Scan(new[]{library},new List<GameRecord>{withoutNames},System.Threading.CancellationToken.None).Single();
                bool blocked=false;try{GameLibrary.Profile(ambiguous);}catch(InvalidOperationException){blocked=true;}
                Check(blocked&&ambiguous.NeedsProcess&&!ambiguous.ReadyToImport,"scanned games cannot be imported before selecting a process");
                var pendingRow=new ListViewItem(new[]{ambiguous.Name,ambiguous.Platform,ambiguous.Folder}){Tag=ambiguous};
                Theme.SetScanProcess(pendingRow,true);
                Check(pendingRow.SubItems[3].Text=="手动添加游戏进程","missing process cell offers manual selection");
                ambiguous.ProcessName="Project-Win64-Shipping.exe";
                Theme.SetScanProcess(pendingRow,false);
                var completed=GameLibrary.Profile(ambiguous);
                Check(ambiguous.ReadyToImport&&pendingRow.SubItems[3].Text==completed.ProcessName&&completed.PauseTimeOnExit&&completed.TargetType=="Steam"&&completed.SteamAppId=="553850",
                    "supplying the process unlocks import and retains Steam launch settings");
                File.WriteAllText(Path.Combine(steamapps,"appmanifest_99.acf"),"\"appid\" \"99\" \"name\" \"Outside\" \"installdir\" \"..\\..\\..\"");
                Check(GameLibrary.Scan(new[]{library},libraryCatalog,System.Threading.CancellationToken.None).Count==1,"manifest traversal outside common directory is ignored");
                var local=GameLibrary.Scan(new[]{install},libraryCatalog,System.Threading.CancellationToken.None);
                Check(local.Count==1 && local[0].Platform=="本地" && GameLibrary.Profile(local[0]).TargetType=="Exe","custom folder scan recognizes known game executables");
                var roots=GameLibrary.PathsFromVdf("\"libraryfolders\" { \"0\" { \"path\" \"D:\\\\Games\" } \"1\" { \"path\" \"G:\\\\SteamLibrary\" } }");
                Check(roots.SequenceEqual(new[]{@"D:\Games",@"G:\SteamLibrary"}),"Steam library paths decode VDF backslashes");
                settings.LibraryPaths.Add(library);store.Save(settings);
                Check(store.Load().LibraryPaths.Single()==library && store.Load().Profiles.Count==1,"library paths persist without replacing game profiles");
                Check(!File.Exists(store.PathName+".bak"),"saving existing settings does not produce a backup file");
                var decoded=Json.Obj(Json.New().DeserializeObject(NativeTimeCodec.Decode("tQFyfxIRojp5VV0af2aH+NTIV8bVNTg0IucyDzXNbZRx4eIOK7u+ZkTb5Lc=")));
                Check(Json.Number(Json.Obj(Json.Get(decoded,"data")),"pause_status",-1)==1,"native timer response decoding");
                Check(NativeTimeCodec.Decode(NativeTimeCodec.Encode("{\"中文\":1}"))=="{\"中文\":1}","timer codec UTF-8 round-trip");
                var paused1=new TotalTimeState { Paused=true,AccountFingerprint="account",RemainingSeconds=120,ServerTime=100 };
                var paused2=new TotalTimeState { Paused=true,AccountFingerprint="account",RemainingSeconds=120,ServerTime=103 };
                Check(TotalTimePause.IsPauseConfirmed(paused1,paused2,"account"),"pause confirmed only by fresh stable balance");
                paused2.RemainingSeconds=117;
                Check(!TotalTimePause.IsPauseConfirmed(paused1,paused2,"account"),"paused flag with decreasing balance is not success");
                paused2.RemainingSeconds=120;paused2.ServerTime=100;
                Check(!TotalTimePause.IsPauseConfirmed(paused1,paused2,"account"),"same cached status is not fresh pause confirmation");
                paused2.ServerTime=103;paused2.AccountFingerprint="other";
                Check(!TotalTimePause.IsPauseConfirmed(paused1,paused2,"account"),"account switch cannot confirm pause");
                paused2.AccountFingerprint="account";paused2.Paused=false;
                Check(!TotalTimePause.IsPauseConfirmed(paused1,paused2,"account"),"timer resumed between reads is not success");
                paused2.Paused=true;paused1.RemainingSeconds=-1;
                Check(!TotalTimePause.IsPauseConfirmed(paused1,paused2,"account"),"missing balance cannot confirm pause");
                var native=NativeTimeSession.FromLogLine("[post] \"https://api1.leigod.com/client/pause/status?account_token=fake&hardware_id=device\" ~ body ~");
                Check(native!=null && native.ActionUri("/client/pause").Host=="api1.leigod.com","timer action stays on native origin");
                Check(NativeTimeSession.FromLogLine("[post] \"https://webapi.leigod.com/client/pause/status?account_token=fake\"")==null && NativeTimeSession.FromLogLine("[post] \"https://api1.leigod.com.evil.test/client/pause/status?account_token=fake\"")==null,"alternate or lookalike timer hosts rejected");
                var exitState=new GameExitState(TimeSpan.FromSeconds(GameExitSupervisor.ExitConfirmationSeconds)); var when=DateTime.UtcNow;
                Check(!exitState.Observe(false,when),"no pause before game is ever seen");
                Check(!exitState.Observe(true,when),"running game never pauses timer");
                Check(!exitState.Observe(false,when.AddSeconds(1)) && !exitState.Observe(false,when.AddMilliseconds(2999)),"exit grace period prevents premature pause");
                Check(!exitState.Observe(true,when.AddSeconds(3)),"game handoff or restart cancels exit countdown");
                exitState.Observe(false,when.AddSeconds(4));
                Check(!exitState.Observe(false,when.AddMilliseconds(5999)) && exitState.Observe(false,when.AddSeconds(6)),"timer eligible after two seconds of confirmed exit");
                Check(GameExitSupervisor.MayPause(4120,4120,0) && !GameExitSupervisor.MayPause(4120,777,0) && !GameExitSupervisor.MayPause(4120,4120,1),"other game sessions prevent global timer pause");
                Check(GameExitSupervisor.Names(new LaunchProfile{ProcessName="helldivers2.exe;steam.exe|OTHER.exe"}).SequenceEqual(new[]{"helldivers2","OTHER"}),"game process detection excludes persistent Steam client");
                using(var prompt=new AutoPausePrompt(token=>"paused",text=>{}))
                    Check(prompt.StartPosition==FormStartPosition.CenterScreen&&prompt.TopMost,"pause prompt opens centered and stays above the accelerator");
                using(var owner=new Form())
                using(var cancelPause=new System.Threading.CancellationTokenSource()) {
                    cancelPause.Cancel();
                    bool attempted=false;
                    var pauseTask=AutoPausePrompt.ShowAsync(owner,token=>{attempted=true;return "paused";},text=>{},cancelPause.Token);
                    Check(Application.OpenForms.OfType<AutoPausePrompt>().Any(prompt=>prompt.Visible&&prompt.Owner==owner&&prompt.TopMost),
                        "manual stop displays the shared topmost pause prompt in the main UI");
                    var deadline=System.Diagnostics.Stopwatch.StartNew();
                    while(!pauseTask.IsCompleted&&deadline.ElapsedMilliseconds<3000) {Application.DoEvents();System.Threading.Thread.Sleep(10);}
                    Check(pauseTask.IsCanceled&&!attempted&&!Application.OpenForms.OfType<AutoPausePrompt>().Any(),
                        "cancelling manual stop closes its prompt without running the pause action");
                }
                int pauseAttempts=0, retryWaits=0;
                Func<Func<string>,Action<PauseNotConfirmedException>,string> retryPause=(attempt,wait)=>
                    AutoPausePrompt.RetryUnconfirmed(()=>Task.FromResult(attempt()),error=>{wait(error);return Task.FromResult(0);}).GetAwaiter().GetResult();
                Check(retryPause(()=>{pauseAttempts++;return "paused";},error=>retryWaits++)=="paused"
                    && pauseAttempts==1&&retryWaits==0,"confirmed pause is not retried");
                pauseAttempts=0;
                string firstFailure=null;
                string latePause=retryPause(()=>{
                    if(++pauseAttempts==1)throw new PauseNotConfirmedException("first click unconfirmed");
                    return "paused";
                },error=>{retryWaits++;firstFailure=error.Message;});
                Check(latePause=="paused"&&pauseAttempts==2&&retryWaits==1&&firstFailure=="first click unconfirmed","unconfirmed pause logs the first failure and retries once");
                pauseAttempts=0;retryWaits=0;
                try {
                    retryPause(()=>{pauseAttempts++;throw new PauseNotConfirmedException("still unconfirmed");},error=>retryWaits++);
                    throw new Exception("Pause failure was swallowed.");
                } catch(PauseNotConfirmedException) {}
                Check(pauseAttempts==2&&retryWaits==1,"a second unconfirmed pause is not retried");
                pauseAttempts=0;
                try {
                    retryPause(()=>{pauseAttempts++;throw new PauseNotConfirmedException("first click unconfirmed");},error=>{throw new PauseSupersededException();});
                    throw new Exception("Superseded pause was not interrupted.");
                } catch(PauseSupersededException) {}
                Check(pauseAttempts==1,"new game activity blocks the retry");
                pauseAttempts=0;retryWaits=0;
                try {
                    retryPause(()=>{pauseAttempts++;throw new OperationCanceledException();},error=>retryWaits++);
                    throw new Exception("Cancellation was swallowed.");
                } catch(OperationCanceledException) {}
                Check(pauseAttempts==1&&retryWaits==0,"cancelled pause is not retried");
                Check(GameExitSupervisor.Names(new LaunchProfile{TargetType="Exe",Executable=@"C:\Game\Launcher.exe",ProcessName=""}).Length==0,"unknown launcher process is not mistaken for the real game");
                Check(Json.New().Deserialize<LaunchProfile>("{\"GameId\":4120}").PauseTimeOnExit,"existing profiles enable requested auto-pause default");
                var manual=new LaunchProfile { GameId=4120,Name="我的配置",GameTitle="绝地潜兵2",TargetType="Exe",SteamAppId="999999",Executable=@"C:\example\game.exe" };
                using(var editor=new GameEditor(new List<GameRecord>{new GameRecord{Id=4120,Title="绝地潜兵2",SteamAppId="553850"}},manual)) {
                    var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                    ((TextBox)typeof(GameEditor).GetField("search",flags).GetValue(editor)).Text="绝地";
                    var input=(TextBox)typeof(GameEditor).GetField("processNames",flags).GetValue(editor);
                    var pair=(TableLayoutPanel)input.Parent;
                    pair.PerformLayout();
                    var detect=pair.Controls.OfType<Button>().Single(b=>b.Text=="识别运行中游戏");
                    var choose=pair.Controls.OfType<Button>().Single(b=>b.Text=="手动选择 EXE");
                    float scale=editor.CurrentAutoScaleDimensions.Height/96f;
                    Check(detect.Width==(int)Math.Round(141*scale)&&detect.Height==(int)Math.Round(35*scale)&&
                        Math.Abs(2*input.Top+input.Height-2*detect.Top-detect.Height)<=1&&input.Right<detect.Left
                        &&choose.Size==detect.Size&&choose.Top==detect.Top&&choose.Left>detect.Right,
                        "process detection uses launch button dimensions and is centered beside the input");
                    typeof(GameEditor).GetMethod("FilterGames",flags).Invoke(editor,null);
                    Check(((ComboBox)typeof(GameEditor).GetField("target",flags).GetValue(editor)).SelectedIndex==1 && ((TextBox)typeof(GameEditor).GetField("steamId",flags).GetValue(editor)).Text=="999999","filtering same game preserves custom launch configuration");
                }
                var setupFlags=BindingFlags.NonPublic|BindingFlags.Instance;
                var fresh=new SettingsStore(Path.Combine(folder,"fresh-settings.json")).Load();
                Check(!fresh.SetupCompleted && fresh.ClientPath=="" && fresh.LibraryPaths.Count==0 && fresh.Profiles.Count==0,"first launch starts with no configured paths or games and requires setup");
                using(var cleanSettings=new ClientSettingsDialog(fresh)) {
                    var tabs=cleanSettings.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<RadioButton>();
                    Check(tabs.Select(tab=>tab.Text).SequenceEqual(new[]{"雷神连接","检查更新"}),
                        "settings leaves library scanning to the add game flow");
                }
                using(var scanSave=new Button())
                using(var scanner=new LocalGameScanPanel(fresh,libraryCatalog,scanSave)) {
                    Check(scanner.LibraryPaths.Count==0,"opening the scan page does not auto-discover Steam libraries");
                    ((System.Threading.Tasks.Task)typeof(LocalGameScanPanel).GetMethod("Scan",setupFlags).Invoke(scanner,null)).GetAwaiter().GetResult();
                    Check(scanner.LibraryPaths.Count==0,"scanning without selected folders does not add automatic library paths");
                }
                foreach(var existing in new[]{new LaunchProfile{GameId=4120},new LaunchProfile{GameId=9999,SteamAppId="553850",ProcessName="My chosen game.exe"}}) {
                    var scanSettings=new LauncherSettings{LibraryPaths=new List<string>{library},Profiles=new List<LaunchProfile>{existing}};
                    using(var scanSave=new Button())
                    using(var scanner=new LocalGameScanPanel(scanSettings,existing.GameId==4120?libraryCatalog:new List<GameRecord>{withoutNames},scanSave)) {
                        var scan=(Task)typeof(LocalGameScanPanel).GetMethod("Scan",setupFlags).Invoke(scanner,null);
                        var deadline=System.Diagnostics.Stopwatch.StartNew();
                        while(!scan.IsCompleted&&deadline.ElapsedMilliseconds<3000) {Application.DoEvents();System.Threading.Thread.Sleep(10);}
                        Check(scan.IsCompleted,"local scan finishes loading the test library");
                        scan.GetAwaiter().GetResult();
                        var results=(ListView)typeof(LocalGameScanPanel).GetField("games",setupFlags).GetValue(scanner);
                        var row=results.Items.Cast<ListViewItem>().Single();
                        Check(results.Columns[2].Text=="安装位置"&&results.Columns[3].Text=="游戏进程"&&row.SubItems[3].Text==(existing.GameId==4120?installed[0].ProcessName:existing.ProcessName),
                            "scan results display process names to the right of the install folder");
                        var check=new ItemCheckEventArgs(row.Index,CheckState.Checked,CheckState.Unchecked);
                        typeof(ListView).GetMethod("OnItemCheck",setupFlags).Invoke(results,new object[]{check});
                        Check(row.Text.EndsWith("（已添加）")&&check.NewValue==CheckState.Unchecked&&scanner.SelectedGames.Count==0,
                            "a library result already present by accelerator game ID or Steam app ID is labelled and cannot be selected");
                    }
                }
                using(var addGame=new GameEditor(libraryCatalog,null,fresh,scanner=>false))
                using(var wizardEditor=new GameEditor(libraryCatalog,null))
                using(var editGame=new GameEditor(libraryCatalog,manual)) {
                    Check(LeigodProvider.GameDetailUri(12174)=="leigod://open/jump?path=gameDetail/12174",
                        "region and node selection opens the requested game without auto acceleration");
                    var localEntry=new GameRecord{Id=12174,Title="深空当铺",Platforms="Steam",SteamAppId="4348910",RegionCodes=new[]{"1"}};
                    var otherRegion=new GameRecord{Id=12176,Title=localEntry.Title,Platforms="Steam",SteamAppId="4348910",RegionCodes=new[]{"0"}};
                    var otherPlatform=new GameRecord{Id=12175,Title=localEntry.Title,Platforms="SteamDeck",RegionCodes=new[]{"1"}};
                    var regional=Catalog.RegionalGames(new[]{localEntry,otherRegion,otherPlatform},"1");
                    Check(regional.SequenceEqual(new[]{localEntry,otherPlatform})&&localEntry.MatchesId(12176)&&!localEntry.MatchesId(12175),
                        "same-platform regional duplicates resolve to the active catalog entry and preserve other platforms");
                    var fallout=new GameRecord{Id=174,Title="辐射76",Platforms="Steam / XGP",SteamAppId="1151340",RegionCodes=new[]{"1"}};
                    var oldFallout=new GameRecord{Id=7939,Title=fallout.Title,Platforms="Steam",SteamAppId=fallout.SteamAppId,RegionCodes=new[]{"0"}};
                    var console=new GameRecord{Id=7869,Title=fallout.Title,Platforms="Xbox",RegionCodes=new[]{"1"}};
                    var falloutGames=Catalog.RegionalGames(new[]{oldFallout,console,fallout},"1");
                    var enhanced=new GameRecord{Title="GTA5",Platforms="Steam / EPIC",PlatformEdition="PC端全平台(支持增强版)",ShowCatalogId=true,Id=108};
                    Check(enhanced.Subtitle().Contains("PC端全平台(支持增强版)")&&enhanced.Subtitle().Contains("雷神 ID 108")&&
                        enhanced.MatchesSearch("GTA5 EPIC")&&!enhanced.MatchesSearch("GTA5 Switch"),
                        "game search shows and matches catalog platform labels across titles");
                    Check(falloutGames.Single(g=>g.SteamAppId=="1151340").Id==174&&fallout.MatchesId(7939)&&falloutGames.Contains(console),
                        "Fallout 76 uses its regional Steam ID even when that entry also supports XGP");
                    using(var oldGame=new GameEditor(regional,new LaunchProfile{GameId=12176,ProcessName="Custom.exe",SteamAppId="4348910"})) {
                        var selectedList=(GameListBox)typeof(GameEditor).GetField("games",setupFlags).GetValue(oldGame);
                        Check(((GameRecord)selectedList.SelectedItem).Id==12174&&((TextBox)typeof(GameEditor).GetField("processNames",setupFlags).GetValue(oldGame)).Text=="Custom.exe",
                            "an existing profile opens the current region's game detail while retaining its process choice");
                    }
                    var regionButton=(Button)editGame.Controls.Find("chooseLeigodRoute",true).Single();
                    Check(regionButton.Enabled&&addGame.Controls.Find("chooseLeigodRoute",true).Length==0,
                        "the region and node shortcut is available for the current game in the profile editor");
                    ((TextBox)typeof(GameEditor).GetField("search",setupFlags).GetValue(editGame)).Text="no matching game";
                    typeof(GameEditor).GetMethod("FilterGames",setupFlags).Invoke(editGame,null);
                    Check(!regionButton.Enabled,"a search without a game disables its region and node shortcut");
                    var tabs=addGame.Controls.Find("addGameTabs",true).OfType<TableLayoutPanel>().SingleOrDefault();
                    Check(tabs!=null&&tabs.Dock==DockStyle.Top&&tabs.ColumnCount==2&&tabs.ColumnStyles.Cast<ColumnStyle>().All(col=>col.SizeType==SizeType.Percent&&col.Width==50)&&
                        tabs.Controls.OfType<RadioButton>().Select(tab=>tab.Text).SequenceEqual(new[]{"从加速器搜索","扫描本地游戏"})&&
                        wizardEditor.Controls.Find("addGameTabs",true).Length==0&&editGame.Controls.Find("addGameTabs",true).Length==0,
                        "the add game window has two equal-width tabs, while setup and editing keep their single page");
                    var searchTab=(RadioButton)tabs.GetControlFromPosition(0,0);
                    var localTab=(RadioButton)tabs.GetControlFromPosition(1,0);
                    var scanner=addGame.Controls.OfType<Panel>().SelectMany(panel=>panel.Controls.OfType<LocalGameScanPanel>()).Single();
                    var searchInput=(TextBox)typeof(GameEditor).GetField("search",setupFlags).GetValue(addGame);
                    var searchSave=addGame.AcceptButton;
                    var footer=addGame.Controls.OfType<Panel>().Single(panel=>panel.Dock==DockStyle.Bottom);
                    var buttons=footer.Controls.OfType<FlowLayoutPanel>().Single();
                    Check(
                        scanner.Parent.Bottom==footer.Top&&addGame.ClientRectangle.Contains(footer.Bounds)&&
                        buttons.ClientRectangle.Contains(((Button)searchSave).Bounds),
                        "the add game window keeps the page and save button above its bottom edge");
                    Check(searchTab.Checked&&Math.Abs(searchTab.Width-localTab.Width)<=1&&scanner.Parent.Top==tabs.Bottom,
                        "accelerator search opens first and the two methods share the area below the tabs");
                    searchInput.Text="测试搜索";
                    localTab.Checked=true;
                    var localSave=addGame.AcceptButton;
                    Check(((Button)localSave).Text=="添加到我的游戏"&&buttons.ClientRectangle.Contains(((Button)localSave).Bounds),
                        "the local scan action names the game import and fits its footer");
                    typeof(LocalGameScanPanel).GetMethod("AddPath",setupFlags).Invoke(scanner,new object[]{library,true});
                    var scanResults=(ListView)typeof(LocalGameScanPanel).GetField("games",setupFlags).GetValue(scanner);
                    scanResults.Items.Add(new ListViewItem(installed[0].Name){Tag=installed[0],Checked=true});
                    searchTab.Checked=true;
                    Check(addGame.AcceptButton==searchSave&&localSave!=searchSave&&searchInput.Text=="测试搜索"&&scanner.LibraryPaths.Single()==library&&
                        scanner.SelectedGames.Single()==installed[0],
                        "switching the inline page changes the default action and preserves inputs on both pages");
                }
                string setupClient=Path.Combine(folder,"leigod.exe");File.WriteAllText(setupClient,"test fixture, never execute");
                using(var wizard=new SetupWizard(fresh)) {
                    var wizardType=typeof(SetupWizard);
                    var clientInput=(TextBox)wizardType.GetField("client",setupFlags).GetValue(wizard);
                    var acceleratorPanel=(Panel)wizardType.GetField("accelerator",setupFlags).GetValue(wizard);
                    var detect=acceleratorPanel.Controls.OfType<Button>().SingleOrDefault(button=>button.Text=="自动检测");
                    var choose=acceleratorPanel.Controls.OfType<Button>().SingleOrDefault(button=>button.Text=="手动选择");
                    var pathBox=clientInput.Parent;
                    Check(detect!=null&&choose!=null&&pathBox.Parent==acceleratorPanel&&pathBox.Right<detect.Left&&detect.Right<choose.Left&&
                        pathBox.Top==detect.Top&&detect.Top==choose.Top&&pathBox.Height==detect.Height&&detect.Height==choose.Height,
                        "wizard path field and detection buttons share one equal-height row");
                    var libraryPanel=(Panel)wizardType.GetField("library",setupFlags).GetValue(wizard);
                    var directoryList=libraryPanel.Controls.OfType<ListBox>().Single();
                    var libraryActions=libraryPanel.Controls.OfType<Button>().OrderBy(button=>button.Top).ToArray();
                    Check(libraryActions.Select(button=>button.Text).SequenceEqual(new[]{"自动检测","移除","浏览"})&&
                        !libraryPanel.Controls.OfType<TextBox>().Any()&&libraryActions.All(button=>button.Left>directoryList.Right&&button.Left==libraryActions[0].Left&&button.Width==libraryActions[0].Width)&&
                        libraryActions[0].Top==directoryList.Top&&libraryActions[2].Bottom==directoryList.Bottom,
                        "wizard library actions align with the directory list and replace the old path row");
                    var advance=wizardType.GetMethod("Advance",setupFlags);
                    Check(clientInput.Text=="" && wizard.LibraryPaths.Count==0,"setup wizard starts with empty accelerator and library choices");
                    advance.Invoke(wizard,null);
                    Check((int)wizardType.GetField("step",setupFlags).GetValue(wizard)==0 && wizard.DialogResult!=DialogResult.OK,"wizard blocks an invalid accelerator");
                    clientInput.Text=setupClient;advance.Invoke(wizard,null);
                    Check((int)wizardType.GetField("step",setupFlags).GetValue(wizard)==1,"valid accelerator advances to library selection");
                    advance.Invoke(wizard,null);
                    Check(wizard.DialogResult!=DialogResult.OK,"wizard requires at least one library directory");
                    wizardType.GetMethod("AddLibrary",setupFlags).Invoke(wizard,new object[]{library});advance.Invoke(wizard,null);
                    Check((int)wizardType.GetField("step",setupFlags).GetValue(wizard)==2 && wizard.DialogResult!=DialogResult.OK && wizard.LibraryPaths.Single()==library,"adding a selected directory advances to game scanning without finishing setup");
                    var setupGames=(ListView)wizardType.GetField("games",setupFlags).GetValue(wizard);
                    var automatic=new InstalledGame{GameId=manual.GameId,Name="检测结果",Platform="Steam"};
                    var pending=setupGames.Items.Add(new ListViewItem(automatic.Name){Tag=automatic});
                    var attempt=new ItemCheckEventArgs(pending.Index,CheckState.Checked,CheckState.Unchecked);
                    typeof(ListView).GetMethod("OnItemCheck",setupFlags).Invoke(setupGames,new object[]{attempt});
                    Check(attempt.NewValue==CheckState.Unchecked&&!wizard.SelectedGames.Any(),"first setup rejects a missing scanned process");
                    wizardType.GetMethod("AddManualGame",setupFlags).Invoke(wizard,new object[]{manual});
                    wizardType.GetMethod("ClearScannedGames",setupFlags).Invoke(wizard,null);
                    Check(setupGames.Items.Count==1&&wizard.SelectedProfiles.Single()==manual,
                        "wizard keeps the checked manual game and its custom launch profile across rescans");
                    advance.Invoke(wizard,null);
                    Check(wizard.DialogResult==DialogResult.OK,"setup can finish on the scan page with games added later");
                    Check(!fresh.SetupCompleted && fresh.ClientPath=="" && fresh.LibraryPaths.Count==0,"wizard edits do not mutate settings before they are saved");
                    fresh.ClientPath=wizard.ClientPath;fresh.LibraryPaths=wizard.LibraryPaths;fresh.SetupCompleted=true;
                }
                var setupStore=new SettingsStore(Path.Combine(folder,"fresh-settings.json"));setupStore.Save(fresh);
                Check(setupStore.Load().SetupCompleted && setupStore.Load().LibraryPaths.Single()==library,"completed setup persists across launches");
                using(var main=new MainForm(setupStore,fresh)) {
                    var labels=main.Controls.OfType<Panel>().SelectMany(panel=>panel.Controls.OfType<Label>());
                    Check(main.Text=="BoostThenPlay" && labels.Any(label=>label.Text=="BoostThenPlay"),"main window and sidebar show the product name");
                    var builtVersion=typeof(MainForm).Assembly.GetName().Version;
                    var versionLabel=labels.Single(label=>label.Text=="v"+builtVersion.ToString(builtVersion.Revision>0?4:3));
                    var clientState=(Label)typeof(MainForm).GetField("clientState",setupFlags).GetValue(main);
                    typeof(MainForm).GetMethod("UpdateClient",setupFlags).Invoke(main,null);
                    Check(versionLabel.Dock==DockStyle.Bottom&&clientState.Parent==versionLabel.Parent&&clientState.Bottom==versionLabel.Top&&
                        clientState.Text=="加速器已识别","accelerator status is shown above the running build version");
                    var settingsEntry=(Button)typeof(MainForm).GetField("settingsButton",setupFlags).GetValue(main);
                    var addEntry=(Button)typeof(MainForm).GetField("add",setupFlags).GetValue(main);
                    var sidebar=versionLabel.Parent;
                    Check(settingsEntry.Parent==addEntry.Parent && settingsEntry.Parent.Parent==sidebar &&
                        addEntry.Top>=settingsEntry.Bottom && addEntry.Left==settingsEntry.Left && addEntry.Width==settingsEntry.Width,
                        "add game is directly below settings in the sidebar");
                    var gameActions=new[]{"start","only","stop"}.Select(name=>(Button)typeof(MainForm)
                        .GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(main)).ToArray();
                    Check(gameActions[0].Parent.Controls.OfType<Button>().SequenceEqual(gameActions) &&
                        gameActions[0].Width>gameActions[1].Width && gameActions[1].Size==gameActions[2].Size &&
                        gameActions[1].Margin.Left==gameActions[2].Margin.Left &&
                        gameActions[0].BackColor==Theme.Accent && gameActions.Skip(1).All(button=>button.BackColor==Theme.Surface),
                        "game actions share one row and the primary action has the most visual weight");
                    var editActions=new[]{"edit","remove"}.Select(name=>(Button)typeof(MainForm)
                        .GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(main)).ToArray();
                    Check(editActions.All(button=>button.Parent.Parent==gameActions[0].Parent.Parent &&
                        button.Height==gameActions[0].Height),"edit and removal align with the acceleration actions");
                    var adOption=(CheckBox)typeof(MainForm).GetField("closeLeiGodAds",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(main);
                    Check(adOption.Text=="自动关闭广告" && !adOption.Checked,"ad closing is opt-in on existing settings");
                    var minimizeOption=adOption.Parent.Controls.OfType<CheckBox>().SingleOrDefault(box=>box!=adOption);
                    Check(minimizeOption!=null&&minimizeOption.Text=="暂停成功后最小化雷神"&&minimizeOption.Checked&&
                        ((TableLayoutPanel)adOption.Parent).GetRow(minimizeOption)>((TableLayoutPanel)adOption.Parent).GetRow(adOption)&&
                        minimizeOption.Left==adOption.Left,"automatic minimization defaults on and appears below ad closing");
                    var adCard=adOption.Parent.Parent;
                    var pageLayout=(TableLayoutPanel)adCard.Parent;
                    var launchCard=pageLayout.GetControlFromPosition(0,1);
                    Check(pageLayout.GetControlFromPosition(0,2)==adCard &&
                        launchCard.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<Label>().Any(label=>label.Text=="启动入口"),
                        "ad controls are in their own card below the launch card");
                    var logView=(RichTextBox)typeof(MainForm).GetField("log",setupFlags).GetValue(main);
                    var logCard=logView.Parent;
                    var accelerationCard=gameActions[0].Parent.Parent.Parent;
                    var content=pageLayout.Parent;
                    var cards=new[]{logCard,launchCard,adCard,accelerationCard};
                    float homeScale=main.CurrentAutoScaleDimensions.Height/96f;
                    int homeSpacing=(int)Math.Round(12*homeScale);
                    Check(content.Padding.All==homeSpacing&&cards.All(card=>card.Padding.All==homeSpacing)&&cards.Take(3).All(card=>card.Margin.Bottom==homeSpacing),
                        "home uses 12-pixel outer padding, card padding, and gaps at 96 DPI");
                    Check(addEntry.Text=="添加游戏" && content.Padding.Top==content.Padding.Right &&
                        pageLayout.Top==content.Padding.Top && logCard.Top==0 && logView.Height>0 &&
                        pageLayout.GetRow(logCard)==0 && pageLayout.GetRow(accelerationCard)==pageLayout.RowCount-1 &&
                        logCard.Bottom<launchCard.Top && adCard.Bottom<accelerationCard.Top &&
                        accelerationCard.Bottom==pageLayout.ClientSize.Height,
                        "home shows the plain add button, equal top and right margins, log first and actions last");
                    var statusHeading=logCard.Controls.OfType<Label>().Single();
                    var launchLayout=launchCard.Controls.OfType<TableLayoutPanel>().Single();
                    var launchHeading=launchLayout.Controls.OfType<Label>().Single(label=>label.Text=="启动入口");
                    Check(statusHeading.Text=="准备就绪" && statusHeading.Font.SizeInPoints==launchHeading.Font.SizeInPoints &&
                        statusHeading.TextAlign==System.Drawing.ContentAlignment.TopLeft && launchHeading.TextAlign==System.Drawing.ContentAlignment.TopLeft &&
                        statusHeading.Top==statusHeading.Left && launchLayout.Top+launchHeading.Top==launchLayout.Left+launchHeading.Left,
                        "status and launch headings share a font size and equal top and left padding");
                    Check(Math.Abs(main.ClientSize.Height-590*homeScale)<=2,
                        "home opens at the reduced default height");
                    main.Size=main.MinimumSize;
                    var launchHint=launchLayout.Controls.OfType<Label>().FirstOrDefault(label=>label.Text.Contains("任选其一"));
                    Check(launchHint!=null&&launchHint.Text.Contains("Sunshine")&&launchHint.Text.Contains("预加速")&&
                        launchHint.PreferredWidth<=launchHint.Width,"the home warning covers duplicate Steam and Sunshine acceleration and fits the minimum width");
                    Check(main.Height<=(int)Math.Round(580*homeScale)&&logView.Height>0&&accelerationCard.Bottom<=pageLayout.ClientSize.Height&&
                        gameActions.All(button=>button.Bottom<=button.Parent.ClientSize.Height),
                        "home keeps the log and bottom actions within a shorter minimum window");
                    adOption.Checked=true;
                    Check(setupStore.Load().CloseLeiGodAds,"toggling ad closing persists the setting");
                    adOption.Checked=false;
                    Check(!setupStore.Load().CloseLeiGodAds,"ad closing can be switched off again");
                    minimizeOption.Checked=false;
                    Check(!setupStore.Load().MinimizeLeiGodAfterPause&&!setupStore.Load().CloseLeiGodAds,
                        "automatic minimization persists independently from ad closing");
                    minimizeOption.Checked=true;
                    Check(setupStore.Load().MinimizeLeiGodAfterPause,"automatic minimization can be re-enabled");
                }
                using(var cancelled=new SetupWizard(new LauncherSettings())) { cancelled.DialogResult=DialogResult.Cancel; }
                Check(!new SettingsStore(Path.Combine(folder,"cancelled-settings.json")).Load().SetupCompleted,"cancelled setup remains incomplete for the next launch");
                Console.WriteLine("Passed "+count+" checks."); return 0;
            } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
