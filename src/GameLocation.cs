// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

static class GameLocation {
    static readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RailDailyLocal","GamePath.txt");
    public static void Save(string path){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,path);
    }
    static IEnumerable<string> Candidates(){
        foreach(var process in Process.GetProcessesByName("StarRail")){
            string name=null;
            using(process){
                try{name=process.MainModule.FileName;}
                catch(System.ComponentModel.Win32Exception){}
                catch(InvalidOperationException){}
            }
            if(name!=null)yield return name;
        }
        foreach(var drive in DriveInfo.GetDrives()){
            if(drive.DriveType!=DriveType.Fixed || !drive.IsReady)continue;
            foreach(var folder in new[]{@"Star Rail Game",@"miHoYo Launcher\games\Star Rail Game",
                @"Program Files\miHoYo Launcher\games\Star Rail Game",@"Program Files\Star Rail\Games",
                @"Games\Star Rail Game",@"Star Rail\Games"}){
                string path=Path.Combine(drive.Name,folder,"StarRail.exe");
                if(File.Exists(path))yield return path;
            }
        }
    }
    public static string Detect(){
        try{
            if(File.Exists(file)){
                string saved=File.ReadAllText(file).Trim();
                if(Local(saved) && File.Exists(saved))return saved;
            }
            var matches=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in Candidates()){
                if(Local(path) && File.Exists(Path.Combine(Path.GetDirectoryName(path),"config.ini")))matches.Add(path);
            }
            if(matches.Count==1)foreach(var path in matches)return path;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        return "";
    }
    static bool Local(string path){
        return !String.IsNullOrWhiteSpace(path) && path.Length>3 && path[1]==':' && path[2]=='\\'
            && path.IndexOf(':',2)<0 && String.Equals(Path.GetFileName(path),"StarRail.exe",StringComparison.OrdinalIgnoreCase)
            && new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Fixed;
    }
    public static string Verify(string path){
        if(!Local(path) || !File.Exists(path))
            throw new InvalidOperationException("请点「游戏路径」，选择本机固定磁盘上的 StarRail.exe。");
        path=Path.GetFullPath(path);
        if(!File.Exists(Path.Combine(Path.GetDirectoryName(path),"config.ini")))
            throw new InvalidOperationException("客户端目录缺少 config.ini，请确认游戏已完整安装。");
        if(!Trusted(path))throw new InvalidOperationException("无法验证客户端数字签名，请检查安装文件和系统证书。");
        using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(path))){
            string signer=cert.GetNameInfo(X509NameType.SimpleName,false);
            if(signer!="miHoYo Co.,Ltd." || FileVersionInfo.GetVersionInfo(path).ProductName!="Star Rail")
                throw new InvalidOperationException("所选文件的发行者或产品名与已验证的国服客户端不符。");
        }
        return path;
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct FileInfoData {
        public uint size;
        public IntPtr path,handle,subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData {
        public uint size;
        public IntPtr policy,sip;
        public uint ui,revoke,choice;
        public IntPtr info;
        public uint action;
        public IntPtr state,url;
        public uint flags,context;
        public IntPtr settings;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref TrustData data);
    static bool Trusted(string path){
        Guid action=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var info=new FileInfoData{size=(uint)Marshal.SizeOf(typeof(FileInfoData))};
        var data=new TrustData{size=(uint)Marshal.SizeOf(typeof(TrustData)),ui=2,choice=1,flags=0x1000};
        try{
            info.path=Marshal.StringToCoTaskMemUni(path);
            data.info=Marshal.AllocHGlobal((int)info.size);
            Marshal.StructureToPtr(info,data.info,false);
            return WinVerifyTrust(new IntPtr(-1),ref action,ref data)==0;
        }finally{
            Marshal.FreeHGlobal(data.info);
            Marshal.FreeCoTaskMem(info.path);
        }
    }
}
