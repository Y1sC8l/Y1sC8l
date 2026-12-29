using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ShiBiao {
sealed partial class Desktop {
    PageResult document;
    int outputKind;
    bool changingDocument,docZoomed;
    string docSaved="";
    bool DocumentOpen {get{return document!=null;}}
    string EditedText {get{return Get<TextBox>("DocText").Text;}}
    bool ExactWord {get{return Get<ComboBox>("WordStyle").SelectedIndex==1;}}
    bool DocDirty {get{return DocumentOpen&&EditedText!=docSaved;}}
    int ChosenFormat(){
        if(DocumentOpen||Current!=null)return outputKind;
        return Get<RadioButton>("StartWord").IsChecked==true?2:Get<RadioButton>("StartText").IsChecked==true?1:0;
    }
    void ChooseSnip(){RequestInput(DirectSnip,"正在停止，随后截图…");}
    void OnDocumentReady(){
        Click("StartSnip",ChooseSnip);Click("Snip",ChooseSnip);Click("BusySnip",ChooseSnip);
        Get<RadioButton>("StartExcel").Checked+=(s,e)=>Label("WelcomeTip","保留表格行列、合并区域和数字格式");
        Get<RadioButton>("StartText").Checked+=(s,e)=>Label("WelcomeTip","按阅读顺序提取文字，支持编辑、复制和保存 TXT");
        Get<RadioButton>("StartWord").Checked+=(s,e)=>Label("WelcomeTip","导出可编辑的段落与表格，也可将完整图片保存到 Word");
        Click("AsExcel",()=>SwitchFormat(0));Click("AsText",()=>SwitchFormat(1));Click("AsWord",()=>SwitchFormat(2));
        Click("SaveWord",()=>SaveDocument(true,false));Click("SaveText",()=>SaveDocument(false,false));
        Click("DocZoom",()=>ZoomDocument(!docZoomed));Click("CopyText",CopyText);
        Click("DocReread",()=>RetryDocument(false));Click("DocRotate",()=>RetryDocument(true));
        Get<TextBox>("DocName").GotKeyboardFocus+=(s,e)=>Get<TextBox>("DocName").SelectAll();
        Get<TextBox>("DocText").TextChanged+=(s,e)=>{if(!changingDocument&&DocumentOpen)ShowDocumentStats();};
        Get<ComboBox>("WordStyle").SelectionChanged+=(s,e)=>{if(!changingDocument&&DocumentOpen)ShowDocumentStats();};
    }
    void SavePrimary(){
        if(Working||mode!=0)return;
        if(DocumentOpen)SaveDocument(outputKind==2,false);
        else Save(false);
    }
    void ResetFormat(){
        Get<RadioButton>(outputKind==2?"StartWord":outputKind==1?"StartText":"StartExcel").IsChecked=true;
        outputKind=0;
    }
    void SelectFormat(int kind){
        outputKind=kind;
        Show("OutputTypes",true);Enable("OutputTypes",true);Show("FileTools",true);Enable("Save",true);
        Label("SaveLabel",kind==2?"导出 Word":kind==1?"保存 TXT":"导出 Excel");
        Get<Button>("Save").ToolTip=kind==2?"保存 Word 文档  Ctrl+S":kind==1?"保存纯文字文件  Ctrl+S":"保存 Excel 工作簿  Ctrl+S";
        string[] modes={"AsExcel","AsText","AsWord"};
        for(int j=0;j<modes.Length;j++)Get<Button>(modes[j]).Style=(Style)Win.Resources[kind==j?"Main":"Btn"];
        Label("ActiveHint",kind==0?"可调整行列和合并区域，切换到 Word 可继续导出文档。":
            kind==1?"可直接编辑、复制，或保存成 UTF-8 文本。":"可编辑文字与表格，或选择仅保留整张原图。");
        if(kind!=0){
            Label("DocHeading",kind==2?"Word 内容":"提取的文字");
            Label("DocExtension",kind==2?".docx":".txt");
            ShowDocumentStats();
        }
    }
    void ShowDocumentStats(){
        if(!DocumentOpen)return;
        var field=Get<TextBox>("DocText");
        bool exact=ExactWord&&outputKind==2;
        field.IsReadOnly=exact;
        field.Background=exact?new SolidColorBrush(Color.FromRgb(245,248,248)):Brushes.White;
        int n=EditedText.Length;
        string info=n+" 字符"+(document.HasTable?"  ·  含表格":"");
        Label("DocStats",info);
        if(exact)Label("DocNote","原图保真模式将整张图片写入 Word。下方文字仅供核对，如需可编辑内容请改选“可编辑排版”。");
        else if(n==0)Label("DocNote","没有读到清晰文字。可尝试全文重读，或将完整图片保存为 Word。");
        else if(document.HasTable)Label("DocNote","这里按行显示表格。修改文字时请保留换行和列间的制表符，导出 Word 会恢复表格版式。");
        else Label("DocNote","可直接修改下方文字。Word 将参考原图中的标题、字号、颜色和缩进排版。");
        Label("FootRight",document.Review>0?"建议核对原图  ·  "+document.Review+" 处识别存疑":"本机离线处理，无需安装 Office");
    }
    async void SwitchFormat(int kind){
        if(Working||mode!=0||kind==outputKind)return;
        if(kind==0){
            if(!DocumentOpen||!DiscardDocument())return;
            if(Current!=null){
                CloseDocument();SelectFormat(0);Show("Workspace",true);
                Fit();UpdateInfo();Hint("已返回表格，文字编辑不会修改原表格。");
                Label("FootRight","已读 "+Table.Count+" 格  ·  低负载运行");
            }else{
                var page=document.Page;
                await ProcessImage(page,null,true,false,sourceName,sourceFile);
            }
            return;
        }
        if(DocumentOpen){SelectFormat(kind);Hint(kind==2?"确认内容后点“导出 Word”。":"可以复制文字或保存为 TXT。");return;}
        if(Current==null)return;
        Commit();
        // A corrected or edited grid takes precedence over a second OCR pass.
        bool reuse=Table.Ruled||changed||Current.Cuts.Manual;
        var source=reuse&&!Current.Cuts.SourceArea.IsEmpty&&Current.Input!=null?Current.Input:Current.Image;
        await ReadPage(source,null,null,kind,false,reuse);
    }
    async void RetryDocument(bool rotate){
        if(Working||!DocumentOpen)return;
        if(rotate){
            if(!Discard())return;
            var image=document.Page.Turn(1);
            await ReadPage(image,sourceName,sourceFile,outputKind,false,false);
        }else{
            if(!DiscardDocument())return;
            await ReadPage(document.Page,null,null,outputKind,true,false);
        }
    }
    async Task ReadPage(Picture image,string name,string path,int kind,bool textOnly,bool reuse){
        if(Working)return;
        var cts=new CancellationTokenSource();active=cts;
        var bar=Get<ProgressBar>("Progress");bar.Value=0;Label("Stage","正在准备图片");SetBusy(true);
        try{
            Action<string,int> progress=(msg,pct)=>Win.Dispatcher.BeginInvoke(new Action(()=>{
                if(active==cts&&!cts.IsCancellationRequested){bar.Value=pct;Label("Stage",msg);}
            }));
            Scan prior=reuse?Current:null;
            PageResult page;
            try{
                page=await Task.Run(()=>DocReader.Read(image,prior,textOnly,progress,cts.Token));
            }catch(OperationCanceledException){throw;}
            catch(Exception ex){
                cts.Token.ThrowIfCancellationRequested();
                if(kind!=2||!Confirm("文字识别未完成。是否保留这张图，继续以原图方式导出 Word？\n\n"+ex.GetBaseException().Message)){
                    if(kind!=2)Warn("未能提取文字。请换用清晰的图片，或分段截图。\n\n"+ex.GetBaseException().Message);
                    return;
                }
                page=new PageResult{Page=image};
            }
            cts.Token.ThrowIfCancellationRequested();
            if(name!=null){
                // A newly imported document supersedes the old grid only after success.
                if(Current!=null){
                    previousView=null;held=false;panning=false;drag=-1;mode=0;
                    if(layer.IsMouseCaptured)layer.ReleaseMouseCapture();
                    layer.Children.Clear();colCuts=null;rowCuts=null;corners=null;
                    Grid.SelectedCells.Clear();Grid.ItemsSource=null;Grid.Columns.Clear();
                    Get<Image>("Photo").Source=null;
                }
                Current=null;Original=image;sourceName=name;sourceFile=path;
                changed=false;history.Clear();future.Clear();
            }
            OpenDocument(page,kind,name==null);
        }catch(OperationCanceledException){Hint("已取消识别。");}
        catch(Exception ex){Warn("本次处理未完成。\n\n"+ex.GetBaseException().Message);}
        finally{FinishScan(cts);}
    }
    void SetDocField(string name,string value){
        var field=Get<TextBox>(name);
        field.IsUndoEnabled=false;
        try{field.Text=value;field.CaretIndex=0;}
        finally{field.IsUndoEnabled=true;}
    }
    void OpenDocument(PageResult page,int kind,bool samePicture){
        string name=samePicture?Get<TextBox>(DocumentOpen?"DocName":"ExportName").Text:"";
        if(String.IsNullOrWhiteSpace(name))name=WorkbookNames.Suggest(Table,sourceFile,sourceName,DateTime.Today);
        if(name=="表格 "+DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))name=(kind==1?"文字":"文档")+name.Substring(2);
        changingDocument=true;
        try{
            document=page;Show("Welcome",false);Show("Workspace",false);Show("DocumentArea",true);
            Get<Image>("DocPhoto").Source=page.Page.Source();
            Label("DocImageName",sourceName);Get<TextBlock>("DocImageName").ToolTip=sourceName;
            Label("DocSize",page.Page.W+" × "+page.Page.H+" 像素");
            SetDocField("DocText",page.Plain());docSaved=EditedText;SetDocField("DocName",name);
            Get<TextBox>("DocText").ScrollToHome();
            Get<ComboBox>("WordStyle").SelectedIndex=String.IsNullOrWhiteSpace(docSaved)&&kind==2?1:0;
            ZoomDocument(false);SelectFormat(kind);
        }finally{changingDocument=false;}
        Hint(document.Review>0?"有不清晰的区域，导出前请核对文字、金额和日期。":
            "识别完成。点文字可修改，导出前请核对原图。");
    }
    void ZoomDocument(bool full){
        docZoomed=full;
        var viewer=Get<ScrollViewer>("DocViewer");
        var pic=Get<Image>("DocPhoto");
        viewer.HorizontalScrollBarVisibility=viewer.VerticalScrollBarVisibility=full?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
        pic.Stretch=full?Stretch.None:Stretch.Uniform;
        if(full){pic.Width=document.Page.W;pic.Height=document.Page.H;}
        else{pic.Width=pic.Height=Double.NaN;}
        viewer.ScrollToHome();
        Get<Button>("DocZoom").Content=full?"适应窗口":"原始大小";
    }
    void CloseDocument(){
        Show("DocumentArea",false);
        document=null;docSaved="";
        Get<Image>("DocPhoto").Source=null;Label("DocImageName","");
        Get<TextBlock>("DocImageName").ToolTip=null;
        SetDocField("DocName","");SetDocField("DocText","");
    }
    void CopyText(){
        string value=EditedText;
        if(String.IsNullOrWhiteSpace(value)){Warn("没有可复制的文字。");return;}
        try{Clipboard.SetText(value);Hint("文字已复制，可以粘贴到其他文档。");}
        catch{Warn("剪贴板暂时不可用，请稍后重试。");}
    }
    bool DiscardDocument(){
        if(!DocDirty)return true;
        var answer=MessageBox.Show(Win,"识别文字有未保存的修改。是否先保存？\n选择“否”将放弃这些修改。","保存文字修改",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
        if(answer==MessageBoxResult.Yes)return SaveDocument(outputKind==2,true);
        return answer==MessageBoxResult.No;
    }
    static void WriteTextFile(string file,string text){
        string temp=Path.Combine(Path.GetDirectoryName(file),".shibiao-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(fs,new UTF8Encoding(true)))writer.Write(text);
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        }finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    bool SaveDocument(bool word,bool protectChanges){
        if(!DocumentOpen||Working)return false;
        string text=EditedText;
        bool picture=word&&!protectChanges&&ExactWord;
        if(!picture&&String.IsNullOrWhiteSpace(text)){
            Warn("没有可导出的文字。可重读图片，或在下方选择“仅原图保真”导出 Word。");return false;
        }
        if(picture&&DocDirty&&!Confirm("原图模式不会保存文字修改，是否继续仅导出完整图片？"))return false;
        List<WordPart> parts=null;
        if(word&&!picture){
            bool lost;parts=document.Edited(text,out lost);
            if(lost&&!Confirm("表格的行数、制表符或合并区域有变化，无法直接套用原表。是否按当前文字和制表符导出？\n如需保留表格，可取消后恢复换行和制表符。"))return false;
        }
        string ext=word?".docx":".txt";
        string folder=ExportFolder();
        string name=WorkbookNames.Clean(Get<TextBox>("DocName").Text);
        if(name.EndsWith(".docx",StringComparison.OrdinalIgnoreCase)||name.EndsWith(".txt",StringComparison.OrdinalIgnoreCase))
            name=WorkbookNames.Clean(Path.GetFileNameWithoutExtension(name));
        if(name=="")name=(word?"文档 ":"文字 ")+DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        var dialog=new SaveFileDialog{
            Title=word?(picture?"保存原图版 Word":"保存可编辑的 Word 文档"):"保存文字",
            Filter=word?"Word 文档 (*.docx)|*.docx":"UTF-8 文本 (*.txt)|*.txt",DefaultExt=ext,
            FileName=WorkbookNames.Available(folder,name,ext)+ext,InitialDirectory=folder,
            RestoreDirectory=true,AddExtension=true,OverwritePrompt=true
        };
        if(dialog.ShowDialog(Win)!=true)return false;
        string dest=dialog.FileName;
        if(!String.Equals(Path.GetExtension(dest),ext,StringComparison.OrdinalIgnoreCase)
          ||String.Equals(sourceFile,dest,StringComparison.OrdinalIgnoreCase)){Warn("请另选文件名并使用 "+ext+" 后缀。");return false;}
        try{
            if(word)WordExport.Write(dest,document.Page,parts,picture);else WriteTextFile(dest,text);
            if(!picture)docSaved=text;
            lastExportDirectory=Path.GetDirectoryName(dest)??"";
            SetDocField("DocName",Path.GetFileNameWithoutExtension(dest));Hint("已保存到 "+dest);
            MessageBox.Show(Win,(picture?"已保存原图版 Word，图片中的文字不能直接编辑。":word?"已保存可编辑的 Word，请打开核对排版。":"已保存 UTF-8 文本。")+"\n\n"+dest,"保存成功",MessageBoxButton.OK,MessageBoxImage.Information);
            return true;
        }catch(Exception ex){Warn("保存失败。请检查文件是否已打开，或另选保存位置。\n\n"+ex.GetBaseException().Message);return false;}
    }
}
}
