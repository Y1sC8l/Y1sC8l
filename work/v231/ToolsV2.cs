using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
sealed partial class Desktop {
    void FromOriginal(int next){
        if(Original==null||Current==null||Working)return;
        previousView=Current.Image;Current.Image=Original;
        Get<Image>("Photo").Source=Original.Source();SetMode(next);Fit();
        Hint(next==3?"在完整原图上拖动四个圆点，围住整张表格。":"请在完整原图上框选表格。按 Esc 返回识别结果。");
    }
    void ChooseCounts(){
        if(Current==null||mode!=2)return;
        var dialog=new Window{Title="设置行数和列数",Width=400,Height=318,ResizeMode=ResizeMode.NoResize,Owner=Win,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=Win.FontFamily,FontSize=14,ShowInTaskbar=false,Background=Brushes.White};
        var panel=new StackPanel{Margin=new Thickness(22,16,22,16)};
        panel.Children.Add(new TextBlock{Text="行数包括大标题和日期行。已有数量正确时保留原分隔线，调整后可继续拖动。",TextWrapping=TextWrapping.Wrap,Foreground=(Brush)Win.Resources["Muted"],Margin=new Thickness(0,0,0,12)});
        var fields=new StackPanel{Orientation=Orientation.Horizontal};
        TextBox[] edit=new TextBox[2];
        for(int i=0;i<2;i++){
            fields.Children.Add(new TextBlock{Text=i==0?"总行数":"总列数",VerticalAlignment=VerticalAlignment.Center});
            edit[i]=new TextBox{Text=((i==0?rowCuts.Count:colCuts.Count)-1).ToString(),Width=87,MaxLength=4,Padding=new Thickness(6,4,6,4),Margin=new Thickness(8,0,17,0)};
            fields.Children.Add(edit[i]);
        }
        panel.Children.Add(fields);
        var merge=new CheckBox{Content="根据原图边框恢复合并单元格",Margin=new Thickness(0,18,0,0),IsChecked=mergeLines,VerticalContentAlignment=VerticalAlignment.Center};
        var distribute=new CheckBox{Content="重新分配全部分隔线，并吸附到附近边框",Margin=new Thickness(0,11,0,0),IsChecked=false,VerticalContentAlignment=VerticalAlignment.Center};
        panel.Children.Add(merge);panel.Children.Add(distribute);
        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
        var cancel=new Button{Content="取消",IsCancel=true,Style=(Style)Win.Resources["Plain"],Margin=new Thickness(0,0,10,0)};
        var ok=new Button{Content="调整分隔线",Style=(Style)Win.Resources["Main"],IsDefault=true};
        ok.Click+=(s,e)=>{
            int rows,cols;
            if(!int.TryParse(edit[0].Text,out rows)||!int.TryParse(edit[1].Text,out cols)||rows<1||cols<1||cols>256||rows>2000||rows*cols>20000){
                MessageBox.Show(dialog,"请输入有效的行列数，单张图片最多支持 20000 格。");return;
            }
            try {
                var map=new InkMap(Current.Image);
                bool force=distribute.IsChecked==true;
                var yy=(!force&&rows==rowCuts.Count-1)?rowCuts:GridInk.Divide(map,rows,rowCuts.First(),rowCuts.Last(),false).ToList();
                var xx=(!force&&cols==colCuts.Count-1)?colCuts:GridInk.Divide(map,cols,colCuts.First(),colCuts.Last(),true).ToList();
                rowCuts=yy;colCuts=xx;mergeLines=merge.IsChecked==true;
                DrawLines();dialog.DialogResult=true;
            }catch(ArgumentException ex){MessageBox.Show(dialog,ex.Message);}
        };
        bar.Children.Add(cancel);bar.Children.Add(ok);panel.Children.Add(bar);dialog.Content=panel;dialog.ShowDialog();
    }
    async void RereadSelection(){
        if(Working||Table==null||mode!=0)return;
        Commit();
        int cols=Table.Cols;
        var todo=new Dictionary<int,RectI>();
        var layout=new PageLayout(Table);
        var rows=new Dictionary<List<Cell>,int>();
        for(int r=0;r<Table.Rows;r++)rows.Add(Table.Data[r],r);
        foreach(var info in Grid.SelectedCells){
            if(!info.IsValid)continue;
            int row;
            if(!rows.TryGetValue((List<Cell>)info.Item,out row))continue;
            int key=layout.Owner[row,info.Column.DisplayIndex];
            RectI b=Table[key/cols,key%cols].Box;
            if(b.Width>=4&&b.Height>=4)todo[key]=b;
        }
        if(todo.Count==0){Hint("请先选中有原图对应位置的单元格。");return;}
        var cts=new CancellationTokenSource();active=cts;
        var bar=Get<ProgressBar>("Progress");bar.Value=0;
        Label("Stage","正在准备选中的 "+todo.Count+" 格");SetBusy(true);
        try{
            Action<string,int> progress=(s,i)=>Win.Dispatcher.BeginInvoke(new Action(()=>{
                if(active==cts&&!cts.IsCancellationRequested){bar.Value=i;Label("Stage",s);}
            }));
            Picture photo=Current.Image;
            var results=await Task.Run(()=>GridInk.Reread(photo,todo,progress,cts.Token));
            cts.Token.ThrowIfCancellationRequested();
            int changedCount=0,unread=0;
            Remember();
            foreach(var pair in results){
                int index=pair.Key;
                Cell src=pair.Value,cell=Table[index/cols,index%cols];
                if(string.IsNullOrWhiteSpace(src.Text)){
                    cell.Check=true;unread++;
                    continue;
                }
                bool different=cell.Text!=src.Text;
                cell.Check=src.Check || (different&&cell.Text.Length>0);
                if(different){cell.Text=src.Text;changedCount++;}
                cell.Confidence=src.Confidence;
            }
            int first=results.Keys.Min();Refresh(first/cols,first%cols);
            Hint("已精读 "+results.Count+" 格，更新 "+changedCount+" 格。"+(unread>0?unread+" 格未读清，已保留原内容。":"")+"可按 Ctrl + Z 撤销。");
        }catch(OperationCanceledException){Hint("已取消重读，表格内容保留。");}
        catch(Exception ex){Warn("选区未能完成识别。\n\n"+ex.GetBaseException().Message);}
        finally{
            FinishScan(cts);
        }
    }
    void MergeSelection(){
        Commit();
        var selected=Grid.SelectedCells.Where(info=>info.IsValid).ToList();
        if(selected.Count<2){Hint("请先拖选一块矩形区域。");return;}
        int r1=selected.Min(i=>Grid.Items.IndexOf(i.Item)),r2=selected.Max(i=>Grid.Items.IndexOf(i.Item));
        int c1=selected.Min(i=>i.Column.DisplayIndex),c2=selected.Max(i=>i.Column.DisplayIndex);
        if(!Valid(r1,c1)||!Valid(r2,c2)||selected.Count!=(r2-r1+1)*(c2-c1+1)){Hint("请连续选中一个矩形区域。");return;}
        var parts=new List<string>();var area=RectI.Empty;bool check=false;
        for(int r=0;r<Table.Rows;r++)for(int c=0;c<Table.Cols;c++){
            var cell=Table[r,c];int end=r+cell.RowSpan-1,last=c+cell.ColSpan-1;
            if(end<r1||last<c1||r>r2||c>c2)continue;
            if(r<r1||c<c1||end>r2||last>c2){Warn("选区只包含了部分已合并的单元格。请先拆分，或完整选中该区域。");return;}
            if(!cell.Box.IsEmpty)area=area.IsEmpty?cell.Box:RectI.Union(area,cell.Box);
            if(cell.Text.Length>0)parts.Add(cell.Text);
            check|=cell.Check;
        }
        if(parts.Count>1&&!Confirm("合并后会把选中内容按顺序分行放到左上角。是否继续？"))return;
        Remember();
        for(int r=r1;r<=r2;r++)for(int c=c1;c<=c2;c++){
            Cell cell=Table[r,c];cell.RowSpan=cell.ColSpan=1;cell.Text="";cell.Check=false;
            if(!cell.OriginalBox.IsEmpty)cell.Box=cell.OriginalBox;
        }
        Cell root=Table[r1,c1];root.RowSpan=r2-r1+1;root.ColSpan=c2-c1+1;root.Box=area;root.Check=check;root.Text=string.Join("\n",parts);
        Refresh(r1,c1);Hint("已合并。点击“排版预览”查看导出效果。");
    }
    void SplitSelection(){
        Commit(); int y=Row,x=Col;
        if(!Valid(y,x))return;
        for(int r=0;r<=y;r++)for(int c=0;c<=x;c++){
            Cell cell=Table[r,c];
            if(cell.RowSpan==1&&cell.ColSpan==1||r+cell.RowSpan<=y||c+cell.ColSpan<=x)continue;
            Remember();cell.RowSpan=cell.ColSpan=1;
            if(!cell.OriginalBox.IsEmpty)cell.Box=cell.OriginalBox;
            Refresh(r,c);Hint("已拆分，文字保留在左上角。需要再次识别时，可在“调整行列”中指定分隔线。");return;
        }
        Hint("当前格未合并。");
    }
    static Brush Paint(string color){
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+color));
    }
    void ShowPrintLayout(){
        if(Table==null||Working)return;
        Commit();var page=new PageLayout(Table);
        Window window=new Window{Owner=Win,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title="原图排版预览",
            Width=Math.Min(1010,Win.ActualWidth-16),Height=Math.Min(900,Win.ActualHeight-12),MinHeight=320,MinWidth=410,ShowInTaskbar=false,FontFamily=Win.FontFamily,Background=Paint("EBF0F1")};
        int m=Table.Cols,n=Table.Rows;
        var x=new double[m+1];var y=new double[n+1];
        for(int i=0;i<m;i++)x[i+1]=x[i]+page.Widths[i]*7.3;
        for(int i=0;i<n;i++)y[i+1]=y[i]+page.Heights[i]*4.0/3;
        var picture=new DrawingGroup();
        int merges=0;
        using(var dc=picture.Open()){
            var gridPen=new Pen(Paint(Table.Ruled?"343C40":"B3BDC1"),1);
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,x[m]+32,y[n]+32));
            var face=new FontFamily("SimSun, Microsoft YaHei UI");
            var culture=CultureInfo.GetCultureInfo("zh-CN");
            for(int r=0;r<n;r++)for(int c=0;c<m;c++){
                if(page.Owner[r,c]!=r*m+c)continue;
                var cell=Table[r,c];
                if(cell.RowSpan>1||cell.ColSpan>1)merges++;
                double w=x[c+cell.ColSpan]-x[c],h=y[r+cell.RowSpan]-y[r];
                var box=new Rect(x[c]+16,y[r]+16,w,h);
                dc.DrawRectangle(Paint(page.Fill(cell)),gridPen,box);
                if(cell.Text.Length==0)continue;
                var family=new Typeface(face,FontStyles.Normal,page.Bold(cell)?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
                var ft=new FormattedText(cell.Text,culture,FlowDirection.LeftToRight,family,page.Size(cell)*4.0/3,Paint(cell.Look.Foreground),1.0);
                ft.MaxTextWidth=Math.Max(12,w-9);ft.MaxTextHeight=Math.Max(12,h-1);ft.Trimming=TextTrimming.CharacterEllipsis;
                ft.TextAlignment=cell.ColSpan>1||cell.Look.Alignment==1?TextAlignment.Center:cell.Look.Alignment==0?TextAlignment.Left:TextAlignment.Right;
                dc.DrawText(ft,new Point(box.Left+4.5,box.Top+Math.Max(0,(h-ft.Height)/2)));
            }
        }
        picture.Freeze();
        var preview=new Image{Source=new DrawingImage(picture),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(14)};
        var scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=preview};
        var panel=new DockPanel();
        var top=new DockPanel{Background=Brushes.White,Height=52};
        var close=new Button{Style=(Style)Win.Resources["Main"],Content="返回编辑",IsCancel=true,Margin=new Thickness(6,0,14,0)};
        DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
        double percent=Math.Min(1,Math.Max(.1,(window.Width-64)/(x[m]+32)));
        Action<double> zoom=(z)=>{percent=Math.Max(.04,Math.Min(4,z));preview.Width=(x[m]+32)*percent;preview.Height=(y[n]+32)*percent;};
        zoom(percent);
        foreach(string label in new[]{"放大","缩小","适宽"}){
            var control=new Button{Content=label,Style=(Style)Win.Resources["Plain"]};
            control.Click+=(s,e)=>zoom(label=="放大"?percent*1.25:label=="缩小"?percent*.8:Math.Max(.1,(window.ActualWidth-64)/(x[m]+32)));
            DockPanel.SetDock(control,Dock.Right);top.Children.Add(control);
        }
        top.Children.Add(new TextBlock{Text=n+" 行 × "+m+" 列，"+merges+" 处合并",VerticalAlignment=VerticalAlignment.Center,FontSize=14,Margin=new Thickness(14,0,4,0),TextTrimming=TextTrimming.CharacterEllipsis});
        DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        if(Get<CheckBox>("OriginalFormat").IsChecked!=true){
            var note=new TextBlock{Text="这是原图排版效果。请勾选“按原图排版”后再导出。",Margin=new Thickness(14,8,0,0),Foreground=Paint("80530E")};
            DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
        }
        panel.Children.Add(scroll);window.Content=panel;window.ShowDialog();
    }
}
}
