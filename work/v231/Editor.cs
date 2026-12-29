using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ShiBiao {
sealed partial class Desktop {
    readonly List<Sheet> history=new List<Sheet>(),future=new List<Sheet>();
    bool redrawing;
    int Row {get{return Grid.CurrentCell.IsValid?Grid.Items.IndexOf(Grid.CurrentCell.Item):-1;}}
    int Col {get{return Grid.CurrentCell.IsValid?Grid.CurrentCell.Column.DisplayIndex:-1;}}
    ContextMenu EditMenu(){
        var m=new ContextMenu();
        Menu(m,"精细识别选中格",RereadSelection);
        m.Items.Add(new Separator());
        Menu(m,"在上方插入行",()=>ChangeSize(true,0));
        Menu(m,"在下方插入行",()=>ChangeSize(true,1));
        Menu(m,"删除当前行",()=>ChangeSize(true,-1));
        m.Items.Add(new Separator());
        Menu(m,"在左侧插入列",()=>ChangeSize(false,0));
        Menu(m,"在右侧插入列",()=>ChangeSize(false,1));
        Menu(m,"删除当前列",()=>ChangeSize(false,-1));
        m.Items.Add(new Separator());
        Menu(m,"合并选中区域",MergeSelection);
        Menu(m,"拆分所在合并区域",SplitSelection);
        m.Items.Add(new Separator());
        Menu(m,"清空选中内容",ClearSelected);
        Menu(m,"标为已核对",Approve);
        return m;
    }
    void OnEditorReady(){
        Click("Modify",()=>Pop(EditMenu(),Get<Button>("Modify")));
        Click("Undo",()=>Revert(true));Click("Redo",()=>Revert(false));Click("Review",Review);
        Grid.ContextMenu=EditMenu();
        Grid.LoadingRow+=(s,e)=>e.Row.Header=(e.Row.GetIndex()+1).ToString();
        Grid.CurrentCellChanged+=(s,e)=>{if(!redrawing&&mode==0)Highlight(true);};
        Grid.PreviewMouseRightButtonDown+=(s,e)=>{
            DependencyObject o=e.OriginalSource as DependencyObject;
            while(o!=null && !(o is DataGridCell) && (o is Visual || o is System.Windows.Media.Media3D.Visual3D))o=VisualTreeHelper.GetParent(o);
            var cell=o as DataGridCell;
            if(cell!=null&&!cell.IsEditing){if(!cell.IsSelected)Grid.SelectedCells.Clear();cell.IsSelected=true;Grid.CurrentCell=new DataGridCellInfo(cell);cell.Focus();}
        };
        Grid.CellEditEnding+=(s,e)=>{
            if(redrawing||e.EditAction!=DataGridEditAction.Commit)return;
            var box=e.EditingElement as TextBox;
            if(box==null)return;
            int r=e.Row.GetIndex(),c=e.Column.DisplayIndex;
            if(!Valid(r,c))return;
            string value=box.Text.Replace("\r\n","\n");
            if(Table[r,c].Text==value&&!Table[r,c].Check)return;
            Remember();
            if(value!=Table[r,c].Text && IsCovered(r,c))Table.UnmergeAt(r,c);
            Table[r,c].Text=value;Table[r,c].Check=false;
            UpdateInfo();
        };
        Grid.PreparingCellForEdit+=(s,e)=>{TextBox tb=e.EditingElement as TextBox;if(tb!=null)tb.SelectAll();};
    }
    bool IsCovered(int r,int c){
        for(int y=0;y<=r;y++)for(int x=0;x<=c;x++)
            if((x!=c||y!=r)&&x+Table[y,x].ColSpan>c&&y+Table[y,x].RowSpan>r)return true;
        return false;
    }
    bool Valid(int r,int c){return Table!=null&&r>=0&&r<Table.Rows&&c>=0&&c<Table.Cols;}
    void UpdateInfo(){
        int count=Table.Flags;
        Label("FootRight","已读 "+Table.Count+" 格  ·  低负载运行");
        Label("Summary",Table.Rows+" 行 × "+Table.Cols+" 列"+(changed?"  ·  已修改":""));
        var b=Get<Button>("Review");b.Content="待核对 "+count+"  ›";b.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
        Enable("Undo",history.Count>0);Enable("Redo",future.Count>0);
    }
    internal void Refresh(int r,int c){
        redrawing=true;Grid.ItemsSource=null;Grid.Columns.Clear();
        try{
            var display=new Style(typeof(TextBlock));
            display.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center));
            display.Setters.Add(new Setter(TextBlock.MarginProperty,new Thickness(8,5,7,5)));
            display.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));
            var editor=new Style(typeof(TextBox));
            editor.Setters.Add(new Setter(TextBox.PaddingProperty,new Thickness(5,2,4,2)));
            editor.Setters.Add(new Setter(TextBox.BorderThicknessProperty,new Thickness(0)));
            editor.Setters.Add(new Setter(TextBox.VerticalContentAlignmentProperty,VerticalAlignment.Center));
            editor.Setters.Add(new Setter(TextBox.MaxLengthProperty,32767));
            editor.Setters.Add(new Setter(TextBox.TextWrappingProperty,TextWrapping.Wrap));
            for(int i=0;i<Table.Cols;i++){
                string path="["+i+"]";
                var cs=new Style(typeof(DataGridCell),(Style)Win.Resources["CellBase"]);
                var warning=new DataTrigger{Binding=new Binding(path+".Check"),Value=true};
                warning.Setters.Add(new Setter(DataGridCell.BackgroundProperty,new SolidColorBrush(Color.FromRgb(255,243,199))));
                warning.Setters.Add(new Setter(DataGridCell.ToolTipProperty,"此处可能漏字或识别不准，请对照原图。双击编辑或右键标为已核对。"));
                cs.Triggers.Add(warning);
                int width=Math.Max(66,Math.Min(245,Table.Data.Max(row=>Export.VisibleWidth(row[i].Text))*8+26));
                Grid.Columns.Add(new DataGridTextColumn{
                    Header=Export.Letter(i),Width=new DataGridLength(width,DataGridLengthUnitType.Star),MinWidth=width,CellStyle=cs,ElementStyle=display,EditingElementStyle=editor,
                    Binding=new Binding(path+".Text"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.Explicit}
                });
            }
            Grid.ItemsSource=Table.Data;
        }finally{redrawing=false;}
        UpdateInfo();
        if(Valid(r,c))Select(r,c);else Highlight(false);
    }
    void Select(int r,int c){
        if(!Valid(r,c)||c>=Grid.Columns.Count)return;
        Grid.SelectedCells.Clear();
        var info=new DataGridCellInfo(Table.Data[r],Grid.Columns[c]);
        Grid.CurrentCell=info;Grid.SelectedCells.Add(info);
        Grid.ScrollIntoView(Table.Data[r],Grid.Columns[c]);Highlight(true);
    }
    void Remember(){
        history.Add(Table.Copy());
        int max=Math.Max(4,Math.Min(50,100000/Math.Max(1,Table.Rows*Table.Cols)));
        if(history.Count>max)history.RemoveAt(0);
        changed=true;future.Clear();
    }
    internal void Revert(bool undo){
        if(Table==null)return;
        Commit();
        var from=undo?history:future;var to=undo?future:history;if(from.Count==0)return;
        int r=Row,c=Col; to.Add(Table.Copy());Current.Table=from.Last();from.RemoveAt(from.Count-1);
        changed=true;Refresh(Math.Min(Table.Rows-1,r),Math.Min(Table.Cols-1,c));Hint(undo?"已撤销上一步。":"已重做。");
    }
    internal void ChangeSize(bool row,int action){
        Commit();int r=Row,c=Col;
        if(!Valid(r,c)){Hint("请先单击要操作的单元格。");return;}
        int count=row?Table.Rows:Table.Cols;
        if(action<0&&count==1){Hint("需要至少保留一行和一列。");return;}
        if(action>=0&&(Table.Rows*Table.Cols>=22000||!row&&count>=256)){Hint("行列数已达上限。");return;}
        Remember();
        if(action>0){if(row)r++;else c++;}
        Table.ChangeAxis(row,row?r:c,action>=0);
        Refresh(Math.Min(r,Table.Rows-1),Math.Min(c,Table.Cols-1));Hint("已调整表格。可以按 Ctrl + Z 撤销。");
    }
    void ClearSelected(){
        Commit();if(Grid.SelectedCells.Count==0)return;
        Remember();foreach(var selected in Grid.SelectedCells){var cell=((List<Cell>)selected.Item)[selected.Column.DisplayIndex];cell.Text="";cell.Check=false;}
        UpdateInfo();Hint("已清空选中内容。按 Ctrl + Z 可恢复。");
    }
    void Approve(){
        Commit();if(Grid.SelectedCells.Count==0)return;
        Remember();foreach(var selected in Grid.SelectedCells)((List<Cell>)selected.Item)[selected.Column.DisplayIndex].Check=false;
        UpdateInfo();Hint("已标为核对完成。");
    }
    void Review(){
        Commit();int n=Table.Rows*Table.Cols;int begin=Row>=0?Row*Table.Cols+Col:-1;
        for(int i=1;i<=n;i++){
            int k=(begin+i)%n,r=k/Table.Cols,c=k%Table.Cols;
            if(Table[r,c].Check){Select(r,c);Hint("请核对 "+Export.Letter(c)+(r+1)+"。双击修改，或右键选择“标为已核对”。");return;}
        }
        UpdateInfo();
    }
}
}
