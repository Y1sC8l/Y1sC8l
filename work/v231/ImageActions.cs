using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ShiBiao {
sealed partial class Desktop {
    // Commands are serialized on the UI thread. An image change requested during
    // OCR runs only after the old worker has stopped and released its engine.
    Action pendingInput;
    static bool ClipboardHasPicture(){
        try{return Clipboard.ContainsImage()||Clipboard.ContainsFileDropList();}
        catch{return false;}
    }
    void RequestInput(Action next,string status){
        if(closing)return;
        if(!Working){next();return;}
        pendingInput=next;
        active.Cancel();
        Label("Stage",status);
    }
    void ChoosePicture(){RequestInput(Open,"正在停止，随后选择图片…");}
    void PastePicture(){
        if(Working&&!ClipboardHasPicture()){
            Warn("剪贴板里没有图片。请先复制图片或截图，当前识别会继续。");
            return;
        }
        RequestInput(Paste,"正在停止，随后粘贴新图…");
    }
    void ClearPicture(){RequestInput(ResetDocument,"正在停止并清空图片…");}
    void CancelScan(){
        pendingInput=null;
        if(active==null)return;
        active.Cancel();
        Label("Stage","正在取消…");
    }
    void SetBusy(bool value){
        Show("Busy",value);
        Enable("CaptureBar",!value);
        Enable("TopBar",!value);
        Enable("Welcome",!value);Enable("OutputTypes",!value);Enable("DocumentArea",!value);
        Enable("Workspace",!value);
        if(value)Get<Button>("Stop").Focus();
    }
    void FinishScan(CancellationTokenSource source){
        Action next=pendingInput;pendingInput=null;
        active=null;source.Dispose();SetBusy(false);
        if(closing){closing=false;Win.Close();return;}
        if(next!=null){
            Win.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
                if(!closing&&Win.IsVisible&&!Working)next();
            }));
        }else if(DocumentOpen)Get<TextBox>("DocText").Focus();
        else if(Current==null)Get<Button>("StartPaste").Focus();
        else Get<Button>("Paste").Focus();
    }
    // Releases only the in-memory document. No file or clipboard operation here.
    void ResetDocument(){
        if(Working||!Discard())return;
        SetCapture(null);
        ResetFormat();
        CloseDocument();Show("OutputTypes",false);
        redrawing=true;
        try{
            held=false;panning=false;drag=-1;mode=0;
            if(layer.IsMouseCaptured)layer.ReleaseMouseCapture();
            layer.Children.Clear();
            colCuts=null;rowCuts=null;corners=null;mergeLines=false;
            previousView=null;Original=null;Current=null;
            history.Clear();future.Clear();changed=false;
            sourceFile="";sourceName="表格";
            Grid.SelectedCells.Clear();
            Grid.ItemsSource=null;Grid.Columns.Clear();
            Get<Image>("Photo").Source=null;
            scale=1;fitting=true;
            frame.Width=double.NaN;frame.Height=double.NaN;
            viewer.ScrollToHome();
            Label("FileName","");Get<TextBlock>("FileName").ToolTip=null;
            Label("Scale","");Label("Summary","");Label("Dimension","");
            SetExportName("");
            Enable("Undo",false);Enable("Redo",false);
            Show("Review",false);Show("DropHint",false);
            Show("Workspace",false);Show("FileTools",false);
            SetMode(0);
            Show("Welcome",true);
        }finally{redrawing=false;}
        Label("FootRight","本机离线处理，无需安装 Office");
        Hint("已清空。可直接粘贴下一张截图，或选择图片。");
        Get<Button>("StartPaste").Focus();
    }
}
}
