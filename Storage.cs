using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class Expense {
    public string id {get;set;}
    public string d {get;set;}
    public string t {get;set;}
    public int c {get;set;}
    public int n {get;set;}
    public string time {get;set;}
    public bool Same(Expense e){
        return id==e.id && d==e.d && t==e.t && n==e.n && c==e.c && time==e.time;
    }
}
public sealed class Book {
    public int version {get;set;}
    public List<Expense> rows {get;set;}
    public Book Check(){
        if(version!=1||rows==null||rows.Count>100000)throw new InvalidDataException("账本版本或笔数无效。");
        var ids=new HashSet<string>();
        foreach(var e in rows){
            DateTime date;
            if(e==null||!Regex.IsMatch(e.id??"",@"\A[a-zA-Z0-9_-]{1,64}\z")||!ids.Add(e.id)||
                String.IsNullOrWhiteSpace(e.t)||e.t.Length>60||e.t.Contains("\0")||
                e.n<1||e.n>999999999||e.c<0||e.c>8||
                !Regex.IsMatch(e.time??"",@"\A([01]\d|2[0-3]):[0-5]\d\z")||
                !DateTime.TryParseExact(e.d,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)||
                date.Year<1900||date.Year>2199)throw new InvalidDataException("账本记录未通过校验，已停止写入。");
        }
        return this;
    }
    public bool Same(Book b){return b.rows.Count==rows.Count&&rows.Zip(b.rows,(x,y)=>x.Same(y)).All(x=>x);}
}

// Use the system SQLite library. All values are bound parameters, never SQL fragments.
sealed class Database : IDisposable {
    const string Lib="winsqlite3.dll";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int len,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int sqlite3_bind_text16(IntPtr stmt,int idx,string text,int len,IntPtr free);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_int(IntPtr stmt,int idx,int val);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text16(IntPtr stmt,int idx);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_int(IntPtr stmt,int idx);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_reset(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
    IntPtr db;
    public Database(string path,bool create=false){
        int rc=sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,create?6:2,IntPtr.Zero);
        if(rc!=0){Dispose();throw new IOException("无法打开 SQLite 账本，请检查磁盘和目录权限。");}
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
    void Check(int code){if(code!=0)throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));}
    IntPtr Statement(string sql){
        IntPtr s;Check(sqlite3_prepare16_v2(db,sql,-1,out s,IntPtr.Zero));return s;
    }
    void Bind(IntPtr s,int idx,string val){Check(sqlite3_bind_text16(s,idx,val,-1,new IntPtr(-1)));}
    string Text(IntPtr s,int i){return Marshal.PtrToStringUni(sqlite3_column_text16(s,i));}
    bool Step(IntPtr s){int code=sqlite3_step(s);if(code==100)return true;if(code!=101)Check(code);return false;}
    void Exec(string sql,params string[] args){
        var s=Statement(sql);
        try{for(int i=0;i<args.Length;i++)Bind(s,i+1,args[i]);while(Step(s)){}}
        finally{sqlite3_finalize(s);}
    }
    string Scalar(string sql){
        var s=Statement(sql);
        try{return Step(s)?Text(s,0):null;}finally{sqlite3_finalize(s);}
    }
    public Book Read(string identity,out string revision){
        Exec("BEGIN");
        if(Scalar("PRAGMA quick_check")!="ok"||Scalar("SELECT identity FROM metadata")!=identity)
            throw new InvalidDataException("数据库身份或完整性校验失败。");
        revision=Scalar("SELECT revision FROM metadata");
        var b=new Book{version=1,rows=new List<Expense>()};
        var s=Statement("SELECT id,day,title,cents,category,clock FROM expenses ORDER BY position");
        try{while(Step(s))b.rows.Add(new Expense{id=Text(s,0),d=Text(s,1),t=Text(s,2),n=sqlite3_column_int(s,3),c=sqlite3_column_int(s,4),time=Text(s,5)});}
        finally{sqlite3_finalize(s);}
        Exec("COMMIT");return b.Check();
    }
    public string Write(string identity,string expected,Book old,Book next){
        Exec("PRAGMA synchronous=FULL");
        Exec("BEGIN IMMEDIATE");
        string revision=Guid.NewGuid().ToString("N");
        try{
            if(old==null){
                Exec("CREATE TABLE metadata(identity TEXT NOT NULL,revision TEXT NOT NULL)");
                Exec("INSERT INTO metadata VALUES(?,?)",identity,revision);
                Exec("CREATE TABLE expenses(id TEXT PRIMARY KEY,day TEXT NOT NULL,title TEXT NOT NULL,cents INTEGER NOT NULL CHECK(cents>0),category INTEGER NOT NULL,clock TEXT NOT NULL,position INTEGER NOT NULL)");
                Exec("CREATE INDEX expense_day ON expenses(day,category)");
                Exec("PRAGMA user_version=1");
            }else{
                if(Scalar("SELECT identity FROM metadata")!=identity||Scalar("SELECT revision FROM metadata")!=expected)
                    throw new IOException("账本已在其他位置修改，请重新启动后再试。");
                Exec("UPDATE metadata SET revision=?",revision);
                var keep=new HashSet<string>(next.rows.Select(x=>x.id));
                foreach(var e in old.rows)if(!keep.Contains(e.id))Exec("DELETE FROM expenses WHERE id=?",e.id);
            }
            var s=Statement("INSERT OR REPLACE INTO expenses VALUES(?,?,?,?,?,?,?)");
            try{
                for(int i=0;i<next.rows.Count;i++){
                    Expense e=next.rows[i];
                    if(old!=null&&i<old.rows.Count&&e.Same(old.rows[i]))continue;
                    Bind(s,1,e.id);Bind(s,2,e.d);Bind(s,3,e.t);Check(sqlite3_bind_int(s,4,e.n));
                    Check(sqlite3_bind_int(s,5,e.c));Bind(s,6,e.time);Check(sqlite3_bind_int(s,7,i));
                    Step(s);Check(sqlite3_reset(s));
                }
            }finally{sqlite3_finalize(s);}
            Exec("COMMIT");return revision;
        }catch{try{Exec("ROLLBACK");}catch{}throw;}
    }
}

public sealed class Paths {
    public string data {get;set;}
    public string backup {get;set;}
    public string identity {get;set;}
    public string legacyHash {get;set;}
}
sealed class Storage {
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=128*1024*1024};
    readonly string root;
    string Settings {get{return Path.Combine(root,"storage-v2.json");}}
    string Original {get{return Path.Combine(root,"data","ledger.json");}}
    string LatestFile {get{return Path.Combine(Config.data,"ledger.sqlite3");}}
    public Paths Config{get;private set;}
    public Book Current{get;private set;}
    public string Warning="",Info="";
    string revision;
    public string Payload {get{return json.Serialize(Current);}}
    static string Stamp(){return DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff");}
    static void Atomic(string path,string value){
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        byte[] content=new UTF8Encoding(false,true).GetBytes(value);
        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            stream.Write(content,0,content.Length);stream.Flush(true);
        }
        if(File.Exists(path))File.Replace(tmp,path,null);
        else File.Move(tmp,path);
    }
    static string Hash(string text){
        using(var h=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(text)));
    }
    void Persist(Paths config){Atomic(Settings,json.Serialize(config));Config=config;}
    Paths Clone(){return json.Deserialize<Paths>(json.Serialize(Config));}
    public Storage(string basePath){
        root=basePath;
        if(File.Exists(Settings)){
            Config=json.Deserialize<Paths>(File.ReadAllText(Settings));
            if(!File.Exists(LatestFile))throw new IOException("原账本不可用。请接回磁盘或恢复原路径，程序不会创建空账本。\n"+LatestFile);
            using(var db=new Database(LatestFile))Current=db.Read(Config.identity,out revision);
            if(File.Exists(Original)&&Hash(File.ReadAllText(Original))!=Config.legacyHash)
                Info="旧版 JSON 在迁移后有变动。本次只读取 SQLite，请核对旧版的新增账单。";
        }else{
            string path=Path.Combine(root,"data");
            Directory.CreateDirectory(path);
            if(File.Exists(Path.Combine(path,"ledger.sqlite3")))throw new IOException("检测到已有数据库，配置文件缺失。已停止以免覆盖数据。");
            bool legacy=File.Exists(Original);
            string raw=legacy?File.ReadAllText(Original):"{\"version\":1,\"rows\":[]}";
            Current=json.Deserialize<Book>(raw).Check();
            if(legacy)Atomic(Path.Combine(path,"before-migration-"+Stamp()+".json"),raw);
            var config=new Paths{data=path,identity=Guid.NewGuid().ToString("N"),legacyHash=Hash(raw)};
            Switch(config);
            if(legacy)Info="已迁移 "+Current.rows.Count+" 笔支出到 SQLite。旧 JSON 已保留，请从现在起只使用新版。";
        }
        Backup();
    }
    void Switch(Paths config){
        string path=Path.Combine(config.data,"ledger.sqlite3"),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        if(File.Exists(path))throw new IOException("目标目录已有账本，请选择新的空文件夹。");
        string rev;
        using(var db=new Database(temp,true))db.Write(config.identity,null,null,Current);
        using(var db=new Database(temp))if(!db.Read(config.identity,out rev).Same(Current))throw new IOException("复制后逐笔校验失败，原账本保留。");
        File.Move(temp,path);
        try{Persist(config);}catch{File.Move(path,temp);throw;}
        revision=rev;
    }
    public void ChangeFolder(string dir){
        if(!Directory.Exists(dir))throw new IOException("目标文件夹不可用。");
        var next=Clone();next.data=Path.GetFullPath(dir);
        if(String.Equals(next.data,Config.data,StringComparison.OrdinalIgnoreCase))return;
        if(File.Exists(Path.Combine(next.data,"ledger.json")))throw new IOException("目标文件夹中有其他账本，请换一个文件夹。");
        string rev;using(var db=new Database(LatestFile))
            if(!db.Read(Config.identity,out rev).Same(Current)||rev!=revision)throw new IOException("旧账本有变化，请重新打开程序。");
        Switch(next);Backup();
    }
    string BackupPath(Paths cfg){return Path.Combine(cfg.backup,"LiziLedger-"+cfg.identity.Substring(0,12));}
    void CopyBackup(Paths cfg){
        string sub=BackupPath(cfg);
        if(!Directory.Exists(sub))throw new IOException("备份盘未连接或备份文件夹不可用。");
        Atomic(Path.Combine(sub,"ledger-"+DateTime.Today.ToString("yyyy-MM-dd")+".json"),Payload);
    }
    public void SetBackup(string dir){
        var next=Clone();next.backup=dir;
        if(!String.IsNullOrEmpty(dir)){
            if(!Directory.Exists(dir))throw new IOException("备份目录不存在。");
            Directory.CreateDirectory(BackupPath(next));CopyBackup(next);
        }
        Persist(next);Warning="";
    }
    public void Backup(){
        Warning="";
        if(String.IsNullOrEmpty(Config.backup))return;
        try{CopyBackup(Config);}catch(Exception ex){Warning="自动备份未成功，主账本仍可用。"+ex.Message;}
    }
    public string BackupFolder{get{return String.IsNullOrEmpty(Config.backup)?"":BackupPath(Config);}}
    public void Save(string payload,string action){
        Book next=json.Deserialize<Book>(payload).Check();
        if(!File.Exists(LatestFile))throw new IOException("账本磁盘未连接或数据库已移走。");
        var before=Payload;
        if(action=="import"||action=="restore")Atomic(Path.Combine(Config.data,"before-"+action+"-"+Stamp()+".json"),before);
        string day=Path.Combine(Config.data,"daily-"+DateTime.Today.DayOfWeek+".json");
        if(!File.Exists(day)||File.GetLastWriteTime(day).Date!=DateTime.Today)Atomic(day,before);
        Atomic(Path.Combine(Config.data,"previous.json"),before);
        using(var db=new Database(LatestFile))revision=db.Write(Config.identity,revision,Current,next);
        Current=next;Backup();
    }
}


#if TEST
static class StorageTests {
    static void Assert(bool value){if(!value)throw new Exception("Storage test failed");}
    public static void Run(string sandbox){
        string root=Path.Combine(sandbox,"storage-check"),data=Path.Combine(root,"data"),other=Path.Combine(root,"新目录"),backup=Path.Combine(root,"backup");
        foreach(var path in new[]{data,other,backup})Directory.CreateDirectory(path);
        string legacy=Path.Combine(data,"ledger.json");
        var book=new Book{version=1,rows=new List<Expense>()};
        for(int i=0;i<600;i++)book.rows.Add(new Expense{id="n"+i,t="午餐 ' "+i,d="2024-02-29",time="12:20",c=0,n=310+i});
        var json=new JavaScriptSerializer();string original=json.Serialize(book);
        File.WriteAllText(legacy,original);
        var s=new Storage(root);
        Assert(s.Current.Same(book)&&File.ReadAllText(legacy)==original);
        s.SetBackup(backup);s.ChangeFolder(other);
        Assert(File.Exists(Path.Combine(data,"ledger.sqlite3"))&&new Storage(root).Current.Same(book));
        string sub=s.BackupFolder;
        Directory.Move(sub,sub+"-off");
        book.rows.RemoveAt(17);book.rows[24].n=8;
        s.Save(json.Serialize(book),"import");
        Assert(s.Warning!=""&&new Storage(root).Current.Same(book));
        Directory.Move(sub+"-off",sub);s.Backup();
        Assert(s.Warning==""&&json.Deserialize<Book>(File.ReadAllText(Directory.GetFiles(sub,"*.json").Single())).Same(book));
        try{s.ChangeFolder(data);throw new Exception("Overwrote existing book");}catch(IOException){}
        try{s.Save("{\"version\":1,\"rows\":[{}]}","save");throw new Exception("Invalid row accepted");}catch(InvalidDataException){}
        Directory.Move(other,other+"-off");
        try{new Storage(root);throw new Exception("Missing drive accepted");}catch(IOException){}
        Directory.Move(other+"-off",other);
        Assert(new Storage(root).Current.Same(book)&&File.ReadAllText(legacy)==original);
    }
}
#endif
