using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Fields=System.Collections.Generic.Dictionary<string, object>;

namespace Shiyi
{
    // Windows ships this SQLite provider. No WebView profile or browser database is needed.
    sealed class Library : IDisposable
    {
        const string Dll="winsqlite3.dll";
        const int Row=100,Done=101;
        [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int sqlite3_open16(string filename,out IntPtr db);
        [DllImport(Dll)]static extern int sqlite3_close(IntPtr db);
        [DllImport(Dll)]static extern int sqlite3_busy_timeout(IntPtr db,int ms);
        [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int len,out IntPtr statement,IntPtr tail);
        [DllImport(Dll,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int sqlite3_bind_text16(IntPtr stmt,int index,string value,int len,IntPtr transient);
        [DllImport(Dll)]static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll)]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
        [DllImport(Dll)]static extern int sqlite3_column_bytes16(IntPtr stmt,int col);
        [DllImport(Dll)]static extern int sqlite3_finalize(IntPtr stmt);
        IntPtr db;
        internal Library(string folder)
        {
            Check(sqlite3_open16(Path.Combine(folder,"reading.sqlite3"),out db));
            Check(sqlite3_busy_timeout(db,1800));
            Execute("PRAGMA secure_delete=ON");
            Execute("CREATE TABLE IF NOT EXISTS notes(id TEXT PRIMARY KEY,parent TEXT NOT NULL,updated INTEGER NOT NULL,star INTEGER NOT NULL,body TEXT NOT NULL)");
            int schema=int.Parse(Query("PRAGMA user_version").Single());
            if(schema>1)throw new UserNotice("本机记录由更新的版本创建，请使用较新的拾义打开。");
            if(schema==0)Transaction(()=>
            {
                // Upgrade pre-release databases atomically; avoid loading complete
                // conversations when simply paging through the record list.
                Execute("ALTER TABLE notes ADD COLUMN app TEXT NOT NULL DEFAULT ''");
                Execute("ALTER TABLE notes ADD COLUMN brief TEXT NOT NULL DEFAULT '{}'");
                foreach(var row in Query("SELECT body FROM notes").ToArray())Put(Json.Parse(row));
                Execute("PRAGMA user_version=1");
                return true;
            });
            Execute("CREATE INDEX IF NOT EXISTS app_time ON notes(app,updated DESC)");
            Execute("CREATE INDEX IF NOT EXISTS last_read ON notes(updated DESC)");
            Execute("CREATE INDEX IF NOT EXISTS branches ON notes(parent)");
        }
        static void Check(int code)
        {
            if(code!=0)throw new UserNotice("本机阅读记录读写失败，错误码 "+code+"。请检查目录权限和可用空间。");
        }
        IEnumerable<string> Query(string sql,params string[] args)
        {
            Check(sqlite3_prepare16_v2(db,sql,-1,out var stmt,IntPtr.Zero));
            try
            {
                for(int i=0;i<args.Length;i++)
                    Check(sqlite3_bind_text16(stmt,i+1,args[i],-1,new IntPtr(-1)));
                while(true)
                {
                    int result=sqlite3_step(stmt);
                    if(result==Done)yield break;
                    if(result!=Row)Check(result);
                    var p=sqlite3_column_text16(stmt,0);
                    yield return p==IntPtr.Zero?"":Marshal.PtrToStringUni(p,sqlite3_column_bytes16(stmt,0)/2);
                }
            }
            finally{sqlite3_finalize(stmt);}
        }
        void Execute(string sql,params string[] args){foreach(var _ in Query(sql,args)){}}
        T Transaction<T>(Func<T> action)
        {
            Execute("BEGIN IMMEDIATE");
            try{T value=action();Execute("COMMIT");return value;}
            catch{Execute("ROLLBACK");throw;}
        }
        internal Fields Get(string id)
        {
            var json=Query("SELECT body FROM notes WHERE id=?",id).FirstOrDefault();
            return json==null?null:Json.Parse(json);
        }
        static IEnumerable<Fields> Turns(Fields n)=>n.Items("turns").OfType<Fields>();
        static object Brief(Fields n)
        {
            string intro=Turns(n).FirstOrDefault().Str("answer");
            if(intro.Length>220)intro=intro.Substring(0,char.IsLowSurrogate(intro[220])?219:220);
            return new{id=n.Str("id"),term=n.Str("term"),other=n.Str("other"),label=n.Str("label"),
                source=n.Map("source"),updated=n.Value("updated"),starred=n.Flag("starred"),intro};
        }
        internal object[] Recent(int limit) =>
            Query("SELECT body FROM notes ORDER BY updated DESC LIMIT ?",Placement.Clamp(limit,1,250).ToString())
            .Select(Json.Parse).Select(n=>(object)new{term=n.Str("term"),other=n.Str("other"),context=n.Map("context"),starred=n.Flag("starred")}).ToArray();
        internal object[] Children(string id)=>Query("SELECT brief FROM notes WHERE parent=? ORDER BY updated DESC",id).Select(Json.Parse).ToArray();
        static bool Matches(Fields n,string q)
        {
            if(q.Length==0)return true;
            bool Has(string v) => v.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
            return Has(n.Str("term"))||Has(n.Str("other"))||Has(n.Str("label"))||Has(n.Map("source").Str("app"))||
                Has(n.Map("context").Str("paragraph"))||Turns(n).Any(t=>Has(t.Str("question"))||Has(t.Str("answer")));
        }
        IEnumerable<Fields> Filter(Fields query)
        {
            string q=query.Str("search").Trim(),app=query.Str("app");
            bool stars=query.Flag("stars");
            return Query("SELECT body FROM notes "+(stars?"WHERE star=1 ":"")+"ORDER BY updated DESC,id")
                .Select(Json.Parse).Where(n=>(app==""||app==n.Map("source").Str("app"))&&Matches(n,q));
        }
        internal object Catalog(Fields query)
        {
            var apps=Query("SELECT DISTINCT app FROM notes WHERE app<>'' ORDER BY app COLLATE NOCASE").ToArray();
            int total=int.Parse(Query("SELECT COUNT(*) FROM notes").Single());
            int limit=Placement.Clamp(query.Num("limit",60),1,100);
            int offset=Math.Max(0,query.Num("offset"));
            var items=new List<object>();
            int matched;
            if(string.IsNullOrWhiteSpace(query.Str("search")))
            {
                string filter=" WHERE 1=1"+(query.Flag("stars")?" AND star=1":"");
                var values=new List<string>();
                if(query.Str("app")!=""){filter+=" AND app=?";values.Add(query.Str("app"));}
                matched=int.Parse(Query("SELECT COUNT(*) FROM notes"+filter,values.ToArray()).Single());
                if(offset>=matched)offset=Math.Max(0,(matched-1)/limit*limit);
                values.Add(limit.ToString());values.Add(offset.ToString());
                items.AddRange(Query("SELECT brief FROM notes"+filter+" ORDER BY updated DESC,id LIMIT ? OFFSET ?",values.ToArray()).Select(Json.Parse));
            }
            else
            {
                matched=0;
                foreach(var n in Filter(query))
                {
                    if(matched++<offset)continue;
                    if(items.Count<limit)items.Add(Brief(n));
                }
                if(offset>=matched && offset>0)
                {
                    query["offset"]=Math.Max(0,(matched-1)/limit*limit);
                    return Catalog(query);
                }
            }
            return new{items,apps,total,matched,offset};
        }
        void Put(Fields note)
        {
            string body=Json.Encode(note);
            if(body.Length>8000000)throw new UserNotice("单条对话过长。请先复制回答，再开始新的解释。");
            Execute("INSERT OR REPLACE INTO notes(id,parent,updated,star,body,app,brief) VALUES(?,?,?,?,?,?,?)",
                note.Str("id"),note.Str("parentId"),Convert.ToString(note["updated"],CultureInfo.InvariantCulture),note.Flag("starred")?"1":"0",body,note.Map("source").Str("app"),Json.Encode(Brief(note)));
        }
        internal Fields Save(Fields note,string op,Preferences prefs)
        {
            string id=note.Str("id");
            if(!Guid.TryParse(id,out _))throw new UserNotice("无效的阅读记录。");
            return Transaction(()=>
            {
                var prior=Get(id);
                if(prior==null && (note.Num("rev")!=0||op=="star"))throw new UserNotice("这条记录已删除，请重新发起解释。");
                if(op=="star")
                {
                    prior["starred"]=!prior.Flag("starred");Put(prior);return prior;
                }
                if(prior!=null && prior.Num("rev")!=note.Num("rev"))
                    throw new UserNotice("其他窗口已更新这条记录。请先复制本次回答，再重新打开记录。");
                var turns=Turns(note).ToArray();
                if(turns.Length==0||turns.Any(t=>string.IsNullOrWhiteSpace(t.Str("answer"))||t.Flag("partial")))
                    throw new UserNotice("只有完整回答才能保存。");
                bool star=op=="starAndSave" || (prior?.Flag("starred")??false);
                if(!prefs.SaveHistory&&!star)throw new UserNotice("自动记录已关闭，可主动收藏这次回答。");
                note["starred"]=star;
                note["rev"]=(prior?.Num("rev")??0)+1;
                note["updated"]=Json.Now;
                if(!prefs.SaveSource)note["source"]=new Fields();
                else note["source"]=new Fields{["app"]=note.Map("source").Str("app")};
                string parent=note.Str("parentId");
                if(parent==id||parent.Length>0&&Get(parent)==null)note["parentId"]="";
                Put(note);
                return note;
            });
        }
        void Detach(Fields note)
        {
            note["parentId"]="";note["rev"]=note.Num("rev")+1;Put(note);
        }
        internal bool Delete(string id)
        {
            return Transaction(()=>
            {
                Execute("DELETE FROM notes WHERE id=?",id);
                foreach(var row in Query("SELECT body FROM notes WHERE parent=?",id).ToArray())Detach(Json.Parse(row));
                return true;
            });
        }
        internal bool Clear(bool keepStars)
        {
            return Transaction(()=>
            {
                if(!keepStars)Execute("DELETE FROM notes");
                else
                {
                    Execute("DELETE FROM notes WHERE star=0");
                    foreach(var row in Query("SELECT body FROM notes WHERE parent<>'' AND parent NOT IN (SELECT id FROM notes)").ToArray())
                        Detach(Json.Parse(row));
                }
                return true;
            });
        }
        internal int Export(Fields query,string file)
        {
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            int count=0;
            try
            {
                using(var output=new StreamWriter(tmp,false,new UTF8Encoding(false)))
                {
                    output.WriteLine("# 拾义 · 阅读记录\n");
                    foreach(var n in Filter(query))
                    {
                        if(count++>0)output.WriteLine("\n---\n");
                        string header=n.Str("term")+(n.Str("other").Length>0?" · "+n.Str("other"):"");
                        output.WriteLine("## "+header.Replace('\n',' ').Replace('\r',' ')+"\n");
                        var date=DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(n["created"])).ToLocalTime();
                        var app=n.Map("source").Str("app");
                        output.WriteLine("*"+date.ToString("yyyy-MM-dd HH:mm")+" · "+n.Str("label")+
                            (app.Length>0?" · "+app:"")+(n.Flag("starred")?" · 已收藏":"")+"*\n");
                        foreach(string k in new[]{"parent","heading","before","paragraph","after","manual"})
                        {
                            var paragraph=n.Map("context").Str(k);
                            if(paragraph.Length>0)output.WriteLine("> "+paragraph.Replace("\n","\n> ")+"\n");
                        }
                        foreach(var t in Turns(n))
                        {
                            if(t.Str("question").Length>0)output.WriteLine("**"+(n.Str("action")=="direct"&&t==Turns(n).First()?"问题":"追问")+"**　"+t.Str("question")+"\n");
                            output.WriteLine(t.Str("answer")+"\n");
                        }
                    }
                }
                if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
            return count;
        }
        public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
    }
}
