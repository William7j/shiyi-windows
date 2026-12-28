using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using Shiyi;
using Fields=System.Collections.Generic.Dictionary<string,object>;

class NativeTests
{
    static int count;
    static void Ok(bool value,string msg)
    {
        if(!value)throw new Exception(msg);
        count++;Console.WriteLine("PASS "+msg);
    }
    static void Reject(Action a,string msg)
    {
        try{a();}catch(UserNotice){Ok(true,msg);return;}
        throw new Exception("Expected rejection "+msg);
    }
    static Fields Note(string text,string parent="")
    {
        return new Fields{
            ["term"]=text,["label"]="解释",["action"]="explain",["id"]=Guid.NewGuid().ToString(),["starred"]=false,
            ["parentId"]=parent,["rev"]=0,["created"]=Json.Now,["turns"]=new[]{new Fields{["answer"]="**回答** · "+text,["question"]=""}},
            ["source"]=new Fields{["app"]="obsidian.exe",["title"]="private-title",["url"]="private-url"},
            ["context"]=new Fields{["paragraph"]="上下文",["manual"]="额外补充"}
        };
    }
    static void Settings(string root)
    {
        var prefs=new Preferences(root);
        Ok(prefs.Context=="near"&&prefs.Hotkey=="Ctrl+Alt+J"&&!prefs.Paused&&prefs.SaveHistory&&!prefs.HasKey,"desktop defaults");
        Ok(prefs.CanRead("unused",false),"default allows desktop gestures");
        Ok(prefs.AllowEditing("notepad.exe")&&prefs.ChatBubbles,"automatic editors and chat selection by default");
        prefs.Patch(new Fields{["context"]="none",["autoEditors"]=false,["chatBubbles"]=false});
        var explicitPrefs=new Preferences(root);
        Ok(!explicitPrefs.AllowEditing("notepad.exe")&&!explicitPrefs.ChatBubbles&&explicitPrefs.Context=="none","honor explicitly restricted settings");
        prefs.Patch(new Fields{["context"]="near",["autoEditors"]=true,["chatBubbles"]=true});
        var cfg=new Fields{["base"]="https://example.test/path/v1/chat/completions/",["model"]="mock",["remember"]=true};
        const string demo="not-a-real-api-key+012345";
        prefs.Connection(cfg,demo);
        string path=Path.Combine(root,"preferences.json");
        string raw=File.ReadAllText(path,Encoding.UTF8);
        Ok(!raw.Contains(demo)&&!Json.Encode(prefs.Snapshot()).Contains(demo)&&prefs.HasKey,"DPAPI ciphertext and no key exposed to UI");
        var restored=new Preferences(root);
        Ok(restored.ResolveKey(restored.Root,"")==demo,"protected credential survives restart");
        Ok(restored.ResolveKey("https://example.test/alternate","")=="","changing the path invalidates the secret");
        cfg["base"]="https://example.test/new";
        Reject(()=>restored.Connection(cfg,""),"no silent use of old key for a new service");
        cfg["base"]="http://127.0.0.1:12345/v1";
        restored.Connection(cfg,"");
        Ok(!restored.HasKey&&!new Preferences(root).HasKey,"local endpoint gets no old key");
        cfg["remember"]=false;
        restored.Connection(cfg,demo);
        Ok(restored.HasKey&&!new Preferences(root).HasKey&&!File.ReadAllText(path).Contains(demo),"session secret stays in memory");
        restored.Forget();Ok(!restored.HasKey,"forget clears in-memory credential");
        foreach(var url in new[]{"http://example.org","https://name:password@example.org","ftp://localhost","http://localhost.bad","https://example.test/a?key=1","file:///a","https://e.test/#","http://[::ffff:7f00:1]"})
            Reject(()=>Preferences.Endpoint(url),"reject "+url);
        restored.Patch(new Fields{["extensionApps"]=new[]{"msedge.exe","CHROME"},["pausedApps"]=new[]{"Notes"},["editorApps"]=new[]{"Obsidian.EXE"}});
        Ok(!restored.CanRead("msedge.exe",false)&&restored.CanRead("msedge.exe",true)&&!restored.CanRead("chrome.exe",false),"browser coexistence keeps hotkey");
        Ok(!restored.CanRead("notes.exe",true)&&restored.Contains("editorApps","obsidian.exe"),"paused and editor overrides");
        restored.Patch(new Fields{["mode"]="manual"});
        Ok(!restored.CanRead("notepad.exe",false)&&restored.CanRead("notepad.exe",true),"hotkey only mode");
        restored.Patch(new Fields{["paused"]=true});
        Ok(!restored.CanRead("notepad.exe",true),"pause all includes hotkey");
        restored.TogglePause("notes.exe");
        Ok(!new Preferences(root).Contains("pausedApps","notes.exe"),"app resume persists");
        var custom=new Fields{["id"]="own-xyz",["name"]="从零推导",["prompt"]="推导 {{text}}"};
        restored.Patch(new Fields{["custom"]=new[]{custom}});
        Ok(restored.Actions().First().Value=="从零推导"&&new Preferences(root).Actions().Count()==1,"custom menu saved");
        Reject(()=>restored.Patch(new Fields{["base"]="http://localhost"}),"endpoint cannot be modified as ordinary preference");
        Reject(()=>Preferences.AppList(new[]{@"subfolder\notes.exe"}),"paths not valid in the app list");
    }
    static void Database(string folder)
    {
        var p=new Preferences(folder);p.Patch(new Fields{["saveHistory"]=true,["saveSource"]=true});
        string parent,child;
        using(var lib=new Library(folder))
        {
            var first=lib.Save(Note("协方差"),"write",p);
            parent=first.Str("id");
            Ok(first.Num("rev")==1&&first.Map("source").Count==1&&first.Map("source").Str("app")=="obsidian.exe","only process retained");
            var other=lib.Get(parent);
            var copy=lib.Get(parent);
            other["turns"]=other.Items("turns").Concat(new object[]{new Fields{["question"]="能举例吗",["answer"]="例子"}}).ToArray();
            lib.Save(other,"write",p);
            Reject(()=>lib.Save(copy,"write",p),"optimistic concurrency prevents lost replies");
            var branch=lib.Save(Note("相关系数",parent),"write",p);
            child=branch.Str("id");
            Ok(lib.Children(parent).Length==1,"child link");
            lib.Save(branch,"star",p);
            var query=new Fields{["search"]="举例",["app"]="obsidian.exe"};
            Ok(Json.Parse(Json.Encode(lib.Catalog(query))).Num("matched")==1,"search follow-up and app filter");
            string md=Path.Combine(folder,"export.md");
            Ok(lib.Export(query,md)==1&&File.ReadAllText(md).Contains("**追问**　能举例吗")&&!File.ReadAllText(md).Contains("相关系数"),"export filtered Markdown");
            lib.Delete(parent);
            Ok(lib.Get(parent)==null&&lib.Get(child).Str("parentId")=="","delete preserves child and removes dangling link");
            Reject(()=>lib.Save(other,"write",p),"deleted record cannot reappear via stale save");
            p.Patch(new Fields{["saveHistory"]=false});
            var privateNote=Note("不自动记录");
            Reject(()=>lib.Save(privateNote,"write",p),"disable auto save");
            var keep=lib.Save(privateNote,"starAndSave",p);
            Ok(keep.Flag("starred")&&lib.Save(keep,"write",p).Num("rev")==2,"explicitly starred follow-up retained");
            var partial=Note("中断");
            ((Fields)partial.Items("turns")[0])["partial"]=true;
            Reject(()=>lib.Save(partial,"starAndSave",p),"no interrupted answers in database");
            p.Patch(new Fields{["saveHistory"]=true,["saveSource"]=false});
            var noSource=lib.Save(Note("无来源"),"write",p);
            Ok(noSource.Map("source").Count==0,"source metadata can be disabled");
            lib.Clear(true);
            Ok(lib.Recent(250).Length==2&&lib.Get(child).Flag("starred"),"keep favorites during clear");
        }
        using(var lib=new Library(folder))
        {
            Ok(lib.Get(child).Str("term")=="相关系数","SQLite survives reopen");
            lib.Clear(false);
            Ok(lib.Recent(250).Length==0,"clear all");
            for(int i=0;i<65;i++)lib.Save(Note("分页记录"+i),"write",p);
            var page=Json.Parse(Json.Encode(lib.Catalog(new Fields{["limit"]=60,["offset"]=60})));
            Ok(page.Num("total")==65&&page.Num("matched")==65&&page.Items("items").Length==5,"paginated summary query");
            var end=Json.Parse(Json.Encode(lib.Catalog(new Fields{["limit"]=60,["offset"]=999,["search"]="分页记录"})));
            Ok(end.Num("offset")==60&&end.Items("items").Length==5,"search page after deletion");
            Ok(lib.Export(new Fields{["limit"]=60,["offset"]=60},Path.Combine(folder,"all-pages.md"))==65,"export all matching pages");
        }
    }
    static void BubbleSelection()
    {
        Ok(ChatSelection.Matches(new Source(IntPtr.Zero,0,"weixin.exe"))&&
           ChatSelection.Matches(new Source(IntPtr.Zero,0,"wechat.exe"))&&
           !ChatSelection.Matches(new Source(IntPtr.Zero,0,"notes.exe")),"chat fallback restricted to known applications");
        foreach(double scale in new[]{1d,1.25,1.5,2.0})
        {
            int D(int px)=>Win.Px(px,scale);
            var bubble=new Rectangle(D(36),D(8),D(108),D(36));
            var mark=new Rectangle(bubble.Left+D(40),D(17),D(28),D(19));
            int w=D(240),h=D(56);
            var frame=Enumerable.Repeat(0xf6f6f6,w*h).ToArray();
            void Fill(Rectangle box,int rgb)
            {
                for(int y=box.Top;y<box.Bottom;y++)
                for(int x=box.Left;x<box.Right;x++)frame[y*w+x]=rgb;
            }
            var pointer=new Point(mark.Right,mark.Top+D(9));
            Fill(bubble,0x9deaac);
            Ok(!ChatSelection.Locate(frame,w,h,pointer,scale,out _,out _),"unselected bubble at "+scale);
            Fill(mark,0x55c68c);
            Ok(ChatSelection.Locate(frame,w,h,pointer,scale,out var bounds,out var selected)&&bounds==bubble&&selected==mark&&
                ChatSelection.Resolve("甲乙丙丁戊己",bounds,selected,scale,out int line)=="丙丁"&&line==0,"selected run at "+scale);
            Fill(new Rectangle(mark.Right+D(2),mark.Y,D(10),mark.Height),0x3b8ecc);
            Ok(!ChatSelection.Locate(frame,w,h,pointer,scale,out _,out _),"ambiguous highlights rejected at "+scale);
        }
        var area=new Rectangle(12,8,108,56);
        var run=new Rectangle(52,36,28,20);
        Ok(ChatSelection.Resolve("甲乙丙丁戊己\n壹贰叁肆伍陆",area,run,1,out int second)=="叁肆"&&second==1,
            "map explicit line break without crossing messages");
        Ok(ChatSelection.Resolve("甲乙丙丁戊己",area,run,1,out _)=="","reject unmodelled automatic wrapping");
        Ok(ChatSelection.Resolve("甲乙\ufffc丁戊己",new Rectangle(12,8,108,36),new Rectangle(52,16,28,20),1,out _)=="","reject embedded object");
        Ok(ChatSelection.Resolve("ABC",new Rectangle(0,0,52,36),new Rectangle(12,8,28,20),1,out _)=="ABC","Latin abbreviation");
    }
    static void VisualChatTests()
    {
        // Artificial layout, no actual messages or screenshots.
        const int w=577,h=237;
        var box=new Rectangle(105,126,356,72);
        var mark=new Rectangle(269,143,56,38);
        var p=new Point(mark.Right,mark.Top+18);
        var data=new int[w*h];
        void Fill(Rectangle r,int c)
        {
            for(int y=r.Top;y<r.Bottom;y++)for(int x=r.Left;x<r.Right;x++)data[y*w+x]=c;
        }
        void Setup(int bg,int sel)
        {
            Fill(new Rectangle(0,0,w,h),0xf9f9f9);
            Fill(box,bg);
            Fill(mark,sel);
            for(int i=0;i<2;i++)
            {
                Fill(new Rectangle(mark.Left+9+i*28,mark.Top+8,5,22),0x262626);
                Fill(new Rectangle(mark.Left+4+i*28,mark.Top+15,19,4),0x262626);
            }
        }
        Setup(0xeeeeef,0xa0e2ca);
        Ok(ChatHighlight.Find(data,w,h,p,2,false)==mark,"group row with only a chat view");
        Ok(ChatHighlight.Find(data,w,h,new Point(297,162),2,true)==mark,"recheck centered on highlighted run");
        Ok(ChatHighlight.Find(data,w,h,new Point(mark.Left-2,162),2,true)==mark,"right-to-left mouse selection");
        Ok(ChatHighlight.Find(data,w,h,new Point(450,162),2,true).IsEmpty,"unrelated mark too far from release");
        Ok(ChatHighlight.Find(data,w,h,new Point(280,195),2,true).IsEmpty,"release on a different line");
        Ok(ChatSelection.RecoverRow("群成员\n甲乙丙丁戊己庚辛壬癸子",box,new[]{mark},2)=="己庚","sender header excluded from returned text");
        Ok(ChatSelection.RecoverRow("甲乙丙丁戊己庚辛壬癸子",box,new[]{mark},2)=="","no guessed label");
        Ok(ChatSelection.RecoverRow("群成员\n标题\n甲乙丙丁戊己庚辛壬癸子",box,new[]{mark},2)=="","ambiguous multiline label rejected");
        Setup(0xf9f9f9,0xa0e2ca);
        Ok(ChatHighlight.Find(data,w,h,p,2,false).IsEmpty,"generic Qt selection outside a message bubble");
        Setup(0xeeeeef,0xbdbdbd);
        Ok(ChatHighlight.Find(data,w,h,p,2,true).IsEmpty,"ignore a grey inline label");
        Setup(0xeeeeef,0xa0e2ca);
        Fill(mark,0xa0e2ca);
        Ok(ChatHighlight.Find(data,w,h,p,2,false).IsEmpty,"solid coloured rectangle without any ink");
        Setup(0xeeeeef,0xeeeeef);
        Ok(ChatHighlight.Find(data,w,h,p,2,false).IsEmpty,"plain text is not selected");
        Setup(0x99e69b,0x55c68c);
        Ok(ChatHighlight.Find(data,w,h,p,2,true)==mark,"outgoing bubble highlighted");
        Setup(0x99e69b,0x99e69b);
        Ok(ChatHighlight.Find(data,w,h,p,2,false).IsEmpty,"unselected green bubble rejected");
        Setup(0xeeeeef,0xa0e2ca);
        Fill(new Rectangle(269,143,3,38),0xf9f9f9);
        Ok(ChatHighlight.Find(data,w,h,p,2,true)!=mark,"reject unverified boundary");
        Ok(ChatHighlight.Find(data,w,h,new Point(-1,0),2,true).IsEmpty,"pointer is outside the strip");
        Ok(ChatHighlight.Find(data,w,h,p,0,true).IsEmpty,"invalid DPI scale rejected");
    }
    static void ChatGestures(string folder)
    {
        var settings=new Preferences(folder);
        var wx=new Source(IntPtr.Zero,0,"weixin.exe");
        var other=new Source(IntPtr.Zero,0,"notes.exe");
        Ok(InputController.PollInterval(wx,settings)==15&&InputController.PollInterval(other,settings)==33,"shorter polling only for automatic chat lookup");
        settings.Patch(new Fields{["paused"]=true});
        Ok(InputController.PollInterval(wx,settings)==33,"pause still applies to chat");
        settings.Patch(new Fields{["paused"]=false,["mode"]="manual"});
        Ok(InputController.PollInterval(wx,settings)==33&&!settings.CanRead(wx.App,false)&&settings.CanRead(wx.App,true),"manual lookup stays manual");
        settings.Patch(new Fields{["mode"]="button",["chatBubbles"]=false});
        Ok(InputController.PollInterval(wx,settings)==33,"no extra polling for disabled bubbles");
        settings.Patch(new Fields{["chatBubbles"]=true,["pausedApps"]=new[]{"Weixin.exe"}});
        Ok(InputController.PollInterval(wx,settings)==33&&!settings.CanRead(wx.App,true),"app pause also blocks the WeChat hotkey");
        settings.Patch(new Fields{["pausedApps"]=Array.Empty<string>()});
    }
    static void WrappedBubbles()
    {
        foreach(double scale in new[]{1d,1.25,1.5,2d})
        {
            int D(int n)=>Win.Px(n,scale);
            int em=D(14),pad=D(12),w=D(320),h=D(125),pitch=D(20),runH=D(19);
            var pixels=new int[w*h];
            var box=new Rectangle(D(20),D(29),em*6+2*pad,pitch*2+2*D(8));
            Rectangle Run(int n,int start,int length)=>new Rectangle(box.Left+pad+start*em,
                box.Top+D(8)+n*pitch+(pitch-runH)/2,em*length,runH);
            void Paint(Rectangle r,int color)
            {
                for(int y=r.Top;y<r.Bottom;y++)
                    for(int x=r.Left;x<r.Right;x++)pixels[y*w+x]=color;
            }
            void Draw(params Rectangle[] marks)
            {
                Paint(new Rectangle(0,0,w,h),0xf9f9f9);
                Paint(new Rectangle(box.Left,D(7),D(9),D(8)),0x707070);
                Paint(box,0xededed);
                foreach(var m in marks)
                {
                    Paint(m,0x9ccaff);
                    for(int x=m.Left+D(3);x<m.Right-D(3);x+=em)
                        Paint(new Rectangle(x,m.Top+D(4),D(2),D(10)),0x161616);
                }
            }
            const string msg="甲乙丙丁戊己\n庚辛壬癸";
            const string soft="甲乙丙丁戊己庚辛壬癸";
            string Read(string s,Rectangle run,int extra=0)
            {
                var p=new Point(run.Right+extra,run.Top+run.Height/2);
                if(!ChatSelection.LocateRows(pixels,w,h,p,scale,out var bounds,out var marks))return "";
                return ChatSelection.ResolveRows(s,bounds,marks,scale,out _);
            }
            var r1=Run(0,3,3);
            var r2=Run(1,0,2);
            var r3=Run(1,1,2);
            Draw();
            Ok(Read(msg,r1)=="","ignore header without highlight "+scale);
            Draw(r1);
            Ok(Read(msg,r1)=="丁戊己","group header "+scale);
            Ok(Read(msg,r1,D(30))=="丁戊己","short horizontal overshoot "+scale);
            Ok(Read(msg,r1,D(53))=="","distant pointer "+scale);
            Draw(r3);
            Ok(Read(soft,r3)=="辛壬","second visual line "+scale);
            Draw(r1,r2);
            Ok(Read(msg,r2)=="丁戊己\n庚辛","preserve explicit newline "+scale);
            Ok(Read(soft,r2)=="丁戊己庚辛","join soft wrap "+scale);
            Ok(Read(soft,r1)=="丁戊己庚辛","reverse drag "+scale);
            Ok(Read("甲乙丙丁戊己庚x壬癸",r1)=="","reject unknown mixed soft wrap "+scale);
            Draw(r1,r3);
            Ok(Read(msg,r3)==""&&Read(soft,r3)=="","disjoint rows "+scale);
            Draw(Run(0,1,2),r2);
            Ok(Read("甲甲甲甲甲甲\n庚辛壬癸",r2)=="","repeated text is not proof of boundary "+scale);
            Draw(Run(0,0,1),Run(0,4,2));
            Ok(Read(msg,r1)=="","two separate runs of the same colour "+scale);
            Draw(r2);
            Ok(!ChatSelection.LocateRows(pixels,w,h,new Point(-1,2),scale,out _,out _),"out of item pointer "+scale);
        }
    }
    static void Desktop()
    {
        foreach(var s in new[]{"sm20.exe","sm19.exe","SuperMemo.exe","SuperMemo 20.exe","KeePassXC.exe","Bitwarden.exe","1Password.exe","Dashlane.exe","CredentialUIBroker.exe","LogonUI.exe","ProtonPass.exe","拾义.exe"})
            Ok(Source.Protected(s,"Any"),"exclude "+s);
        Ok(Source.Protected("other.exe","TElWind")&&!Source.Protected("obsidian.exe","Chrome_WidgetWin_1"),"process and class exclusions");
        InputController.ParseKey("Ctrl+Alt+J",out var mask,out var vk);
        Ok(mask==0x4003&&vk==74,"Ctrl+Alt+J, no repeat");
        Reject(()=>InputController.ParseKey("Ctrl+Ctrl+X",out _,out _),"reject repeated modifier");
        Reject(()=>InputController.ParseKey("K",out _,out _),"reject unmodified key");
        int cases=0;
        foreach(var work in new[]{new Rectangle(-1920,-340,1920,1040),new Rectangle(0,0,1920,1032),new Rectangle(1920,0,2560,1390),new Rectangle(-780,-1200,780,1180)})
        foreach(var scale in new[]{1d,1.25,1.5,1.75,2.0,2.5})
        foreach(int x in new[]{work.Left,work.Left+work.Width/2,work.Right-50})
        foreach(int y in new[]{work.Top,work.Top+work.Height/2,work.Bottom-22})
        foreach(bool reader in new[]{false,true})
        {
            var r=Placement.Near(new Rectangle(x,y,40,20),new Size(Win.Px(reader?466:214,scale),Win.Px(reader?620:42,scale)),work,Win.Px(8,scale),reader);
            if(!work.Contains(r))throw new Exception("out of monitor "+r+" / "+work);
            cases++;
        }
        Ok(cases==432,"432 virtual monitor, corner and DPI placements");
        var origin=new Source(new IntPtr(123),7,"fixture");
        var A=new Selection{Source=origin,Text="熵",Identity="a",Anchor=new Rectangle(100,50,40,18)};
        var B=new Selection{Source=origin,Text="熵",Identity="a",Anchor=new Rectangle(126,50,14,18),LastGlyphOnly=true};
        Ok(A.Same(B),"legacy last glyph to full range");
        B.Anchor=new Rectangle(126,80,14,18);Ok(!A.Same(B),"reject scrolled selection");
        B.Anchor=A.Anchor;B.Identity="b";Ok(!A.Same(B),"reject replacement element");
        B.Identity=A.Identity;B.Text="量";Ok(!A.Same(B),"reject changed text");
        B.Text=A.Text;B.Context["paragraph"]="new";Ok(!A.Same(B),"reject changed context");
    }
    static void UpdateTests()
    {
        const string tag="https://github.com/William7j/shiyi-windows/releases/tag/v1.2.1";
        Ok(Updates.StableTag(new Uri(tag))=="v1.2.1","official release tag");
        foreach(string url in new[]{tag.Replace("github.com","example.com"),tag.Replace("William7j","Other"),
            tag.Replace("https","http"),tag+"-rc",tag+"?query",tag+"#fragment",tag+"/extra"})
        {
            bool denied=false;
            try{Updates.StableTag(new Uri(url));}catch(InvalidDataException){denied=true;}
            Ok(denied,"invalid release redirect rejected");
        }
        const long now=1800000000000L,day=86400000;
        Ok(Updates.ShouldCheck(now,0,0,true,false),"first automatic check");
        Ok(Updates.ShouldCheck(now,now-day,0,true,false),"daily interval reached");
        Ok(!Updates.ShouldCheck(now,now-day+1,0,true,false),"no repeated check in 24h");
        Ok(!Updates.ShouldCheck(now,0,0,false,false),"disabled");
        Ok(!Updates.ShouldCheck(now,0,0,true,true),"deduplicate concurrent checks");
        Ok(!Updates.ShouldCheck(now,0,now+1000,true,false),"respect rate limit");
        Ok(ReleaseInfo.ParseVersion("1.1.10")>ReleaseInfo.ParseVersion("1.1.9"),"numeric version order");
        foreach(string bad in new[]{"1.2","01.1.0","1.3.0-beta","abc","99999.1.1"})
        {
            bool rejected=false;
            try{ReleaseInfo.ParseVersion(bad);}catch(InvalidDataException){rejected=true;}
            Ok(rejected,"reject version "+bad);
        }
    }
    [STAThread]static void Main()
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        var temp=Path.Combine(Path.GetTempPath(),"Shiyi-NativeTests-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            UpdateTests();Desktop();BubbleSelection();WrappedBubbles();VisualChatTests();ChatGestures(temp);Settings(temp);Database(temp);
            Ok(Shortcut.Create(temp)&&File.Exists(Path.Combine(temp,"拾义.lnk")),"opt-in shortcut in isolated folder");
            Ok(!Shortcut.Create(temp),"existing shortcut preserved");
            Console.WriteLine("Native assertions: "+count);
        }
        finally
        {
            if(Path.GetDirectoryName(Path.GetFullPath(temp))==Path.GetTempPath().TrimEnd('\\')&&Path.GetFileName(temp).StartsWith("Shiyi-NativeTests-"))
                Directory.Delete(temp,true);
        }
    }
}
