using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;

[assembly:AssemblyTitle("栗子记账")]
[assembly:AssemblyProduct("栗子记账")]
[assembly:AssemblyDescription("本地个人支出账本")]
[assembly:AssemblyVersion("2.0.0.0")]
[assembly:AssemblyFileVersion("2.0.0.0")]
[assembly:AssemblyInformationalVersion("2.0.0")]
static class Desktop {
    public const string Id="LiziLedger.Desktop";
    public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    public static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [DllImport("shell32.dll")]static extern void SHChangeNotify(int ev,uint flags,IntPtr a,IntPtr b);
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")] class Link {}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink {
        void GetPath();void GetIDList();void SetIDList();void GetDescription();
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string description);
        void GetWorkingDirectory();void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string dir);
        void GetArguments();void SetArguments();void GetHotkey();void SetHotkey();void GetShowCmd();void SetShowCmd();
        void GetIconLocation();void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string file,int index);
        void SetRelativePath();void Resolve();void SetPath([MarshalAs(UnmanagedType.LPWStr)]string file);
    }
    [StructLayout(LayoutKind.Sequential,Pack=4)]struct Key {public Guid fmt;public uint pid;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct Value {[FieldOffset(0)]public ushort type;[FieldOffset(8)]public IntPtr text;}
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore {void Count();void At();void Get();void SetValue(ref Key key,ref Value v);void Commit();}
    public static void Install(){
        string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","LiziLedger");
        string path=Path.Combine(home,"LiziLedger.exe");
        Directory.CreateDirectory(home);
        if(!String.Equals(Application.ExecutablePath,path,StringComparison.OrdinalIgnoreCase)){
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.Copy(Application.ExecutablePath,temp);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        string filename=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"栗子记账.lnk");
        var link=(IShellLink)new Link();
        link.SetPath(path);link.SetWorkingDirectory(home);link.SetIconLocation(path,0);link.SetDescription("栗子记账");
        var store=(IStore)link;
        var key=new Key{fmt=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),pid=5};
        var val=new Value{type=31,text=Marshal.StringToCoTaskMemUni(Id)};
        try{store.SetValue(ref key,ref val);store.Commit();((IPersistFile)link).Save(filename,true);}
        finally{Marshal.FreeCoTaskMem(val.text);Marshal.FinalReleaseComObject(link);}
        SHChangeNotify(0x08000000,0,IntPtr.Zero,IntPtr.Zero);
    }
}
