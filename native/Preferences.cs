using Microsoft.Win32;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Fields=System.Collections.Generic.Dictionary<string, object>;

namespace Shiyi
{
    sealed class UserNotice:Exception {internal UserNotice(string msg):base(msg){}}

    static class Json
    {
        static JavaScriptSerializer Codec() => new JavaScriptSerializer{MaxJsonLength=32*1024*1024,RecursionLimit=48};
        internal static string Encode(object v)=>Codec().Serialize(v);
        internal static T Read<T>(string s)=>Codec().Deserialize<T>(s);
        internal static Fields Parse(string s)=>Read<Fields>(s);
        internal static string Str(this Fields data,string key,string fallback="")=>
            data!=null&&data.TryGetValue(key,out var o)&&o is string str?str:fallback;
        internal static int Num(this Fields data,string key,int fallback=0) =>
            int.TryParse(Convert.ToString(data?.Value(key)),out int i)?i:fallback;
        internal static bool Flag(this Fields data,string key)=>data!=null&&data.TryGetValue(key,out var o)&&o is bool flag&&flag;
        internal static object Value(this Fields data,string key) => data!=null&&data.TryGetValue(key,out var o)?o:null;
        internal static Fields Map(this Fields data,string key) => data.Value(key) as Fields ?? new Fields();
        internal static object[] Items(this Fields data,string key) =>
            data.Value(key) is IList list?list.Cast<object>().ToArray():Array.Empty<object>();
        internal static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    sealed class Preferences
    {
        internal const string Official="https://api.deepseek.com";
        internal const string DefaultKey="Ctrl+Alt+J";
        internal static readonly string[] Buttons={"explain","relate","example","deeper","before","translate","direct","follow"};
        static readonly HashSet<string> Allowed=new HashSet<string>{
            "mode","context","theme","size","remember","thinking","review","saveSource","saveHistory",
            "paused","pausedApps","editorApps","autoEditors","chatBubbles","extensionApps","hotkey","startup","custom","promptOverrides","welcomed"};
        readonly string path;
        string key="",encrypted="",keyBase="";
        internal bool KeyUnreadable {get;private set;}
        internal Fields Values {get;private set;}
        internal string Root=>Values.Str("base",Official);
        internal string Context=>Values.Str("context","near");
        internal bool ChatBubbles=>!Values.ContainsKey("chatBubbles")||Values.Flag("chatBubbles");
        internal bool AllowEditing(string app)=>!Values.ContainsKey("autoEditors")||Values.Flag("autoEditors")||Contains("editorApps",app);
        internal string Mode=>Values.Str("mode","button");
        internal string Hotkey=>Values.Str("hotkey",DefaultKey);
        internal bool Paused=>Values.Flag("paused");
        internal bool SaveHistory=>!Values.ContainsKey("saveHistory")||Values.Flag("saveHistory");
        internal bool SaveSource=>!Values.ContainsKey("saveSource")||Values.Flag("saveSource");
        internal bool HasKey=>key.Length>0&&keyBase==Root;
        internal bool Dark
        {
            get
            {
                var theme=Values.Str("theme","auto");
                if(theme!="auto")return theme=="dark";
                return (int)(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)??1)==0;
            }
        }
        internal Preferences(string folder)
        {
            path=Path.Combine(folder,"preferences.json");
            Values=new Fields();
            if(!File.Exists(path))return;
            var disk=Json.Parse(File.ReadAllText(path,Encoding.UTF8));
            if(!(disk?.Value("prefs") is Fields prefs))throw new UserNotice("设置文件无法解析。请先备份数据目录并检查 preferences.json。");
            Values=prefs;
            encrypted=disk.Str("protectedKey");
            keyBase=disk.Str("keyBase");
            if(encrypted.Length==0||!Values.Flag("remember")||keyBase!=Root)return;
            try
            {
                var bytes=ProtectedData.Unprotect(Convert.FromBase64String(encrypted),Entropy(Root),DataProtectionScope.CurrentUser);
                try{key=Encoding.UTF8.GetString(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}
            }
            catch(Exception ex) when(ex is CryptographicException||ex is FormatException){KeyUnreadable=true;}
        }
        static byte[] Entropy(string root)=>Encoding.UTF8.GetBytes("Shiyi.Desktop/v1\n"+root);
        internal Fields Snapshot()
        {
            var state=new Fields(Values);
            state["hasKey"]=HasKey;state["keyUnreadable"]=KeyUnreadable;
            return state;
        }
        internal bool Contains(string list,string app)=>Values.Items(list).OfType<string>().Contains(app,StringComparer.OrdinalIgnoreCase);
        internal bool CanRead(string app,bool hot) => !Paused&&!Contains("pausedApps",app)&&
            (hot||(Mode!="manual"&&!Contains("extensionApps",app)));
        internal IEnumerable<KeyValuePair<string,string>> Actions()
        {
            foreach(var a in Values.Items("custom").OfType<Fields>())yield return new KeyValuePair<string,string>(a.Str("id"),a.Str("name"));
        }
        internal static string Endpoint(string value)
        {
            value=(value??"").Trim();
            if(value.Length>500 || value.IndexOfAny(new[]{'?','#','\\','\r','\n','\t',' '})>=0 ||
               !Uri.TryCreate(value,UriKind.Absolute,out var u) || u.UserInfo.Length!=0 ||
               string.IsNullOrEmpty(u.Host)||u.Port<=0 ||
               (u.Scheme!="https" && !(u.Scheme=="http" && (u.Host=="127.0.0.1"||u.Host=="localhost"))))
                throw new UserNotice("请检查接口地址。云端须使用 HTTPS，本机可用 localhost 或 127.0.0.1。");
            var root=u.GetLeftPart(UriPartial.Path).TrimEnd('/');
            const string suffix="/chat/completions";
            if(root.EndsWith(suffix,StringComparison.Ordinal))root=root.Substring(0,root.Length-suffix.Length).TrimEnd('/');
            return root;
        }
        internal static bool IsLocal(string root)
        {
            var u=new Uri(root);return u.Host=="127.0.0.1"||u.Host=="localhost";
        }
        internal string ResolveKey(string root,string provided)
        {
            if(provided.Length>2048||provided.Any(c=>c<'!'||c>'~'))throw new UserNotice("API Key 包含空格或无效字符。");
            return provided.Length>0?provided:root==Root && HasKey?key:"";
        }
        internal static string CheckModel(string model)
        {
            if(string.IsNullOrWhiteSpace(model)||model.Length>120||model.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)))
                throw new UserNotice("模型名称不正确，请检查是否包含空格。");
            return model;
        }
        internal void Connection(Fields config,string supplied)
        {
            var root=Endpoint(config.Str("base"));
            var nextKey=ResolveKey(root,supplied);
            if(!IsLocal(root)&&nextKey.Length==0)throw new UserNotice("请填写当前接口的 API Key。");
            var next=new Fields(Values){
                ["base"]=root,["model"]=CheckModel(config.Str("model")),
                ["remember"]=config.Flag("remember"),["thinking"]=config.Flag("thinking")
            };
            string secret="";
            if(next.Flag("remember")&&nextKey.Length>0)
            {
                var bytes=Encoding.UTF8.GetBytes(nextKey);
                try{secret=Convert.ToBase64String(ProtectedData.Protect(bytes,Entropy(root),DataProtectionScope.CurrentUser));}
                finally{Array.Clear(bytes,0,bytes.Length);}
            }
            Persist(next,secret,root);
            key=nextKey;keyBase=root;encrypted=secret;KeyUnreadable=false;
        }
        internal void Forget()
        {
            Persist(new Fields(Values){["remember"]=false},"","");
            key=encrypted=keyBase="";KeyUnreadable=false;
        }
        internal static string[] AppList(IEnumerable<object> input)
        {
            var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var o in input)
            {
                var name=(o as string??"").Trim().ToLowerInvariant();
                if(name.Length==0)continue;
                if(name.Length>150||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name=="."||name==".."||name==".exe")
                    throw new UserNotice("请填写应用的进程名，例如 notepad.exe。");
                result.Add(name.EndsWith(".exe")?name:name+".exe");
            }
            if(result.Count>250)throw new UserNotice("应用名单过长，请保留常用应用。");
            return result.OrderBy(s=>s).ToArray();
        }
        internal void Patch(Fields patch)
        {
            var next=new Fields(Values);
            foreach(var item in patch)
            {
                if(!Allowed.Contains(item.Key)||item.Key=="remember"||item.Key=="thinking")throw new UserNotice("未知的设置项。");
                switch(item.Key)
                {
                    case "pausedApps":case "editorApps":case "extensionApps":
                        next[item.Key]=AppList(patch.Items(item.Key));break;
                    case "custom":
                        var list=patch.Items(item.Key).OfType<Fields>().ToArray();
                        if(list.Length>12||list.Select(x=>x.Str("id")).Distinct().Count()!=list.Length ||
                           list.Any(x=>!Regex.IsMatch(x.Str("id"),@"^own-[a-z0-9-]{1,50}$")||x.Str("name").Length<1||x.Str("name").Length>12||
                            x.Str("prompt").Length<1||x.Str("prompt").Length>3000))
                            throw new UserNotice("请检查自定义动作的名称和提示词。");
                        next[item.Key]=list.Select(x=>new Fields{["id"]=x.Str("id"),["name"]=x.Str("name"),["prompt"]=x.Str("prompt")}).ToArray();break;
                    case "promptOverrides":
                        var prompts=patch.Map(item.Key);
                        if(prompts.Any(p=>!Buttons.Contains(p.Key)||!(p.Value is string str)||str.Length>3000))throw new UserNotice("请检查提示词。");
                        next[item.Key]=prompts;break;
                    case "size":next["size"]=Placement.Clamp(patch.Num("size",15),13,21);break;
                    case "mode":case "theme":case "context":
                        var options=item.Key=="mode"?new[]{"button","icon","manual"}:item.Key=="theme"?new[]{"auto","light","dark"}:new[]{"none","paragraph","near"};
                        if(!options.Contains(patch.Str(item.Key)))throw new UserNotice("请检查阅读偏好。");
                        next[item.Key]=item.Value;break;
                    case "hotkey":next[item.Key]=patch.Str(item.Key);break;
                    default:next[item.Key]=patch.Flag(item.Key);break;
                }
            }
            Persist(next,encrypted,keyBase);
        }
        void Persist(Fields values,string secret,string binding)
        {
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                var json=Json.Encode(new{schema=1,prefs=values,protectedKey=secret,keyBase=secret.Length>0?binding:""});
                File.WriteAllText(tmp,json,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                Values=values;
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal void TogglePause(string app)
        {
            var names=Values.Items("pausedApps").OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            if(!names.Remove(app))names.Add(app);
            Patch(new Fields{["pausedApps"]=names.ToArray()});
        }
    }
}
