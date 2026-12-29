using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RectI=System.Drawing.Rectangle;

namespace ShiBiao {
sealed class Rule {
    internal int At,From,To,Thickness;
    internal int Length {get{return To-From;}}
}
sealed class InkMap {
    internal int W,H;
    internal byte[] Gray,Mask;
    internal bool Negative;
    internal InkMap(Picture im) {
        W=im.W;H=im.H;
        Gray=new byte[W*H];Mask=new byte[W*H];
        int dark=0;
        byte[] p=im.Pixels;
        for(int i=0,k=0;i<Gray.Length;i++,k+=4){
            Gray[i]=(byte)((p[k]*29+p[k+1]*150+p[k+2]*77+128)>>8);if(Gray[i]<116)dark++;
        }
        Negative=dark>Gray.Length*.58;
        // A sliding local mean avoids keeping a large summed-area image.
        int rad=Math.Max(7,Math.Min(31,Math.Min(W,H)/25));
        int[] sums=new int[W];
        for(int y=-rad;y<H;y++) {
            int incoming=(y+rad)*W,outgoing=(y-rad-1)*W;
            if(y+rad<H)for(int x=0;x<W;x++) sums[x]+=Gray[incoming+x];
            if(y>rad)for(int x=0;x<W;x++)sums[x]-=Gray[outgoing+x];
            if(y<0)continue;
            int sum=0, nrows=Math.Min(y+rad+1,H)-Math.Max(0,y-rad);
            for(int x=-rad;x<W;x++){
                if(x+rad<W)sum+=sums[x+rad];
                if(x>rad)sum-=sums[x-rad-1];
                if(x<0)continue;
                int count=(Math.Min(x+rad+1,W)-Math.Max(0,x-rad))*nrows;
                int z=y*W+x;
                int diff=sum-Gray[z]*count;
                if((Negative?-diff:diff)>count*9)Mask[z]=1;
            }
        }
    }
    internal double Skew(){
        if(W<125||H<65)return 0;
        int total=0;
        for(int i=0;i<Mask.Length;i++) if(Mask[i]!=0)total++;
        if(total<180||total>Mask.Length*.38)return 0;
        int skip=1+total/44000;
        int[] xs=new int[total/skip+2],ys=new int[total/skip+2];
        int n=0,counter=0;
        for(int i=0;i<Mask.Length;i++)if(Mask[i]!=0&&counter++%skip==0){xs[n]=i%W;ys[n]=i/W;n++;}
        int margin=Math.Max(W,H)/6+6;
        var a=new int[H+2*margin];var b=new int[W+2*margin];
        Func<double,double> score=angle=>{
            Array.Clear(a,0,a.Length);Array.Clear(b,0,b.Length);
            double t=Math.Tan(angle*Math.PI/180.0);
            for(int i=0;i<n;i++){a[(int)(margin+ys[i]-t*xs[i]+.5)]++;b[(int)(margin+xs[i]+t*ys[i]+.5)]++;}
            double s=0;
            for(int j=1;j<a.Length;j++){double v=a[j]+a[j-1];s+=v*v;}
            for(int j=1;j<b.Length;j++){double v=b[j]+b[j-1];s+=v*v;}
            return s;
        };
        double zero=score(0),best=zero,deg=0;
        for(int i=-30;i<=30;i++) {
            double s=score(i*.2); if(s>best){best=s;deg=i*.2;}
        }
        double initial=deg;
        for(int i=-10;i<=10;i++){
            double d=initial+i*.02;double s=score(d);if(s>best){best=s;deg=d;}
        }
        return best>zero*1.105 && Math.Abs(deg)>.109 && Math.Abs(deg)<=6.1 ? deg : 0;
    }
    internal List<Rule> Rules(bool vertical) {
        int size=vertical?H:W,count=vertical?W:H,step=vertical?W:1;
        int limit=Math.Max(23,(int)(size*(vertical?.20:.25)));
        int gap=Math.Min(5,1+size/750);
        List<Rule> all=new List<Rule>();
        for(int r=0;r<count;r++) {
            int start=-1,last=-1,best=0,left=0,right=0,hits=0,solid=0,longest=0;
            int offset=vertical?r:r*W;
            for(int k=0;k<=size;k++) {
                if(k<size && Mask[offset+k*step]>0) {
                    if(start<0)start=k;
                    solid=k==last+1?solid+1:1; longest=Math.Max(longest,solid);
                    last=k;hits++;
                } else if(start>=0 && (k==size || k-last>gap)){
                    int length=last-start+1;
                    if(length>=limit && length>best && hits>=length*.79 && longest>=Math.Min(26,Math.Max(12,length*.12))){
                        best=length;left=start;right=last+1;
                    }
                    start=-1;hits=0;longest=0;solid=0;
                }
            }
            if(best>0)all.Add(new Rule{At=r,From=left,To=right,Thickness=1});
        }
        var merged=new List<Rule>();
        for(int i=0;i<all.Count;){
            int j=i+1;
            while(j<all.Count && all[j].At-all[j-1].At<=2)j++;
            var line=all.GetRange(i,j-i).OrderByDescending(x=>x.Length).First();
            int a=all[i].At,b=all[j-1].At;
            if(b-a<Math.Min(28,Math.Max(9,count/18))){
                merged.Add(new Rule{At=(a+b)/2,From=line.From,To=line.To,Thickness=b-a+1});
            }
            i=j;
        }
        if(merged.Count>=3) {
            int mid=Layout.Median(merged.Select(r=>r.Length));
            merged.RemoveAll(r=>r.Length<mid*.47);
        }
        return merged;
    }
    internal double Coverage(int at,int from,int to,bool vertical) {
        int size=vertical?W:H,n=0,c=0;
        int border=Math.Max(2,(to-from)/9);
        for(int u=from+border;u<to-border;u++){
            c++;
            for(int i=Math.Max(0,at-2);i<=Math.Min(at+2,size-1);i++)
                if(Mask[vertical?u*W+i:i*W+u]!=0){ n++;break;}
        }
        return c<3?1:(double)n/c;
    }
}

sealed class Layout {
    internal RectI SourceArea;
    internal int[] X,Y;
    internal int[] VerticalTones,HorizontalTones;
    internal int RuleTolerance=2;
    internal bool ShadedTitle;
    internal int Rows {get{return Y.Length-1;}}
    internal int Cols {get{return X.Length-1;}}
    internal bool GridX,GridY,Manual,Rectified,Clipped,AutoMerge,FullFallback;
    internal string Description {get{if(Rectified)return "整表校正";if(FullFallback)return "已改用全文定位";return Manual?"手动分隔":(GridX&&GridY?"有框表格":(GridX||GridY?"部分边框":"按文字排列"));}}
    internal RectI Box(int row,int col,int rs=1,int cs=1){return RectI.FromLTRB(X[col],Y[row],X[col+cs],Y[row+rs]);}
    internal static int Median(IEnumerable<int> source) {
        int[] v=source.OrderBy(x=>x).ToArray(); return v.Length==0?0:v[v.Length/2];
    }
    internal static int Cx(RectI r){return r.X+r.Width/2;}
    internal static int Cy(RectI r){return r.Y+r.Height/2;}
    internal static int Index(int[] cuts,int value) {
        int i=Array.BinarySearch(cuts,value);
        if(i<0)i=~i-1;
        return i<0||i>=cuts.Length-1?-1:i;
    }
    internal static int[] Compact(IEnumerable<int> values,int gap) {
        var sorted=values.OrderBy(x=>x).ToList();
        var v=new List<int>();
        foreach(int k in sorted)if(v.Count==0 || k-v.Last()>=gap)v.Add(k);
        return v.ToArray();
    }
    internal static Layout Analyze(InkMap map,List<RectI> words,bool textOnly) {
        var hor=textOnly?new List<Rule>():map.Rules(false);
        var vert=textOnly?new List<Rule>():map.Rules(true);
        int typical=Math.Max(6,Median(words.Select(b=>b.Height)));
        var g=new Layout();
        g.X=Axis(vert,hor,map.W,typical,words,true);
        g.Y=Axis(hor,vert,map.H,typical,words,false);
        if(!textOnly && words.Count>=4){
            int limit=Math.Max(1,words.Count/10);
            if(g.X!=null && words.Count(b=>Index(g.X,Cx(b))<0)>limit){g.X=null;g.FullFallback=true;}
            if(g.Y!=null && words.Count(b=>Index(g.Y,Cy(b))<0)>limit){g.Y=null;g.FullFallback=true;}
        }
        g.GridX=g.X!=null;g.GridY=g.Y!=null;
        if(g.Y==null)g.Y=RowsFromBoxes(words,map.H,typical);
        if(g.X==null)g.X=ColumnsFromBoxes(words,g.Y,map.W,typical);
        return g;
    }

    static int[] Axis(List<Rule> rules,List<Rule> across,int length,int typical,List<RectI> words,bool xAxis) {
        if(rules.Count==0)return null;
        int gap=Math.Max(5,Math.Min(16,typical/3));
        int a=rules.Min(r=>r.At), b=rules.Max(r=>r.At);
        bool span=across.Count>=2;
        if(span){
            int near=Median(across.Select(r=>r.From)),far=Median(across.Select(r=>r.To));
            if(near<a-gap)a=near;if(far>b+gap)b=far;
        }
        // If borders are cropped, some text may sit outside the first and last visible dividers.
        int needed=span?Math.Max(2,(int)Math.Ceiling(words.Count*.15)):1;
        if(a>=gap&&words.Count(r=>(xAxis?Cx(r):Cy(r))<a-gap)>=needed && (!span||a<typical*1.6))a=0;
        if(b<=length-gap&&words.Count(r=>(xAxis?Cx(r):Cy(r))>b+gap)>=needed && (!span||length-b<typical*1.6))b=length;
        if(!span && rules.Count<2 && (a>0 || b<length))return null;
        List<int> vals=rules.Where(r=>r.At>a+gap && r.At<b-gap).Select(r=>r.At).ToList();
        vals.Add(a);vals.Add(b);
        int[] result=Compact(vals,gap);
        if(result.Length<2)return null;
        if(result.Length==2 && (rules.Count<2||!span))return null;
        if(result.Length==2&&words.Count>1){
            if(!xAxis && RowsFromBoxes(words,length,typical).Length>2)return null;
            if(xAxis && words.Count>=3)return null;
        }
        return result;
    }
    sealed class Band {
        internal List<RectI> Words=new List<RectI>();
        internal int Center {get{return Median(Words.Select(Cy));}}
        internal int Top {get{return Words.Min(r=>r.Top);}}
        internal int Bottom {get{return Words.Max(r=>r.Bottom);}}
    }
    static int[] RowsFromBoxes(List<RectI> words,int h,int typical) {
        var bands=new List<Band>();
        foreach(var r in words.OrderBy(Cy)) {
            var last=bands.LastOrDefault();
            if(last==null || Cy(r)-last.Center>Math.Max(typical*.47,r.Height*.49)) {
                last=new Band();bands.Add(last);
            }
            last.Words.Add(r);
        }
        var cuts=new List<int>{0};
        for(int j=1;j<bands.Count;j++){
            var p=bands[j-1]; var q=bands[j];
            int cut=p.Bottom<q.Top?(p.Bottom+q.Top)/2:(p.Center+q.Center)/2;
            cuts.Add(cut);
        }
        cuts.Add(h);
        return Compact(cuts,3);
    }
    internal static int[] ColumnsFromBoxes(List<RectI> words,int[] rows,int w,int typical){
        var groups=words.GroupBy(r=>Index(rows,Cy(r))).Where(g=>g.Key>=0).Select(g=>g.OrderBy(x=>x.Left).ToList()).ToList();
        var cuts=new List<int>{0,w};
        Split(groups,0,w,typical,cuts,0);
        return Compact(cuts,Math.Max(4,typical/3));
    }
    static void Split(List<List<RectI>> groups,int a,int b,int height,List<int> cuts,int depth){
        if(b-a<height*.6||depth>18 || cuts.Count>=200)return;
        int[] votes=new int[b-a+1],cross=new int[b-a+1];
        int rows=0,min=Math.Max(2,(int)Math.Round(height*.26));
        foreach(var group in groups) {
            int end=-1; bool had=false;
            foreach(var t in group){
                if(Cx(t)<a||Cx(t)>=b)continue;
                had=true;int left=Math.Max(a,t.Left),right=Math.Min(b,t.Right);
                if(end>=a && left-end>=min){
                    int weight=left-end>height*.72?4:3;
                    votes[end-a]+=weight; votes[left-a]-=weight;
                }
                cross[left-a]++;cross[right-a]--;end=Math.Max(end,right);
            }
            if(had)rows++;
        }
        int best=0,v=0,c=0,low=0,high=0,start=0,prev=-1;
        for(int x=0;x<b-a;x++){
            v+=votes[x];c+=cross[x];int score=v-c*3;
            if(score!=prev)start=x;
            if(score>best || (score==best && x-start>high-low)){best=score;low=start;high=x;}
            prev=score;
        }
        if(best<Math.Max(3,Math.Min(12,rows*.60)))return;
        int cut=a+(low+high+1)/2;
        if(cut<=a+2||cut>=b-2)return;
        cuts.Add(cut);
        Split(groups,a,cut,height,cuts,depth+1); Split(groups,cut,b,height,cuts,depth+1);
    }
}
}
