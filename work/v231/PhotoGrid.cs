using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
// Lines are located independently, so a camera view need not have a common skew angle.
sealed class PhotoGrid {
    internal sealed class Stroke {
        internal double Slope,Intercept;
        internal int From,To,Rank;
        internal double At(double u){return Intercept+Slope*u;}
        internal bool Reaches(double u,int eps){return u>=From-eps && u<=To+eps;}
    }
    sealed class Probe {
        readonly InkMap im;
        readonly int along,across,du,dv,rad,stride,tol,polarity;
        readonly CancellationToken token;
        internal Probe(InkMap map,bool vertical,CancellationToken ct){
            im=map;token=ct;
            along=vertical?im.H:im.W;across=vertical?im.W:im.H;
            du=vertical?im.W:1;dv=vertical?1:im.W;
            rad=Math.Max(2,Math.Min(9,Math.Min(along,across)/350));
            tol=Math.Max(2,Math.Min(6,Math.Min(along,across)/580));
            stride=Math.Max(1,(along+260)/261);
            polarity=im.Negative?-1:1;
        }
        int Ridge(int u,int v){
            if(v<0||v>=across||u<0||u>=along)return 0;
            int pos=u*du+v*dv;
            int center=im.Gray[pos];
            int left=v<rad?255:(im.Gray[pos-rad*dv]-center)*polarity;
            int right=v+rad>=across?255:(im.Gray[pos+rad*dv]-center)*polarity;
            return Math.Min(left,right);
        }
        int Near(int u,int v,int radius,out int strength){
            int found=-1;strength=0;
            int a=Math.Max(0,v-radius),b=Math.Min(across-1,v+radius);
            for(int j=a;j<=b;j++){
                int value=Ridge(u,j);
                if(value<14)continue;
                int score=Math.Min(105,value)-Math.Abs(j-v)*7;
                if(score>strength){strength=score;found=j;}
            }
            return found;
        }
        int[] Samples(){
            var hits=new List<int>();
            int side=Math.Max(2,Math.Min(7,rad+1));
            for(int u=side;u<along-side;u+=stride){
                int added=0;
                for(int v=0;v<across;v++) {
                    int signal=Ridge(u,v);if(signal<18)continue;
                    if(v>0&&Ridge(u,v-1)>signal || v+1<across&&Ridge(u,v+1)>=signal)continue;
                    int value;
                    if(Near(u-side,v,1,out value)<0||Near(u+side,v,1,out value)<0)continue;
                    hits.Add(u);hits.Add(v);
                    if(++added>245)break;
                    v++;
                }
                token.ThrowIfCancellationRequested();
            }
            return hits.ToArray();
        }
        internal List<Stroke> Find(){
            var points=Samples(); var result=new List<Stroke>();
            int center=along/2, margin=along/8+10, size=across+2*margin;
            int[] counts=new int[size],best=new int[size];
            double[] bestSlope=new double[size];
            int half=Math.Min(320,Math.Max(24,(int)Math.Ceiling(.19*along/tol)));
            int minVotes=Math.Max(12,(int)(along/(double)stride*.17));
            if(points.Length<2*minVotes)return result;
            for(int k=-half;k<=half;k++){
                if(k%24==0)token.ThrowIfCancellationRequested();
                Array.Clear(counts,0,size);double slope=k*.19/half;
                for(int n=0;n<points.Length;n+=2){
                    int bin=(int)(points[n+1]+margin+.5-(points[n]-center)*slope);
                    if(bin>0 && bin<size-1)counts[bin]++;
                }
                int sum=0;
                for(int i=0;i<size;i++){
                    sum+=counts[i];if(i>2*tol)sum-=counts[i-2*tol-1];
                    if(i<2*tol || sum<minVotes)continue;
                    int m=i-tol,score=sum*2+counts[m]+counts[m-1]+counts[m+1];
                    if(score>best[m]){best[m]=score;bestSlope[m]=slope;}
                }
            }
            int minGap=Math.Max(5,2*tol+1),tested=0;
            var bins=Enumerable.Range(tol,size-2*tol).Where(j=>best[j]>0 && best[j]>=best[j-1] && best[j]>best[j+1]).OrderByDescending(j=>best[j]);
            foreach(int m in bins){
                if((++tested%24)==0)token.ThrowIfCancellationRequested();
                if(tested>650||result.Count>350)break;
                int v=m-margin;
                if(result.Any(l=>Math.Abs(l.At(center)-v)<minGap))continue;
                var s=new Stroke{Slope=bestSlope[m],Intercept=v-center*bestSlope[m]};
                if(!Refine(s))continue;
                int mid=(s.From+s.To)/2;
                if(result.Any(l=>Math.Abs(l.At(mid)-s.At(mid))<minGap))continue;
                result.Add(s);
            }
            return result.OrderBy(l=>l.At(center)).ToList();
        }
        bool Refine(Stroke line){
            int sample=Math.Max(1,along/1000);
            for(int pass=0;pass<3;pass++){
                int radius=pass==0?tol+2:tol;
                double su=0,sv=0,suu=0,suv=0,total=0;
                for(int u=0;u<along;u+=sample){
                    int strength;
                    int v=Near(u,(int)Math.Round(line.At(u)),radius,out strength);
                    if(v<0)continue;
                    double wt=Math.Min(75,Math.Max(10,strength));
                    su+=wt*u;sv+=wt*v;suu+=wt*u*u;suv+=wt*(double)u*v;total+=wt;
                }
                double denom=total*suu-su*su;
                if(total<1 || denom<=1)return false;
                line.Slope=(total*suv-su*sv)/denom;
                line.Intercept=(sv-line.Slope*su)/total;
            }
            if(Math.Abs(line.Slope)>.205)return false;
            // Reject short pieces of characters. Keep interrupted rules through a merged heading.
            int groups=(along+sample-1)/sample;int[] lengths=new int[groups+1];int[] good=new int[groups];
            int longest=0,run=0,silence=0,solid=0;
            for(int i=0;i<groups;i++){
                int u=i*sample,quality;
                int v=Near(u,(int)Math.Round(line.At(u)),Math.Max(1,tol-1),out quality);
                if(v>=0&&quality>=11){
                    good[i]=1;if(quality>24)solid++;
                    run++;silence=0;longest=Math.Max(run,longest);
                }else if(++silence>Math.Max(2,5/sample)){run=0;}
                lengths[i+1]=lengths[i]+good[i];
            }
            if(lengths[groups]<groups*.20 || longest<Math.Min(groups*.12,Math.Max(12,groups*.067)))return false;
            int win=Math.Min(groups/4,Math.Max(8,Math.Min(28,groups/32)));
            int first=-1,last=-1,begin=-1,end=-1,weight=0;
            for(int i=0;i<=groups-win;i++){
                if(lengths[i+win]-lengths[i]<win*.72)continue;
                if(begin<0||i-end>Math.Max(8,groups*.047)){begin=i;}
                end=i+win;
                int hits=lengths[end]-lengths[begin];
                if(hits>weight){weight=hits;first=begin;last=end-1;}
            }
            if(first<0 || (last-first)<groups*.205 || weight<Math.Max(groups*.18,(last-first)*.60))return false;
            while(first<last&&good[first]==0)first++;
            while(last>first&&good[last]==0)last--;
            line.From=first*sample;line.To=last*sample;line.Rank=weight+solid/4;
            return true;
        }
    }
    static Point Intersection(Stroke horizontal,Stroke vertical) {
        double x=(vertical.Intercept+vertical.Slope*horizontal.Intercept)/(1-vertical.Slope*horizontal.Slope);
        return new Point(x,horizontal.At(x));
    }
    static bool Meets(Stroke h,Stroke v,int radius) {
        Point a=Intersection(h,v);
        return h.Reaches(a.X,radius) && v.Reaches(a.Y,radius);
    }
    static bool WidthMatch(Stroke line,Stroke l,Stroke r,int width,int radius){
        double a=Math.Max(0,Intersection(line,l).X),b=Math.Min(width-1,Intersection(line,r).X);
        return Math.Abs(line.From-a)<radius && Math.Abs(line.To-b)<radius;
    }
    static List<Stroke> Ordered(List<Stroke> all,int middle,int gap){
        var found=new List<Stroke>();
        foreach(var s in all.OrderByDescending(t=>t.Rank))
            if(!found.Any(t=>Math.Abs(t.At(middle)-s.At(middle))<gap))found.Add(s);
        return found.OrderBy(t=>t.At(middle)).ToList();
    }
    static int Pitch(List<Stroke> lines,int middle){
        var p=new List<int>();
        for(int i=1;i<lines.Count;i++)p.Add((int)Math.Round(lines[i].At(middle)-lines[i-1].At(middle)));
        return Math.Max(6,Layout.Median(p));
    }
    // Convert a point back to coordinates in the rectified page.
    static Point Local(Point[] q, Point p) {
        Point a=q[0],b=q[1],c=q[2],d=q[3];
        Vector i=b-c,j=d-c,delta=(a-b)+(c-d);
        double denom=Vector.CrossProduct(i,j),g=Vector.CrossProduct(delta,j)/denom,k=Vector.CrossProduct(i,delta)/denom;
        Vector x=b-a+g*(b-p),y=d-a+k*(d-p),rhs=p-a;
        return new Point(Vector.CrossProduct(rhs,y)/Vector.CrossProduct(x,y),Vector.CrossProduct(x,rhs)/Vector.CrossProduct(x,y));
    }
    static int[] Flatten(List<Stroke> lines,Stroke near,Stroke far,Point[] quad,int size,bool vertical){
        int[] axis=new int[lines.Count];axis[axis.Length-1]=size;
        for(int i=1;i<lines.Count-1;i++){
            var line=lines[i];
            Point p=Local(quad,vertical?Intersection(near,line):Intersection(line,near));
            Point q=Local(quad,vertical?Intersection(far,line):Intersection(line,far));
            double a=vertical?p.X:p.Y,b=vertical?q.X:q.Y;
            if(double.IsNaN(a+b)||Math.Abs(a-b)>.075||a+b<=0||a+b>=2)return null;
            axis[i]=(int)Math.Round((a+b)*size*.5);
        }
        for(int i=1;i<axis.Length;i++)if(axis[i]-axis[i-1]<5)return null;
        return axis;
    }
    static bool Bound(List<Stroke> vs,List<Stroke> hs,InkMap map,int eps){
        int w=map.W,h=map.H;
        var raw=hs.ToArray();
        int threshold=Math.Max(2,(int)Math.Ceiling(raw.Length*.18));
        // Crossings with the other family of rules keep page decorations out.
        int best=vs.Max(v=>hs.Count(l=>Meets(l,v,eps)));
        threshold=Math.Max(2,Math.Min(threshold,(int)Math.Ceiling(best*.23)));
        vs.RemoveAll(v=>hs.Count(s=>Meets(s,v,eps))<threshold);
        if(vs.Count<3)return false;
        int required=Math.Max(2,(int)Math.Ceiling(vs.Count*.31));
        hs.RemoveAll(l=>vs.Count(v=>Meets(l,v,eps))<required);
        if(hs.Count<3)return false;
        vs.RemoveAll(v=>hs.Count(s=>Meets(s,v,eps))<Math.Max(2,hs.Count*.18));
        if(vs.Count<3)return false;
        int pitch=Pitch(hs,w/2);
        // A caption can sit above the vertical dividers; recover only a line ending on the same borders.
        foreach(var l in raw){
            if(hs.Contains(l))continue;
            double y=l.At(w/2);
            double dist=Math.Min(Math.Abs(y-hs[0].At(w/2)),Math.Abs(y-hs.Last().At(w/2)));
            if(dist<1.8*pitch && WidthMatch(l,vs.First(),vs.Last(),w,Math.Max(10,eps+3)))hs.Add(l);
        }
        hs.Sort((a,b)=>a.At(w/2).CompareTo(b.At(w/2)));
        if(hs.Count>=8) {
            while(hs.Count>4&&hs[1].At(w/2)-hs[0].At(w/2)>pitch*3.2)hs.RemoveAt(0);
            while(hs.Count>4&&hs.Last().At(w/2)-hs[hs.Count-2].At(w/2)>pitch*3.2)hs.RemoveAt(hs.Count-1);
        }
        // A clipped photo can omit an exterior rule while other rules continue to the image edge.
        int lExtra=hs.Count(s=>Intersection(s,vs[0]).X-s.From>eps*2);
        int rExtra=hs.Count(s=>s.To-Intersection(s,vs.Last()).X>eps*2);
        if(lExtra>=hs.Count*.40){
            var extra=hs.Where(s=>Intersection(s,vs[0]).X-s.From>eps*2).ToList();
            var edge=EdgeFit(extra,true,w);vs.Insert(0,edge);
        }
        if(rExtra>=hs.Count*.40){
            var extra=hs.Where(s=>s.To-Intersection(s,vs.Last()).X>eps*2).ToList();
            var edge=EdgeFit(extra,false,w);vs.Add(edge);
        }
        return true;
    }
    static Stroke EdgeFit(List<Stroke> lines,bool left,int w){
        var pts=lines.Select(s=>new Point(left?s.From:s.To,s.At(left?s.From:s.To))).OrderBy(p=>p.Y).ToList();
        int n=Math.Max(1,pts.Count/3);
        double x0=pts.Take(n).Average(p=>p.X),x1=pts.Skip(pts.Count-n).Average(p=>p.X);
        double y0=pts.Take(n).Average(p=>p.Y),y1=pts.Skip(pts.Count-n).Average(p=>p.Y);
        double slope=Math.Min(.18,Math.Max(-.18,(x1-x0)/Math.Max(1,y1-y0)));
        double intercept=Layout.Median(pts.Select(p=>(int)Math.Round(p.X-slope*p.Y)));
        return new Stroke{Slope=slope,Intercept=intercept,From=(int)pts.First().Y,To=(int)pts.Last().Y};
    }
    internal static Layout Find(InkMap map,Picture source,CancellationToken ct,out Picture corrected){
        corrected=source;int w=map.W,h=map.H;
        if(Math.Min(w,h)<50)return null;
        int eps=Math.Min(19,Math.Max(8,Math.Max(w,h)/170));
        int gap=Math.Max(6,Math.Min(w,h)/320);
        var hs=Ordered(new Probe(map,false,ct).Find(),w/2,gap);
        if(hs.Count<3)return null;
        var vs=Ordered(new Probe(map,true,ct).Find(),h/2,gap);
        if(vs.Count<3 || !Bound(vs,hs,map,eps))return null;
        var left=vs[0];var right=vs.Last();var top=hs[0];var bottom=hs.Last();
        Point[] quad={Intersection(top,left),Intersection(top,right),Intersection(bottom,right),Intersection(bottom,left)};
        if(quad.Any(p=>p.X<-.12*w || p.X>1.12*w||p.Y<-.12*h||p.Y>1.12*h))return null;
        double area=0;
        for(int i=0;i<4;i++)area+=quad[i].X*quad[(i+1)%4].Y-quad[i].Y*quad[(i+1)%4].X;
        if(area<.35*w*h || hs.Count*vs.Count>25500)return null;
        // Even when a few CJK strokes happen to align, they should not form a grid at both margins.
        int leftIn=hs.Count(s=>s.From<=Math.Max(0,Intersection(s,left).X)+eps);
        int rightIn=hs.Count(s=>s.To>=Math.Min(w-1,Intersection(s,right).X)-eps);
        if(Math.Max(leftIn,rightIn)<hs.Count*.46 || Math.Min(leftIn,rightIn)<1)return null;
        int extendsUp=vs.Count(v=>v.From+eps*2<Intersection(top,v).Y);
        int extendsDown=vs.Count(v=>v.To-eps*2>Intersection(bottom,v).Y);
        if(extendsUp>=Math.Max(2,vs.Count*.5)||extendsDown>=Math.Max(2,vs.Count*.5))return null;
        bool cropped=quad.Any(p=>p.X< -2||p.X>w+2||p.Y< -2||p.Y>h+2);
        bool straight=!cropped&&Math.Abs(top.Slope*w)<.45&&Math.Abs(bottom.Slope*w)<.45&&Math.Abs(left.Slope*h)<.45&&Math.Abs(right.Slope*h)<.45;
        Picture fit;
        int[] x,y;
        if(straight){
            int[] vx=vs.Select(v=>(int)Math.Round(v.At(h/2))).ToArray();
            int[] hy=hs.Select(l=>(int)Math.Round(l.At(w/2))).ToArray();
            var rect=RectI.FromLTRB(Math.Max(0,vx.First()),Math.Max(0,hy.First()),Math.Min(w,vx.Last()+1),Math.Min(h,hy.Last()+1));
            if(rect.Width<20||rect.Height<20)return null;
            fit=rect==source.Bounds?source:source.Crop(rect);
            x=vx.Select(v=>v-rect.Left).ToArray();y=hy.Select(v=>v-rect.Top).ToArray();
            x[0]=0;y[0]=0;x[x.Length-1]=fit.W;y[y.Length-1]=fit.H;
            for(int i=1;i<x.Length;i++)if(x[i]-x[i-1]<5)return null;
            for(int i=1;i<y.Length;i++)if(y[i]-y[i-1]<5)return null;
        }else{
            for(int i=0;i<quad.Length;i++)quad[i]+=new Vector(.5,.5);
            try{fit=source.Rectify(quad);}catch(ArgumentException){return null;}
            x=Flatten(vs,top,bottom,quad,fit.W,true);
            y=Flatten(hs,left,right,quad,fit.H,false);
            if(x==null||y==null)return null;
        }
        ct.ThrowIfCancellationRequested();
        var aligned=Object.ReferenceEquals(fit,source)?map:new InkMap(fit);
        x=GridInk.Refine(aligned,x,true,y); y=GridInk.Refine(aligned,y,false,x);
        x=GridInk.Supported(aligned,x,true,y);y=GridInk.Supported(aligned,y,false,x);
        if(x.Length<3||y.Length<3)return null;
        corrected=fit;
        RectI extent=RectI.FromLTRB((int)Math.Floor(quad.Min(p=>p.X)),(int)Math.Floor(quad.Min(p=>p.Y)),
            (int)Math.Ceiling(quad.Max(p=>p.X))+1,(int)Math.Ceiling(quad.Max(p=>p.Y))+1);
        extent.Intersect(source.Bounds);
        return new Layout{SourceArea=extent,X=x,Y=y,GridX=true,GridY=true,Rectified=!straight,Clipped=cropped};
    }
}
}
