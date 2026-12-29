using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using RectI=System.Drawing.Rectangle;
[assembly: AssemblyTitle("工具包离线版 4.0")]
[assembly: AssemblyProduct("工具包离线版")]
[assembly: AssemblyDescription("工具包离线版，集成截图、图片转 Excel、文字识别和 Word 导出等工具")]
[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.0.0.0")]

namespace ShiBiao {
static class Program {
    [STAThread] public static void Main(string[] args){
        try{
            LocalMode.Apply();
            var app=new Application();
            app.DispatcherUnhandledException+=(s,e)=>{
                e.Handled=true;
                MessageBox.Show("操作未完成。请检查图片或保存位置后重试。\n\n"+e.Exception.GetBaseException().Message,"工具包离线版",MessageBoxButton.OK,MessageBoxImage.Warning);
            };
            var ui=new Desktop();
            if(args.Length>=1 && File.Exists(args[0])){
                bool opened=false;
                ui.Win.ContentRendered+=(s,e)=>{
                    if(opened)return;
                    opened=true;
                    if(ui.Original==null&&!ui.Working)ui.OpenPath(args[0]);
                };
            }
            app.Run(ui.Win);
        }catch(Exception ex){
            MessageBox.Show("程序启动失败。请使用 64 位 Windows 10 或 Windows 11。\n\n"+ex.GetBaseException().Message,"工具包离线版",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
}
sealed partial class Desktop {
    internal Window Win;
    internal Picture Original;
    internal Scan Current;
    internal DataGrid Grid;
    internal Sheet Table {get{return Current==null?null:Current.Table;}}
    internal bool Working {get{return active!=null;}}
    string sourceName="表格",sourceFile="";
    CancellationTokenSource active;
    bool changed=false,closing=false;
    internal T Get<T>(string name) where T:class {return (T)Win.FindName(name);}
    internal void Label(string name,string text){Get<TextBlock>(name).Text=text;}
    internal void Show(string name,bool visible){Get<UIElement>(name).Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
    void Enable(string name,bool enabled){Get<UIElement>(name).IsEnabled=enabled;}
    void Click(string name,Action fn){Get<Button>(name).Click+=(s,e)=>fn();}
    void Hint(string s){Label("Status",s);Get<TextBlock>("Status").ToolTip=s;}
    void Warn(string s){MessageBox.Show(Win,s,"工具包离线版",MessageBoxButton.OK,MessageBoxImage.Information);}
    bool Confirm(string s){return MessageBox.Show(Win,s,"工具包离线版",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
    internal Desktop(){
        Win=(Window)XamlReader.Parse(Assets.Text("Table.Main.xaml"));
        ConfigureOfflineFont();
        var area=SystemParameters.WorkArea;
        if(area.Width<935||area.Height<595){
            double k=Math.Min((area.Width-24)/900.0,(area.Height-42)/525.0);
            Win.MinWidth=900*k;Win.MinHeight=525*k;((FrameworkElement)Win.Content).LayoutTransform=new ScaleTransform(k,k);
        }
        Win.Width=Math.Min(Win.Width,area.Width-15);
        Win.Height=Math.Min(Win.Height,area.Height-10);
        Grid=Get<DataGrid>("Result");
        Click("StartOpen",ChoosePicture);Click("StartPaste",PastePicture);
        Click("Open",ChoosePicture);Click("Paste",PastePicture);Click("ClearImage",ClearPicture);
        Click("BusyOpen",ChoosePicture);Click("BusyPaste",PastePicture);Click("BusyClear",ClearPicture);
        Click("AutoName",SuggestName);
        Get<TextBox>("ExportName").GotKeyboardFocus+=(s,e)=>Get<TextBox>("ExportName").SelectAll();
        Click("Demo",()=>Import(Demo.Create(),"采购清单示例",""));
        Click("Help",Help);
        Click("StartTools",OpenTools);Click("Tools",OpenTools);Click("BusyTools",OpenTools);
        Click("Stop",CancelScan);
        Click("Save",SavePrimary);Click("Csv",()=>Save(true));Click("Copy",CopyAll);
        Click("Rotate",()=>Rescan(Current.Image.Turn(1),null,false,false));
        Click("Restore",()=>{
            var options=new ContextMenu();
            Menu(options,"从完整原图重新框选",()=>FromOriginal(1));
            Menu(options,"从完整原图校正四角",()=>FromOriginal(3));
            Menu(options,"恢复并自动识别原图",()=>Rescan(Original,null,true,false));
            Pop(options,Get<Button>("Restore"));
        });
        Click("PageView",ShowPrintLayout);
        Get<CheckBox>("OriginalFormat").Checked+=(s,e)=>Show("Header",false);
        Get<CheckBox>("OriginalFormat").Unchecked+=(s,e)=>Show("Header",true);
        Click("Retry",()=>{
            var menu=new ContextMenu();
            Menu(menu,"自动识别表格",()=>Rescan(Current.Image,null,true,false));
            Menu(menu,"忽略边框，按文字排列",()=>Rescan(Current.Image,null,false,true));
            Menu(menu,"精细识别当前行列（耗时更长）",()=>Rescan(Current.Image,Current.Cuts,false,false,true));
            Menu(menu,"使用完整原图按文字排列",()=>Rescan(Original,null,false,true));
            Pop(menu,Get<Button>("Retry"));
        });
        OnEditorReady();OnImageReady();OnDocumentReady();OnCaptureReady();
        Win.PreviewKeyDown+=KeyDown;
        Win.Closing+=(s,e)=>{
            if(Working){closing=true;CancelScan();e.Cancel=true;return;}
            if(!Discard())e.Cancel=true;
        };
        Win.PreviewDragOver+=(s,e)=>{
            bool ok=!closing&&e.Data.GetDataPresent(DataFormats.FileDrop);
            if(ok){
                if(!Get<UIElement>("DropHint").IsVisible)Label("DropText",Working||DocumentOpen||Current!=null?"松开鼠标，替换当前图片":"松开鼠标，开始识别图片");
                e.Effects=DragDropEffects.Copy;Show("DropHint",true);e.Handled=true;
            }
        };
        Win.PreviewDragLeave+=(s,e)=>Show("DropHint",false);
        Win.PreviewDrop+=(s,e)=>{
            Show("DropHint",false);
            if(!closing&&e.Data.GetDataPresent(DataFormats.FileDrop)){
                string[] names=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(names!=null && names.Length>0){if(names.Length==1){string file=names[0];RequestInput(()=>OpenPath(file),"正在停止，随后替换图片…");}else Warn("一次可识别一张图片，请单独拖入。");}
                e.Handled=true;
            }
        };
    }
    void KeyDown(object sender,KeyEventArgs e){
        if(e.Key==Key.T&&Keyboard.Modifiers==ModifierKeys.Control){
            e.Handled=true;if(!e.IsRepeat)OpenTools();return;
        }
        if(e.Key==Key.S&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&recentCapture!=null){
            e.Handled=true;if(!e.IsRepeat)SaveCapture();return;
        }
        if(e.Key==Key.S&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Alt)){
            e.Handled=true;if(!e.IsRepeat)ChooseSnip();return;
        }
        bool ctrl=Keyboard.Modifiers==ModifierKeys.Control;
        bool inEdit=Keyboard.FocusedElement is TextBox;
        if(ctrl&&(e.Key==Key.O||e.Key==Key.N||e.Key==Key.V)){
            // Plain text still pastes into an active cell or the file name field.
            if(e.Key==Key.V&&inEdit&&!Working&&!ClipboardHasPicture())return;
            e.Handled=true;
            if(e.IsRepeat)return;
            if(e.Key==Key.O)ChoosePicture();
            else if(e.Key==Key.V)PastePicture();
            else if(Working||DocumentOpen||Current!=null||recentCapture!=null)ClearPicture();
            return;
        }
        if(Working){
            if(e.Key==Key.Escape){e.Handled=true;CancelScan();}
            return;
        }
        if(DocumentOpen){
            if(ctrl&&e.Key==Key.S){e.Handled=true;SavePrimary();}
            return;
        }
        if(e.Key==Key.Escape&&mode!=0){SetMode(0);e.Handled=true;return;}
        if(Table!=null&&mode==0){
            if(ctrl&&e.Key==Key.S){e.Handled=true;Save(false);}
            else if(ctrl&&!inEdit&&(e.Key==Key.Z||e.Key==Key.Y)){e.Handled=true;Revert(e.Key==Key.Z);}
            else if(e.Key==Key.Delete&&!inEdit && Grid.IsKeyboardFocusWithin){e.Handled=true;ClearSelected();}
        }
    }
    void Menu(ContextMenu menu,string name,Action a){
        var item=new MenuItem{Header=name,Padding=new Thickness(9,6,14,6)};item.Click+=(s,e)=>a();menu.Items.Add(item);
    }
    void Pop(ContextMenu menu,UIElement owner){
        menu.Placement=PlacementMode.Bottom;menu.PlacementTarget=owner;menu.IsOpen=true;
    }
    internal void Commit(){
        Grid.CommitEdit(DataGridEditingUnit.Cell,true);
        Grid.CommitEdit(DataGridEditingUnit.Row,true);
    }
    bool Discard(){
        if(!DiscardDocument())return false;
        Commit();
        if(!changed)return true;
        var answer=MessageBox.Show(Win,"表格中有尚未导出的修改，是否先保存为 Excel？\n选择“否”将放弃这些修改。","保存修改",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
        if(answer==MessageBoxResult.Yes)return Save(false);
        return answer==MessageBoxResult.No;
    }
    void Open(){
        if(Working)return;
        var dlg=new OpenFileDialog{Title=Current==null&&!DocumentOpen?"选择图片":"选择替换图片",Filter="常用图片|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.jfif;*.gif|所有文件|*.*",CheckFileExists=true,Multiselect=false};
        if(dlg.ShowDialog(Win)==true)OpenPath(dlg.FileName);
    }
    internal void OpenPath(string path){
        try{
            if(!File.Exists(path)){Warn("未找到图片，请选择本机上的图片文件。");return;}
            var im=Picture.Open(path);
            Import(im,Path.GetFileName(path),path);
        }catch(Exception ex){Warn("这张图片无法读取。请尝试使用 PNG 或 JPG 格式，或直接粘贴截图。\n\n"+ex.GetBaseException().Message);}
    }
    void Paste(){
        try{
            if(Clipboard.ContainsImage()){
                var image=Clipboard.GetImage();
                if(image!=null){
                    // Windows screenshot DIBs sometimes contain an entirely zero alpha plane.
                    if(image.Format==PixelFormats.Bgra32||image.Format==PixelFormats.Pbgra32){
                        int w=image.PixelWidth,h=image.PixelHeight;
                        if((long)w*h<=25000000){
                            var data=new byte[w*h*4];image.CopyPixels(data,4*w,0);
                            bool transparent=true;for(int i=3;i<data.Length;i+=4)if(data[i]!=0){transparent=false;break;}
                            if(transparent)image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,data,4*w);
                        }
                    }
                    Import(Picture.FromSource(image),"粘贴的截图","");return;
                }
            }
            if(Clipboard.ContainsFileDropList()){
                var files=Clipboard.GetFileDropList();
                if(files.Count>1){Warn("请一次复制一张图片。");return;}
                if(files.Count==1){OpenPath(files[0]);return;}
            }
            Warn("剪贴板里没有图片。可以先用 Win + Shift + S 截取表格，再按 Ctrl + V。");
        }catch(Exception ex){Warn("未能粘贴图片，请重新截图或选择本地文件。\n\n"+ex.GetBaseException().Message);}
    }
    async void Import(Picture image,string name,string path,Picture nativeSnip=null){
        if(Working||!Discard())return;
        SetCapture(nativeSnip);
        int kind=ChosenFormat();
        if(kind==0)await ProcessImage(image,null,true,false,name,path);
        else await ReadPage(image,name,path,kind,false,false);
    }
    async void Rescan(Picture image,Layout manual,bool deskew,bool textOnly,bool detail=false){
        if(image==null||Working||!Discard())return;
        await ProcessImage(image,manual,deskew,textOnly,null,null,detail);
    }
    internal async Task ProcessImage(Picture image,Layout manual,bool deskew,bool textOnly,string name,string path,bool detail=false){
        if(Working)return;
        var cts=new CancellationTokenSource();
        active=cts;
        var bar=Get<ProgressBar>("Progress");bar.Value=0;Label("Stage","正在准备图片");
        SetBusy(true);
        try{
            Action<string,int> progress=(s,i)=>Win.Dispatcher.BeginInvoke(new Action(()=>{
                if(active==cts&&!cts.IsCancellationRequested){bar.Value=i;Label("Stage",s);}
            }));
            var scan=await Task.Run(()=>{
                using(var engine=new Engine())return engine.Read(image,manual,deskew,textOnly,progress,cts.Token,detail);
            });
            cts.Token.ThrowIfCancellationRequested();
            if(name!=null){Original=image;sourceName=name;sourceFile=path;}
            scan.Input=image;
            ApplyScan(scan);
            if(name!=null||String.IsNullOrWhiteSpace(Get<TextBox>("ExportName").Text))
                SetExportName(WorkbookNames.Suggest(Table,sourceFile,sourceName,DateTime.Today));
        }catch(OperationCanceledException){Hint("已取消识别。");}
        catch(Exception ex){Warn("本次识别未完成。可尝试截取较小的表格，或换用更清晰的图片。\n\n"+ex.GetBaseException().Message);}
        finally{
            FinishScan(cts);
        }
    }
    internal void ApplyScan(Scan scan){
        CloseDocument();SelectFormat(0);
        previousView=null;colCuts=null;rowCuts=null;corners=null;
        Current=scan;changed=false;history.Clear();future.Clear();
        Show("Welcome",false);Show("Workspace",true);Show("FileTools",true);
        Label("FileName",sourceName);Get<TextBlock>("FileName").ToolTip=sourceName;
        Label("Dimension",scan.Image.W+" × "+scan.Image.H+" 像素");
        Get<Image>("Photo").Source=scan.Image.Source();
        SetMode(0);Refresh(-1,-1);Fit();
        Win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(Fit));
        Hint(scan.Table.Count==0?"未读到清晰文字，请尝试框选表格、旋转图片或手动调整行列。":
            (scan.Skew==0?"":"已校正 "+Math.Abs(scan.Skew).ToString("0.##")+"°  ·  ")+scan.Cuts.Description+"  ·  双击单元格可修改，导出前请核对重要数字。");
        if(scan.Cuts.Clipped)Hint("照片边缘未拍全。请检查首尾列，或在“整张原图”中重新框选。");
        else if(scan.Cuts.FullFallback)Hint("边框没有覆盖全部文字，已用文字位置重新划分。请核对行列数。");
        else if(scan.Table.Cols<=2&&scan.Image.W>500)Hint("识别为 "+scan.Table.Cols+" 列。如果图片中还有其他列，请选“调整行列”或“整张原图”。");
        Label("FootRight","已读 "+scan.Table.Count+" 格  ·  低负载运行");
    }
    string lastExportDirectory="";
    void SetExportName(string title){
        var field=Get<TextBox>("ExportName");
        // Keep Ctrl+Z in this box from bringing back a previous picture's name.
        field.IsUndoEnabled=false;
        try{field.Text=title;field.CaretIndex=field.Text.Length;}
        finally{field.IsUndoEnabled=true;}
    }
    void SuggestName(){
        if(Table==null)return;
        Commit();
        SetExportName(WorkbookNames.Suggest(Table,sourceFile,sourceName,DateTime.Today));
    }
    string ExportFolder(){
        if(lastExportDirectory.Length!=0&&Directory.Exists(lastExportDirectory))return lastExportDirectory;
        if(!string.IsNullOrEmpty(sourceFile)){
            string parent=Path.GetDirectoryName(sourceFile);
            if(!String.IsNullOrEmpty(parent)&&Directory.Exists(parent))return parent;
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }
    bool Save(bool csv){
        if(Working||Table==null)return false;
        Commit();
        var ext=csv?".csv":".xlsx";
        string directory=ExportFolder();
        string name=WorkbookNames.Clean(Get<TextBox>("ExportName").Text);
        if(String.IsNullOrWhiteSpace(name))name=WorkbookNames.Suggest(Table,sourceFile,sourceName,DateTime.Today);
        string proposed=WorkbookNames.Available(directory,name,ext);
        var dlg=new SaveFileDialog{
            Title=csv?"导出 CSV":"导出 Excel 表格",
            FileName=proposed+ext,InitialDirectory=directory,RestoreDirectory=true,
            Filter=csv?"CSV 文件 (*.csv)|*.csv":"Excel 工作簿 (*.xlsx)|*.xlsx",
            DefaultExt=ext,OverwritePrompt=true,AddExtension=true};
        if(dlg.ShowDialog(Win)!=true)return false;
        try{
            if(!Path.GetExtension(dlg.FileName).Equals(ext,StringComparison.OrdinalIgnoreCase)){Warn("请使用 "+ext+" 后缀保存文件。");return false;}
            if(string.Equals(sourceFile,dlg.FileName,StringComparison.OrdinalIgnoreCase)){Warn("请另选文件名以保留原图。");return false;}
            WriteResult(dlg.FileName,csv);
            lastExportDirectory=Path.GetDirectoryName(dlg.FileName)??"";
            SetExportName(Path.GetFileNameWithoutExtension(dlg.FileName));
            UpdateInfo();
            Hint("已导出到 "+dlg.FileName);
            MessageBox.Show(Win,"已导出 "+Table.Rows+" 行、"+Table.Cols+" 列。\n\n"+dlg.FileName,"导出成功",MessageBoxButton.OK,MessageBoxImage.Information);
            return true;
        }catch(Exception e){Warn("保存失败。请检查文件是否已在其他程序中打开，或另选保存位置。\n\n"+e.GetBaseException().Message);return false;}
    }
    internal void WriteResult(string path,bool csv){
        Commit();
        Export.Save(Table,path,Get<CheckBox>("Header").IsChecked==true,Get<CheckBox>("AllText").IsChecked==true,csv,Get<CheckBox>("OriginalFormat").IsChecked==true);
        changed=false;
    }
    void CopyAll(){
        if(Table==null)return;
        Commit();
        try{
            Clipboard.SetText(Export.Delimited(Table,false));
            Hint("已复制 "+Table.Rows+" 行、"+Table.Cols+" 列。可粘贴到 Excel 或 WPS，保留编号格式建议导出 Excel。");
        }catch{Warn("剪贴板暂时不可用，请稍后重试。");}
    }
    void Help(){
        string guide=@"工具包离线版 4.0

全部 12 项工具
在首页、转换界面或识别过程中点击“全部工具”，也可以按 Ctrl + T。程序会先校验随附的工具箱，再通过本机浏览器独立打开，无需连接网络。为方便下次启动，工具箱程序会保存在本机应用数据目录。图片和文档不会自动传递到新窗口，需要时请在工具箱中重新选择。关闭工具箱窗口即可回到这里继续处理图片。

截图与选图
先选“转 Excel”“提取文字”或“转 Word”。点击“直接截图”或按 Ctrl + Alt + S，主窗口会暂时隐藏。按住鼠标左键拖出需要的区域，松开后识别。Esc 或右键取消。也可拖入一张图片，或按 Ctrl + V 粘贴。建议每次只截取一张表格，保留完整边框。多页 TIFF 和 GIF 仅读取第一帧。

提取文字与 Word
识别后可切换上方的输出方式。按行核对文字，点“复制全部”或“保存 TXT”。原图有表格时，各列用制表符分隔，按 Tab 可补回分隔。想统一调整表格行列或合并位置，建议先在 Excel 视图中调整后再切换。文字视图中的修改不会同步回 Excel。
Word 默认导出无底色的可编辑段落和表格，浅色文字改用黑字。字号、加粗、对齐及间距按图片估计，复杂图文、手写、印章和多栏可能需要调整。需要完全保留图案和布局时，选择“仅原图保真”，保存的文档里是一张完整图片，识别文字和修改不会写入。标题或正文漏读时，点“全文重读”，按文字位置识别，不保留原有表格线。

保存截图
松开鼠标后自动识别。识别中、完成后或取消识别后，都能点“保存截图 PNG”或按 Ctrl + Shift + S，选择保存位置。保存的是最近一次框选的完整原图，后续校正、旋转和裁剪不会改动它。换图或清空前请先保存。取消保存不会写入文件。程序不自动保存截图，也不修改剪贴板。

换图与清空
点“替换图片”（Ctrl + O）选另一张图片，或复制新图后直接按 Ctrl + V。拖入图片也能替换。点“清空图片”（Ctrl + N）回到首页，原图和已导出的文件都保留。识别中换图会先停止当前任务。表格有未保存的修改时，可先导出或取消操作。Delete 只清空选中的单元格。

核对与修改
单击单元格可定位原图。双击或按 F2 修改，回车确认。浅黄色格子建议优先核对。识别可能出错，金额、日期和编号请逐一确认。Ctrl + Z 撤销，Ctrl + Y 重做。右键菜单可增删行列。调整行列会保留其他位置的合并格式。在合并区域的空格中输入文字会拆开该区域。

照片和表格线
如果自动取景不完整，从“整张原图”重新框选，或拖动四角进行透视校正。数字表格、菜单、名单均可按行列识别。加粗、颜色和对齐是按图片估计的，合并区域可在右侧预览。

行列不准时
用“框选”截取表格。照片斜拍时，点“校正”，将四个圆点拖到表格的四角，点击“应用”。用“调整行列”选择分列或分行，点击空白处添加线，拖动已有分隔线，右键删除。用“数量”可指定行数和列数，保留分隔线后点“应用”。在表格中右键能合并或拆分，预览中可查看排版。个别模糊字可选中单元格，右键“精细识别选中格”。只更新选区，没读出字时保留原内容，按 Ctrl + Z 可以撤销。手写、严重倾斜、复杂合并及模糊图片可能需要手动修正。

文件命名
在右侧“文件名”框里可以直接改名，无需填写扩展名。“自动命名”优先保留简短的原图名，截图会尝试使用明确的表格标题，否则使用“表格”加当天日期。重名时会建议加序号，仍可在保存窗口选择其他名称和位置。Excel 工作表标签跟随文件名，最长 31 个字符。

导出 Excel
默认勾选“按原图排版”，保留表格边框、合并关系及相对行高和列宽。取消后可使用统一的首行样式。按 Ctrl + S 保存 .xlsx 文件，默认保留带前导零的编号，普通金额按数值保存。年月日和时分完整时导出为日期时间，截图没有显示的秒数无法恢复。勾选“全部按文本导出”可保留文本形式。CSV 不保留样式或合并关系，建议优先用 Excel 格式。

隐私与运行环境
程序在本机处理图片，不上传内容，不需要账号或联网。选择本地文件夹保存即可。程序限制自身使用一个逻辑处理器，分批识别并在批次间暂停。适用 64 位 Windows 10/11，使用系统内置的 .NET Framework 和 Windows ML。

识别模型
PP-OCRv4 中文检测及识别模型，来源为 PaddleOCR / RapidOCR（rapidocr-onnxruntime 1.4.4），采用 Apache License 2.0。模型已适配 Windows ML，调整了兼容算子和输出解码。";
        var modal=new Window{Title="使用说明",Owner=Win,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(610,Win.ActualWidth-30),Height=Math.Min(635,Win.ActualHeight-26),Background=Brushes.White,ShowInTaskbar=false,FontFamily=Win.FontFamily};
        var panel=new DockPanel{Margin=new Thickness(22,16,22,17)};
        var box=new TextBox{Text=guide,IsReadOnly=true,Background=Brushes.White,Foreground=(Brush)Win.Resources["Ink"],FontSize=14,BorderThickness=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(0,0,10,0)};
        TextBlock.SetLineHeight(box,24);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,13,0,0)};
        var close=new Button{Content="关闭",Width=84,IsCancel=true,Style=(Style)Win.Resources["Main"]};close.Click+=(s,e)=>modal.Close();
        var notice=new Button{Content="开源许可",Style=(Style)Win.Resources["Plain"],Margin=new Thickness(0,0,10,0)};
        notice.Click+=(s,e)=>{bool b=box.Text==guide;box.Text=b?Assets.Text("license"):guide;box.ScrollToHome();notice.Content=b?"使用说明":"开源许可";};
        row.Children.Add(notice);row.Children.Add(close);DockPanel.SetDock(row,Dock.Bottom);
        panel.Children.Add(row);panel.Children.Add(box);modal.Content=panel;modal.ShowDialog();
    }
}
}

