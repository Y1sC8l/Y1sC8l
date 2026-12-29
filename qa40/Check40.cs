using System;
using System.IO;
using System.Threading;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Reflection;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

public static class Cloud {
    const BindingFlags F=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.Instance;
    static Assembly bin;
    static Type T(string n){return bin.GetType("ShiBiao."+n,true);}
    static object Run(object o,string name,params object[] args){
        Type t=o is Type?(Type)o:o.GetType();
        return t.GetMethod(name,F).Invoke(o is Type?null:o,args);
    }
    static object Field(object o,string n){return o.GetType().GetField(n,F).GetValue(o);}
    static void Ensure(bool ok,string label){if(!ok)throw new Exception(label);}
    static string folder="samples33/";
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string klass,string name);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr win,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr win,out uint pid);
    static void SelectSave(string title){
        for(int i=0;i<100;i++){
            Thread.Sleep(150);
            IntPtr hwnd=FindWindow("#32770",title);
            uint pid;
            if(hwnd!=IntPtr.Zero && GetWindowThreadProcessId(hwnd,out pid)!=0 && pid==System.Diagnostics.Process.GetCurrentProcess().Id){
                Thread.Sleep(700);
                PostMessage(hwnd,0x111,(IntPtr)1,IntPtr.Zero);
                return;
            }
        }
    }
    static void Crop(object ui, Window win,object grid,bool interactive){
        var r=new Rectangle(19,11,347,179);
        object shot;
        using(var bitmap=(Bitmap)Run(grid,"ToBitmap")){
            using(var picker=(Forms.Form)Activator.CreateInstance(T("ScreenSelection"),F,null,new object[]{bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height)},null)){
                Run(picker,"OnMouseDown",new Forms.MouseEventArgs(Forms.MouseButtons.Left,1,r.Right-1,r.Bottom-1,0));
                Run(picker,"OnMouseMove",new Forms.MouseEventArgs(Forms.MouseButtons.Left,1,r.X,r.Y,0));
                Run(picker,"OnMouseUp",new Forms.MouseEventArgs(Forms.MouseButtons.Left,1,r.X,r.Y,0));
                Ensure(r.Equals(Field(picker,"selection")),"crop area");
            }
            shot=Run(T("ScreenSelection"),"ReadArea",bitmap,r);
        }
        Run(ui,"SetCapture",shot);
        foreach(string id in new[]{"CaptureBar","BusyCaptureBar"})
            Ensure(((UIElement)win.FindName(id)).Visibility==Visibility.Visible,"show "+id);
        string file=folder+"capture.png";
        if(!interactive)Run(shot,"SavePng",file);
        else{
            win.Show();
            T("Desktop").GetField("captureDirectory",F).SetValue(ui,Path.GetFullPath(folder));
            Thread th=new Thread(()=>SelectSave("保存截图  347 × 179 像素"));th.IsBackground=true;th.Start();
            var save=(Button)win.FindName("SaveCapture");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,save));
            var result=Directory.GetFiles(folder,"截图 *.png");
            Ensure(result.Length==1,"save dialog");
            file=result[0];
        }
        object read=Run(T("Picture"),"Open",file);
        Ensure((int)Field(read,"W")==r.Width && (int)Field(read,"H")==r.Height,"image dimensions");
        byte[] a=(byte[])Field(read,"Pixels"),b=(byte[])Field(grid,"Pixels");
        int w=(int)Field(grid,"W");
        for(int y=0;y<r.Height;y++)for(int x=0;x<r.Width;x++)for(int c=0;c<4;c++)
            Ensure(a[4*(y*r.Width+x)+c]==b[4*((y+r.Y)*w+x+r.X)+c],"cropped PNG differs");
        Run(ui,"SetCapture",(object)null);
        foreach(string id in new[]{"CaptureBar","BusyCaptureBar"})
            Ensure(((UIElement)win.FindName(id)).Visibility==Visibility.Collapsed,"hide "+id);
        Console.WriteLine("WPF PNG 347x179 pixel-perfect, reverse drag, both save bars and clear, dialog="+interactive);
    }
    static string Digest(Stream input){
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    static string HashFile(string file){
        using(var input=File.OpenRead(file))return Digest(input);
    }
    static void VerifyToolbox(){
        string source=Path.GetFullPath("deliverable/OfficeDesk-4.0.html");
        Ensure(File.Exists(source) && new FileInfo(source).Length>0,"packaged toolbox missing");
        string expected=HashFile(source);
        using(var data=bin.GetManifestResourceStream("OfficeDesk-4.0.html"))
            Ensure(data!=null && Digest(data)==expected,"embedded HTML differs from reference");
        Type desktop=T("Desktop");
        string path=(string)Run(desktop,"PrepareTools");
        Ensure(Path.IsPathRooted(path)&&File.Exists(path),"toolbox extraction did not create a local file");
        string cache=Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ShiBiao","OfficeDesk"))+Path.DirectorySeparatorChar;
        Ensure(Path.GetFullPath(path).StartsWith(cache,StringComparison.OrdinalIgnoreCase),"toolbox must be in LocalApplicationData");
        Ensure(Path.GetFileName(path)=="OfficeDesk-4.0.html","toolbox filename");
        Ensure(HashFile(path)==expected,"toolbox extraction content mismatch");
        DateTime before=File.GetLastWriteTimeUtc(path);
        string again=(string)Run(desktop,"PrepareTools");
        Ensure(String.Equals(path,again,StringComparison.Ordinal),"toolbox path changed");
        Ensure(HashFile(again)==expected,"toolbox repeat content mismatch");
        Ensure(before==File.GetLastWriteTimeUtc(again),"cache rewritten unnecessarily");
        File.WriteAllText(Path.GetFullPath("tools-path.txt"),path,new System.Text.UTF8Encoding(false));
        Console.WriteLine("WPF TOOLBOX reference, resource and both extractions match. Cache reused. SHA256 "+expected);
    }
    [STAThread] public static int Main(string[] args){
        try{
            bin=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Console.WriteLine("WPF loading "+bin.FullName);
            Run(T("LocalMode"),"Apply");
            var app=new Application();
            var ui=Activator.CreateInstance(T("Desktop"),true);
            var win=(Window)Field(ui,"Win");
            foreach(string n in new string[]{"StartTools","Tools","BusyTools","StartExcel","StartText","StartOpen","StartPaste","StartSnip","Snip","BusySnip","CopyText","SaveText","StartWord","AsExcel","AsText","AsWord","DocText","SaveWord","SaveCapture","BusySaveCapture","CaptureBar"})
                Ensure(win.FindName(n)!=null,"Missing "+n);
            var grid=Run(T("Picture"),"Open",folder+"grid.png");
            if(args.Length>1){Crop(ui,win,grid,true);return 0;}
            Ensure(bin.GetName().Version.ToString()=="4.0.0.0","wrong version");
            Ensure(win.Title.Contains("工具包离线版")&&win.Title.Contains("4.0"),"unexpected window title");
            Console.WriteLine("WPF CONTROLS launchers, OCR, text, Word and native screenshot ready");
            VerifyToolbox();
            win.Show();
            win.UpdateLayout();
            var host=(FrameworkElement)win.Content;
            var raster=new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(host.ActualWidth),(int)Math.Ceiling(host.ActualHeight),96,96,System.Windows.Media.PixelFormats.Pbgra32);
            raster.Render(host);
            var jpg=new System.Windows.Media.Imaging.JpegBitmapEncoder{QualityLevel=76};
            var reduced=new System.Windows.Media.Imaging.TransformedBitmap(raster,new System.Windows.Media.ScaleTransform(0.75,0.75));
            jpg.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(reduced));
            using(var ms=new MemoryStream()){
                jpg.Save(ms);File.WriteAllBytes(folder+"windows-home.jpg",ms.ToArray());
                Console.WriteLine("WPFJPEG "+Convert.ToBase64String(ms.ToArray()));
            }
            win.Hide();
            Run(T("WordExport"),"Write",folder+"photo.docx",grid,null,true);
            Action<string,int> progress=(s,n)=>{};
            using(var engine=(IDisposable)Activator.CreateInstance(T("Engine"),true)){
                var scan=Run(engine,"Read",grid,null,true,false,progress,CancellationToken.None,false);
                Run(T("Export"),"Save",Field(scan,"Table"),folder+"grid.xlsx",false,false,false,true);
            }
            foreach(string n in new string[]{"grid","notice","flow","period","list","dark"}){
                var pic=Run(T("Picture"),"Open",folder+n+".png");
                var doc=Run(T("DocReader"),"Read",pic,null,false,progress,CancellationToken.None);
                string plain=(string)Run(doc,"Plain");
                File.WriteAllText(folder+n+".txt",plain,new System.Text.UTF8Encoding(true));
                Console.WriteLine("WPF OCR "+n+" chars="+plain.Length);
                if(!String.IsNullOrWhiteSpace(plain))
                    Run(T("WordExport"),"Write",folder+n+".docx",Field(doc,"Page"),Field(doc,"Parts"),false);
            }
            Crop(ui,win,grid,false);
            win.Close();
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}