using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Diagnostics;
using Microsoft.Win32;

namespace GameBoost {
    public sealed class InstalledGame {
        public int GameId; public string Name="",SteamAppId="",Executable="",ProcessName="",Platform="",Folder="";
        internal int[] AlternateIds=new int[0];
        public string ScannedProcessText { get { return String.IsNullOrWhiteSpace(ProcessName)?"未识别":ProcessName; } }
        public bool NeedsProcess { get { return GameId>0&&String.IsNullOrWhiteSpace(ProcessName); } }
        public bool ReadyToImport { get { return GameId>0&&!NeedsProcess; } }
    }
    public static class GameLibrary {
        static readonly Regex Pairs=new Regex(@"""(?<key>(?:\\.|[^""\\])*)""\s*""(?<value>(?:\\.|[^""\\])*)""");
        static string Decode(string value) { return value.Replace(@"\\",@"\").Replace("\\\"","\""); }
        public static string[] PathsFromVdf(string text) {
            return Pairs.Matches(text).Cast<Match>().Where(m=>m.Groups["key"].Value=="path").Select(m=>Decode(m.Groups["value"].Value)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        static string Value(string text,string key) {
            var m=Pairs.Matches(text).Cast<Match>().FirstOrDefault(x=>x.Groups["key"].Value==key);return m==null?"":Decode(m.Groups["value"].Value);
        }
        public static string Normalize(string path) {
            var full=Path.GetFullPath(path.Trim().Trim('"'));
            if(full.Length>=2 && full[1]==':')full=Char.ToUpperInvariant(full[0])+full.Substring(1);
            return full.Length>Path.GetPathRoot(full).Length?full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar):full;
        }
        static List<string> SteamLibraries() {
            var roots=new List<string>();
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})foreach(string name in new[]{@"Software\Valve\Steam",@"Software\WOW6432Node\Valve\Steam"})
                try { using(var key=hive.OpenSubKey(name)) {if(key==null)continue;foreach(string value in new[]{"SteamPath","InstallPath"}){var path=Convert.ToString(key.GetValue(value));if(!String.IsNullOrWhiteSpace(path))roots.Add(Normalize(path));}} }catch{}
            string standard=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");if(Directory.Exists(standard))roots.Add(standard);
            foreach(string root in roots.ToArray())try {string file=Path.Combine(root,"steamapps","libraryfolders.vdf");if(File.Exists(file))roots.AddRange(PathsFromVdf(File.ReadAllText(file)).Select(Normalize));}catch{}
            return roots.Where(root=>Directory.Exists(Path.Combine(root,"steamapps"))).Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static List<string> Discover() {
            var libraries=SteamLibraries();
            var games=Scan(libraries,new List<GameRecord>(),CancellationToken.None);
            return libraries.Where(root=>games.Any(game=>game.Folder.StartsWith(root.TrimEnd('\\','/')+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))).ToList();
        }
        static IEnumerable<string> Executables(string root,CancellationToken token,int maxDepth=4) {
            var pending=new Queue<Tuple<string,int>>();pending.Enqueue(Tuple.Create(root,0));int visited=0;
            while(pending.Count>0 && visited++<10000) {
                token.ThrowIfCancellationRequested();var item=pending.Dequeue();string[] files,dirs;
                try { files=Directory.GetFiles(item.Item1,"*.exe");dirs=item.Item2<maxDepth?Directory.GetDirectories(item.Item1):new string[0]; }catch{continue;}
                foreach(string file in files)if(Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase))yield return file;
                foreach(string dir in dirs)try {if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0)pending.Enqueue(Tuple.Create(dir,item.Item2+1));}catch{}
            }
        }
        static string[] Processes(GameRecord game) { return Regex.Split(game.ProcessName??"",@"[;,|\r\n]+").Select(x=>Path.GetFileName(x.Trim().Trim('"'))).Where(x=>x!="").ToArray(); }
        static string SteamInstall(string steamapps,string dir) {
            if(String.IsNullOrWhiteSpace(dir))return null;
            string common=Normalize(Path.Combine(steamapps,"common")),install=Normalize(Path.Combine(common,dir));
            return install.StartsWith(common+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&Directory.Exists(install)?install:null;
        }
        internal static string ShippingExecutable(string folder) {
            // A packaged Unreal game stores its client under <project>/Binaries/Win64.
            string match=null;
            foreach(string project in Directory.GetDirectories(folder)) {
                if(String.Equals(Path.GetFileName(project),"Engine",StringComparison.OrdinalIgnoreCase))continue;
                string bin=Path.Combine(project,"Binaries","Win64");
                if(!Directory.Exists(bin))continue;
                foreach(string file in Directory.GetFiles(bin,"*-Win64-Shipping.exe")) {
                    if(Regex.IsMatch(Path.GetFileName(file),@"(?:Server|Editor|CrashReportClient)-Win64-Shipping\.exe$",RegexOptions.IgnoreCase))continue;
                    if(match!=null)return null;
                    match=file;
                }
            }
            return match;
        }
        static string MatchTitle(string title) { return Regex.Replace(title??"",@"[^\p{L}\p{Nd}]","").ToUpperInvariant(); }
        internal static string ProcessRole(string path) {
            string name=Path.GetFileNameWithoutExtension(path);
            if(Regex.IsMatch(name,"crashhandler|crashreport|bugreport",RegexOptions.IgnoreCase))return "崩溃报告工具";
            if(Regex.IsMatch(name,"anticheat|start_protected_game",RegexOptions.IgnoreCase))return "反作弊程序";
            if(Regex.IsMatch(name,"launcher|installer|setup|unins|updater",RegexOptions.IgnoreCase))return "启动或维护工具";
            return "";
        }
        internal static List<string> ProcessFiles(string folder,CancellationToken token) {
            return Executables(folder,token,Int32.MaxValue).OrderBy(path=>ProcessRole(path)!="")
                .ThenBy(path=>path,StringComparer.OrdinalIgnoreCase).ToList();
        }
        internal static string InstallFolder(string appId,string executable,IEnumerable<string> libraries,GameRecord selected=null) {
            string folder=null;
            if(File.Exists(executable))folder=Path.GetDirectoryName(Path.GetFullPath(executable));
            else {
                bool byId=Regex.IsMatch(appId??"",@"^[0-9]+$");
                if(!byId&&(!String.IsNullOrWhiteSpace(appId)||selected==null))return "";
                var titles=selected==null?new string[0]:new[]{MatchTitle(selected.Title),MatchTitle(selected.English)};
                var matches=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(string root in libraries.Concat(SteamLibraries()).Distinct(StringComparer.OrdinalIgnoreCase)) {
                    string apps=String.Equals(Path.GetFileName(root),"steamapps",StringComparison.OrdinalIgnoreCase)?root:Path.Combine(root,"steamapps");
                    if(!Directory.Exists(apps))continue;
                    foreach(string manifest in Directory.GetFiles(apps,byId?"appmanifest_"+appId+".acf":"appmanifest_*.acf")) {
                        string text=File.ReadAllText(manifest);
                        string title=MatchTitle(Value(text,"name"));
                        if(byId?Value(text,"appid")!=appId:title==""||!titles.Contains(title))continue;
                        string install=SteamInstall(apps,Value(text,"installdir"));
                        if(install!=null)matches.Add(install);
                    }
                }
                if(matches.Count==1)folder=matches.Single();
            }
            return folder;
        }
        internal static string DetectProcess(string appId,string executable,IEnumerable<string> libraries,GameRecord selected=null) {
            string folder=InstallFolder(appId,executable,libraries,selected);
            if(String.IsNullOrEmpty(folder))return "";
            string prefix=folder.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var process in Process.GetProcesses())using(process) {
                try {
                    if(process.MainWindowHandle==IntPtr.Zero)continue;
                    string path=process.MainModule.FileName;
                    if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                    string name=Path.GetFileName(path);
                    if(ProcessRole(name)=="")names.Add(name);
                } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
            }
            return names.Count==1?names.Single():"";
        }
        public static List<InstalledGame> Scan(IEnumerable<string> paths,List<GameRecord> catalog,CancellationToken token) {
            var found=new Dictionary<string,InstalledGame>(StringComparer.OrdinalIgnoreCase);
            var byProcess=new Dictionary<string,GameRecord>(StringComparer.OrdinalIgnoreCase);
            foreach(var game in catalog.Where(g=>!g.RemotePlatform))foreach(var process in Processes(game))if(!byProcess.ContainsKey(process))byProcess[process]=game;
            foreach(string root in paths.Where(x=>!String.IsNullOrWhiteSpace(x)).Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase)) {
                token.ThrowIfCancellationRequested();if(!Directory.Exists(root))continue;
                string steamapps=Path.GetFileName(root).Equals("steamapps",StringComparison.OrdinalIgnoreCase)?root:Path.Combine(root,"steamapps");
                if(Directory.Exists(steamapps)) {
                    string[] manifests;try{manifests=Directory.GetFiles(steamapps,"appmanifest_*.acf");}catch{continue;}
                    foreach(string manifest in manifests) {
                        token.ThrowIfCancellationRequested();
                        try {
                            string text=File.ReadAllText(manifest),id=Value(text,"appid"),dir=Value(text,"installdir");if(!Regex.IsMatch(id,@"^\d+$")||dir=="")continue;
                            if(id=="228980"||id=="993090")continue;
                            string install=SteamInstall(steamapps,dir);
                            if(install==null)continue;
                            var game=catalog.Where(g=>!g.RemotePlatform&&g.SteamAppId==id).OrderByDescending(g=>!String.IsNullOrWhiteSpace(g.ProcessName)).FirstOrDefault();
                            var record=new InstalledGame{GameId=game==null?0:game.Id,Name=game==null?Value(text,"name"):game.Title,SteamAppId=id,Platform="Steam",Folder=install,ProcessName=game==null?"":game.ProcessName};
                            if(game!=null)record.AlternateIds=game.AlternateIds;
                            if(game!=null && Processes(game).Length>0)record.Executable=Executables(install,token).FirstOrDefault(f=>Processes(game).Contains(Path.GetFileName(f),StringComparer.OrdinalIgnoreCase))??"";
                            else if(game!=null) {
                                try {record.Executable=ShippingExecutable(install)??"";}
                                catch(IOException) {} catch(UnauthorizedAccessException) {}
                                record.ProcessName=Path.GetFileName(record.Executable);
                            }
                            found["steam:"+id]=record;
                        }catch(OperationCanceledException){throw;}catch{}
                    }
                } else foreach(string file in Executables(root,token)) {
                    GameRecord game;if(!byProcess.TryGetValue(Path.GetFileName(file),out game))continue;
                    found["exe:"+file]=new InstalledGame{GameId=game.Id,AlternateIds=game.AlternateIds,Name=game.Title,Platform="本地",Executable=file,ProcessName=Path.GetFileName(file),Folder=Path.GetDirectoryName(file)};
                }
            }
            return found.Values.OrderBy(g=>g.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static LaunchProfile SavedProfile(InstalledGame game,IEnumerable<LaunchProfile> profiles) {
            return profiles.FirstOrDefault(profile=>game.GameId>0&&profile.GameId==game.GameId)
                ??profiles.FirstOrDefault(profile=>game.AlternateIds.Contains(profile.GameId))
                ??profiles.FirstOrDefault(profile=>!String.IsNullOrEmpty(game.SteamAppId)&&profile.SteamAppId==game.SteamAppId);
        }
        internal static bool AlreadyAdded(InstalledGame game,IEnumerable<LaunchProfile> profiles) {
            return SavedProfile(game,profiles)!=null;
        }
        public static LaunchProfile Profile(InstalledGame game) {
            if(game.GameId<=0)throw new InvalidOperationException("此游戏尚未匹配雷神目录。");
            if(game.NeedsProcess)throw new InvalidOperationException("请先手动添加游戏进程。");
            return new LaunchProfile{Name=game.Name,GameTitle=game.Name,GameId=game.GameId,SteamAppId=game.SteamAppId,TargetType=game.Platform=="Steam"?"Steam":"Exe",Executable=game.Executable,WorkingDirectory=game.Folder,ProcessName=game.ProcessName,PauseTimeOnExit=!String.IsNullOrWhiteSpace(game.ProcessName)};
        }
    }
}
