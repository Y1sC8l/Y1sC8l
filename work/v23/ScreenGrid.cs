using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RectI=System.Drawing.Rectangle;

namespace ShiBiao {
static class ScreenGrid {
    sealed class Line {
        internal int At,Start,End,First,Last,Tone;
        internal double Score;
    }
    // For a spreadsheet screenshot, a rule repeats the same tone for a long uninterrupted span.
    // This keeps an aligned series of glyph stems from acting as a column boundary.
    static List<Line> Lines(InkMap map,bool vertical,int paper,CancellationToken token) {
        int n=vertical?map.H:map.W,total=vertical?map.W:map.H;
        int du=vertical?map.W:1,dv=vertical?1:map.W;
        int reach=Math.Min(7,Math.Max(3,Math.Min(map.W,map.H)/300));
        int step=Math.Max(1,(n+1159)/1160),minVotes=Math.Max(10,(int)Math.Ceiling(n*.26/step));
        int[] hist=new int[256];
        var kept=new List<Line>();
        for(int v=0;v<total;v++){
            if((v&63)==0)token.ThrowIfCancellationRequested();
            Array.Clear(hist,0,hist.Length);int best=0,tone=0;
            for(int u=1;u<n-1;u+=step){
                int k=u*du+v*dv,z=map.Gray[k];
                if(v>0 && v+1<total && Math.Abs(map.Gray[k-dv]-z)<2 && Math.Abs(map.Gray[k+dv]-z)<2)continue;
                if(v>=reach&&Math.Abs(map.Gray[k-reach*dv]-z)<3)continue;
                if(v+reach<total&&Math.Abs(map.Gray[k+reach*dv]-z)<3)continue;
                int score=++hist[z];
                if(score>best){best=score;tone=z;}
            }
            if(best<minVotes||Math.Abs(tone-paper)<2)continue;
            int run=0,longest=0,first=n,last=-1,breaks=0,tight=0,contiguous=0;
            for(int u=0;u<n;u++){
                int z=map.Gray[u*du+v*dv];
                if(Math.Abs(z-tone)<=1){
                    if(first>u)first=u;
                    last=u;breaks=0;longest=Math.Max(longest,++run);
                    contiguous=Math.Max(contiguous,++tight);
                }else{tight=0;if(++breaks>3)run=0;}
            }
            double required=Math.Min(76,Math.Max(20,n*.33));
            if(longest<required||(contiguous<required&&best<.54*n/step))continue;
            var prev=kept.LastOrDefault();
            if(prev!=null&&v-prev.End<=2){
                prev.End=v;
                if(best>prev.Score*1.05||(best>=prev.Score*.95&&Math.Abs(tone-paper)>Math.Abs(prev.Tone-paper))){prev.At=v;prev.Score=best;prev.First=first;prev.Last=last;prev.Tone=tone;}
            }else kept.Add(new Line{At=v,Start=v,End=v,First=first,Last=last,Tone=tone,Score=best});
        }
        return kept.Where(l=>l.End-l.Start<9).ToList();
    }
    // Resampling and light noise can break exact colour runs. Only try this
    // fallback for a regular, four-sided grid extending to the frame edges.
    static List<Line> NoisyLines(InkMap map,bool vertical,CancellationToken token){
        int n=vertical?map.H:map.W,across=vertical?map.W:map.H;
        int du=vertical?map.W:1,dv=vertical?1:map.W,step=Math.Max(1,(n+639)/640);
        int[] hist=new int[256],med=new int[across],bgFreq=new int[256];
        float[] density=new float[across];
        for(int v=0;v<across;v++){
            if((v&63)==0)token.ThrowIfCancellationRequested();
            Array.Clear(hist,0,hist.Length);int cnt=0;
            for(int u=1;u<n-1;u+=step){hist[map.Gray[u*du+v*dv]]++;cnt++;}
            int tally=0,m=0;
            for(;m<255;m++)if((tally+=hist[m])>=cnt*.5)break;
            med[v]=m;bgFreq[m]++;
            int near=0;
            for(int c=Math.Max(0,m-8);c<=Math.Min(255,m+8);c++)near+=hist[c];
            density[v]=(float)near/cnt;
        }
        int paper=0;
        for(int m=1;m<256;m++)if(bgFreq[m]>bgFreq[paper])paper=m;
        var found=new List<Line>();
        int reach=Math.Min(6,Math.Max(3,Math.Min(map.W,map.H)/320));
        for(int v=0;v<across;v++){
            int tone=med[v],diff=Math.Abs(tone-paper);
            bool outside=v<=4||v>=across-5;
            if(diff<6||density[v]<(outside?.76:.57))continue;
            int a=v>=reach?med[v-reach]:paper,b=v+reach<across?med[v+reach]:paper;
            if(Math.Abs(a-tone)<5||Math.Abs(b-tone)<5)continue;
            int immediate=Math.Max(v>0?Math.Abs(med[v-1]-tone):0,v+1<across?Math.Abs(med[v+1]-tone):0);
            if(immediate<3)continue;
            int qualified=0,lim=Math.Min(8,Math.Max(3,diff/2)),longest=0,run=0,gap=0,lead=0,tail=0;
            int band=Math.Max(6,Math.Min(20,n/18));
            for(int u=0;u<n;u++){
                if(Math.Abs(map.Gray[u*du+v*dv]-tone)<=lim){
                    qualified++;
                    if(u<band)lead++;
                    if(n-u<=band)tail++;
                    gap=0;longest=Math.Max(longest,++run);
                }else if(++gap>4)run=0;
            }
            if(qualified<n*(outside?.68:.53)||longest<Math.Min(90,Math.Max(26,n*.35))||
                (outside&&(lead<band*.38||tail<band*.38)))continue;
            double score=diff*(double)density[v];var last=found.LastOrDefault();
            if(last!=null&&v-last.End<=3){
                last.End=v;
                if(score>last.Score){last.At=v;last.Tone=tone;last.Score=score;}
            }else found.Add(new Line{At=v,End=v,Tone=tone,Score=score});
        }
        if(found.Count<3||found[0].At>4||found.Last().At<across-5)return null;
        for(int i=1;i<found.Count;i++)if(found[i].At-found[i-1].At<6)return null;
        int reference=(found[0].Tone+found.Last().Tone+1)/2;
        if(Math.Abs(reference-paper)>=15&&Math.Abs(found[0].Tone-found.Last().Tone)<=9){
            // A line ending at a merged cell may only cover a fraction of the page.
            bool[] known=new bool[across];
            foreach(var l in found)for(int j=Math.Max(0,l.At-5);j<=Math.Min(across-1,l.At+5);j++)known[j]=true;
            for(int v=6;v<across-6;v++){
                if((v&63)==0)token.ThrowIfCancellationRequested();
                if(known[v]||Math.Abs(med[v-reach]-reference)<7||Math.Abs(med[v+reach]-reference)<7)continue;
                int run=0,gap=0,longest=0,hits=0;
                for(int u=0;u<n;u++){
                    int k=u*du+v*dv,z=map.Gray[k];
                    if(Math.Abs(z-reference)<=8&&Math.Abs(map.Gray[k-dv*reach]-z)>=6&&Math.Abs(map.Gray[k+dv*reach]-z)>=6){
                        hits++;gap=0;longest=Math.Max(longest,++run);
                    }else if(++gap>3)run=0;
                }
                if(hits>=.27*n&&longest>=Math.Min(77,Math.Max(28,n*.24))){
                    found.Add(new Line{At=v,End=v,Tone=reference,Score=hits});
                    for(int j=v-5;j<=v+5;j++)known[j]=true;
                }
            }
            found.Sort((a,b)=>a.At.CompareTo(b.At));
        }
        return found;
    }
    static double HeaderCoverage(InkMap map,int y,int left,int right,int tone,int allowance){
        int n=0;
        for(int x=left;x<=right;x++)if(Math.Abs(map.Gray[y*map.W+x]-tone)<=allowance)n++;
        return n/(double)(right-left+1);
    }
    // Only restore a shaded header when the two side rules reach above the first
    // detected horizontal and a visible colour transition spans the same frame.
    static bool RestoreHeader(InkMap map,List<Line> hor,List<Line> vert){
        if(hor.Count<4||vert==null||vert.Count<3||hor.Count>1999||vert.Count>257)return false;
        int left=vert[0].At,right=vert.Last().At,top=vert[0].First,bottom=hor[0].At;
        int tone=hor[0].Tone,span=right-left+1,delta=bottom-top,normal=hor[1].At-bottom;
        if(top<0||Math.Abs(vert.Last().First-top)>2||delta<20||delta<normal*1.4||delta>normal*2.7||
           span<map.W*.6||top>map.H*.12||Math.Abs(vert[0].Tone-tone)>3||Math.Abs(vert.Last().Tone-tone)>3)return false;
        if(HeaderCoverage(map,top,left,right,tone,2)<.96||HeaderCoverage(map,top+3,left,right,tone,3)<.80)return false;
        int seam=-1;
        for(int y=top+(int)(delta*.66);y>=top+(int)Math.Ceiling(delta*.34);y--){
            if(HeaderCoverage(map,y,left,right,tone,1)>=.93&&HeaderCoverage(map,y+3,left,right,tone,3)<.28&&
                HeaderCoverage(map,y-3,left,right,tone,3)>.7){seam=y;break;}
        }
        if(seam<0)return false;
        int low=right,high=left,previous=-1,runs=0,height=seam-top,ink=0;
        for(int x=left+3;x<=right-3;x++){
            int hits=0;
            for(int y=top+2;y<seam-1;y++)if(Math.Abs(map.Gray[y*map.W+x]-tone)>18)hits++;
            if(hits==0)continue;
            ink+=hits;
            if(previous<0||x-previous>=Math.Max(7,height*.8))runs++;
            low=Math.Min(low,x);high=Math.Max(high,x);previous=x;
        }
        if(runs==0||ink<Math.Max(6,height*.8))return false;
        hor.Insert(0,new Line{At=seam,Start=seam,End=seam,First=left,Last=right,Tone=tone,Score=span});
        hor.Insert(0,new Line{At=top,Start=top,End=top,First=left,Last=right,Tone=tone,Score=span});
        if(runs!=1||Math.Abs((high+low)-(left+right))>Math.Max(12,span*.08)||high-low<height*.7)return false;
        bool crosses=false;
        for(int j=1;j<vert.Count-1;j++){
            int x=vert[j].At,votes=0;
            if(x<3||x>=map.W-3)return false;
            if(x>low&&x<high)crosses=true;
            for(int y=top+2;y<seam-1;y++){
                int i=y*map.W+x,z=map.Gray[i];
                if(z==tone&&map.Gray[i-3]!=z&&map.Gray[i+3]!=z)votes++;
            }
            if(votes>height*.6)return false;
        }
        return crosses||high-low>=height*1.6;
    }
    static bool Supported(List<Line> axis,List<Line> other,int extent) {
        int first=other[0].At,last=other.Last().At,tolerance=Math.Max(4,Math.Min(12,extent/100));
        if(last-first<extent*.56)return false;
        for(int i=1;i<axis.Count;i++)if(axis[i].At-axis[i-1].At<5)return false;
        return Math.Abs(axis[0].First-first)<=tolerance && Math.Abs(axis[0].Last-last)<=tolerance &&
            Math.Abs(axis.Last().First-first)<=tolerance && Math.Abs(axis.Last().Last-last)<=tolerance;
    }
    internal static Layout Find(Picture source,InkMap map,CancellationToken token,out Picture corrected){
        corrected=source;
        if(Math.Min(map.W,map.H)<42)return null;
        var frequency=new int[256];int paper=0;
        for(int i=0;i<map.Gray.Length;i++){
            int value=map.Gray[i];frequency[value]++;
            if(frequency[value]>frequency[paper])paper=value;
        }
        var hor=Lines(map,false,paper,token);
        var vert=hor.Count>=3&&hor.Count<=2001?Lines(map,true,paper,token):null;
        bool restoredTitle=RestoreHeader(map,hor,vert);
        bool exact=vert!=null&&vert.Count>=3&&vert.Count<=257&&(hor.Count-1)*(vert.Count-1)<=20000
            &&Supported(hor,vert,map.W)&&Supported(vert,hor,map.H);
        if(!exact){
            if(Math.Min(map.W,map.H)<58)return null;
            hor=NoisyLines(map,false,token);if(hor==null)return null;
            vert=NoisyLines(map,true,token);
            if(vert==null||vert.Count>257||(hor.Count-1)*(vert.Count-1)>20000)return null;
        }
        RectI rect=RectI.FromLTRB(vert[0].At,hor[0].At,vert.Last().At+1,hor.Last().At+1);
        if(rect!=source.Bounds)corrected=source.Crop(rect);
        var x=vert.Select(l=>l.At-rect.Left).ToArray();
        var y=hor.Select(l=>l.At-rect.Top).ToArray();
        x[x.Length-1]=rect.Width;y[y.Length-1]=rect.Height;
        return new Layout{SourceArea=rect,GridX=true,GridY=true,X=x,Y=y,ShadedTitle=exact&&restoredTitle,RuleTolerance=exact?2:8,VerticalTones=vert.Select(l=>l.Tone).ToArray(),HorizontalTones=hor.Select(l=>l.Tone).ToArray()};
    }
}
}
