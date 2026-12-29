using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
sealed partial class Desktop {
    ScrollViewer viewer;
    Canvas layer;
    FrameworkElement frame;
    double scale=1;
    bool fitting=true,held=false,panning=false;
    int mode=0;
    Point start,pivot;
    List<int> colCuts,rowCuts;
    int drag=-1;
    Point[] corners;
    bool dragCol,mergeLines;
    Picture previousView;
    SolidColorBrush Accent= new SolidColorBrush(Color.FromRgb(0,151,121));
    SolidColorBrush Gold= new SolidColorBrush(Color.FromRgb(238,141,34));
    void OnImageReady(){
        viewer=Get<ScrollViewer>("Viewer");layer=Get<Canvas>("Overlay");frame=Get<FrameworkElement>("Frame");
        Click("Fit",Fit);Click("Plus",()=>Zoom(1.25));Click("Minus",()=>Zoom(.8));
        Click("Crop",()=>SetMode(1));Click("CancelCrop",()=>SetMode(0));Click("Adjust",()=>SetMode(2));Click("CancelLines",()=>SetMode(0));
        Click("Perspective",()=>SetMode(3));Click("CancelCorners",()=>SetMode(0));
        Click("ApplyCorners",()=>{
            try{Rescan(Current.Image.Rectify(corners),null,false,false);}
            catch(ArgumentException ex){Warn(ex.Message);}
        });
        Click("SetCounts",ChooseCounts);
        Click("ClearLines",()=>{
            if(IsColumn()){colCuts=new List<int>{0,Current.Image.W};}else{rowCuts=new List<int>{0,Current.Image.H};}DrawLines();
        });
        Click("ApplyLines",()=>{
            var layout=new Layout{X=colCuts.ToArray(),Y=rowCuts.ToArray(),GridX=Current.Cuts.GridX,GridY=Current.Cuts.GridY,Manual=true,AutoMerge=mergeLines,Clipped=Current.Cuts.Clipped};
            Rescan(Current.Image,layout,false,false);
        });
        Get<RadioButton>("Cols").Checked+=(s,e)=>{if(mode==2)DrawLines();};
        Get<RadioButton>("Rows").Checked+=(s,e)=>{if(mode==2)DrawLines();};
        viewer.SizeChanged+=(s,e)=>{if(fitting&&Current!=null)Fit();};
        viewer.PreviewMouseWheel+=(s,e)=>{if(Current!=null&&(Keyboard.Modifiers&ModifierKeys.Control)!=0){Zoom(e.Delta>0?1.2:1/1.2);e.Handled=true;}};
        viewer.ScrollChanged+=(s,e)=>{if(fitting&&(e.ViewportWidthChange!=0||e.ViewportHeightChange!=0)&&Current!=null)Fit();};
        layer.MouseLeftButtonDown+=Down;layer.MouseRightButtonDown+=Right;layer.MouseMove+=Move;layer.MouseLeftButtonUp+=Up;
        layer.LostMouseCapture+=(s,e)=>{held=false;panning=false;drag=-1;};
    }
    bool IsColumn(){return Get<RadioButton>("Cols").IsChecked==true;}
    void SetMode(int value){
        if(value==0&&previousView!=null){Current.Image=previousView;previousView=null;Get<Image>("Photo").Source=Current.Image.Source();}
        mode=value;held=false;panning=false;drag=-1;
        if(layer.IsMouseCaptured)layer.ReleaseMouseCapture();
        Show("PhotoTools",mode==0);Show("LineTools",mode==2);Show("CropTools",mode==1);
        Show("CornerTools",mode==3);
        Enable("OutputTypes",mode==0);Enable("OutputPane",mode==0);Enable("Save",mode==0);Enable("Restore",mode==0);
        layer.Cursor=mode==0?Cursors.Hand:Cursors.Cross;
        layer.Children.Clear();
        if(mode==2){
            mergeLines=Current.Cuts.Manual?Current.Cuts.AutoMerge:Current.Cuts.GridX && Current.Cuts.GridY;
            colCuts=Current.Cuts.X.ToList();rowCuts=Current.Cuts.Y.ToList();
            DrawLines();
        }else if(mode==3){
            double w=Current.Image.W,h=Current.Image.H;
            double a=.07*w,b=.07*h;
            corners=new[]{new Point(a,b),new Point(w-a,b),new Point(w-a,h-b),new Point(a,h-b)};
            Hint("拖动圆点，或点击图片移动最近的圆点。四个角要沿表格外框排列。");
            DrawCorners();
        }else if(mode==1)Hint("请在图片上框选完整表格，松开后将重新识别。按 Esc 取消。");
        else {if(fitting&&Current!=null)Fit();Hint("单击单元格定位原图，双击修改。按住 Ctrl 滚动鼠标可缩放原图。");Highlight(false);}
    }
    internal void Fit(){
        if(Current==null)return;
        fitting=true;
        viewer.HorizontalScrollBarVisibility=viewer.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;
        double w=Math.Max(20,viewer.ActualWidth-28),h=Math.Max(20,viewer.ActualHeight-28);
        SetScale(Math.Min(w/Current.Image.W,h/Current.Image.H));
    }
    void SetScale(double next){
        scale=Math.Max(.01,Math.Min(8.0,next));
        frame.Width=Math.Max(1,scale*Current.Image.W);frame.Height=Math.Max(1,scale*Current.Image.H);
        Label("Scale",(scale*100).ToString("0")+"%");
        if(mode==2)DrawLines();else if(mode==3)DrawCorners();else Highlight(false);
    }
    void Zoom(double k){
        if(Current==null)return;fitting=false;
        viewer.HorizontalScrollBarVisibility=viewer.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        double x=(viewer.HorizontalOffset+viewer.ViewportWidth/2)/scale,y=(viewer.VerticalOffset+viewer.ViewportHeight/2)/scale;
        SetScale(scale*k);viewer.ScrollToHorizontalOffset(x*scale-viewer.ViewportWidth/2);
        viewer.ScrollToVerticalOffset(y*scale-viewer.ViewportHeight/2);
    }
    void DrawBox(double x,double y,double w,double h){
        var box=new Rectangle{Width=Math.Max(2,w),Height=Math.Max(2,h),Fill=new SolidColorBrush(Color.FromArgb(43,0,184,133)),Stroke=Accent,StrokeThickness=2,IsHitTestVisible=false};
        Canvas.SetLeft(box,x);Canvas.SetTop(box,y);layer.Children.Add(box);
    }
    void Highlight(bool adjust){
        if(mode!=0)return;
        layer.Children.Clear();
        if(!Valid(Row,Col))return;
        var b=Table[Row,Col].Box;if(b.IsEmpty)return;
        DrawBox(scale*b.X,scale*b.Y,scale*b.Width,scale*b.Height);
        if(adjust&&!fitting){
            double x=scale*Layout.Cx(b)+12,y=scale*Layout.Cy(b)+12;
            if(x<viewer.HorizontalOffset+15||x>viewer.HorizontalOffset+viewer.ViewportWidth-15)viewer.ScrollToHorizontalOffset(x-viewer.ViewportWidth/2);
            if(y<viewer.VerticalOffset+15||y>viewer.VerticalOffset+viewer.ViewportHeight-15)viewer.ScrollToVerticalOffset(y-viewer.ViewportHeight/2);
        }
    }
    void DrawLines(){
        layer.Children.Clear();
        bool col=IsColumn();
        foreach(int x in colCuts)layer.Children.Add(new Line{X1=x*scale,X2=x*scale,Y1=scale*rowCuts.First(),Y2=scale*rowCuts.Last(),Stroke=Accent,StrokeThickness=col?2:1,Opacity=col?.93:.65,IsHitTestVisible=false});
        foreach(int y in rowCuts)layer.Children.Add(new Line{X1=scale*colCuts.First(),X2=scale*colCuts.Last(),Y1=scale*y,Y2=scale*y,Stroke=Gold,StrokeThickness=col?1:2,Opacity=col?.65:.93,IsHitTestVisible=false});
        Hint((rowCuts.Count-1)+" 行 × "+(colCuts.Count-1)+" 列  ·  左键添加或拖动"+(col?"竖线":"横线")+"，右键删除内部分隔线。按 Esc 取消。");
    }
    int Nearest(List<int> cuts,double pos){
        int best=-1;double dist=6;
        for(int i=0;i<cuts.Count;i++){
            double d=Math.Abs(pos-scale*cuts[i]); if(d<=dist){dist=d;best=i;}
        }
        return best;
    }
    void DrawCorners(){
        layer.Children.Clear();
        var points=new PointCollection(corners.Select(p=>new Point(scale*p.X,scale*p.Y)));
        var mask=new GeometryGroup{FillRule=FillRule.EvenOdd};
        mask.Children.Add(new RectangleGeometry(new Rect(0,0,Current.Image.W*scale,Current.Image.H*scale)));
        var shape=new PathFigure{StartPoint=points[0],IsClosed=true,IsFilled=true};
        for(int i=1;i<4;i++)shape.Segments.Add(new LineSegment(points[i],true));
        mask.Children.Add(new PathGeometry(new[]{shape}));
        layer.Children.Add(new Path{Data=mask,Fill=new SolidColorBrush(Color.FromArgb(120,18,37,46)),IsHitTestVisible=false});
        layer.Children.Add(new Polygon{Points=points,Stroke=Accent,StrokeThickness=2,IsHitTestVisible=false});
        for(int i=0;i<4;i++){
            var dot=new Ellipse{Width=16,Height=16,Fill=Brushes.White,Stroke=Accent,StrokeThickness=3,IsHitTestVisible=false};
            Canvas.SetLeft(dot,points[i].X-8);Canvas.SetTop(dot,points[i].Y-8);layer.Children.Add(dot);
        }
    }
    Point ImagePoint(Point p){
        return new Point(Math.Max(0,Math.Min(Current.Image.W,p.X/scale)),Math.Max(0,Math.Min(Current.Image.H,p.Y/scale)));
    }
    void Down(object sender,MouseButtonEventArgs e){
        if(Current==null||Working)return;
        start=e.GetPosition(layer);held=true;layer.CaptureMouse();
        if(mode==0){
            pivot=new Point(viewer.HorizontalOffset,viewer.VerticalOffset);start=e.GetPosition(viewer);panning=false;
        }else if(mode==3){
            Point pt=ImagePoint(start);drag=Enumerable.Range(0,4).OrderBy(i=>(corners[i]-pt).LengthSquared).First();
            corners[drag]=pt;DrawCorners();
        }else if(mode==2){
            dragCol=IsColumn();var list=dragCol?colCuts:rowCuts;
            double pos=dragCol?start.X:start.Y;
            drag=Nearest(list,pos);
            int at=(int)Math.Round(pos/scale);
            if(drag==-1 && at>list.First()+3 && at<list.Last()-3 && list.All(q=>Math.Abs(q-at)>4)){
                list.Add(at);list.Sort();drag=list.IndexOf(at);DrawLines();
            }
        }
        e.Handled=true;
    }
    void Right(object sender,MouseButtonEventArgs e){
        if(mode!=2)return;
        var point=e.GetPosition(layer);bool col=IsColumn();var list=col?colCuts:rowCuts;
        int i=Nearest(list,col?point.X:point.Y);
        if(i>0 && i<list.Count-1){list.RemoveAt(i);DrawLines();}
        e.Handled=true;
    }
    void Move(object sender,MouseEventArgs e){
        Point pt=e.GetPosition(layer);
        if(!held){
            if(mode==2){
                bool col=IsColumn();
                layer.Cursor=Nearest(col?colCuts:rowCuts,col?pt.X:pt.Y)>=0?(col?Cursors.SizeWE:Cursors.SizeNS):Cursors.Cross;
            }
            return;
        }
        if(mode==0){
            var pos=e.GetPosition(viewer);var delta=pos-start;
            if(delta.Length>4)panning=true;
            if(panning){viewer.ScrollToHorizontalOffset(pivot.X-delta.X);viewer.ScrollToVerticalOffset(pivot.Y-delta.Y);}
        }else if(mode==1){
            layer.Children.Clear();
            DrawBox(Math.Min(start.X,pt.X),Math.Min(start.Y,pt.Y),Math.Abs(pt.X-start.X),Math.Abs(pt.Y-start.Y));
        }else if(mode==3&&drag>=0){
            corners[drag]=ImagePoint(pt);DrawCorners();
        }else if(drag>=0){
            var list=dragCol?colCuts:rowCuts;
            int a=drag==0?0:list[drag-1]+4;
            int b=drag==list.Count-1?(dragCol?Current.Image.W:Current.Image.H):list[drag+1]-4;
            if(b>=a)list[drag]=Math.Max(a,Math.Min(b,(int)Math.Round((dragCol?pt.X:pt.Y)/scale)));DrawLines();
        }
    }
    void Up(object sender,MouseButtonEventArgs e){
        if(!held)return;
        Point pt=e.GetPosition(layer);bool moved=panning;
        held=false;layer.ReleaseMouseCapture();
        if(mode==1){
            var box=RectI.FromLTRB((int)(Math.Min(start.X,pt.X)/scale),(int)(Math.Min(start.Y,pt.Y)/scale),(int)Math.Ceiling(Math.Max(start.X,pt.X)/scale),(int)Math.Ceiling(Math.Max(start.Y,pt.Y)/scale));
            box.Intersect(Current.Image.Bounds);
            if(box.Width<25||box.Height<20){layer.Children.Clear();Hint("选区太小。请拖动鼠标框选完整表格，或按 Esc 取消。");return;}
            Rescan(Current.Image.Crop(box),null,true,false);
        }else if(mode==0&&!moved){
            int x=(int)(pt.X/scale),y=(int)(pt.Y/scale);
            for(int r=0;r<Table.Rows;r++)for(int c=0;c<Table.Cols;c++)if(Table[r,c].Box.Contains(x,y)){Select(r,c);return;}
        }
    }
}
}
