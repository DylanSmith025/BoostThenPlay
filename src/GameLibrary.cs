using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace GameBoost {
    public sealed class InstalledGame {
        public int GameId; public string Name="",SteamAppId="",Executable="",ProcessName="",Platform="",Folder="";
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
        public static List<string> Discover() {
            var roots=new List<string>();
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})foreach(string name in new[]{@"Software\Valve\Steam",@"Software\WOW6432Node\Valve\Steam"})
                try { using(var key=hive.OpenSubKey(name)) {if(key==null)continue;foreach(string value in new[]{"SteamPath","InstallPath"}){var path=Convert.ToString(key.GetValue(value));if(!String.IsNullOrWhiteSpace(path))roots.Add(Normalize(path));}} }catch{}
            string standard=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");if(Directory.Exists(standard))roots.Add(standard);
            foreach(string root in roots.ToArray())try {string file=Path.Combine(root,"steamapps","libraryfolders.vdf");if(File.Exists(file))roots.AddRange(PathsFromVdf(File.ReadAllText(file)).Select(Normalize));}catch{}
            var libraries=roots.Where(root=>Directory.Exists(Path.Combine(root,"steamapps"))).Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var games=Scan(libraries,new List<GameRecord>(),CancellationToken.None);
            return libraries.Where(root=>games.Any(game=>game.Folder.StartsWith(root.TrimEnd('\\','/')+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))).ToList();
        }
        static IEnumerable<string> Executables(string root,CancellationToken token) {
            var pending=new Queue<Tuple<string,int>>();pending.Enqueue(Tuple.Create(root,0));int visited=0;
            while(pending.Count>0 && visited++<10000) {
                token.ThrowIfCancellationRequested();var item=pending.Dequeue();string[] files,dirs;
                try { files=Directory.GetFiles(item.Item1,"*.exe");dirs=item.Item2<4?Directory.GetDirectories(item.Item1):new string[0]; }catch{continue;}
                foreach(string file in files)yield return file;
                foreach(string dir in dirs)try {if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0)pending.Enqueue(Tuple.Create(dir,item.Item2+1));}catch{}
            }
        }
        static string[] Processes(GameRecord game) { return Regex.Split(game.ProcessName??"",@"[;,|\r\n]+").Select(x=>Path.GetFileName(x.Trim().Trim('"'))).Where(x=>x!="").ToArray(); }
        public static List<InstalledGame> Scan(IEnumerable<string> paths,List<GameRecord> catalog,CancellationToken token) {
            var found=new Dictionary<string,InstalledGame>(StringComparer.OrdinalIgnoreCase);
            var byProcess=new Dictionary<string,GameRecord>(StringComparer.OrdinalIgnoreCase);
            foreach(var game in catalog)foreach(var process in Processes(game))if(!byProcess.ContainsKey(process))byProcess[process]=game;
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
                            string common=Normalize(Path.Combine(steamapps,"common")),install=Normalize(Path.Combine(common,dir));
                            if(!install.StartsWith(common+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(install))continue;
                            var game=catalog.Where(g=>g.SteamAppId==id).OrderByDescending(g=>!String.IsNullOrWhiteSpace(g.ProcessName)).FirstOrDefault();
                            var record=new InstalledGame{GameId=game==null?0:game.Id,Name=game==null?Value(text,"name"):game.Title,SteamAppId=id,Platform="Steam",Folder=install,ProcessName=game==null?"":game.ProcessName};
                            if(game!=null && Processes(game).Length>0)record.Executable=Executables(install,token).FirstOrDefault(f=>Processes(game).Contains(Path.GetFileName(f),StringComparer.OrdinalIgnoreCase))??"";
                            found["steam:"+id]=record;
                        }catch(OperationCanceledException){throw;}catch{}
                    }
                } else foreach(string file in Executables(root,token)) {
                    GameRecord game;if(!byProcess.TryGetValue(Path.GetFileName(file),out game))continue;
                    found["exe:"+file]=new InstalledGame{GameId=game.Id,Name=game.Title,Platform="本地",Executable=file,ProcessName=Path.GetFileName(file),Folder=Path.GetDirectoryName(file)};
                }
            }
            return found.Values.OrderBy(g=>g.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static bool AlreadyAdded(InstalledGame game,IEnumerable<LaunchProfile> profiles) {
            return profiles.Any(profile=>profile.GameId==game.GameId ||
                (!String.IsNullOrEmpty(game.SteamAppId)&&profile.SteamAppId==game.SteamAppId));
        }
        public static LaunchProfile Profile(InstalledGame game) {
            if(game.GameId<=0)throw new InvalidOperationException("此游戏尚未匹配雷神目录。");
            return new LaunchProfile{Name=game.Name,GameTitle=game.Name,GameId=game.GameId,SteamAppId=game.SteamAppId,TargetType=game.Platform=="Steam"?"Steam":"Exe",Executable=game.Executable,WorkingDirectory=game.Folder,ProcessName=game.ProcessName,PauseTimeOnExit=!String.IsNullOrWhiteSpace(game.ProcessName)};
        }
    }
}
