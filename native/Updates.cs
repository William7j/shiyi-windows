using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Fields=System.Collections.Generic.Dictionary<string,object>;

namespace Shiyi
{
    internal sealed class Updates : IDisposable
    {
        const string Repo="William7j/shiyi-windows";
        const long Day=86400000;
        readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
        readonly string cache;
        readonly bool installed,isolated;
        readonly Action<object> notify;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=15000};
        readonly HttpClient http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
        ReleaseInfo offer;
        string signed,state="idle",message="",etag="";
        long checkedAt,retryAt,received,nextAttempt;
        bool auto=true,disposed;
        CancellationTokenSource job;
        internal bool Running=>job!=null;
        internal bool Ready=>offer!=null&&state=="ready";
        internal bool Available=>offer!=null;
        string Payload=>Path.Combine(cache,offer.Package.name);
        string StateFile=>Path.Combine(cache,"state.json");
        internal Updates(bool alternate,Action<object> signal)
        {
            cache=ReleaseInfo.Cache(dir);installed=ReleaseInfo.Installed(dir);notify=signal;isolated=alternate;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Shiyi-Windows/"+ReleaseInfo.VersionText);
            try
            {
                var old=Json.Parse(File.ReadAllText(StateFile));
                auto=!old.Flag("disabled");
                if(old.Str("current")==ReleaseInfo.VersionText)
                {
                    long.TryParse(old.Str("checked"),out checkedAt);
                    if(old.Str("source")=="releases")long.TryParse(old.Str("retry"),out retryAt);
                    etag=old.Str("etag");
                    if(old.Str("manifest")!="")
                    {
                        signed=old.Str("manifest");
                        offer=new ReleaseInfo(signed,installed,ReleaseInfo.VersionText);
                        state="available";
                        if(File.Exists(Payload)) {offer.Verify(Payload);state="ready";}
                    }
                    else if(checkedAt>0)state="latest";
                }
            }
            catch{etag="";checkedAt=0;retryAt=0;if(offer==null)signed=null;}
            if(checkedAt>Json.Now||checkedAt<0)checkedAt=0;
            if(retryAt>Json.Now+Day)retryAt=0;
            if(File.Exists(Path.Combine(cache,"rollback.txt")))
            {
                state="error";message="上次更新未完成，已保留原版本。可重新检查。";
                try{File.Delete(Path.Combine(cache,"rollback.txt"));}catch{}
            }
            timer.Tick+=(s,e)=>{timer.Interval=600000;Due();};timer.Start();
        }
        internal object Snapshot()=>new{state,message,automatic=auto,last=checkedAt,retryAt,received,
            current=ReleaseInfo.VersionText,installed,version=offer?.Number??"",notes=offer?.Notes??"",size=offer?.Package.size??0};
        void Emit(){if(!disposed)notify(Snapshot());}
        void Save()
        {
            ReleaseInfo.Write(StateFile,Json.Encode(new{current=ReleaseInfo.VersionText,source="releases",disabled=!auto,
                @checked=checkedAt.ToString(),retry=retryAt.ToString(),manifest=signed,etag}));
        }
        internal void SetAuto(bool enabled)
        {
            var prior=auto;auto=enabled;
            try{Save();}catch{auto=prior;throw;}
            Emit();
        }
        internal static bool ShouldCheck(long now,long last,long retry,bool enabled,bool running)=>
            enabled&&!running&&now>=retry&&(last==0||now-last>=Day);
        internal void Due()
        {
#if SHIYI_TEST_FEED
            if(!isolated||string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SHIYI_TEST_PORT")))return;
#else
            if(isolated)return;
#endif
            if(!disposed&&Json.Now>=nextAttempt&&ShouldCheck(Json.Now,checkedAt,retryAt,auto,Running))Start(false);
        }
        internal void Cancel(){job?.Cancel();}
        static Uri Endpoint(string path)
        {
#if SHIYI_TEST_FEED
            if(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SHIYI_PROFILE"))&&
                int.TryParse(Environment.GetEnvironmentVariable("SHIYI_TEST_PORT"),out var port))
                return new Uri("http://127.0.0.1:"+port+"/"+path);
            throw new InvalidOperationException();
#else
            return path=="latest"?new Uri("https://api.github.com/repos/"+Repo+"/releases/latest"):
                new Uri("https://github.com/"+Repo+"/releases/download/v"+path);
#endif
        }
        async Task<HttpResponseMessage> Get(string path,CancellationToken token)
        {
            var endpoint=Endpoint(path);
            if(isolated&&!endpoint.IsLoopback)throw new UserNotice("隔离测试未连接更新源。");
            for(int i=0;i<6;i++)
            {
                using(var request=new HttpRequestMessage(HttpMethod.Get,endpoint))
                {
                    if(path=="latest"&&etag!=""&&System.Net.Http.Headers.EntityTagHeaderValue.TryParse(etag,out var cached))request.Headers.IfNoneMatch.Add(cached);
                    var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
                    int code=(int)response.StatusCode;
                    if(response.IsSuccessStatusCode||(code==304&&path=="latest"))return response;
                    using(response)
                    {
                        if(code==429||code==403)
                        {
                            retryAt=Json.Now+(long)Math.Min(Day,Math.Max(60000,(response.Headers.RetryAfter?.Delta?.TotalMilliseconds??3600000)));
                            throw new UserNotice("更新源暂时限制访问，请稍后重试。");
                        }
                        if(code<300||code>=400||response.Headers.Location==null)throw new HttpRequestException();
                        endpoint=new Uri(endpoint,response.Headers.Location);
                        if(endpoint.Scheme!="https"||!endpoint.IsDefaultPort||endpoint.UserInfo!=""||
                            !(endpoint.Host=="github.com"||endpoint.Host=="api.github.com"||endpoint.Host=="release-assets.githubusercontent.com"||
                              endpoint.Host=="objects.githubusercontent.com"))throw new InvalidDataException();
                    }
                }
            }
            throw new HttpRequestException();
        }
        async Task<string> Metadata(HttpResponseMessage response,int max,CancellationToken token)
        {
            using(var stream=await response.Content.ReadAsStreamAsync())
            using(var registration=token.Register(stream.Dispose))
            using(var data=new MemoryStream())
            {
                byte[] buffer=new byte[8192];int n;
                while((n=await stream.ReadAsync(buffer,0,buffer.Length,token))>0)
                {
                    if(data.Length+n>max)throw new InvalidDataException();
                    data.Write(buffer,0,n);
                }
                return System.Text.Encoding.UTF8.GetString(data.ToArray()).TrimStart('\uFEFF');
            }
        }
        // The public release page resolves directly to the stable tag without
        // requiring the shared anonymous GitHub API budget. Never follow its
        // redirect to a different repository or interpret arbitrary HTML.
        internal static string StableTag(Uri location)
        {
            const string prefix="/"+Repo+"/releases/tag/v";
            if(location==null||!location.IsAbsoluteUri||location.Scheme!="https"||location.Host!="github.com"||
                !location.IsDefaultPort||location.UserInfo!=""||location.Query!=""||location.Fragment!=""||
                !location.AbsolutePath.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException();
            string version=location.AbsolutePath.Substring(prefix.Length);
            ReleaseInfo.ParseVersion(version);
            return "v"+version;
        }
        async Task<HttpResponseMessage> Latest(CancellationToken token)
        {
#if !SHIYI_TEST_FEED
            if(isolated)throw new UserNotice("隔离测试未连接更新源。");
            var page=new Uri("https://github.com/"+Repo+"/releases/latest");
            try
            {
                using(var r=await http.GetAsync(page,HttpCompletionOption.ResponseHeadersRead,token))
                {
                    int code=(int)r.StatusCode;
                    if(code==301||code==302||code==307||code==308)
                    {
                        if(r.Headers.Location==null)throw new InvalidDataException();
                        string tag=StableTag(new Uri(page,r.Headers.Location));
                        return new HttpResponseMessage(HttpStatusCode.OK){
                            Content=new StringContent(Json.Encode(new {tag_name=tag,prerelease=false,draft=false}))
                        };
                    }
                    if(code==403||code==429)
                    {
                        retryAt=Json.Now+(long)Math.Min(Day,Math.Max(60000,r.Headers.RetryAfter?.Delta?.TotalMilliseconds??3600000));
                        throw new UserNotice("更新源暂时限制访问，请稍后重试。");
                    }
                }
            }
            catch(HttpRequestException){token.ThrowIfCancellationRequested();}
#endif
            return await Get("latest",token);
        }
        async Task Check(CancellationToken token)
        {
            using(var response=await Latest(token))
            {
                if(response.StatusCode==HttpStatusCode.NotModified&&checkedAt==0)throw new InvalidDataException();
                if(response.StatusCode!=HttpStatusCode.NotModified)
                {
                    var data=Json.Parse(await Metadata(response,1048576,token));
                    string tag=data.Str("tag_name");
                    if(data.Flag("draft")||data.Flag("prerelease")||!tag.StartsWith("v"))throw new UserNotice("暂时无法确认正式版信息，请稍后重试。");
                    var version=tag.Substring(1);
                    if(ReleaseInfo.ParseVersion(version)>ReleaseInfo.ParseVersion(ReleaseInfo.VersionText))
                    {
                        using(var metadata=await Get(version+"/shiyi-update.json",token))
                        {
                            var content=await Metadata(metadata,65536,token);
                            var verified=new ReleaseInfo(content,installed,ReleaseInfo.VersionText);
                            if(verified.Number!=version)throw new InvalidDataException();
                            offer=verified;signed=content;
                        }
                    }
                    else {offer=null;signed=null;}
                    etag=response.Headers.ETag?.ToString()??"";
                }
                state=offer==null?"latest":"available";
                if(offer!=null&&File.Exists(Payload))
                {
                    try{await Task.Run(()=>offer.Verify(Payload));state="ready";}
                    catch(InvalidDataException){File.Delete(Payload);}
                }
                checkedAt=Json.Now;retryAt=0;Save();
            }
        }
        async Task Download(CancellationToken token)
        {
            Directory.CreateDirectory(cache);
            string file=Payload,part=file+".part";
            try
            {
                using(var response=await Get(offer.Number+"/"+offer.Package.name,token))
                using(var input=await response.Content.ReadAsStreamAsync())
                using(var registration=token.Register(input.Dispose))
                using(var output=new FileStream(part,FileMode.Create,FileAccess.Write,FileShare.None,65536,true))
                {
                    int count;var buffer=new byte[65536];long report=0;
                    while((count=await input.ReadAsync(buffer,0,buffer.Length,token))>0)
                    {
                        if(received+count>offer.Package.size)throw new InvalidDataException();
                        await output.WriteAsync(buffer,0,count,token);
                        received+=count;
                        if(Json.Now-report>=120){Emit();report=Json.Now;}
                    }
                }
                state="verifying";Emit();
                await Task.Run(()=>offer.Verify(part),token);token.ThrowIfCancellationRequested();
                if(File.Exists(file))File.Replace(part,file,null);else File.Move(part,file);
                state="ready";Save();
            }
            finally{if(File.Exists(part))File.Delete(part);}
        }
        internal async void Start(bool download)
        {
            if(Running||disposed||download&&(offer==null||Ready))return;
            if(Json.Now<retryAt){message="更新源暂时不可用，请稍后重试。";Emit();return;}
            state=download?"downloading":"checking";message="";received=0;
            job=new CancellationTokenSource();
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(job.Token))
            try
            {
                Emit();timeout.CancelAfter(TimeSpan.FromSeconds(download?300:25));
                if(download)await Download(timeout.Token);else await Check(timeout.Token);
            }
            catch(Exception ex)
            {
                if(job.IsCancellationRequested)
                {state=offer==null?"idle":"available";message="已取消。";}
                else
                {
                    state="error";
                    message=ex is UserNotice?ex.Message:ex is InvalidDataException||ex is System.Security.Cryptography.CryptographicException?
                        "更新信息或文件校验失败，未安装。":ex is UnauthorizedAccessException?"没有写入权限，请检查更新目录。":
                        download?"下载未完成，请检查网络和磁盘空间。":"暂时无法检查更新，请检查网络后重试。";
                    if(ex is InvalidDataException||ex is System.Security.Cryptography.CryptographicException)etag="";
                    if(!download)nextAttempt=Json.Now+3600000;
                    if(!download&&offer!=null&&File.Exists(Payload)){
                        try{offer.Verify(Payload);state="ready";}catch{}
                    }
                    try{Save();}catch{}
                }
            }
            finally{job.Dispose();job=null;Emit();}
        }
        internal void Apply()
        {
            if(!Ready||Running)throw new UserNotice("请重新检查更新。");
            try
            {
                if(installed)
                {
                    string id="Shiyi.Desktop";
#if SHIYI_TEST_FEED
                    id+=".QA";
#endif
                    using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\"+id))
                        if(!string.Equals(key?.GetValue("InstallLocation") as string,dir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                            throw new UserNotice("安装位置与登记不一致。请从开始菜单启动，或重新安装拾义。");
                }
                offer.Verify(Payload);
                using(var probe=new FileStream(Path.Combine(dir,".shiyi-write-"+Guid.NewGuid().ToString("N")),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
                if(new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace<offer.Package.size*3L+32000000)throw new IOException();
                ReleaseInfo.Write(Path.Combine(cache,"offer.json"),signed);
                string worker=Path.Combine(cache,"Apply.exe");
                File.Copy(Path.Combine(dir,"Shiyi.Update.exe"),worker,true);
                var start=new ProcessStartInfo(worker,"apply "+Process.GetCurrentProcess().Id+" \""+dir.TrimEnd('\\')+"\"")
                    {UseShellExecute=false,WorkingDirectory=cache,CreateNoWindow=true};
                using(var p=Process.Start(start)){if(p==null)throw new IOException();}
            }
            catch(UserNotice){throw;}
            catch{state="error";message="暂时无法更新。请检查程序目录的写入权限、可用空间和文件占用，或手动换包。";Emit();throw new UserNotice(message);}
        }
        public void Dispose(){disposed=true;timer.Dispose();Cancel();http.Dispose();}
    }
}
