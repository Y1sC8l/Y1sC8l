using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
sealed class CellLook {
    internal int Alignment=1,InkHeight,Weight;
    internal string Background="FFFFFF",Foreground="151515";
    internal bool Heading;
}
static class GridInk {
    static int DarkLine(InkMap map,int u,int v,bool vertical,int delta){
        int size=vertical?map.W:map.H;
        if(v<delta||v>=size-delta)return 0;
        int q=vertical?u*map.W+v:v*map.W+u,side=vertical?delta:delta*map.W;
        int z=map.Gray[q],a=map.Gray[q-side]-z,b=map.Gray[q+side]-z;
        return map.Negative?Math.Min(-a,-b):Math.Min(a,b);
    }
    static double Strength(InkMap map,bool vertical,int pos,int first,int last,int width,bool flexible,int tone=-1,int tolerance=2){
        int len=last-first;
        if(len<5)return 1;
        if(tone>=0 && flexible){
            int skip=Math.Max(1,Math.Min(5,len/13)),total=0,found=0;
            for(int u=first+skip;u<last-skip;u++){
                int value=map.Gray[vertical?u*map.W+pos:pos*map.W+u];total++;
                if(Math.Abs(value-tone)<=tolerance)found++;
            }
            double agreement=found/(double)Math.Max(1,total);
            if(agreement>.79||agreement<.30)return agreement;
        }
        bool edge=false;int reach=Math.Max(2,Math.Min(5,len/14));
        int border=Math.Max(1,Math.Min(6,len/17));
        int step=Math.Max(1,len/440),count=0,hit=0,left=0,right=0,ln=0,rn=0;
        int delta=Math.Max(2,Math.Min(7,width+1));
        for(int i=first+border;i<last-border;i+=step){
            bool yes=false;
            int radius=flexible?width:0;
            for(int j=-radius;j<=radius;j++){
                if(DarkLine(map,i,pos+j,vertical,delta)>13){yes=true;break;}
            }
            if(yes){hit++;if(i-first<border+reach||last-i<=border+reach)edge=true;}count++;
            if(i-first<len*.23){ln++;if(yes)left++;}
            if(last-i<len*.23){rn++;if(yes)right++;}
        }
        double ratio=(double)hit/Math.Max(1,count);
        if(!flexible)return ratio;
        double l=(double)left/Math.Max(1,ln),r=(double)right/Math.Max(1,rn);
        // A centered word is sometimes printed across the gap in a merged header.
        if(ratio<.36||(!edge&&ratio<.81)||(l<.32&&r<.32&&ratio<.79))return .22*ratio;
        return .46*ratio+.30*Math.Max(l,r)+.24*Math.Min(l,r);
    }
    // A projection through repeated glyphs can be very dark but breaks at every cell margin.
    // Require evidence at both ends of a series of cells before adding an extra rule.
    static bool CrossesCells(InkMap map, bool vertical, int pos, int[] crossings, int d){
        int supported=0,usable=0,delta=Math.Max(2,Math.Min(7,d+1));
        for(int k=1;k<crossings.Length;k++){
            int a=crossings[k-1],b=crossings[k],len=b-a;
            if(len<8)continue;
            usable++;
            int skip=Math.Min(4,Math.Max(1,len/16)),band=Math.Min(6,Math.Max(2,len/12));
            int lead=0,tail=0,all=0,count=0;
            for(int t=a+skip;t<b-skip;t++){
                count++;
                if(DarkLine(map,t,pos,vertical,delta)<=13)continue;
                all++;
                if(t<a+skip+band)lead++;
                if(t>=b-skip-band)tail++;
            }
            if(lead>0&&tail>0&&all>=.76*count)supported++;
        }
        return usable>0&&supported>=Math.Max(1,(int)Math.Ceiling(.46*usable));
    }
    static bool HasStraightRun(InkMap map,bool vertical,int pos,int first,int last,int d){
        int need=Math.Min(32,Math.Max(6,(int)Math.Ceiling((last-first)*.25)));
        for(int j=-d;j<=d;j++){
            int run=0,miss=0;
            for(int i=first+1;i<last-1;i++){
                if(DarkLine(map,i,pos+j,vertical,d+1)>13){miss=0;if(++run>=need)return true;}
                else if(++miss>1)run=0;
            }
        }
        return false;
    }
    internal static int[] Supported(InkMap map,int[] axis,bool vertical,int[] other){
        if(axis.Length<4||other.Length<4)return axis;
        int width=Math.Min(4,Math.Max(2,Math.Min(map.W,map.H)/500));
        var keep=new List<int>{axis[0]};
        for(int i=1;i<axis.Length-1;i++){
            int hits=0;
            for(int j=1;j<other.Length;j++)
                if(Strength(map,vertical,axis[i],other[j-1],other[j],width,true)>=.72)hits++;
            if(hits>=Math.Max(1,(int)Math.Ceiling((other.Length-1)*.10)))keep.Add(axis[i]);
        }
        keep.Add(axis.Last());
        return keep.Count>=3&&keep.Count>=axis.Length*.54?keep.ToArray():axis;
    }
    internal static int[] Refine(InkMap map,int[] axis,bool vertical,int[] crossings){
        int across=vertical?map.W:map.H,along=vertical?map.H:map.W;
        int d=Math.Max(2,Math.Min(5,Math.Min(across,along)/450));
        double[] line=new double[across+1];
        for(int i=3;i<across-3;i++)line[i]=Strength(map,vertical,i,0,along,d,false);
        var gaps=new List<int>();for(int i=1;i<axis.Length;i++)gaps.Add(axis[i]-axis[i-1]);
        int pitch=Math.Max(10,Layout.Median(gaps)),margin=Math.Max(5,Math.Min(20,pitch/3));
        var result=new List<int>{0};
        for(int i=1;i<axis.Length-1;i++){
            int search=Math.Min(Math.Max(4,Math.Min(24,pitch/4)),Math.Min(axis[i]-axis[i-1],axis[i+1]-axis[i])/3);
            int best=axis[i];double max=0;
            for(int j=axis[i]-search;j<=axis[i]+search;j++){
                double value=line[j]+.35*(line[j-1]+line[j+1])-.008*Math.Abs(j-axis[i]);
                if(value>max){best=j;max=value;}
            }
            if(max<.20||(Math.Abs(best-axis[i])>3&&!CrossesCells(map,vertical,best,crossings,d)))best=axis[i];
            if(best>=result.Last()+5 && best<across-4)result.Add(best);
        }
        result.Add(across);
        // Recover a missed border from direct evidence, never by filling empty rows with guessed text.
        int[] baseline=result.ToArray();
        for(int i=1;i<baseline.Length;i++){
            int a=baseline[i-1],b=baseline[i];
            if(b-a<Math.Max(10,margin*2))continue;
            var peaks=new List<int>();
            for(int pos=a+margin;pos<=b-margin;pos++){
                if(line[pos]>.60&&line[pos]>=line[pos-1]&&line[pos]>line[pos+1])peaks.Add(pos);
            }
            foreach(int peak in peaks.OrderByDescending(z=>line[z])){
                if(result.All(t=>Math.Abs(t-peak)>=margin)&&CrossesCells(map,vertical,peak,crossings,d))result.Add(peak);
            }
        }
        return result.OrderBy(x=>x).ToArray();
    }
    // Optional width and height hints. Choose strong nearby rules, without changing the requested count.
    internal static int[] Divide(InkMap map,int count,int from,int to,bool vertical){
        if(count<1||count>2000||to-from<5*count)throw new ArgumentException("分隔后每格过小，请减少行列数或放大原图。");
        int[] cuts=new int[count+1]; cuts[0]=from;cuts[count]=to;
        if(count==1)return cuts;
        double pitch=(double)(to-from)/count;
        // Non-uniform tables often have a narrow label column or an extra-tall heading.
        // Prefer measured rules whenever they account for all requested divisions.
        var strengths=new double[to-from+1];
        int extent=vertical?map.H:map.W;
        int delta=Math.Max(2,Math.Min(5,Math.Min(map.W,map.H)/450));
        for(int j=from+5;j<=to-5;j++)strengths[j-from]=Strength(map,vertical,j,0,extent,delta,false);
        foreach(double threshold in new[]{.68,.53,.41,.31}){
            var peaks=new List<int>();
            int gap=Math.Max(5,Math.Min(10,(int)(pitch*.23)));
            for(int j=5;j<=to-from-5;j++){
                if(strengths[j]<threshold||strengths[j]<strengths[j-1]||strengths[j]<=strengths[j+1])continue;
                if(peaks.Count==0||j-peaks.Last()>=gap)peaks.Add(j);
                else if(strengths[j]>strengths[peaks.Last()])peaks[peaks.Count-1]=j;
            }
            if(peaks.Count==count-1){
                for(int i=1;i<count;i++)cuts[i]=from+peaks[i-1];
                return cuts;
            }
        }
        for(int i=1;i<count;i++){
            int x=from+(int)Math.Round(pitch*i);
            int radius=(int)Math.Min(pitch*.38,100);
            int a=Math.Max(cuts[i-1]+5,x-radius),b=Math.Min(to-(count-i)*5,x+radius);
            double best=.27;int mark=Math.Min(b,Math.Max(a,x));
            for(int j=a;j<=b;j++){
                double s=strengths[j-from]-.18*Math.Abs(x-j)/pitch;
                if(s>best){mark=j;best=s;}
            }
            cuts[i]=mark;
        }
        return cuts;
    }
    static int Root(int[] parent,int v){
        while(v!=parent[v]){parent[v]=parent[parent[v]];v=parent[v];}return v;
    }
    static int Tone(int[] h,int n,double f){
        int k=Math.Max(1,(int)(n*f));
        for(int i=0;i<256;i++)if((k-=h[i])<=0)return i;return 255;
    }
    static int[] Components(InkMap map,Layout g){
        int rows=g.Rows,cols=g.Cols;
        int[] parent=Enumerable.Range(0,rows*cols).ToArray();
        if(g.Manual?!g.AutoMerge:(!g.GridX||!g.GridY))return parent;
        int tol=Math.Min(4,Math.Max(2,Math.Min(map.W,map.H)/500));
        double[,] v=new double[rows,cols],h=new double[rows,cols];
        int[] vSeen=new int[cols],hSeen=new int[rows];
        for(int r=0;r<rows;r++)for(int c=0;c<cols;c++){
            if(c>0){
                v[r,c]=(r==0&&g.ShadedTitle)?0:Strength(map,true,g.X[c],g.Y[r],g.Y[r+1],tol,true,g.VerticalTones==null?-1:g.VerticalTones[c],g.RuleTolerance);
                if(g.Clipped&&(r==0||r+1==rows)&&v[r,c]>=.32&&v[r,c]<.56&&!HasStraightRun(map,true,g.X[c],g.Y[r],g.Y[r+1],tol))v[r,c]*=.45;
                if(v[r,c]>.46)vSeen[c]++;
            }
            if(r>0){
                h[r,c]=Strength(map,false,g.Y[r],g.X[c],g.X[c+1],tol,true,g.HorizontalTones==null?-1:g.HorizontalTones[r],g.RuleTolerance);
                if(g.Clipped&&(c==0||c+1==cols)&&h[r,c]>=.32&&h[r,c]<.56&&!HasStraightRun(map,false,g.Y[r],g.X[c],g.X[c+1],tol))h[r,c]*=.45;
                if(h[r,c]>.46)hSeen[r]++;
            }
        }
        for(int r=0;r<rows;r++)for(int c=0;c<cols;c++){
            int index=r*cols+c;
            if(c>0&&vSeen[c]>=Math.Max(1,rows*.18)&&v[r,c]<.37)
                parent[Root(parent,index)]=Root(parent,index-1);
            if(r>0&&hSeen[r]>=Math.Max(1,cols*.18)&&h[r,c]<.37)
                parent[Root(parent,index)]=Root(parent,index-cols);
        }
        // A broken or shadowed line may connect several unrelated cells. Accept rectangular unions only.
        int[] ids=new int[parent.Length];for(int i=0;i<ids.Length;i++)ids[i]=Root(parent,i);
        foreach(var group in Enumerable.Range(0,ids.Length).GroupBy(i=>ids[i]).ToList()){
            if(group.Count()==1)continue;
            int r1=group.Min(i=>i/cols),r2=group.Max(i=>i/cols);
            int c1=group.Min(i=>i%cols),c2=group.Max(i=>i%cols);
            bool rectangle=(r2-r1+1)*(c2-c1+1)==group.Count();
            if(rectangle)foreach(int index in group){
                int r=index/cols,c=index%cols;
                if((r>r1&&h[r,c]>.55)||(c>c1&&v[r,c]>.55)){rectangle=false;break;}
            }
            foreach(int index in group)ids[index]=rectangle?r1*cols+c1:index;
        }
        return ids;
    }
    // Cache exact normalised text rasters for this pass only. Never fuzzy-match amounts or identifiers.
    static void RecognizeDistinct(Picture prepared,List<TextPiece> pieces,Neural nn,Action<int,int> report,CancellationToken token,bool careful){
        var seen=new Dictionary<string,TextPiece>(StringComparer.Ordinal);
        var sources=new Dictionary<TextPiece,TextPiece>();
        var unique=new List<TextPiece>();
        int budget=2400000;
        foreach(var p in pieces){
            token.ThrowIfCancellationRequested();
            RectI box=p.Box,limit=p.Limit;
            int rx=Math.Max(2,box.Height/4),ry=Math.Max(1,box.Height/5);
            int pw=box.Width+2*rx,ph=box.Height+2*ry,n=pw*ph;
            if(n>65536||n>budget||limit.IsEmpty){unique.Add(p);continue;}
            byte[] ink=new byte[n];
            for(int y=limit.Top;y<limit.Bottom;y++)for(int x=limit.Left;x<limit.Right;x++){
                int dest=(y-box.Y+ry)*pw+x-box.X+rx;
                ink[dest]=(byte)(255-prepared.Pixels[(y*prepared.W+x)*4]);
            }
            string key=p.Col+"/"+box.Width+"/"+box.Height+"/"+Convert.ToBase64String(ink);
            TextPiece src;
            if(seen.TryGetValue(key,out src))sources.Add(p,src);
            else{seen.Add(key,p);unique.Add(p);budget-=n;}
        }
        nn.Recognize(prepared,unique,report,token,careful);
        foreach(var pair in sources){
            var target=pair.Key;
            var original=pair.Value;
            target.Value=original.Value;target.Confidence=original.Confidence;target.Lowest=original.Lowest;
            target.Width=original.Width;target.Disputed=original.Disputed;
        }
    }
    internal static Scan Read(Picture image,InkMap map,Layout g,Neural nn,bool careful,Action<string,int> output,CancellationToken token){
        int n=g.Rows,m=g.Cols;
        if(n<1||m<1||m>256||n*m>20000)throw new ArgumentException("表格分隔线过多，请先框选单张表格。");
        output("按表格线划分 "+n+" 行 "+m+" 列",18);
        var t=new Sheet(n,m){Ruled=g.Manual||g.GridX&&g.GridY};
        int[] ids=Components(map,g);
        for(int i=0;i<ids.Length;i++){
            int r=i/m,c=i%m,pr=ids[i]/m,pc=ids[i]%m;
            t[r,c].OriginalBox=t[r,c].Box=g.Box(r,c);
            t[pr,pc].RowSpan=Math.Max(t[pr,pc].RowSpan,r-pr+1);
            t[pr,pc].ColSpan=Math.Max(t[pr,pc].ColSpan,c-pc+1);
        }
        byte[] normalized=new byte[image.Pixels.Length];
        List<TextPiece> pieces=new List<TextPiece>();
        for(int r=0;r<n;r++){
            token.ThrowIfCancellationRequested();
            for(int c=0;c<m;c++){
                if(ids[r*m+c]!=r*m+c)continue;
                var cell=t[r,c];
                cell.Box=g.Box(r,c,cell.RowSpan,cell.ColSpan);
                cell.Look.Heading=cell.ColSpan==m && m>=2;
                ReadCell(image,map,cell,r,c,pieces,normalized);
                if((g.Clipped&&c==0&&cell.ColSpan==1)||(g.ShadedTitle&&r==0&&c==0))cell.Check=true;
            }
        }
        token.ThrowIfCancellationRequested();
        if(g.Clipped&&n>=5){
            for(int c=0;c<m;c+=Math.Max(1,m-1)){
                int centered=0,present=0;
                for(int r=0;r<n;r++){
                    var cell=t[r,c];
                    if(cell.ColSpan!=1||cell.Look.InkHeight==0)continue;
                    present++;
                    if(cell.Look.Alignment==1)centered++;
                }
                if(present>=5&&centered>=present*.76){
                    for(int r=0;r<n;r++)if(t[r,c].ColSpan==1)t[r,c].Look.Alignment=1;
                }
            }
        }
        var prepped=new Picture(image.W,image.H,normalized);
        RecognizeDistinct(prepped,pieces,nn,(a,b)=>output("正在识别文字   "+a+" / "+b,25+70*a/b),token,careful);
        if(g.VerticalTones!=null&&g.HorizontalTones!=null)NumericReview.Flag(prepped,pieces,token);
        foreach(var p in pieces){
            Cell cell=t[p.Row,p.Col];
            cell.Confidence=Math.Min(cell.Confidence,p.Confidence);
            cell.Check|=p.NeedsReview||p.Disputed||p.Box.Height<=7;
            if(!string.IsNullOrEmpty(p.Value))cell.Text+=(cell.Text==""?"":"\n")+p.Value;
        }
        // Flag isolated gaps for review without filling them with invented values.
        var rowText=new int[n];var colText=new int[m];var rowCells=new int[n];var colCells=new int[m];
        for(int r=0;r<n;r++)for(int c=0;c<m;c++){
            var cell=t[r,c];
            if(ids[r*m+c]!=r*m+c||cell.RowSpan!=1||cell.ColSpan!=1)continue;
            rowCells[r]++;colCells[c]++;
            if(cell.Text.Length>0){rowText[r]++;colText[c]++;}
        }
        for(int r=0;r<n;r++)for(int c=0;c<m;c++){
            var cell=t[r,c];
            if(ids[r*m+c]!=r*m+c||cell.Text.Length!=0)continue;
            bool hole=cell.RowSpan==1&&cell.ColSpan==1&&rowText[r]>=3&&colText[c]>=3
                &&rowText[r]==rowCells[r]-1&&colText[c]>=.78*colCells[c];
            if(cell.Look.InkHeight>0||hole)cell.Check=true;
        }
        output("正在整理合并单元格和排版",99);
        return new Scan{Image=image,Table=t,Cuts=g};
    }
    internal static Dictionary<int,Cell> Reread(Picture page,Dictionary<int,RectI> boxes,Action<string,int> output,CancellationToken token){
        // Use a local crop and only submit the selected text areas to the recognizer.
        RectI zone=boxes.Values.Aggregate((a,b)=>RectI.Union(a,b));zone.Intersect(page.Bounds);
        var picture=zone==page.Bounds?page:page.Crop(zone);
        var map=new InkMap(picture);
        var results=new Dictionary<int,Cell>();
        var pieces=new List<TextPiece>();
        byte[] normalized=new byte[picture.Pixels.Length];
        foreach(var target in boxes){
            token.ThrowIfCancellationRequested();
            RectI region=target.Value;region.Offset(-zone.Left,-zone.Top);region.Intersect(picture.Bounds);
            var item=new Cell{Box=region};
            results.Add(target.Key,item);
            if(region.Width>=3&&region.Height>=3)ReadCell(picture,map,item,target.Key,0,pieces,normalized);
        }
        token.ThrowIfCancellationRequested();
        using(var recognizer=new Neural()){
            recognizer.Recognize(new Picture(picture.W,picture.H,normalized),pieces,
                (a,b)=>output("正在核对选区文字   "+a+" / "+b,15+83*a/b),token,true);
        }
        foreach(var piece in pieces){
            Cell cell=results[piece.Row];
            cell.Check|=piece.NeedsReview||piece.Disputed||piece.Box.Height<=7;
            cell.Confidence=Math.Min(cell.Confidence,piece.Confidence);
            if(!string.IsNullOrEmpty(piece.Value))cell.Text+=(cell.Text==""?"":"\n")+piece.Value;
        }
        return results;
    }
    // An isolated one-pixel remnant of a border should not stretch the box across a large blank gap.
    static bool EdgeFragment(int[] cols,int height,bool reverse){
        int n=cols.Length,other=reverse?-1:1,origin=reverse?n-1:0;
        int span=Math.Min(30,Math.Max(8,(int)(height*.7)));
        if(n<2*span+4||cols[origin]==0||cols[origin]>height*.60)return false;
        for(int k=1;k<=span;k++)if(cols[origin+other*k]>0)return false;
        int otherInk=0;
        for(int k=span+1;k<n;k++)otherInk+=cols[origin+other*k];
        return otherInk>=Math.Max(14,height*1.8);
    }
    static void ReadCell(Picture im,InkMap map,Cell cell,int row,int col,List<TextPiece> pieces,byte[] dst){
        RectI outer=cell.Box;
        int inset=Math.Max(1,Math.Min(4,Math.Min(outer.Width,outer.Height)/14));
        RectI b=RectI.FromLTRB(outer.Left+inset,outer.Top+inset,outer.Right-inset,outer.Bottom-inset);
        if(b.Width<3||b.Height<3)return;
        int w=b.Width,h=b.Height,total=w*h;
        int[] hist=new int[256];
        for(int y=b.Y;y<b.Bottom;y++)for(int k=y*map.W+b.Left,endPixel=k+w;k<endPixel;k++)hist[map.Gray[k]]++;
        int mid=Tone(hist,total,.5),dark=Tone(hist,total,.008),light=Tone(hist,total,.992);
        bool invert=mid<145 && light-mid>mid-dark;
        if(mid<145&&light-mid<19&&total>900&&Tone(hist,total,.9985)-mid>Math.Max(30,mid-Tone(hist,total,.0015)))invert=true;
        int bg=Tone(hist,total,invert?.30:.70);
        bg=invert?Math.Max(bg,mid-10):Math.Min(bg,mid+10);
        int contrast=invert?light-bg:bg-dark;
        long sr=0,sg=0,sb=0;int sample=0,step=Math.Max(1,Math.Min(h,w)/20);
        for(int y=b.Top;y<b.Bottom;y+=step)for(int x=b.Left;x<b.Right;x+=step){
            int pos=y*map.W+x;
            if(Math.Abs(map.Gray[pos]-bg)>12)continue;
            sr+=im.Pixels[pos*4+2];sg+=im.Pixels[pos*4+1];sb+=im.Pixels[pos*4];sample++;
        }
        if(sample>0){
            int red=(int)(sr/sample),green=(int)(sg/sample),blue=(int)(sb/sample);
            int spread=Math.Max(red,Math.Max(green,blue))-Math.Min(red,Math.Min(green,blue));
            if(invert || spread>=30 || (spread>=17&&bg>215)){
                cell.Look.Background=red.ToString("X2")+green.ToString("X2")+blue.ToString("X2");
                if(invert)cell.Look.Foreground="FFFFFF";
            }
        }
        if(contrast<19 && total>900){
            int rare=Tone(hist,total,invert?.9985:.0015);
            if(Math.Abs(rare-bg)>=38)contrast=Math.Abs(rare-bg);
        }
        if(contrast<19)return;
        int limit=Math.Max(12,(int)Math.Round(contrast*(cell.Look.Heading&&w>8*h?.48:.33)));
        int floor=Math.Max(5,(int)(contrast*.11)),range=Math.Max(14,(int)(contrast*.94)-floor);
        int[] rows=new int[h],cols=new int[w];byte[] mask=new byte[total];
        for(int y=0;y<h;y++){
            int start=(b.Y+y)*map.W+b.X;
            for(int x=0;x<w;x++){
                int i=start+x,gray=map.Gray[i],score=invert?gray-bg:bg-gray;
                if(score>=limit){mask[y*w+x]=1;rows[y]++;cols[x]++;}
                int value=255-Math.Min(255,Math.Max(0,(score-floor)*255/range));
                int offset=i*4;dst[offset]=dst[offset+1]=dst[offset+2]=(byte)value;dst[offset+3]=255;
            }
        }
        int border=Math.Min(6,Math.Max(1,Math.Min(w,h)/7));
        bool dropStart=EdgeFragment(cols,h,false),dropEnd=EdgeFragment(cols,h,true);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            bool remove=(x<border||x>=w-border)&&cols[x]>=h*.68;
            remove|=(y<border||y>=h-border)&&rows[y]>=w*.71;
            remove|=(x==0&&dropStart)||(x==w-1&&dropEnd);
            if(!remove)continue;
            mask[y*w+x]=0;
            int offset=((y+b.Y)*map.W+b.X+x)*4;dst[offset]=dst[offset+1]=dst[offset+2]=255;
        }
        Array.Clear(rows,0,h);
        int amount=0,edgeOnly=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(mask[y*w+x]!=0){rows[y]++;amount++;if(x==0||x==w-1)edgeOnly++;}
        if(amount>=5&&w>=12&&h>=11&&(contrast<95||edgeOnly==amount)){
            int center=0;
            for(int y=2;y<h-2&&center<3;y++)for(int x=2;x<w-2&&center<3;x++)center+=mask[y*w+x];
            if(center<3){cell.Check=contrast>=95||amount>=Math.Max(20,total*.01);return;}
        }
        if(amount<Math.Max(5,total*.0006))return;
        int rowMin=Math.Min(4,Math.Max(1,w/140));
        int gap=Math.Max(2,Math.Min(8,h/11)),first=-1,last=-1;
        int startCount=pieces.Count;
        int textLeft=w,textRight=-1;
        for(int y=0;y<=h;y++){
            if(y<h && rows[y]>=rowMin){if(first<0)first=y;last=y;continue;}
            if(first<0 || (y<h&&y-last<=gap))continue;
            int left=w,right=-1,pixels=0;
            for(int l=first;l<=last;l++)for(int x=0;x<w;x++)if(mask[l*w+x]>0){
                left=Math.Min(left,x);right=Math.Max(right,x);pixels++;
            }
            int bh=last-first+1,bw=right-left+1;
            bool dash=bh<4 && first>h*.20&&last<h*.8&&bw>=Math.Max(5,h*.18)
                &&Math.Max(rows[first],Math.Max(rows[last],rows[(first+last)/2]))>=bw*.66;
            if(dash){int cy=(first+last)/2;bh=Math.Min(h,Math.Max(6,h*2/3));first=Math.Max(0,Math.Min(h-bh,cy-bh/2));}
            bool edgeRun=bh<=h*.28&&bw>w*.78&&(first<=1||last>=h-2)&&(contrast<48||bw>bh*15||pixels<.05*bw*bh);
            if(!edgeRun && (bh>=4 || dash) && bw>=1 && pixels>=Math.Max(5,dash?bw*.7:bh*.85) && (bw>=2||bh>h*.32)){
                var rect=new RectI(b.X+left,b.Y+first,bw,bh);
                RectI clip=rect;clip.Inflate(Math.Max(2,bh/4),Math.Max(1,bh/5));clip.Intersect(b);
                pieces.Add(new TextPiece(rect,row,col,false){Limit=clip});
                cell.Look.InkHeight=Math.Max(cell.Look.InkHeight,bh);
                cell.Look.Weight=Math.Max(cell.Look.Weight,pixels*100/(bw*bh));
                textLeft=Math.Min(textLeft,left);textRight=Math.Max(textRight,right);
            }
            first=-1;
        }
        if(pieces.Count==startCount && amount>Math.Max(16,total*.012))cell.Check=true;
        if(textRight>=textLeft&&!cell.Look.Heading){
            int diff=textLeft-(w-1-textRight);
            bool nearEdge=Math.Min(textLeft,w-1-textRight)<=Math.Max(3,Math.Min(8,w/20));
            if(Math.Abs(diff)>Math.Max(6,w*.145)||(nearEdge&&Math.Abs(diff)>=Math.Max(8,w*.065)))cell.Look.Alignment=diff<0?0:2;
        }
    }
}
}
