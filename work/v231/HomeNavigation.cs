using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PanelGrid=System.Windows.Controls.Grid;
using OfflineKit;

namespace ShiBiao {
sealed partial class Desktop {
    ToolHome home;
    PanelGrid landing,editor;
    Button back,resume;
    bool AtHome {get{return landing.Visibility==Visibility.Visible;}}
    bool HasResult {get{return Get<UIElement>("Welcome").Visibility!=Visibility.Visible;}}
    bool CanResume {get{return Working||HasResult||recentCapture!=null;}}

    void OnHomeReady(){
        landing=Get<PanelGrid>("LandingPanel");
        editor=Get<PanelGrid>("EditorPanel");
        back=Get<Button>("StartTools");
        resume=Get<Button>("ResumeWork");
        resume.Click+=(s,e)=>ShowEditor();
        home=new ToolHome(OpenHomeTool);
        System.Windows.Documents.TextElement.SetFontFamily(home,Win.FontFamily);
        PanelGrid.SetRow(home,2);
        landing.Children.Add(home);
        foreach(string name in new[]{"StartExcel","StartText","StartWord"})
            Get<RadioButton>(name).Checked+=(s,e)=>UpdateImportHeader();
        UpdateImportHeader();
        foreach(string name in new[]{"Welcome","Busy","CaptureBar"}){
            UIElement pane=Get<UIElement>(name);
            DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty,pane.GetType())
                .AddValueChanged(pane,(s,e)=>RefreshHomeNavigation());
        }
        Win.Loaded+=(s,e)=>{if(AtHome)home.Focus();};
        ShowHome();
    }
    void UpdateImportHeader(){
        bool word=Get<RadioButton>("StartWord").IsChecked==true;
        bool text=Get<RadioButton>("StartText").IsChecked==true;
        Label("FormatTitle",word?"图片转 Word":text?"提取文字":"图片转 Excel");
        string path=word?
            "M6 2.5H14L20 8.5V19.5Q20 21.5 18 21.5H6Q4 21.5 4 19.5V4.5Q4 2.5 6 2.5Z M14 2.5V8.5H20 M8 11.5L10 17.5L12 13L14 17.5L16 11.5":
            text?"M3 8V5Q3 3 5 3H8 M16 3H19Q21 3 21 5V8 M21 16V19Q21 21 19 21H16 M8 21H5Q3 21 3 19V16 M7.5 9V7.5H16.5V9 M12 7.5V16.5 M9.7 16.5H14.3":
            "M5 3.5H19Q21 3.5 21 5.5V18.5Q21 20.5 19 20.5H5Q3 20.5 3 18.5V5.5Q3 3.5 5 3.5Z M3 9H21 M3 14.7H21 M9.3 9V20.5 M15.3 9V20.5";
        Get<System.Windows.Shapes.Path>("FormatIcon").Data=Geometry.Parse(path);
    }
    void RefreshHomeNavigation(){
        back.Visibility=HasResult?Visibility.Collapsed:Visibility.Visible;
        resume.Visibility=CanResume?Visibility.Visible:Visibility.Collapsed;
        resume.Content=Working?"正在识别，返回查看进度  ›":HasResult?"返回当前识别结果  ›":"返回最近截图  ›";
    }
    void ShowHome(){
        RefreshHomeNavigation();
        Show("DropHint",false);
        // Hidden preserves the dimensions needed by a scan that is still running.
        editor.Visibility=Visibility.Hidden;
        landing.Visibility=Visibility.Visible;
        home.Reset();
        home.Focus();
    }
    internal void ShowEditor(){
        Show("DropHint",false);
        landing.Visibility=Visibility.Collapsed;
        editor.Visibility=Visibility.Visible;
        Get<Button>(Working?"Stop":HasResult?"Paste":"StartOpen").Focus();
    }
    void SelectHomeFormat(string id){
        if(Working)return;
        if(HasResult)SwitchFormat(id=="word"?2:id=="text"?1:0);
        else Get<RadioButton>(id=="word"?"StartWord":id=="text"?"StartText":"StartExcel").IsChecked=true;
    }
    void OpenHomeTool(string id){
        if(closing)return;
        switch(id){
            case "about":case "help":Help();return;
            case "excel":case "word":case "text":
                ShowEditor();SelectHomeFormat(id);return;
            case "snap":case "open":case "paste":
                bool existing=CanResume;
                ShowEditor();
                if(!existing)SelectHomeFormat("excel");
                if(id=="snap")ChooseSnip();
                else if(id=="open")ChoosePicture();
                else PastePicture();
                if(!existing&&!CanResume)ShowHome();
                return;
            default:OpenWebTool(id);return;
        }
    }
    void HomeKey(KeyEventArgs e){
        bool ctrl=Keyboard.Modifiers==ModifierKeys.Control;
        if(ctrl&&e.Key==Key.N){e.Handled=true;home.Reset();return;}
        if(ctrl&&e.Key==Key.V&&home.SearchFocused&&!ClipboardHasPicture())return;
        bool snip=Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Alt)&&e.Key==Key.S;
        if(snip||(ctrl&&(e.Key==Key.V||e.Key==Key.O))){
            e.Handled=true;
            if(!e.IsRepeat)OpenHomeTool(snip?"snap":e.Key==Key.V?"paste":"open");
        }
    }
    void HomeDrop(DragEventArgs e,bool commit){
        if(commit)Show("DropHint",false);
        if(closing||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
        e.Handled=true;
        string id="excel";
        for(DependencyObject node=home.InputHitTest(e.GetPosition(home)) as DependencyObject;
            node is Visual;node=VisualTreeHelper.GetParent(node)){
            var button=node as Button;
            if(button==null)continue;
            string tag=button.Tag as string;
            if(tag=="word"||tag=="text")id=tag;
            break;
        }
        if(!commit){
            e.Effects=Working?DragDropEffects.None:DragDropEffects.Copy;
            Label("DropText",Working?"请先完成当前识别":HasResult?"松开鼠标，替换当前图片":
                id=="word"?"松开鼠标，图片转 Word":id=="text"?"松开鼠标，提取文字":"松开鼠标，图片转 Excel");
            Show("DropHint",true);return;
        }
        if(Working)return;
        string[] files=e.Data.GetData(DataFormats.FileDrop) as string[];
        if(files==null||files.Length!=1){Warn("请拖入一张图片。处理多张图片时，请使用“批量图片转换”。");return;}
        ShowEditor();
        if(!HasResult)SelectHomeFormat(id);
        OpenPath(files[0]);
    }
}
}
