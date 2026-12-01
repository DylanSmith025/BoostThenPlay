using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace GameBoost {
    // Wire format used by the installed native client. No credentials are stored here.
    public static class NativeTimeCodec {
        static byte[] Transform(byte[] input) {
            var box=Enumerable.Range(0,256).Select(n=>(byte)n).ToArray(); byte[] key=Encoding.ASCII.GetBytes("abc"); int j=0;
            for(int i=0;i<256;i++) { j=(j+box[i]+key[i%key.Length])&255; byte t=box[i];box[i]=box[j];box[j]=t; }
            var output=new byte[input.Length]; int a=0; j=0;
            for(int i=0;i<input.Length;i++) { a=(a+1)&255;j=(j+box[a])&255;byte t=box[a];box[a]=box[j];box[j]=t;output[i]=(byte)(input[i]^box[(box[a]+box[j])&255]); }
            return output;
        }
        public static string Decode(string input) {
            if(input.TrimStart().StartsWith("{")) return input;
            byte[] packed=Transform(Convert.FromBase64String(input.Trim()));
            if(packed.Length<6 || (packed[0]&15)!=8) throw new InvalidDataException("雷神计时返回格式无法识别。");
            using(var memory=new MemoryStream(packed,2,packed.Length-6))
            using(var inflate=new DeflateStream(memory,CompressionMode.Decompress))
            using(var result=new MemoryStream()) {
                byte[] block=new byte[8192]; int count;
                while((count=inflate.Read(block,0,block.Length))>0) { if(result.Length+count>2*1024*1024) throw new InvalidDataException("雷神计时返回过大。"); result.Write(block,0,count); }
                return Encoding.UTF8.GetString(result.ToArray()).Trim();
            }
        }
        public static string Encode(string input) {
            byte[] bytes=Encoding.UTF8.GetBytes(input); uint a=1,b=0;
            foreach(byte value in bytes) { a=(a+value)%65521;b=(b+a)%65521; }
            using(var memory=new MemoryStream()) {
                memory.WriteByte(0x78);memory.WriteByte(0x9c);
                using(var deflate=new DeflateStream(memory,CompressionMode.Compress,true)) deflate.Write(bytes,0,bytes.Length);
                uint checksum=(b<<16)|a;
                for(int i=3;i>=0;i--) memory.WriteByte((byte)(checksum>>(8*i)));
                return Convert.ToBase64String(Transform(memory.ToArray()));
            }
        }
    }
    public sealed class NativeTimeSession {
        readonly Uri native;
        NativeTimeSession(Uri uri) { native=uri; }
        public Uri ActionUri(string path) {
            if(path!="/client/pause/status" && path!="/client/pause") throw new InvalidOperationException("不支持的计时操作。");
            return new UriBuilder(native) { Path=path,Fragment="" }.Uri;
        }
        public static NativeTimeSession FromLogLine(string line) {
            if(!line.Contains("[post]")) return null;
            var match=Regex.Match(line,"\"(https://[^\"]+)\"",RegexOptions.IgnoreCase); Uri uri;
            if(!match.Success || !Uri.TryCreate(match.Groups[1].Value,UriKind.Absolute,out uri)) return null;
            if(uri.Scheme!="https" || !Regex.IsMatch(uri.Host,@"^api[0-9]+\.leigod\.com$",RegexOptions.IgnoreCase) || !uri.IsDefaultPort || !uri.AbsolutePath.StartsWith("/client/",StringComparison.Ordinal) || uri.UserInfo!="") return null;
            if(!Regex.IsMatch(uri.Query,@"(?:\?|&)account_token=[^&]+")) return null;
            return new NativeTimeSession(uri);
        }
        public static NativeTimeSession Read(string clientPath) {
            string root=Path.Combine(Path.GetDirectoryName(clientPath),"resources","llogs");
            if(Directory.Exists(root)) foreach(string file in Directory.GetFiles(root,"http-*.log").OrderByDescending(x=>x,StringComparer.Ordinal).Take(3)) {
                string[] lines=ReadTail(file,2*1024*1024).Split('\n');
                for(int i=lines.Length-1;i>=0;i--) { var found=FromLogLine(lines[i]); if(found!=null) return found; }
            }
            throw new InvalidOperationException("没有找到雷神当前登录状态。请先在雷神登录并完成一次加速。");
        }
        internal static string ReadTail(string file,int limit) {
            using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                input.Position=Math.Max(0,input.Length-limit);
                using(var reader=new StreamReader(input,Encoding.UTF8)) return reader.ReadToEnd();
            }
        }
    }
    public sealed class TotalTimeState {
        public bool Paused; public string AccountFingerprint;
        public int RemainingSeconds=-1; public long ServerTime;
    }
    public static class TotalTimePause {
        static Dictionary<string,object> Request(NativeTimeSession session,string path) {
            try {
                ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
                var request=(HttpWebRequest)WebRequest.Create(session.ActionUri(path));
                request.Method="POST";request.ContentType="text/plain; charset=UTF-8";request.AllowAutoRedirect=false;request.Timeout=12000;request.ReadWriteTimeout=12000;request.Proxy=WebRequest.DefaultWebProxy;
                byte[] body=Encoding.UTF8.GetBytes(NativeTimeCodec.Encode("{}"));request.ContentLength=body.Length;
                using(var stream=request.GetRequestStream()) stream.Write(body,0,body.Length);
                using(var response=(HttpWebResponse)request.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) {
                    string text=reader.ReadToEnd();
                    var json=Json.Obj(Json.New().DeserializeObject(NativeTimeCodec.Decode(text)));
                    if(Json.Number(json,"code",-1)!=0) {
                        string message=Regex.Replace(Json.Text(json,"msg"),@"https?://\S+|[A-Za-z0-9_-]{24,}","[隐藏]");
                        if(message.Length>120) message=message.Substring(0,120);
                        throw new InvalidOperationException("雷神计时接口未成功（代码 "+Json.Number(json,"code",-1)+"）："+message);
                    }
                    return json;
                }
            } catch(WebException) { throw new InvalidOperationException("无法连接雷神计时接口。总时长暂停未确认，请在雷神中检查。"); }
        }
        public static TotalTimeState ReadStatus(NativeTimeSession session) {
            var data=Json.Obj(Json.Get(Request(session,"/client/pause/status"),"data"));
            int state=Json.Number(data,"pause_status",-1);
            if(state!=0 && state!=1) throw new InvalidDataException("无法确认雷神总时长是否暂停。");
            string identity=Json.Text(data,"nn_number"); if(identity=="") identity=Json.Text(data,"nn_id");
            if(identity=="") throw new InvalidDataException("无法确认雷神当前账号，总时长未做更改。");
            string fingerprint;
            using(var hash=SHA256.Create()) fingerprint=Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(identity)));
            long serverTime; Int64.TryParse(Json.Text(data,"now_time_samp"),out serverTime);
            return new TotalTimeState { Paused=state==1,AccountFingerprint=fingerprint,RemainingSeconds=Json.Number(data,"expired_time_stamp",-1),ServerTime=serverTime };
        }
        public static bool IsPauseConfirmed(TotalTimeState first,TotalTimeState second,string expectedAccount) {
            return first!=null && second!=null && !String.IsNullOrEmpty(expectedAccount)
                && first.AccountFingerprint==expectedAccount && second.AccountFingerprint==expectedAccount
                && first.Paused && second.Paused && first.RemainingSeconds>=0
                && first.RemainingSeconds==second.RemainingSeconds && first.ServerTime>0
                && second.ServerTime>=first.ServerTime+2;
        }
        public static bool Pause(string clientPath,string expectedAccount,Func<bool> stillAllowed) {
            var session=NativeTimeSession.Read(clientPath); var before=ReadStatus(session);
            if(before.AccountFingerprint!=expectedAccount) throw new InvalidOperationException("雷神账号已切换，跳过自动暂停。");
            if(stillAllowed==null || !stillAllowed()) throw new PauseSupersededException();
            if(!before.Paused) Request(session,"/client/pause");
            var first=ReadStatus(session);
            System.Threading.Thread.Sleep(2500);
            if(!stillAllowed()) throw new PauseSupersededException();
            var second=ReadStatus(session);
            if(!IsPauseConfirmed(first,second,expectedAccount)) throw new InvalidOperationException("总时长暂停未确认：暂停标志、账号或连续两次余额核验未通过，请检查雷神顶部总时长。");
            RunLog.Write("服务器计时核验：pause_status=1，余额 "+first.RemainingSeconds+" → "+second.RemainingSeconds+" 秒，服务器时间间隔 "+(second.ServerTime-first.ServerTime)+" 秒。客户端界面状态未核验。");
            return !before.Paused;
        }
    }
}
