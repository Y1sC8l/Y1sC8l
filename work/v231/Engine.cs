using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
sealed class Cell : INotifyPropertyChanged {
    string value="";
    bool check;
    internal int RowSpan=1,ColSpan=1;
    internal RectI Box,OriginalBox;
    internal float Confidence=1;
    internal CellLook Look=new CellLook();
    public bool Check {get{return check;} set{if(check!=value){check=value;On("Check");}}}
    public string Text {get{return value;}set{this.value=value??"";On("Text");}}
    public event PropertyChangedEventHandler PropertyChanged;
    void On(string name){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(name));}
    internal Cell Clone(){return new Cell{Text=Text,Check=Check,Box=Box,OriginalBox=OriginalBox,RowSpan=RowSpan,ColSpan=ColSpan,Confidence=Confidence,Look=Look};}
}
sealed class Sheet {
    internal List<List<Cell>> Data;
    internal bool Ruled;
    internal int Rows {get{return Data.Count;}}
    internal int Cols {get{return Data[0].Count;}}
    internal Cell this[int r,int c] {get{return Data[r][c];}}
    internal Sheet(int rows,int cols) {
        Data=new List<List<Cell>>();
        for(int y=0;y<rows;y++) Data.Add(Enumerable.Range(0,cols).Select(_=>new Cell()).ToList());
    }
    internal void UnmergeAt(int row,int col){
        for(int r=0;r<=row;r++)for(int c=0;c<=col;c++){
            Cell cell=this[r,c];
            if(r+cell.RowSpan<=row||c+cell.ColSpan<=col)continue;
            cell.RowSpan=cell.ColSpan=1;
            if(!cell.OriginalBox.IsEmpty)cell.Box=cell.OriginalBox;
            return;
        }
    }
    internal void ChangeAxis(bool rows,int at,bool insert){
        // Re-map merged rectangles without dropping the label when a leading row is removed.
        var moves=new List<Tuple<int,int,Cell>>();
        for(int r=0;r<Rows;r++)for(int c=0;c<Cols;c++){
            Cell root=this[r,c];
            if(root.RowSpan<2&&root.ColSpan<2)continue;
            int start=rows?r:c,span=rows?root.RowSpan:root.ColSpan;
            if(at<start||at>=start+span||(insert&&at==start))continue;
            if(!insert&&span==1)continue;
            if(rows)root.RowSpan+=insert?1:-1;
            else root.ColSpan+=insert?1:-1;
            if(!insert){
                if(at==start){
                    Cell replacement=this[rows?r+1:r,rows?c:c+1];
                    root.OriginalBox=replacement.OriginalBox;
                    moves.Add(Tuple.Create(r,c,root));
                }
                RectI area=RectI.Empty;
                for(int i=r;i<r+root.RowSpan+(rows?1:0);i++)for(int j=c;j<c+root.ColSpan+(rows?0:1);j++){
                    if((rows?i:j)==at)continue;
                    RectI box=this[i,j].OriginalBox;
                    if(!box.IsEmpty)area=area.IsEmpty?box:RectI.Union(area,box);
                }
                root.Box=area;
            }
        }
        if(rows){
            if(insert)Data.Insert(at,Enumerable.Range(0,Cols).Select(_=>new Cell()).ToList());
            else Data.RemoveAt(at);
        }else{
            foreach(var row in Data)if(insert)row.Insert(at,new Cell());else row.RemoveAt(at);
        }
        foreach(var move in moves)Data[move.Item1][move.Item2]=move.Item3;
    }
    internal Sheet Copy(){return new Sheet(0,0){Ruled=Ruled,Data=Data.Select(row=>row.Select(c=>c.Clone()).ToList()).ToList()};}
    internal int Flags {get{return Data.Sum(row=>row.Count(x=>x.Check));}}
    internal int Count {get{return Data.Sum(row=>row.Count(x=>x.Text.Length>0));}}
}
sealed class Scan {
    internal Picture Image,Input;
    internal Layout Cuts;
    internal Sheet Table;
    internal double Skew;
}
sealed class Engine: IDisposable {
    readonly Neural nn=new Neural();
    public void Dispose(){nn.Dispose();}
    internal Scan Read(Picture im,Layout manual,bool deskew,bool textOnly,Action<string,int> progress,CancellationToken token,bool detail=false){
        token.ThrowIfCancellationRequested();
        progress("正在分析图片",4);
        var map=new InkMap(im);
        if(manual!=null)return GridInk.Read(im,map,manual,nn,detail,progress,token);
        if(!textOnly){
            progress("正在寻找整张表格的交点和四角",8);
            Picture page;
            Layout detected=ScreenGrid.Find(im,map,token,out page);
            if(detected==null)detected=PhotoGrid.Find(map,im,token,out page);
            if(detected!=null){
                return GridInk.Read(page,Object.ReferenceEquals(im,page)?map:new InkMap(page),detected,nn,detail,progress,token);
            }
        }
        double deg=0;
        if(manual==null && deskew) {
            deg=map.Skew();
            if(deg!=0){im=im.Rotate(-deg);map=new InkMap(im);}
        }
        progress("正在定位文字与表格边框",12);
        var boxes=nn.LocateFull(im,map.Negative,token);
        Layout grid=Layout.Analyze(map,boxes,textOnly);
        if(!textOnly&&grid.GridX&&grid.GridY){
            int captured=boxes.Count(b=>Layout.Index(grid.X,Layout.Cx(b))>=0&&Layout.Index(grid.Y,Layout.Cy(b))>=0);
            if(captured>=boxes.Count*.88&&grid.Rows*grid.Cols>=boxes.Count*.74){
                var ruled=GridInk.Read(im,map,grid,nn,detail,progress,token);ruled.Skew=deg;return ruled;
            }
            if(captured<boxes.Count*.88||grid.Rows*grid.Cols<boxes.Count*.55){
                grid=Layout.Analyze(map,boxes,true);grid.FullFallback=true;
            }
        }
        if(grid.Cols<1||grid.Rows<1)throw new Exception("未找到表格，请框选更清晰的区域。");
        if(grid.Rows*grid.Cols>20000||grid.Cols>256)throw new Exception("检测到的行列过多，请分段截取表格。");
        progress("正在划分 "+grid.Rows+" 行 "+grid.Cols+" 列",25);
        var tab=new Sheet(grid.Rows,grid.Cols);
        var locations=new List<RectI>[grid.Rows,grid.Cols];
        foreach(var b in boxes){
            int r=Layout.Index(grid.Y,Layout.Cy(b)),c=Layout.Index(grid.X,Layout.Cx(b));
            if(r<0||c<0)continue;
            if(locations[r,c]==null)locations[r,c]=new List<RectI>();
            locations[r,c].Add(b);
        }
        bool[,] covered=new bool[grid.Rows,grid.Cols];
        List<TextPiece> pieces=new List<TextPiece>();
        for(int r=0;r<grid.Rows;r++){
            token.ThrowIfCancellationRequested();
            for(int c=0;c<grid.Cols;c++){
                Cell cell=tab[r,c];
                cell.OriginalBox=cell.Box=grid.Box(r,c);
                if(covered[r,c])continue;
                int cs=1,rs=1;
                var matches=locations[r,c]??new List<RectI>();
                if(!grid.Manual && grid.GridX && grid.GridY){
                    while(c+cs<grid.Cols && !covered[r,c+cs] && map.Coverage(grid.X[c+cs],grid.Y[r],grid.Y[r+1],true)<.62){
                        var others=locations[r,c+cs];
                        if(matches.Count>0 && others!=null)break;
                        if(others!=null)matches.AddRange(others);
                        covered[r,c+cs]=true;cs++;
                    }
                    if(cs==1)while(r+rs<grid.Rows && map.Coverage(grid.Y[r+rs],grid.X[c],grid.X[c+1],false)<.62){
                        var others=locations[r+rs,c];
                        if(matches.Count>0 && others!=null)break;
                        if(others!=null)matches.AddRange(others);
                        covered[r+rs,c]=true;rs++;
                    }
                }
                cell.RowSpan=rs;cell.ColSpan=cs;cell.Box=grid.Box(r,c,rs,cs);
                int before=pieces.Count;
                Extract(map,cell.Box,r,c,grid,matches,pieces);
                if(before==pieces.Count && matches.Count>0)cell.Check=true;
            }
        }
        nn.Recognize(im,pieces,(n,total)=>progress("正在识别文字  "+n+" / "+total,30+65*n/total),token,detail);
        token.ThrowIfCancellationRequested();
        foreach(var p in pieces) {
            Cell cell=tab[p.Row,p.Col];
            cell.Confidence=Math.Min(cell.Confidence,p.Confidence);
            if(p.NeedsReview||p.Disputed)cell.Check=true;
            cell.Look.InkHeight=Math.Max(cell.Look.InkHeight,p.Box.Height);
            if(p.Value.Length>0)cell.Text+=(cell.Text.Length==0?"":"\n")+p.Value;
        }
        progress("正在整理表格",99);
        return new Scan{Cuts=grid,Image=im,Skew=deg,Table=tab};
    }

    static int Quant(int[] hist,int count){
        for(int i=0;i<256;i++)if((count-=hist[i])<=0)return i;return 255;
    }
    internal static void Extract(InkMap map,RectI box,int r,int c,Layout grid,List<RectI> matches,List<TextPiece> pieces) {
        int px=grid.GridX?Math.Min(4,Math.Max(1,box.Width/30)):0;
        int py=grid.GridY?Math.Min(4,Math.Max(1,box.Height/18)):0;
        RectI limit=RectI.FromLTRB(box.X+px,box.Y+py,box.Right-px,box.Bottom-py);
        if(limit.Width<3||limit.Height<4)return;
        RectI roi=limit;
        if(matches.Count>0) {
            RectI zone=matches[0];
            foreach(var b in matches)zone=RectI.Union(zone,b);
            int ext=Math.Max(2,zone.Height/6);
            zone.Inflate(ext,ext); roi.Intersect(zone);
        }
        if(roi.Width<2||roi.Height<3)return;
        int[] hist=new int[256];int count=roi.Width*roi.Height;
        for(int y=roi.Top;y<roi.Bottom;y++)for(int x=roi.Left;x<roi.Right;x++)hist[map.Gray[y*map.W+x]]++;
        int bg=Quant(hist,count/2),lo=Quant(hist,Math.Max(1,count/500)),hi=Quant(hist,Math.Max(1,count-count/500));
        bool inv=bg<135 && hi-bg>bg-lo;
        int contrast=inv?hi-bg:bg-lo;
        if(contrast<(matches.Count>0?10:28))return;
        int threshold=Math.Max(9,(int)(contrast*.35));
        int w=roi.Width,h=roi.Height;
        byte[] ink=new byte[w*h];
        int[] rows=new int[h],cols=new int[w];
        for(int y=0;y<h;y++){
            int k=(y+roi.Y)*map.W+roi.X;
            for(int x=0;x<w;x++){
                if((inv?map.Gray[k+x]-bg:bg-map.Gray[k+x])>=threshold) {
                    ink[y*w+x]=1;rows[y]++;cols[x]++;
                }
            }
        }
        int edge=Math.Max(1,Math.Min(7,h/6));
        for(int y=0;y<h;y++){
            if(rows[y]>w*.82 && (y<edge||h-y<=edge)&&w>h*1.4){
                Array.Clear(ink,w*y,w);rows[y]=0;
            }
        }
        for(int x=0;x<w;x++){
            if(cols[x]>h*.82 && (x<edge||w-x<=edge) && w>=h*.55) {
                for(int y=0;y<h;y++)if(ink[y*w+x]>0){ink[y*w+x]=0;rows[y]--;}
            }
        }
        int first=-1,last=-1;
        int gap=Math.Max(2,Math.Min(9,h/9));
        for(int y=0;y<=h;y++){
            if(y<h && rows[y]>0){if(first<0)first=y;last=y;continue;}
            if(first<0 || (y<h&&y-last<=gap))continue;
            int left=w,right=-1,pixels=0;
            for(int yy=first;yy<=last;yy++)for(int x=0;x<w;x++)if(ink[yy*w+x]!=0){
                left=Math.Min(left,x);right=Math.Max(right,x);pixels++;
            }
            int bh=last+1-first,bw=right+1-left;
            if(bh>=3&&bw>=1&&pixels>=5 && (matches.Count>0 || (bh>=Math.Max(5,Math.Min(14,h*.15))&&pixels>Math.Max(7,w*h*.0009)&&pixels<bw*bh*.95))){
                var b=new RectI(roi.X+left,roi.Y+first,bw,bh);
                pieces.Add(new TextPiece(b,r,c,inv){Limit=limit});
            }
            first=-1;
        }
    }
}
}
