using System;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Shiyi
{
    // Shared by the desktop and the standalone update worker. Never infer
    // a version or a distribution channel from the directory name.
    internal sealed class ReleaseInfo
    {
        internal sealed class Asset { public string name; public int size; public string sha256; }
        sealed class Document { public string version,platform,notes; public Asset portable,installed; }
        sealed class Envelope { public string body,signature; }
        internal readonly Asset Package;
        internal readonly string Number,Notes;
        internal const int MaxBytes=128*1024*1024;
        internal static string VersionText=>Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        internal static bool Installed(string dir)=>File.Exists(Path.Combine(dir,"installed.flag"));
        internal static string Cache(string dir)
        {
            var profile=Environment.GetEnvironmentVariable("SHIYI_PROFILE");
            var root=string.IsNullOrWhiteSpace(profile)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Shiyi"):Path.GetFullPath(profile);
            string id=(Installed(dir)?"setup-":"zip-");
            using(var sha=SHA256.Create())
                id+=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(dir).TrimEnd('\\').ToUpperInvariant()))).Replace("-","").Substring(0,24);
            return Path.Combine(root,"Updates",id);
        }
        internal static Version ParseVersion(string text)
        {
            if(!Regex.IsMatch(text??"",@"^(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\.(0|[1-9]\d{0,4})\z"))throw new InvalidDataException();
            var v=Version.Parse(text);
            if(v.Major>65534||v.Minor>65534||v.Build>65534)throw new InvalidDataException();
            return v;
        }
        internal ReleaseInfo(string json,bool installed,string current)
        {
            var codec=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=6};
            var envelope=codec.Deserialize<Envelope>(json);
            var body=Convert.FromBase64String(envelope.body);
            using(var rsa=new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp=false;
                rsa.FromXmlString(ReleaseKey.Xml);
                if(!rsa.VerifyData(body,"SHA256",Convert.FromBase64String(envelope.signature)))
                    throw new InvalidDataException("发布签名不匹配");
            }
            var doc=codec.Deserialize<Document>(Encoding.UTF8.GetString(body));
            Number=doc.version;
            if(ParseVersion(Number)<=ParseVersion(current)||doc.platform!="windows-x64")throw new InvalidDataException();
            Notes=doc.notes??"";
            Package=installed?doc.installed:doc.portable;
            if(Package==null||Package.name!="shiyi-windows-"+Number+"-x64."+(installed?"exe":"zip")||
                Package.size<=0||Package.size>MaxBytes||!Regex.IsMatch(Package.sha256??"",@"^[a-f0-9]{64}\z"))
                throw new InvalidDataException();
        }
        internal void Verify(string path)
        {
            using(var file=File.OpenRead(path))
            using(var sha=SHA256.Create())
                if(file.Length!=Package.size||BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant()!=Package.sha256)
                    throw new InvalidDataException("更新包不完整");
        }
        internal static void Write(string path,string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(tmp,content,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
}
