using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GameBoost {
    internal static class StartupUpdate {
        const string Repository="DylanSmith025/BoostThenPlay";
        const string LegacyAssetName="GameBoostLauncher.exe", ExecutableName="BoostThenPlay.exe";
        const int MaxUpdateBytes=16*1024*1024;
        const string StageMarker=".updating-";
        const string SignatureLabel="GameBoostUpdate";
        internal const string ApplyArgument="--apply-update";
        internal const string RestartArgument="--update-restarted";
        internal const string PublicKey="<RSAKeyValue><Modulus>t/qAlD27Y/68I07mLD0G6Cx8tuv6cqvAT/aOJL3+k8PZWwx3ck3PKNTKhI8QdXqEuo9UIDnrxjX+NT/SLttBExpmA3BFRlpKAPsjv87qr15vPMfrfyi0AW21TqYcMzx2TFRiLHqoDZaqKHaO1h9DfTvF9Nx1uSFb4vM2wSrKWAvsyMYV7w9ERBHcbpMrYpg6tv6q4bSxCHj+R0op9m+iaHcHKLtYSwyGkvlZl5b9fhIYZlwZxjniVaSf6G+5d8HmOz/GFjcDDV35wmyOEnJb1/RlAyzluO5cmcAxEURgEC7WV4xVMhMjlBRteJhb0mzXMBvmaFZ+lDXBIIX2thxS1U9WpWYH0POo8r5MWcz3DAF6B0pJQozdWKJG2YTS4M8Hna5ojGZET/emWVZS4+L/dS/wT1DaHdytKSOrYl1NYbuYgk54/jKuFEdPjfk0bB1YxfSw6DFUmFvDZuIAMicGRZe5tmo0lTtsexJhvWpg1ynjYCSICJ9OUvUb9o9dVhqV</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        static readonly Version CurrentVersion=typeof(StartupUpdate).Assembly.GetName().Version;
        internal static string VersionLabel { get { return "v"+CurrentVersion.ToString(CurrentVersion.Revision>0?4:3); } }

        internal sealed class Release {
            internal readonly string Tag,Notes,AssetName;
            internal readonly Version Version;
            internal readonly byte[] Signature;
            internal Release(string tag,Version version,string notes,byte[] signature,string assetName) {
                Tag=tag; Version=version; Notes=notes; Signature=signature; AssetName=assetName;
            }
        }

        internal static Version NewerVersion(string tag,Version current) {
            Version version;
            if(!Regex.IsMatch(tag,@"^v[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?$") ||
               !Version.TryParse(tag.Substring(1),out version))return null;
            if(version.Revision<0)version=new Version(version.Major,version.Minor,version.Build,0);
            return version>current?version:null;
        }

        internal static bool Verify(byte[] payload,byte[] signature,string publicKey) {
            using(var rsa=new RSACryptoServiceProvider { PersistKeyInCsp=false }) {
                rsa.FromXmlString(publicKey);
                return rsa.VerifyData(payload,CryptoConfig.MapNameToOID("SHA256"),signature);
            }
        }

        static byte[] Download(HttpClient client,Uri uri,CancellationToken cancellation) {
            for(int redirects=0;redirects<4;redirects++) {
                if(uri.Scheme!=Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo!="" ||
                    !(new[]{"api.github.com","github.com","release-assets.githubusercontent.com",
                        "objects.githubusercontent.com","github-releases.githubusercontent.com"}).Contains(uri.Host))
                    throw new InvalidDataException("更新下载地址不受信任。");
                using(var response=client.GetAsync(uri,cancellation).GetAwaiter().GetResult()) {
                    int status=(int)response.StatusCode;
                    if(status>=300&&status<400&&response.Headers.Location!=null) {
                        uri=new Uri(uri,response.Headers.Location);
                        continue;
                    }
                    response.EnsureSuccessStatusCode();
                    return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                }
            }
            throw new InvalidDataException("更新下载重定向次数过多。");
        }

        internal static Release ParseRelease(Dictionary<string,object> release,Version current) {
            if(release==null || !release.ContainsKey("tag_name"))throw new InvalidDataException("GitHub 发布信息不完整。");
            string tag=Json.Text(release,"tag_name");
            Version version=NewerVersion(tag,current);
            if(version==null || Equals(Json.Get(release,"prerelease"),true) || Equals(Json.Get(release,"draft"),true))return null;

            string body=Json.Text(release,"body");
            var signature=Regex.Match(body,@"(?m)^"+SignatureLabel+@": ([A-Za-z0-9+/=]{512})\r?$");
            string notes=Regex.Replace(body,@"<!--.*?-->",String.Empty,RegexOptions.Singleline);
            notes=Regex.Replace(notes,@"(?m)^"+SignatureLabel+@":[^\r\n]*\r?\n?",String.Empty).Trim();
            string zipName="BoostThenPlay-"+tag+".zip";
            string assetName=Json.Array(Json.Get(release,"assets")).Any(asset=>Json.Text(Json.Obj(asset),"name")==zipName)?zipName:LegacyAssetName;
            return new Release(tag,version,notes,signature.Success?Convert.FromBase64String(signature.Groups[1].Value):null,assetName);
        }

        internal static byte[] ReadExecutable(byte[] package,string assetName) {
            if(assetName==LegacyAssetName)return package;
            using(var input=new MemoryStream(package,false))
            using(var archive=new ZipArchive(input,ZipArchiveMode.Read)) {
                if(archive.Entries.Count!=1 || archive.Entries[0].FullName!=ExecutableName)
                    throw new InvalidDataException("更新 ZIP 中应只有 BoostThenPlay.exe。");
                var entry=archive.Entries[0];
                if(entry.Length<=0 || entry.Length>MaxUpdateBytes)
                    throw new InvalidDataException("更新 ZIP 中的程序大小无效。");
                using(var stream=entry.Open())
                using(var executable=new MemoryStream((int)entry.Length)) {
                    var buffer=new byte[8192];
                    int read;
                    while((read=stream.Read(buffer,0,buffer.Length))>0) {
                        if(executable.Length+read>entry.Length)
                            throw new InvalidDataException("更新 ZIP 中的程序大小不一致。");
                        executable.Write(buffer,0,read);
                    }
                    if(executable.Length!=entry.Length)
                        throw new InvalidDataException("更新 ZIP 中的程序大小不一致。");
                    return executable.ToArray();
                }
            }
        }

        static HttpClient CreateClient() {
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false });
            client.MaxResponseContentBufferSize=MaxUpdateBytes;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BoostThenPlay/"+CurrentVersion);
            return client;
        }

        internal static Release Check() {
            using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            using(var client=CreateClient()) {
                var metadata=Download(client,new Uri("https://api.github.com/repos/"+Repository+"/releases/latest"),timeout.Token);
                return ParseRelease(Json.Obj(Json.New().DeserializeObject(Encoding.UTF8.GetString(metadata))),CurrentVersion);
            }
        }

        internal static void StartInstall(string executable,Release release) {
            if(release.Signature==null)throw new InvalidDataException("新版缺少发布签名。");
            RemoveOldStages(executable);
            string staged=null;
            try {
                using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                using(var client=CreateClient()) {
                    var asset=new Uri("https://github.com/"+Repository+"/releases/download/"+release.Tag+"/"+release.AssetName);
                    var payload=ReadExecutable(Download(client,asset,timeout.Token),release.AssetName);
                    if(!Verify(payload,release.Signature,PublicKey))
                        throw new InvalidDataException("新版签名验证失败。");
                    staged=executable+StageMarker+Guid.NewGuid().ToString("N")+".exe";
                    using(var file=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        file.Write(payload,0,payload.Length);
                    }
                    using(var file=new FileStream(staged,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                        if(!File.ReadAllBytes(staged).SequenceEqual(payload))
                            throw new InvalidDataException("更新文件在暂存后发生变化。");
                        var assembly=AssemblyName.GetAssemblyName(staged);
                        if(assembly.Name!="GameBoostLauncher"||assembly.Version!=release.Version)
                            throw new InvalidDataException("更新文件版本与发布版本不一致。");
                        using(var current=Process.GetCurrentProcess())
                        using(var worker=Start(staged,ApplyArgument,current.Id.ToString()))
                            if(worker==null)throw new InvalidOperationException("未能启动更新进程。");
                    }
                    RunLog.Write("已验证更新包，正在更新至 "+release.Tag+"。");
                }
            } catch {
                TryDelete(staged);
                throw;
            }
        }

        static Process Start(string file,params string[] arguments) {
            return Process.Start(new ProcessStartInfo(file,WinArguments.Join(arguments)) {
                UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(file)
            });
        }

        internal static int Apply(string staged,string parentArgument) {
            var name=Regex.Match(staged,@"^(?<target>.+\.exe)"+Regex.Escape(StageMarker)+@"(?<stageId>[0-9a-f]{32})\.exe$",RegexOptions.IgnoreCase);
            int pid;
            if(!name.Success || !Int32.TryParse(parentArgument,out pid)||pid<=0)return 1;
            string target=name.Groups["target"].Value;
            try {
                Process parent=null;
                try { parent=Process.GetProcessById(pid); }
                catch(ArgumentException) {}
                using(parent) {
                    if(parent!=null && !parent.WaitForExit(12000))throw new TimeoutException("旧版进程未退出。");
                }
            } catch(Exception e) {
                RunLog.Write("自动更新已取消："+e.Message);
                return 1;
            }

            string pending=staged+".pending";
            string backup=staged+".backup";
            bool replaced=false;
            FileStream updateLock=null;
            try {
                updateLock=AcquireLock(target);
                string stageId=name.Groups["stageId"].Value;
                if(AssemblyName.GetAssemblyName(target).Version>=CurrentVersion) {
                    Restart(target,stageId);
                    return 0;
                }
                File.Copy(staged,pending);
                File.Replace(pending,target,backup);
                replaced=true;
                Restart(target,stageId);
                RunLog.Write("自动更新完成："+CurrentVersion+"。");
                TryDelete(backup);
                return 0;
            } catch(Exception e) {
                RunLog.Write("应用自动更新失败："+e.Message);
                try {
                    if(replaced)File.Replace(backup,target,null);
                    Restart(target);
                } catch(Exception fallback) {
                    RunLog.Write("自动更新恢复失败："+fallback.Message);
                }
                return 1;
            } finally {
                TryDelete(pending);
                if(updateLock!=null)updateLock.Dispose();
            }
        }

        static FileStream AcquireLock(string target) {
            for(int attempt=0;;attempt++) {
                try {
                    return new FileStream(target+".update.lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,
                        FileShare.None,1,FileOptions.DeleteOnClose);
                } catch(IOException) {
                    if(attempt==10)throw;
                    Thread.Sleep(200);
                }
            }
        }

        static void Restart(string target,string stageId=null) {
            var arguments=stageId==null?new[]{RestartArgument}:new[]{RestartArgument,stageId};
            using(var process=Start(target,arguments))
                if(process==null)throw new InvalidOperationException("未能重启启动器。");
        }

        internal static void CleanupOnStartup(string executable,string stageId) {
            Guid id;
            if(Guid.TryParseExact(stageId,"N",out id)) {
                string stage=executable+StageMarker+id.ToString("N")+".exe";
                // The update worker is still running from this file when it starts its replacement.
                for(int attempt=0;attempt<20;attempt++) {
                    if(TryDelete(stage))break;
                    Thread.Sleep(150);
                }
            }
            RemoveOldStages(executable);
        }

        static void RemoveOldStages(string executable) {
            try {
                string folder=Path.GetDirectoryName(executable);
                string prefix=Path.GetFileName(executable)+StageMarker;
                foreach(string staged in Directory.EnumerateFiles(folder,prefix+"*.exe")) {
                    if(Regex.IsMatch(Path.GetFileName(staged),@"^"+Regex.Escape(prefix)+@"[0-9a-f]{32}\.exe$") &&
                        File.GetLastWriteTimeUtc(staged)<DateTime.UtcNow.AddDays(-1))TryDelete(staged);
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }

        static bool TryDelete(string file) {
            if(file==null)return false;
            try { File.Delete(file);return true; }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }
    }
}
