using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using System.Windows.Forms;

namespace Shiyi
{
    // Copied outside the application directory by the running desktop.
    // The intent file is written only after a complete backup exists.
    static class Worker
    {
#if SHIYI_TEST_FEED
        const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Shiyi.Desktop.QA";
#else
        const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Shiyi.Desktop";
#endif
        static string cache,dir,exe,journal,backup,stage;
        static bool setup;
        static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
        static string Safe(string root,string name)
        {
            name=name.Replace('/','\\');
            if(string.IsNullOrWhiteSpace(name)||name.Contains(":")||Path.IsPathRooted(name))throw new InvalidDataException();
            string path=root;
            foreach(string item in name.Split('\\'))
            {
                if(item.Length==0||item.EndsWith(".")||item.EndsWith(" ")||item.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new InvalidDataException();
                path=Path.Combine(path,item);
                if((Directory.Exists(path)||File.Exists(path))&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException();
            }
            return path;
        }
        static void Put(string source,string dest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            var tmp=dest+".shiyi-"+Guid.NewGuid().ToString("N");
            try{
                File.Copy(source,tmp,false);
                if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        static HashSet<string> Files(string folder)
        {
            var names=new HashSet<string>(CI);
            foreach(string line in File.ReadAllLines(Safe(folder,"files.lst")))
            {
                string name=line.Replace('/','\\');
                Safe(folder,name);
                if((name.Contains("\\")&&!name.StartsWith("ui\\",StringComparison.OrdinalIgnoreCase))||
                    name.EndsWith(".db",StringComparison.OrdinalIgnoreCase)||name.EndsWith(".sqlite3",StringComparison.OrdinalIgnoreCase)||
                    CI.Equals(name,"preferences.json")||!names.Add(name))throw new InvalidDataException();
            }
            names.Add("files.lst");
            if(setup){names.Add("Uninstall.exe");names.Add("installed.flag");}
            if(!names.Contains("拾义.exe")||!names.Contains("Shiyi.Update.exe")||!names.Contains(@"ui\library.html"))
                throw new InvalidDataException();
            return names;
        }
        static string VersionOf(string file)=>FileVersionInfo.GetVersionInfo(file).FileVersion;
        static void Extract(string package,string version)
        {
            Directory.CreateDirectory(stage);
            if(setup)
            {
                using(var proc=Process.Start(new ProcessStartInfo(package,"/S /STAGEONLY /D="+stage)
                    {UseShellExecute=false,WorkingDirectory=cache,CreateNoWindow=true}))
                {
                    if(!proc.WaitForExit(90000)||proc.ExitCode!=0)throw new IOException();
                }
            }
            else using(var zip=ZipFile.OpenRead(package))
            {
                string prefix="拾义独立版-"+version+"-win-x64/";
                long bytes=0;
                foreach(var entry in zip.Entries)
                {
                    string full=entry.FullName.Replace('\\','/');
                    if(!full.StartsWith(prefix,StringComparison.Ordinal)||zip.Entries.Count>2048)throw new InvalidDataException();
                    if(full.EndsWith("/"))continue;
                    string target=Safe(stage,full.Substring(prefix.Length));
                    if((bytes+=entry.Length)>512L*1024*1024)throw new InvalidDataException();
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target,false);
                }
            }
            if(ReleaseInfo.Installed(stage)!=setup||VersionOf(Safe(stage,"拾义.exe"))!=version+".0")throw new InvalidDataException();
        }
        static void SetVersion(string value)
        {
            if(!setup)return;
            using(var key=Registry.CurrentUser.OpenSubKey(Reg,true))
            {
                if(key==null||!CI.Equals((string)key.GetValue("InstallLocation"),dir))throw new InvalidOperationException();
                key.SetValue("DisplayVersion",value);
            }
        }
        static void Restore()
        {
            var entries=File.ReadAllLines(journal);
            if(entries.Length<3||!CI.Equals(dir,entries[0]))throw new InvalidDataException();
            backup=Safe(cache,entries[1]);
            foreach(var entry in entries.Skip(2))
            {
                var name=entry.Substring(1);
                string to=Safe(dir,name);
                if(entry[0]=='+')Put(Safe(backup,name),to);
                else if(entry[0]=='-'&&File.Exists(to))File.Delete(to);
            }
            SetVersion(VersionOf(exe).Substring(0,VersionOf(exe).LastIndexOf('.')));
            File.Delete(journal);
        }
        static void ClearManaged(string path)
        {
            if(!CI.Equals(Path.GetDirectoryName(path),cache)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
            var files=Files(path);
            foreach(string name in files)File.Delete(Safe(path,name));
            foreach(string folder in new[]{@"ui\lib\fonts",@"ui\lib",@"ui\guide",@"ui\icons","ui",""})
            {
                string target=folder==""?path:Safe(path,folder);
                if(Directory.Exists(target)&&!Directory.EnumerateFileSystemEntries(target).Any())Directory.Delete(target);
            }
        }
        static bool Launch()
        {
            string id=Guid.NewGuid().ToString("N");
            using(var ok=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\Shiyi.Health."+id))
            using(var p=Process.Start(new ProcessStartInfo(exe,"--verify-update "+id){UseShellExecute=false,WorkingDirectory=dir}))
            {
                for(int i=0;i<180&&!p.HasExited;i++)
                    if(ok.WaitOne(250))return !p.HasExited;
                if(!p.HasExited){p.Kill();p.WaitForExit(10000);}
                return false;
            }
        }
        static void Update(string version)
        {
            var offer=new ReleaseInfo(File.ReadAllText(Path.Combine(cache,"offer.json")),setup,version);
            string package=Path.Combine(cache,offer.Package.name);
            offer.Verify(package);
            string id=Guid.NewGuid().ToString("N");
            stage=Safe(cache,"new-"+id);
            backup=Safe(cache,"old-"+id);
            if(new DriveInfo(Path.GetPathRoot(cache)).AvailableFreeSpace<offer.Package.size*3L+32000000)throw new IOException();
            Extract(package,offer.Number);
            var previous=Files(dir);
            var next=Files(stage);
            var all=previous.Union(next,CI).OrderBy(f=>CI.Equals(f,"拾义.exe")?1:0).ToArray();
            var lines=new List<string>{dir,Path.GetFileName(backup)};
            foreach(var file in all)
            {
                string target=Safe(dir,file);
                if(next.Contains(file)&&!File.Exists(Safe(stage,file)))throw new InvalidDataException();
                if(File.Exists(target))
                {
                    if(!previous.Contains(file))throw new IOException();
                    using(File.Open(target,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
                    Put(target,Safe(backup,file));lines.Add("+"+file);
                }
                else lines.Add("-"+file);
            }
            ReleaseInfo.Write(journal,string.Join("\n",lines));
#if SHIYI_TEST_FEED
            string fault=Environment.GetEnvironmentVariable("SHIYI_TEST_FAILURE");
            if(fault=="backup")Environment.Exit(93);
            int changed=0;
#endif
            foreach(string file in all)
            {
#if SHIYI_TEST_FEED
                if(fault=="partial"&&changed++==all.Length/2)Environment.Exit(93);
#endif
                if(next.Contains(file))Put(Safe(stage,file),Safe(dir,file));
                else File.Delete(Safe(dir,file));
            }
            SetVersion(offer.Number);
#if SHIYI_TEST_FEED
            if(fault=="beforeStart")Environment.Exit(93);
            if(fault=="launch"&&!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SHIYI_PROFILE")))
                throw new InvalidOperationException("Simulated failure");
#endif
            if(!Launch())throw new InvalidOperationException();
            File.Delete(journal);
            // Retain only the previous program backup. Never recurse into
            // unknown folders, user files, links, or the program directory.
            try
            {
                File.Delete(package);
                ClearManaged(stage);
                foreach(string old in Directory.GetDirectories(cache,"old-*"))
                    if(!CI.Equals(old,backup)&&Guid.TryParseExact(Path.GetFileName(old).Substring(4),"N",out _))ClearManaged(old);
            }catch{}
        }
        [STAThread] static int Main(string[] args)
        {
            if(args.Length!=3||!(args[0]=="apply"||args[0]=="recover"))return 2;
            dir=Path.GetFullPath(args[2]).TrimEnd('\\');cache=ReleaseInfo.Cache(dir);
            if(!CI.Equals(cache,AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')))return 2;
            setup=ReleaseInfo.Installed(dir);exe=Safe(dir,"拾义.exe");journal=Path.Combine(cache,"pending.txt");
            using(var mutex=new Mutex(true,@"Local\Shiyi.Apply."+Path.GetFileName(cache),out bool first))
            {
                if(!first)return 2;
                try
                {
                    try{using(var old=Process.GetProcessById(int.Parse(args[1])))
                        if(!old.WaitForExit(25000))return 3;}catch(ArgumentException){}
                    if(File.Exists(journal))Restore();
                    else if(args[0]=="apply")
                    {
                        var current=VersionOf(exe);
                        Update(current.Substring(0,current.LastIndexOf('.')));
                        return 0;
                    }
                }
                catch(Exception e)
                {
                    try
                    {
                        if(File.Exists(journal))Restore();
                        ReleaseInfo.Write(Path.Combine(cache,"rollback.txt"),e.GetType().Name);
                    }
                    catch
                    {
                        MessageBox.Show("上次更新中断，请关闭占用拾义的程序后重试。原版本备份仍在更新目录。","拾义 · 恢复未完成");
                        return 4;
                    }
                }
                finally{mutex.ReleaseMutex();}
            }
            Process.Start(new ProcessStartInfo(exe,"--updated-failed"){UseShellExecute=false,WorkingDirectory=dir});
            return 1;
        }
    }
}
