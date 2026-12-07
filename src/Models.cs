using System;
using System.IO;
using System.IO.Compression;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace GameBoost {
    public class GameRecord {
        public bool IsHot;
        public int CatalogOrder=Int32.MaxValue;
        public string Platforms="";
        internal bool ShowCatalogId;
        internal string PlatformEdition="";
        internal bool RemotePlatform;
        internal string[] RegionCodes=new string[0];
        internal int[] AlternateIds=new int[0];
        internal bool MatchesId(int id) { return Id==id||AlternateIds.Contains(id); }
        internal string Subtitle() {
            string platform=PlatformEdition.IndexOf(Platforms,StringComparison.OrdinalIgnoreCase)>=0?"":Platforms;
            return String.Join("  ·  ",new[]{platform,PlatformEdition,ShowCatalogId?"雷神 ID "+Id:"",English}
                .Where(part=>!String.IsNullOrWhiteSpace(part)).Distinct(StringComparer.OrdinalIgnoreCase));
        }
        internal bool MatchesSearch(string query) {
            string searchable=String.Join(" ",Title,English,Alias,Platforms,PlatformEdition);
            return Regex.Split(query,@"\s+").All(term=>searchable.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
        }
        public int Id; public string Title=""; public string Alias=""; public string English=""; public string SteamAppId=""; public string ProcessName="";
        public override string ToString() { return Title + (String.IsNullOrEmpty(English) ? "" : "  ·  "+English); }
    }
    public class LaunchProfile {
        public string Id=Guid.NewGuid().ToString("N"); public string Name=""; public int GameId;
        public string GameTitle=""; public string English=""; public string ProcessName="";
        public string TargetType="Steam"; public string SteamAppId=""; public string Executable=""; public string Arguments=""; public string WorkingDirectory="";
        public bool PauseTimeOnExit=true;
        public override string ToString() { return Name; }
    }
    public class LauncherSettings {
        public string ClientPath=""; public int TimeoutSeconds=90; public List<LaunchProfile> Profiles=new List<LaunchProfile>();
        public List<string> LibraryPaths=new List<string>();
        public bool SetupCompleted;
        public bool CloseLeiGodAds;
        public bool MinimizeLeiGodAfterPause=true;
    }
    public static class Json {
        public static JavaScriptSerializer New() { return new JavaScriptSerializer { MaxJsonLength=64*1024*1024, RecursionLimit=120 }; }
        public static Dictionary<string,object> Obj(object value) { return value as Dictionary<string,object>; }
        public static string Text(Dictionary<string,object> obj,string key) { object value; return obj!=null && obj.TryGetValue(key,out value) && value!=null ? Convert.ToString(value) : ""; }
        public static int Number(Dictionary<string,object> obj,string key,int fallback) { int n; return Int32.TryParse(Text(obj,key),out n) ? n : fallback; }
        public static object Get(Dictionary<string,object> obj,string key) { object value; return obj!=null && obj.TryGetValue(key,out value)?value:null; }
        public static IEnumerable<object> Array(object value) { var a=value as IEnumerable; return a==null || value is string ? Enumerable.Empty<object>() : a.Cast<object>(); }
    }
    public sealed class SettingsStore {
        public readonly string PathName;
        public SettingsStore(string path) { PathName=path; }
        public static SettingsStore Default() {
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            try { string probe=Path.Combine(folder,".gameboost-write-"+Guid.NewGuid().ToString("N")); File.WriteAllText(probe,""); File.Delete(probe); }
            catch { folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameBoostLauncher"); }
            return new SettingsStore(Path.Combine(folder,"GameBoostLauncher.settings.json"));
        }
        public LauncherSettings Load() {
            if (!File.Exists(PathName)) return new LauncherSettings();
            var result=Json.New().Deserialize<LauncherSettings>(File.ReadAllText(PathName,Encoding.UTF8));
            if (result==null) throw new InvalidDataException("配置文件内容无效："+PathName);
            if (result.Profiles==null) result.Profiles=new List<LaunchProfile>();
            if (result.LibraryPaths==null) result.LibraryPaths=new List<string>();
            result.TimeoutSeconds=Math.Max(15,Math.Min(180,result.TimeoutSeconds));
            return result;
        }
        public void Save(LauncherSettings settings) {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            string temp=PathName+".tmp-"+Guid.NewGuid().ToString("N");
            File.WriteAllText(temp,Json.New().Serialize(settings),new UTF8Encoding(false));
            if (File.Exists(PathName)) File.Replace(temp,PathName,null); else File.Move(temp,PathName);
        }
    }
    public static class WinArguments {
        public static string Quote(string argument) {
            if (argument==null) argument="";
            var s=new StringBuilder("\""); int slashes=0;
            foreach(char c in argument) {
                if(c=='\\') { slashes++; continue; }
                if(c=='\"') { s.Append('\\',slashes*2+1); s.Append(c); slashes=0; continue; }
                s.Append('\\',slashes); slashes=0; s.Append(c);
            }
            s.Append('\\',slashes*2); s.Append('"'); return s.ToString();
        }
        public static string Join(IEnumerable<string> arguments) { return String.Join(" ",arguments.Select(Quote)); }
    }
    public static class LaunchCommands {
        public static string SteamOption(string exe,string id) { return WinArguments.Quote(exe)+" --steam "+id+" -- %command%"; }
        public static string Accelerate(string exe,string id) { return WinArguments.Quote(exe)+" --accelerate "+id; }
        public static string Launch(string exe,string id) { return WinArguments.Quote(exe)+" --launch "+id; }
    }
    public static class GameShortcuts {
        public static string FileName(LaunchProfile profile) {
            string name=profile.Name.Trim();foreach(char c in Path.GetInvalidFileNameChars())name=name.Replace(c,'_');
            return name+" 自动加速版.lnk";
        }
        static string ExistingIcon(string location) {
            if(String.IsNullOrWhiteSpace(location))return "";
            location=Environment.ExpandEnvironmentVariables(location.Trim());
            var index=Regex.Match(location,@",\s*(-?\d+)$");
            string path=(index.Success?location.Substring(0,index.Index):location).Trim().Trim('"');
            return File.Exists(path)?path+","+(index.Success?index.Groups[1].Value:"0"):"";
        }
        public static string IconLocation(LaunchProfile profile,string fallback) {
            if(profile.TargetType=="Steam"&&Regex.IsMatch(profile.SteamAppId??"",@"^\d+$")) {
                foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
                foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
                    try {
                        using(var root=RegistryKey.OpenBaseKey(hive,view))
                        using(var key=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Steam App "+profile.SteamAppId)) {
                            if(key==null)continue;
                            string icon=ExistingIcon(Convert.ToString(key.GetValue("DisplayIcon")));if(icon!="")return icon;
                        }
                    }catch{}
            }
            string executable=ExistingIcon(profile.Executable);return executable!=""?executable:fallback+",0";
        }
        public static void Create(LaunchProfile profile,string launcher,string destination) {
            object shell=null,link=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));link=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{destination});
                foreach(var pair in new Dictionary<string,object>{{"TargetPath",launcher},{"Arguments","--launch "+profile.Id},{"WorkingDirectory",Path.GetDirectoryName(launcher)},{"Description","先连接雷神，再启动 "+profile.Name},{"IconLocation",IconLocation(profile,launcher)}})
                    link.GetType().InvokeMember(pair.Key,System.Reflection.BindingFlags.SetProperty,null,link,new[]{pair.Value});
                link.GetType().InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,link,null);
            }finally{
                if(link!=null)System.Runtime.InteropServices.Marshal.ReleaseComObject(link);
                if(shell!=null)System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
    }
    public static class Catalog {
        internal static string ClientRegion() {
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"leigod","startup-metrics");
            try {
                if(!Directory.Exists(folder))return "";
                var file=new DirectoryInfo(folder).GetFiles("*.json").OrderByDescending(f=>f.LastWriteTimeUtc).FirstOrDefault();
                if(file==null||file.Length>2*1024*1024)return "";
                var data=Json.Obj(Json.New().DeserializeObject(File.ReadAllText(file.FullName)));
                foreach(var item in Json.Array(Json.Get(data,"events"))) {
                    var evt=Json.Obj(item);
                    if(Json.Text(evt,"name")!="renderer.game_list_init.start")continue;
                    return Json.Text(Json.Obj(Json.Get(evt,"detail")),"regionCode");
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
            return "";
        }
        internal static List<GameRecord> RegionalGames(IEnumerable<GameRecord> games,string region) {
            var result=new List<GameRecord>();
            foreach(var group in games.GroupBy(g=>new {g.Title,g.English,g.SteamAppId,
                Platform=g.SteamAppId!=""&&g.Platforms.Split('/').Any(p=>p.Trim()=="Steam")?"Steam":g.Platforms})) {
                var local=group.Where(g=>g.RegionCodes.Contains(region)).ToList();
                if(region!=""&&local.Count==1&&group.All(g=>g.RegionCodes.Length>0)) {
                    var preferred=local[0];
                    preferred.AlternateIds=group.Where(g=>g.Id!=preferred.Id).Select(g=>g.Id).ToArray();
                    result.Add(preferred);
                } else result.AddRange(group);
            }
            return result;
        }
        internal static int ResolveGameId(string clientPath,int savedId) {
            try {
                var game=Load(clientPath).FirstOrDefault(g=>g.MatchesId(savedId));
                if(game!=null)return game.Id;
            } catch(IOException) {} catch(InvalidDataException) {} catch(UnauthorizedAccessException) {}
            return savedId;
        }
        public static string SteamId(string url) {
            var m=Regex.Match(url??"",@"^steam://(?:rungameid|run)/(\d+)/?$",RegexOptions.IgnoreCase);
            return m.Success?m.Groups[1].Value:"";
        }
        static string ReadGzip(Stream stream) {
            using(var unzip=new GZipStream(stream,CompressionMode.Decompress))
            using(var output=new MemoryStream()) {
                var buffer=new byte[16384]; int n;
                while((n=unzip.Read(buffer,0,buffer.Length))>0) { if(output.Length+n>64*1024*1024) throw new InvalidDataException("游戏目录过大"); output.Write(buffer,0,n); }
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }
        public static List<GameRecord> Load(string clientPath) {
            var games=new Dictionary<int,GameRecord>();
            if(!File.Exists(clientPath))throw new FileNotFoundException("请先在设置中选择雷神程序 leigod.exe。");
            if(!String.IsNullOrWhiteSpace(clientPath)) {
                string folder=Path.Combine(Path.GetDirectoryName(clientPath),"resources","static");
                if(Directory.Exists(folder)) foreach(string file in Directory.EnumerateFiles(folder).Where(f=>!f.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase)).OrderBy(File.GetLastWriteTimeUtc)) {
                    try {
                        var info=new FileInfo(file); if(info.Length<2 || info.Length>12*1024*1024) continue;
                        Dictionary<string,object> data;
                        using(var input=File.OpenRead(file)) { if(input.ReadByte()!=31 || input.ReadByte()!=139) continue; input.Position=0; data=Json.New().DeserializeObject(ReadGzip(input)) as Dictionary<string,object>; }
                        var platformNames=new Dictionary<string,string>();
                        foreach(var item in Json.Array(Json.Get(data,"platform_list"))) {
                            var platform=Json.Obj(item);
                            platformNames[Json.Text(platform,"id")]=Json.Text(platform,"title");
                        }
                        foreach(var item in Json.Array(Json.Get(data,"game_list"))) {
                            var raw=Json.Obj(item); int id=Json.Number(raw,"id",0);
                            string gameType=Json.Text(raw,"game_type");
                            bool remote=gameType=="5"&&Json.Text(raw,"is_show_v11")=="1";
                            if(id<=0 || (gameType!="0" && gameType!="1"&&!remote)) continue;
                            var g=new GameRecord { Id=id,Title=Json.Text(raw,"title"),Alias=Json.Text(raw,"alias"),English=Json.Text(raw,"game_title_en"),ProcessName=Json.Text(raw,"game_process") };
                            var launch=Json.Obj(Json.Get(raw,"client_launch_config_v11"));
                            var regions=Json.Array(Json.Get(raw,"area")).Select(area=>Json.Text(Json.Obj(area),"include_region_codes")
                                .Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)).ToList();
                            if(regions.All(codes=>codes.Length>0))g.RegionCodes=regions.SelectMany(codes=>codes).Distinct().ToArray();
                            g.IsHot=Json.Number(raw,"hot",0)==1;
                            g.CatalogOrder=Json.Number(raw,"sort_index",Json.Number(raw,"sort_num",Int32.MaxValue));
                            var platformIds=Json.Text(raw,"platform_id_v11").Split(',').Select(value=>value.Trim());
                            g.Platforms=String.Join(" / ",platformIds.Where(platformNames.ContainsKey).Select(key=>platformNames[key]).Distinct(StringComparer.OrdinalIgnoreCase));
                            if(g.Platforms=="")g.Platforms=Json.Text(raw,"game_label");
                            string edition=Json.Text(raw,"game_info").Trim();
                            if(!String.Equals(edition,g.Title,StringComparison.OrdinalIgnoreCase)&&
                                !String.Equals(edition,g.English,StringComparison.OrdinalIgnoreCase))g.PlatformEdition=edition;
                            g.RemotePlatform=remote;
                            g.SteamAppId=SteamId(Json.Text(launch,"Steam"));
                            if(launch!=null&&g.SteamAppId=="") foreach(object path in launch.Values) { string steam=SteamId(Convert.ToString(path)); if(steam!="") { g.SteamAppId=steam; break; } }
                            if(!String.IsNullOrEmpty(g.Title)) games[id]=g;
                        }
                    } catch { /* Ignore incomplete or unrelated cache files. */ }
                }
            }
            if(games.Count==0)throw new InvalidDataException("未读到雷神游戏目录，请先打开雷神并加载游戏列表后重试。");
            var visible=RegionalGames(games.Values,ClientRegion());
            foreach(var group in visible.GroupBy(g=>new {g.Title,Label=g.PlatformEdition==""?g.Platforms:g.PlatformEdition}).Where(group=>group.Count()>1))
                foreach(var game in group)game.ShowCatalogId=true;
            return visible.OrderBy(g=>g.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
    public static class ClientDetection {
        static string ExecutableFromCommand(string command) {
            if(String.IsNullOrWhiteSpace(command)) return "";
            var m=Regex.Match(command,@"^\s*""([^""]+\.exe)""",RegexOptions.IgnoreCase);
            if(m.Success) return m.Groups[1].Value;
            m=Regex.Match(command,@"^\s*(.*?\.exe)(?:\s|,|$)",RegexOptions.IgnoreCase); return m.Success?m.Groups[1].Value:"";
        }
        public static string FindLeigod() {
            var candidates=new List<string>();
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
                try { using(var key=hive.OpenSubKey(@"Software\Classes\leigod\shell\open\command")) { if(key!=null) candidates.Add(ExecutableFromCommand(Convert.ToString(key.GetValue("")))); } } catch {}
                foreach(string root in new[]{@"Software\Microsoft\Windows\CurrentVersion\Uninstall",@"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"}) {
                    try { using(var parent=hive.OpenSubKey(root)) { if(parent==null) continue; foreach(string sub in parent.GetSubKeyNames()) using(var key=parent.OpenSubKey(sub)) {
                        if(key==null) continue; string name=Convert.ToString(key.GetValue("DisplayName"));
                        if(name.IndexOf("雷神",StringComparison.OrdinalIgnoreCase)<0 && name.IndexOf("LeiGod",StringComparison.OrdinalIgnoreCase)<0) continue;
                        string location=Convert.ToString(key.GetValue("InstallLocation")); if(location!="") candidates.Add(Path.Combine(location,"leigod.exe"));
                        candidates.Add(ExecutableFromCommand(Convert.ToString(key.GetValue("DisplayIcon"))));
                    } } } catch {}
                }
            }
            foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"D:\Programs",@"D:\"}) {
                candidates.Add(Path.Combine(root,"LeiGod_Acc","leigod.exe"));
            }
            return candidates.FirstOrDefault(p=>!String.IsNullOrWhiteSpace(p) && String.Equals(Path.GetFileName(p),"leigod.exe",StringComparison.OrdinalIgnoreCase) && File.Exists(p))??"";
        }
        public static string Version(string path) {
            try { return File.ReadAllText(Path.Combine(Path.GetDirectoryName(path),"version_f.txt")).Trim(); } catch { return ""; }
        }
    }
}
