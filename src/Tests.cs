using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace GameBoost {
    public static class Tests {
        static int count;
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); Console.WriteLine("PASS " + label); count++; }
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
                    Check(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame})).IsEmpty,"window close and circled plus are ignored");
                    graphics.DrawImage(icon,original);
                    Check(original.Contains(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame})).Location) &&
                        !((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame})).IsEmpty,"recognizes the popup close sample");
                    graphics.DrawImage(icon,moved);
                    Check(((System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame})).IsEmpty,"ambiguous popup close matches are ignored");
                    graphics.FillRectangle(System.Drawing.Brushes.Black,original);
                    var matched=(System.Drawing.Rectangle)findAd.Invoke(null,new object[]{frame});
                    Check(!matched.IsEmpty && moved.Contains(matched.Location),"recognizes a moved and scaled popup close icon");
                    var screenshot=Environment.GetEnvironmentVariable("BOOST_AD_TEST_SCREENSHOT");
                    if(!String.IsNullOrEmpty(screenshot)) using(var realFrame=new System.Drawing.Bitmap(screenshot)) {
                        var realMatch=(System.Drawing.Rectangle)findAd.Invoke(null,new object[]{realFrame});
                        Check(realMatch.Contains(1083,244),"recognizes the close button in the supplied LeiGod screenshot");
                    }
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
                var update=typeof(Tests).Assembly.GetType("GameBoost.StartupUpdate");
                Check(update!=null,"startup updater is available");
                var verify=update.GetMethod("Verify",BindingFlags.Static|BindingFlags.NonPublic);
                using(var rsa=new RSACryptoServiceProvider(2048) { PersistKeyInCsp=false }) {
                    var payload=Encoding.UTF8.GetBytes("release payload");
                    var signature=rsa.SignData(payload,CryptoConfig.MapNameToOID("SHA256"));
                    string publicKey=rsa.ToXmlString(false);
                    Check((bool)verify.Invoke(null,new object[]{payload,signature,publicKey}),"updater accepts the signed executable bytes");
                    payload[0]^=1;
                    Check(!(bool)verify.Invoke(null,new object[]{payload,signature,publicKey}),"updater rejects altered executable bytes");
                }
                var version=update.GetMethod("NewerVersion",BindingFlags.Static|BindingFlags.NonPublic);
                var current=new Version(0,2,1,0);
                var metadata=new Dictionary<string,object>{{"tag_name","v0.2.2"},{"body","## 更新说明\r\n- 修复暂停\r\n\r\n<!--\r\nGameBoostUpdate: "+new String('A',512)+"\r\n-->"},{"draft",false},{"prerelease",false}};
                var available=StartupUpdate.ParseRelease(metadata,current);
                Check(available!=null && available.Notes=="## 更新说明\r\n- 修复暂停" && available.Signature.Length==384,
                    "the update dialog receives release notes without the signature comment");
                using(var updateDialog=new UpdateDialog(available)) {
                    var notes=updateDialog.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<RichTextBox>().Single();
                    Check(notes.ReadOnly && !notes.DetectUrls && notes.Text.Contains("修复暂停") &&
                        ((Button)updateDialog.AcceptButton).Enabled && ((Button)updateDialog.CancelButton).DialogResult==DialogResult.Cancel,
                        "the update prompt displays notes and offers install or defer");
                }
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
                int elevationRequests=0;
                Check(StartupElevation.Check(true,()=>elevationRequests++)==ElevationResult.Continue && elevationRequests==0,"administrator starts directly without another elevation request");
                Check(StartupElevation.Check(false,()=>elevationRequests++)==ElevationResult.Relaunched && elevationRequests==1,"standard user requests elevation once and stops original startup");
                Check(StartupElevation.Check(false,()=>elevationRequests++,new[]{"--steam","profile-id","--",@"D:\Game\game.exe"})==ElevationResult.Continue && elevationRequests==1,"Steam wrapper keeps the Steam client's original privilege and environment without relaunching");
                Check(StartupElevation.Check(false,()=>{throw new System.ComponentModel.Win32Exception(1223);})==ElevationResult.Cancelled,"cancelled administrator consent exits without a second prompt");
                bool elevationFailure=false;
                try { StartupElevation.Check(false,()=>{throw new System.ComponentModel.Win32Exception(5);}); }catch(System.ComponentModel.Win32Exception e){elevationFailure=e.NativeErrorCode==5;}
                Check(elevationFailure,"other elevation failures are not reported as cancellation or success");
                var elevationArgs=new[]{"--steam","profile-id","--",@"D:\游戏 folder\game.exe","a\"b","",@"ends\"};
                var elevation=StartupElevation.Request(@"C:\Tool Folder\Launcher.exe",elevationArgs,@"D:\游戏 folder");
                Check(elevation.UseShellExecute && elevation.Verb=="runas" && elevation.FileName==@"C:\Tool Folder\Launcher.exe" && elevation.WorkingDirectory==@"D:\游戏 folder","elevation requests the same executable and preserves working directory");
                p=CommandLineToArgvW("launcher.exe "+elevation.Arguments,out n);
                try { Check(n==elevationArgs.Length+1 && elevationArgs.Select((x,i)=>x==Marshal.PtrToStringUni(Marshal.ReadIntPtr(p,(i+1)*IntPtr.Size))).All(x=>x),"elevation preserves Steam arguments including spaces quotes empty and trailing slash"); }
                finally { LocalFree(p); }
                var steam=LaunchCommands.SteamOption("C:\\Tool Folder\\Launcher.exe","abc");
                Check(steam.StartsWith("\"C:\\Tool Folder\\Launcher.exe\" --steam abc -- ") && steam.EndsWith("%command%"),"Steam wraps original executable directly, no cmd.exe lookup");
                Check(Catalog.SteamId("steam://rungameid/553850")=="553850" && Catalog.SteamId("steam://rungameid/553850 & evil")=="","catalog cannot inject a command");
                string folder=Path.Combine(Path.GetTempPath(),"gameboost-test-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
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
                File.WriteAllText(Path.Combine(steamapps,"appmanifest_99.acf"),"\"appid\" \"99\" \"name\" \"Outside\" \"installdir\" \"..\\..\\..\"");
                Check(GameLibrary.Scan(new[]{library},libraryCatalog,System.Threading.CancellationToken.None).Count==1,"manifest traversal outside common directory is ignored");
                var local=GameLibrary.Scan(new[]{install},libraryCatalog,System.Threading.CancellationToken.None);
                Check(local.Count==1 && local[0].Platform=="本地" && GameLibrary.Profile(local[0]).TargetType=="Exe","custom folder scan recognizes known game executables");
                var roots=GameLibrary.PathsFromVdf("\"libraryfolders\" { \"0\" { \"path\" \"D:\\\\Games\" } \"1\" { \"path\" \"G:\\\\SteamLibrary\" } }");
                Check(roots.SequenceEqual(new[]{@"D:\Games",@"G:\SteamLibrary"}),"Steam library paths decode VDF backslashes");
                settings.LibraryPaths.Add(library);store.Save(settings);
                Check(store.Load().LibraryPaths.Single()==library && store.Load().Profiles.Count==1,"library paths persist without replacing game profiles");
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
                var exitState=new GameExitState(TimeSpan.FromSeconds(5)); var when=DateTime.UtcNow;
                Check(!exitState.Observe(false,when),"no pause before game is ever seen");
                Check(!exitState.Observe(true,when),"running game never pauses timer");
                Check(!exitState.Observe(false,when.AddSeconds(1)) && !exitState.Observe(false,when.AddSeconds(5)),"exit grace period prevents premature pause");
                Check(!exitState.Observe(true,when.AddSeconds(6)),"game handoff or restart cancels exit countdown");
                exitState.Observe(false,when.AddSeconds(7));
                Check(exitState.Observe(false,when.AddSeconds(12)),"timer eligible only after real game exits");
                Check(GameExitSupervisor.MayPause(4120,4120,0) && !GameExitSupervisor.MayPause(4120,777,0) && !GameExitSupervisor.MayPause(4120,4120,1),"other game sessions prevent global timer pause");
                Check(GameExitSupervisor.Names(new LaunchProfile{ProcessName="helldivers2.exe;steam.exe|OTHER.exe"}).SequenceEqual(new[]{"helldivers2","OTHER"}),"game process detection excludes persistent Steam client");
                Check(GameExitSupervisor.Names(new LaunchProfile{TargetType="Exe",Executable=@"C:\Game\Launcher.exe",ProcessName=""}).Length==0,"unknown launcher process is not mistaken for the real game");
                Check(Json.New().Deserialize<LaunchProfile>("{\"GameId\":4120}").PauseTimeOnExit,"existing profiles enable requested auto-pause default");
                var manual=new LaunchProfile { GameId=4120,Name="我的配置",GameTitle="绝地潜兵2",TargetType="Exe",SteamAppId="999999",Executable=@"C:\example\game.exe" };
                using(var editor=new GameEditor(new List<GameRecord>{new GameRecord{Id=4120,Title="绝地潜兵2",SteamAppId="553850"}},manual)) {
                    var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                    ((TextBox)typeof(GameEditor).GetField("search",flags).GetValue(editor)).Text="绝地";
                    typeof(GameEditor).GetMethod("FilterGames",flags).Invoke(editor,null);
                    Check(((ComboBox)typeof(GameEditor).GetField("target",flags).GetValue(editor)).SelectedIndex==1 && ((TextBox)typeof(GameEditor).GetField("steamId",flags).GetValue(editor)).Text=="999999","filtering same game preserves custom launch configuration");
                }
                var setupFlags=BindingFlags.NonPublic|BindingFlags.Instance;
                var fresh=new SettingsStore(Path.Combine(folder,"fresh-settings.json")).Load();
                Check(!fresh.SetupCompleted && fresh.ClientPath=="" && fresh.LibraryPaths.Count==0 && fresh.Profiles.Count==0,"first launch starts with no configured paths or games and requires setup");
                using(var cleanSettings=new ClientSettingsDialog(fresh)) {
                    Check(cleanSettings.LibraryPaths.Count==0,"opening settings does not auto-discover Steam libraries");
                    ((System.Threading.Tasks.Task)typeof(ClientSettingsDialog).GetMethod("Scan",setupFlags).Invoke(cleanSettings,null)).GetAwaiter().GetResult();
                    Check(cleanSettings.LibraryPaths.Count==0,"scanning without selected folders does not add automatic library paths");
                }
                string setupClient=Path.Combine(folder,"leigod.exe");File.WriteAllText(setupClient,"test fixture, never execute");
                using(var wizard=new SetupWizard(fresh)) {
                    var wizardType=typeof(SetupWizard);
                    var clientInput=(TextBox)wizardType.GetField("client",setupFlags).GetValue(wizard);
                    var folderInput=(TextBox)wizardType.GetField("folder",setupFlags).GetValue(wizard);
                    var advance=wizardType.GetMethod("Advance",setupFlags);
                    Check(clientInput.Text=="" && wizard.LibraryPaths.Count==0,"setup wizard starts with empty accelerator and library choices");
                    advance.Invoke(wizard,null);
                    Check((int)wizardType.GetField("step",setupFlags).GetValue(wizard)==0 && wizard.DialogResult!=DialogResult.OK,"wizard blocks an invalid accelerator");
                    clientInput.Text=setupClient;advance.Invoke(wizard,null);
                    Check((int)wizardType.GetField("step",setupFlags).GetValue(wizard)==1,"valid accelerator advances to library selection");
                    advance.Invoke(wizard,null);
                    Check(wizard.DialogResult!=DialogResult.OK,"wizard requires at least one library directory");
                    folderInput.Text=library;advance.Invoke(wizard,null);
                    Check((int)wizardType.GetField("step",setupFlags).GetValue(wizard)==2 && wizard.DialogResult!=DialogResult.OK && wizard.LibraryPaths.Single()==library,"adding a typed directory advances to game scanning without finishing setup");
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
                    Check(versionLabel.Dock==DockStyle.Bottom && versionLabel.Controls.Count==0,
                        "the sidebar footer shows only the running build version");
                    using(var settingsDialog=new ClientSettingsDialog(fresh)) {
                        var settingsTabs=settingsDialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<RadioButton>();
                        Check(settingsTabs.Select(tab=>tab.Text).SequenceEqual(new[]{"游戏库","雷神连接","检查更新"}),
                            "check for updates is a peer of the connection settings");
                    }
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
                    var adCard=adOption.Parent.Parent;
                    var pageLayout=(TableLayoutPanel)adCard.Parent;
                    var launchCard=pageLayout.GetControlFromPosition(0,1);
                    Check(pageLayout.GetControlFromPosition(0,2)==adCard &&
                        launchCard.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<Label>().Any(label=>label.Text=="启动入口"),
                        "ad controls are in their own card below the launch card");
                    adOption.Checked=true;
                    Check(setupStore.Load().CloseLeiGodAds,"toggling ad closing persists the setting");
                    adOption.Checked=false;
                    Check(!setupStore.Load().CloseLeiGodAds,"ad closing can be switched off again");
                }
                using(var cancelled=new SetupWizard(new LauncherSettings())) { cancelled.DialogResult=DialogResult.Cancel; }
                Check(!new SettingsStore(Path.Combine(folder,"cancelled-settings.json")).Load().SetupCompleted,"cancelled setup remains incomplete for the next launch");
                Console.WriteLine("Passed "+count+" checks."); return 0;
            } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
