using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace ShiBiao {
sealed partial class Desktop {
    const string ToolResource="OfficeDesk-4.0.html";
    bool toolsOpening;

    static string ContentHash(Stream input){
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    static string ToolFolder(string parent,string name){
        string folder=Path.Combine(parent,name);
        Directory.CreateDirectory(folder);
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("工具缓存目录不能是链接。");
        return folder;
    }
    static bool IsToolCopy(string path,string digest,long expected){
        if(!File.Exists(path))return false;
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("工具缓存文件不能是链接。");
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,65536,FileOptions.SequentialScan)){
            return f.Length==expected && String.Equals(ContentHash(f),digest,StringComparison.Ordinal);
        }
    }

    // Only the app's own embedded HTML is cached. No imported documents or
    // screenshots are passed to the new window. This method never opens the UI.
    internal static string PrepareTools(){return ExtractComponent(ToolResource);}
    void ConfigureOfflineFont(){
        try{
            foreach(var family in System.Windows.Media.Fonts.SystemFontFamilies){
                string name=family.Source;
                if(name=="Microsoft YaHei UI"||name=="Microsoft YaHei"||name=="微软雅黑")return;
            }
            string font=ExtractComponent("DeskHan.otf");
            Uri location=new Uri(Path.GetDirectoryName(font)+Path.DirectorySeparatorChar,UriKind.Absolute);
            Win.FontFamily=new System.Windows.Media.FontFamily(location,"./#Desk Han SC");
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
    }
    static string ExtractComponent(string resource){
        string home=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(String.IsNullOrWhiteSpace(home)||!Path.IsPathRooted(home)||new Uri(home).IsUnc)
            throw new IOException("找不到本机应用数据目录。");
        var assembly=Assembly.GetExecutingAssembly();
        using(var src=assembly.GetManifestResourceStream(resource)){
            if(src==null||src.Length<=0)throw new InvalidDataException("程序没有内置工具箱资源。请使用完整的 4.0 版。");
            string digest=ContentHash(src);
            string root=ToolFolder(ToolFolder(home,"ShiBiao"),"OfficeDesk");
            string dir=ToolFolder(root,digest.Substring(0,24));
            string target=Path.Combine(dir,resource);
            if(IsToolCopy(target,digest,src.Length))return target;
            string temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
            try{
                src.Position=0;
                using(var dest=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.SequentialScan)){
                    src.CopyTo(dest,65536);
                    dest.Flush(true);
                }
                if(!IsToolCopy(temp,digest,src.Length))throw new InvalidDataException("工具箱文件校验失败。请检查本地磁盘空间。");
                try{
                    if(File.Exists(target))File.Replace(temp,target,null);
                    else File.Move(temp,target);
                }catch(IOException){
                    // Concurrent launches can race to install the identical payload.
                    if(!IsToolCopy(target,digest,src.Length))throw;
                }
                if(!IsToolCopy(target,digest,src.Length))throw new InvalidDataException("未能验证工具箱文件。");
                return target;
            }finally{
                try{if(File.Exists(temp))File.Delete(temp);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    static IEnumerable<string> ToolBrowsers(){
        var roots=new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.LocalApplicationData};
        var names=new[]{@"Microsoft\Edge\Application\msedge.exe",@"Google\Chrome\Application\chrome.exe"};
        foreach(string name in names)foreach(var location in roots){
            string path=Environment.GetFolderPath(location);
            if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path)||new Uri(path).IsUnc)continue;
            string browser=Path.Combine(path,name);
            if(File.Exists(browser))yield return browser;
        }
    }
    internal static string ToolAddress(string path,string id){
        return new Uri(path,UriKind.Absolute).AbsoluteUri+"#tool="+Uri.EscapeDataString(id);
    }
    static void OpenLocalToolbox(string path,string id){
        string url=ToolAddress(path,id);
        foreach(string browser in ToolBrowsers()){
            try{
                // No shell expansion. Escaped file URI also supports spaces, # and Chinese paths.
                var info=new ProcessStartInfo(browser,"--disable-background-networking --no-first-run --no-default-browser-check --app=\""+url+"\""){
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(browser)
                };
                using(var p=Process.Start(info)){if(p!=null)return;}
            }catch(System.ComponentModel.Win32Exception){}
             catch(InvalidOperationException){}
             catch(UnauthorizedAccessException){}
        }
        using(var app=Process.Start(new ProcessStartInfo(url){UseShellExecute=true,Verb="open"})){}
    }
    void OpenTools(){if(!closing)ShowHome();}
    async void OpenWebTool(string id){
        if(toolsOpening||closing)return;
        toolsOpening=true;
        Show("ToolLoading",true);
        string prepared=null;
        try{
            prepared=await Task.Run<string>(()=>PrepareTools());
            if(!Win.IsVisible||closing)return;
            OpenLocalToolbox(prepared,id);
            Hint("已打开独立的离线工具箱，当前图片和编辑结果仍保留在这里。");
        }catch(Exception ex){
            if(Win.IsVisible&&!closing){
                string message=prepared==null?"无法准备本机离线工具箱。请检查磁盘空间或应用数据目录的权限。":
                    "未能自动打开工具箱。请用新版浏览器打开以下本机文件。\n\n"+prepared;
                Hint("工具箱未打开。");
                Warn(message+"\n\n"+ex.GetBaseException().Message);
            }
        }finally{
            toolsOpening=false;
            if(!Win.Dispatcher.HasShutdownStarted)Show("ToolLoading",false);
        }
    }
}
}
