using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Program {
#if TEST
    public static string Dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sandbox");
#else
    public static string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LiziLedger");
#endif
    [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibrary(string full);
    public static byte[] Resource(string name) {
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
    }
    static Assembly Resolve(object sender,ResolveEventArgs a){
        string n=new AssemblyName(a.Name).Name;
        if(n=="Microsoft.Web.WebView2.Core"||n=="Microsoft.Web.WebView2.WinForms")return Assembly.Load(Resource(n));
        return null;
    }
    public static void Fail(Exception ex){
#if TEST
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"failure.txt"),ex.ToString());Environment.Exit(1);
#else
        MessageBox.Show("未能打开账本。请检查数据位置和 WebView2 运行环境。\n"+ex.Message,"栗子记账 · 无法启动",MessageBoxButtons.OK,MessageBoxIcon.Error);
#endif
    }
    [STAThread] static void Main(string[] args){
        try{
            try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
#if !TEST
            Desktop.SetCurrentProcessExplicitAppUserModelID(Desktop.Id);
            if(args.Length==1&&args[0]=="--install"){Desktop.Install();return;}
#endif
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Directory.CreateDirectory(Dir);
            using(var guard=new FileStream(Path.Combine(Dir,"session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                AppDomain.CurrentDomain.AssemblyResolve+=Resolve;
                var folder=Path.Combine(Dir,"sdk-4402");
                Directory.CreateDirectory(folder);
                string dll=Path.Combine(folder,"WebView2Loader.dll");
                var data=Resource("loader");
                if(!File.Exists(dll)||!System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(dll),data))File.WriteAllBytes(dll,data);
                if(LoadLibrary(dll)==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                Run();
            }
        }catch(IOException ex){
            if((ex.HResult&65535)==32) MessageBox.Show("账本已经打开，请切换到栗子记账窗口。","栗子记账");else Fail(ex);
        }catch(Exception ex){Fail(ex);}
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(){Application.Run(new Ledger());}
}
class Ledger:Form{
    readonly WebView2 view=new WebView2();
    Storage storage;
    string folder {get{return storage.Config.data;}}
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=128*1024*1024};
    bool ready;
    public Ledger(){
        Text="栗子记账   "+Desktop.Version;BackColor=Color.FromArgb(245,247,244);
        StartPosition=FormStartPosition.CenterScreen;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var screen=Screen.PrimaryScreen.WorkingArea;float dpi;using(var g=Graphics.FromHwnd(IntPtr.Zero))dpi=g.DpiX/96f;
        MinimumSize=new Size(Math.Min((int)(800*dpi),screen.Width),Math.Min((int)(585*dpi),screen.Height));
        Size=new Size(Math.Min((int)(1280*dpi),screen.Width-20),Math.Min((int)(898*dpi),screen.Height-24));
#if TEST
        ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Location=new Point(-5000,0);
        ClientSize=new Size((int)(1220*dpi),(int)(1080*dpi));
#endif
        view.Dock=DockStyle.Fill;view.DefaultBackgroundColor=BackColor;Controls.Add(view);
        Shown+=Init;
    }
    async void Init(object sender,EventArgs args){
        try{
            storage=new Storage(Program.Dir);
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.Dir,"web"));
            await view.EnsureCoreWebView2Async(env);
            var w=view.CoreWebView2;
            w.Settings.AreDevToolsEnabled=false;w.Settings.AreDefaultContextMenusEnabled=false;
            w.Settings.IsStatusBarEnabled=false;w.Settings.IsZoomControlEnabled=false;
            w.Settings.AreBrowserAcceleratorKeysEnabled=false;
            w.Settings.IsPasswordAutosaveEnabled=false;w.Settings.IsGeneralAutofillEnabled=false;
            view.AllowExternalDrop=false;
            w.NavigationStarting+=(o,e)=>{if(!(e.Uri=="about:blank"||e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase)))e.Cancel=true;};
            w.NewWindowRequested+=(o,e)=>e.Handled=true;
            w.WebMessageReceived+=MessageReceived;
#if TEST
            w.NavigationCompleted+=async(o,e)=>{await Task.Delay(1200);if(!ready)Program.Fail(new Exception("Navigation "+e.IsSuccess+" "+e.WebErrorStatus+" "+await view.ExecuteScriptAsync("document.body.innerText.slice(0,200)")));};
#endif
            w.NavigateToString(Encoding.UTF8.GetString(Program.Resource("app")));
        }catch(Exception ex){Program.Fail(ex);Close();}
    }
    void Send(string kind,string payload=""){
        view.CoreWebView2.PostWebMessageAsString(json.Serialize(new{kind,payload}));
    }
    void Status(string kind){
        Send(kind,json.Serialize(new{folder,backup=storage.BackupFolder,warning=storage.Warning,info=storage.Info,version=Desktop.Version}));
    }
    void Choose(bool backup){
        using(var picker=new FolderBrowserDialog()){
            picker.Description=backup?"选择另一块磁盘的备份目录。程序会新建专属子目录。":"选择新的账本目录。复制并逐笔核对后切换，保留原文件。";
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            string dir=picker.SelectedPath;
            if(backup){
                string warning=String.Equals(Path.GetPathRoot(dir),Path.GetPathRoot(folder),StringComparison.OrdinalIgnoreCase)?"与账本同盘，建议选另一块硬盘。\n":"";
                if(MessageBox.Show(this,warning+"将未加密的 JSON 备份保存在\n"+dir+"\n确定启用自动备份？","自动备份",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                storage.SetBackup(dir);
            }else{
                if(MessageBox.Show(this,"将 "+storage.Current.rows.Count+" 笔账单复制到\n"+dir+"\n成功后新版将从这里读写。原数据库保留。","更改存储位置",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                storage.ChangeFolder(dir);
            }
            Status("settings");
        }
    }
    void MessageReceived(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        try{
            var req=json.Deserialize<System.Collections.Generic.Dictionary<string,string>>(e.TryGetWebMessageAsString());
            string a=req["action"],p=req["payload"];
            if(a=="init"){
                Status("status");Send("init",storage.Payload);
            }else if(a=="ready"){
                ready=true;
#if TEST
                Tests();
#endif
            }else if(ready){
                if(a=="save"||a=="import"||a=="restore"){
                    storage.Save(p,a);Send("ok");Status("status");
                }
                if(a=="openFolder"||a=="openBackup"){
                    string path=a=="openFolder"?folder:storage.BackupFolder;
                    if(!Directory.Exists(path))throw new DirectoryNotFoundException("请选择可用的目录。");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe","\""+path+"\""){UseShellExecute=false});
                }
                if(a=="changeFolder"||a=="changeBackup")Choose(a=="changeBackup");
                if(a=="disableBackup"){storage.SetBackup(null);Status("settings");}
                if(a=="retryBackup"){storage.Backup();Status("settings");}
                if(a=="install"){Desktop.Install();Send("installed");}
                if(a=="notices")Send("notices",Encoding.UTF8.GetString(Program.Resource("license"))+"\n"+Encoding.UTF8.GetString(Program.Resource("notice")));
                if(a=="backup"||a=="csv"){
                    bool csv=a=="csv";
                    using(var d=new SaveFileDialog()){
                        d.Filter=csv?"CSV 表格|*.csv":"栗子记账备份|*.json";
                        d.FileName=(csv?"栗子记账-明细-":"栗子记账-备份-")+DateTime.Now.ToString("yyyyMMdd-HHmmss");
                        if(d.ShowDialog(this)==DialogResult.OK){
                            if(String.Equals(Path.GetDirectoryName(d.FileName),folder,StringComparison.OrdinalIgnoreCase)||String.Equals(Path.GetExtension(d.FileName),".sqlite3",StringComparison.OrdinalIgnoreCase)||String.Equals(Path.GetFullPath(d.FileName),Path.Combine(Program.Dir,"data","ledger.json"),StringComparison.OrdinalIgnoreCase))throw new Exception("请将备份保存到程序数据目录以外的位置。");
                            if(!String.Equals(Path.GetExtension(d.FileName),csv?".csv":".json",StringComparison.OrdinalIgnoreCase))throw new Exception("请使用对应的文件扩展名。");
                            File.WriteAllText(d.FileName,p,new UTF8Encoding(csv));Send("exported");
                        }
                    }
                }
                if(a=="load"){
                    using(var d=new OpenFileDialog()){
                        d.Filter="栗子记账备份|*.json";
                        if(d.ShowDialog(this)==DialogResult.OK){
                            if(new FileInfo(d.FileName).Length>50*1024*1024)throw new Exception("备份文件过大。");
                            Send("preview",File.ReadAllText(d.FileName));
                        }
                    }
                }
            }
        }catch(Exception ex){if(!ready){Program.Fail(ex);Close();}else Send("error","文件操作失败，"+ex.Message);}
    }
#if TEST
    async Task<string> Eval(string expr){return await view.ExecuteScriptAsync(expr);}
    async Task Snapshot(string n){
        await Task.Delay(350);
        using(var file=File.Create(Path.Combine(Program.Dir,n+".png")))await view.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
    }
    async void Tests(){
        try{
            StorageTests.Run(Program.Dir);string test=Encoding.UTF8.GetString(Program.Resource("test"));
            foreach(string raw in test.Split('\n')){
                string line=raw.Trim();if(line=="")continue;
                if(line.StartsWith("@")){
                    string u=json.Deserialize<string>(await Eval("window.png"));
                    File.WriteAllBytes(Path.Combine(Program.Dir,line.Substring(1)+".png"),Convert.FromBase64String(u.Split(',')[1]));
                }
                else if(System.Text.RegularExpressions.Regex.IsMatch(line,@"^![a-zA-Z]+$"))await Snapshot(line.Substring(1));
                else if(line.StartsWith("~")){int x=int.Parse(line.Substring(1));ClientSize=new Size(x,x>1100?850:715);await Task.Delay(300);}
                else {
                    string result=await Eval(line);
                    File.AppendAllText(Path.Combine(Program.Dir,"tests.txt"),line+" => "+result+"\r\n");
                    if(result!="true")throw new Exception("FAILED "+line+" => "+result);
                    await Task.Delay(110);
                }
            }
            File.AppendAllText(Path.Combine(Program.Dir,"tests.txt"),"PASS\r\n");Close();
        }catch(Exception ex){Program.Fail(ex);}
    }
#endif
}

