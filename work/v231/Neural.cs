using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.AI.MachineLearning;
using Windows.Storage.Streams;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
static class Assets {
    internal static byte[] Bytes(string filename) {
        using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(filename)) {
            if(src==null)throw new IOException("缺少内置资源 "+filename);
            using(var buf=new MemoryStream()){src.CopyTo(buf);return buf.ToArray();}
        }
    }
    internal static string Text(string filename){return Encoding.UTF8.GetString(Bytes(filename));}
}
sealed class Network : IDisposable {
    LearningModel model;
    LearningModelSession session;
    string input,output;
    internal Network(string filename) {
        LocalMode.Apply();
        using(var stream=new InMemoryRandomAccessStream())
        using(var wr=new DataWriter(stream)) {
            wr.WriteBytes(Assets.Bytes(filename));
            var op=wr.StoreAsync();
            while(op.Status==Windows.Foundation.AsyncStatus.Started) Thread.Sleep(1);
            op.GetResults();
            wr.DetachStream(); stream.Seek(0);
            model=LearningModel.LoadFromStream(RandomAccessStreamReference.CreateFromStream(stream));
            input=model.InputFeatures[0].Name;output=model.OutputFeatures[0].Name;
            session=new LearningModelSession(model,new LearningModelDevice(LearningModelDeviceKind.Cpu));
        }
    }
    internal float[] Predict(float[] data,int batch,int height,int width,out long[] ids) {
        var binding=new LearningModelBinding(session);
        var x=TensorFloat.CreateFromArray(new long[]{batch,3,height,width},data);
        try {
            binding.Bind(input,x);
            var res=session.Evaluate(binding,"");
            if (!res.Succeeded)throw new Exception("模型没有返回结果，请缩小图片后重试。");
            ids=null;
            if(res.Outputs.ContainsKey("ids")){
                var p=(TensorInt64Bit)res.Outputs["ids"];
                ids=p.GetAsVectorView().ToArray();p.Dispose();
            }
            var y=(TensorFloat)res.Outputs[output];
            float[] arr=y.GetAsVectorView().ToArray(); y.Dispose();
            return arr;
        } finally {binding.Clear();x.Dispose();}
    }
    public void Dispose(){session.Dispose();model.Dispose();}
}
sealed class TextPiece {
    internal RectI Box,Limit;
    internal bool Inverse,Disputed;
    internal string Value="";
    internal float Confidence,Lowest;
    internal int Row,Col,Width,PadX,PadY;
    internal TextPiece(RectI box,int row,int col,bool inverse) {
        Box=box;Row=row;Col=col;Inverse=inverse;
    }
    internal void Geometry(double pad){
        PadY=Math.Max(1,(int)Math.Round(Box.Height*pad));
        PadX=Math.Max(1,(int)Math.Round(Box.Height*pad*.95));
        Width=Math.Max(24,Math.Min(1536,(int)Math.Ceiling((Box.Width+2.0*PadX)*48/(Box.Height+2*PadY))));
    }
    internal bool NeedsReview {get{return string.IsNullOrWhiteSpace(Value)||Confidence<.88||Lowest<.55||Width>=1536;}}
}
sealed class Neural : IDisposable {
    Network detect,read;
    static string[] dict;
    static Neural(){
        var letters=Assets.Text("chars").Replace("\r","").Split('\n');
        dict=new string[letters.Length+2];dict[0]="";dict[dict.Length-1]=" ";
        Array.Copy(letters,0,dict,1,letters.Length);
    }
    public void Dispose() {if(detect!=null) detect.Dispose(); if(read!=null)read.Dispose();}
    internal void Recognize(Picture image,List<TextPiece> pieces,Action<int,int> update,CancellationToken token,bool careful=false) {
        if(pieces.Count==0)return;
        if(read==null)read=new Network("rec");
        foreach(var p in pieces)p.Geometry(.17);
        Action<int,int> first=update;
        if(careful&&update!=null)first=(done,total)=>update(done,total*2);
        Process(image,pieces,first,token,false);
        var retry=pieces.Where(p=>(careful || p.NeedsReview || p.Lowest<.77 || p.Confidence<.94) && p.Box.Height>=4 && p.Width<1536).ToList();
        if(retry.Count>0){
            foreach(var p in retry)p.Geometry(.275);
            Action<int,int> next=null;
            if(careful&&update!=null)next=(done,total)=>update(pieces.Count+done,pieces.Count+total);
            Process(image,retry,next,token,true);
        }
    }
    void Process(Picture image,List<TextPiece> pieces,Action<int,int> update,CancellationToken token,bool retry) {
        var sorted=pieces.OrderBy(p=>p.Width).ToArray();
        int offset=0;
        while(offset<sorted.Length) {
            token.ThrowIfCancellationRequested();
            int n=1; int first=sorted[offset].Width;
            while(n<6 && n+offset<sorted.Length && sorted[n+offset].Width<first*1.38+16 && sorted[n+offset].Width*(n+1)<1280)n++;
            int width=Math.Max(40,(sorted[offset+n-1].Width+7)/8*8);
            var t=new float[width*48*3*n];
            for(int b=0;b<n;b++) {
                var p=sorted[offset+b];var box=p.Box;box.Inflate(p.PadX,p.PadY);
                Sample(image,box,t,b*width*48*3,p.Width,48,width,p.Inverse,false,retry,p.Limit);
            }
            long[] ids;
            var prob=read.Predict(t,n,48,width,out ids);
            int steps=ids.Length/n;
            for(int b=0;b<n;b++){
                TextPiece p=sorted[offset+b];
                var result=new StringBuilder();
                float sum=0,min=1;int count=0,last=0;
                for(int i=0;i<steps;i++) {
                    int k=b*steps+i, v=(int)ids[k];
                    if(v>0 && v<dict.Length && v!=last){
                        result.Append(dict[v]);sum+=prob[k];min=Math.Min(min,prob[k]);count++;
                    }
                    last=v;
                }
                float mean=count==0?0:sum/count;
                string val=Normalize(result.ToString());
                if(retry&&val!=p.Value&&(p.Value.Length>0||val.Length>0))p.Disputed=true;
                if(!retry || (val.Length>0 && (p.Value.Length==0||mean>p.Confidence+.008f || (min>p.Lowest+.18f&&mean>p.Confidence-.015f)))){
                    p.Confidence=mean;p.Lowest=count==0?0:min;p.Value=val;
                }
            }
            offset+=n; if(update!=null)update(offset,sorted.Length);
            if(token.WaitHandle.WaitOne(55))token.ThrowIfCancellationRequested();
        }
    }
    static string Normalize(string s) {
        var sb=new StringBuilder();
        foreach(char c in s.Trim()){
            if(c>='０' && c<='９')sb.Append((char)(c-'０'+'0'));
            else if(c=='．')sb.Append('.');
            else sb.Append(c);
        }
        string result=sb.ToString();
        if(Regex.IsMatch(result,@"^[+\-￥¥$]?\s*[0-9][0-9.,，\s]*%?$")){
            result=Regex.Replace(result,@"(?<=\d)\s*([.,，])\s*(?=\d)","$1").Replace('，',',');
        }
        return result;
    }
    static void Sample(Picture im,RectI src,float[] t,int start,int w,int h,int stride,bool invert,bool detector,bool highContrast,RectI limit){
        int area=stride*h;
        double sx=(double)src.Width/w,sy=(double)src.Height/h;
        byte[] d=im.Pixels;
        float[] center={.485f*255,.456f*255,.406f*255},scale={1/(.229f*255),1/(.224f*255),1/(.225f*255)};
        for(int y=0;y<h;y++) {
            double ay=src.Y+(y+.5)*sy-.5;
            int y0=(int)Math.Floor(ay);float fy=(float)(ay-y0);
            int yy=Math.Max(0,Math.Min(im.H-1,y0)),yn=Math.Min(im.H-1,Math.Max(0,y0+1));
            int line=yy*im.W*4,next=yn*im.W*4;
            for(int x=0;x<w;x++) {
                double ax=src.X+(x+.5)*sx-.5;
                int x0=(int)Math.Floor(ax);float fx=(float)(ax-x0);
                int a=Math.Max(0,Math.Min(im.W-1,x0))*4, b=Math.Max(0,Math.Min(im.W-1,x0+1))*4;
                bool pad=!limit.IsEmpty&&!limit.Contains((int)(ax+.5),(int)(ay+.5));
                for(int c=0;c<3;c++) {
                    float v=((1-fx)*d[line+a+c]+fx*d[line+b+c])*(1-fy)+((1-fx)*d[next+a+c]+fx*d[next+b+c])*fy;
                    if(invert)v=255-v;
                    if(highContrast)v=Math.Min(255,Math.Max(0,1.4f*(v-145)+145));
                    t[start+y*stride+x+c*area]=pad?1:(detector?(v-center[c])*scale[c]:(v-127.5f)/127.5f);
                }
            }
        }
    }
    // Overlap tiles only when a page would otherwise have to be downscaled substantially.
    internal List<RectI> LocateFull(Picture im,bool invert,CancellationToken token) {
        int nx=Math.Min(3,(im.W+1279)/1280),ny=Math.Min(4,(im.H+1239)/1240);
        if(nx*ny<=1)return Locate(im,invert,token);
        var all=new List<RectI>();
        for(int iy=0;iy<ny;iy++)for(int ix=0;ix<nx;ix++){
            token.ThrowIfCancellationRequested();
            int x0=ix*im.W/nx,x1=(ix+1)*im.W/nx,y0=iy*im.H/ny,y1=(iy+1)*im.H/ny;
            RectI region=RectI.FromLTRB(Math.Max(0,x0-155),Math.Max(0,y0-68),Math.Min(im.W,x1+155),Math.Min(im.H,y1+68));
            foreach(var piece in Locate(im.Crop(region),invert,token)){
                RectI b=piece;b.Offset(region.Location);
                if(Layout.Cx(b)<x0||Layout.Cx(b)>=x1||Layout.Cy(b)<y0||Layout.Cy(b)>=y1)continue;
                int index=all.FindIndex(t=>Math.Abs(Layout.Cy(t)-Layout.Cy(b))<Math.Min(t.Height,b.Height)*.42 && Math.Min(t.Right,b.Right)-Math.Max(t.Left,b.Left)>Math.Min(t.Width,b.Width)*.68);
                if(index<0)all.Add(b);else if(b.Width>all[index].Width)all[index]=b;
            }
            if(token.WaitHandle.WaitOne(75))token.ThrowIfCancellationRequested();
        }
        return all;
    }
    internal List<RectI> Locate(Picture im,bool invert,CancellationToken token) {
        if(detect==null)detect=new Network("det");
        double ratio=Math.Min(1.6,Math.Min(1280.0/Math.Max(im.W,im.H),Math.Sqrt(800000.0/(im.W*im.H))));
        int w=Math.Max(32,(int)Math.Round(im.W*ratio/32)*32),h=Math.Max(32,(int)Math.Round(im.H*ratio/32)*32);
        var t=new float[3*w*h];
        Sample(im,im.Bounds,t,0,w,h,w,invert,true,false,im.Bounds);
        long[] ids;var heat=detect.Predict(t,1,h,w,out ids);
        token.ThrowIfCancellationRequested();
        var boxes=new List<RectI>();var queue=new int[w*h];
        double sx=(double)im.W/w,sy=(double)im.H/h;
        int[] move={-1,1,-w,w,-w-1,-w+1,w-1,w+1};
        for(int i=0;i<heat.Length;i++){
            if(heat[i]<.30f)continue;
            int l=w,r=0,top=h,bottom=0,add=1,head=0;
            queue[0]=i;float score=heat[i];heat[i]=0;
            while(head<add){
                int index=queue[head++],x=index%w,y=index/w;
                l=Math.Min(l,x);r=Math.Max(r,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                for(int m=0;m<8;m++){
                    int j=index+move[m];
                    if(j<0 || j>=heat.Length || heat[j]<.30f || Math.Abs(j%w-x)>1)continue;
                    queue[add++]=j;score+=heat[j];heat[j]=0;
                }
            }
            if(add<6 || score/add<.49 || bottom-top<2 || r-l<1)continue;
            int a=r-l+1,bh=bottom-top+1;double pad=.76*a*bh/(a+bh);
            var rec=RectI.FromLTRB((int)Math.Floor((l-pad)*sx),(int)Math.Floor((top-pad)*sy),(int)Math.Ceiling((r+pad+1)*sx),(int)Math.Ceiling((bottom+pad+1)*sy));
            rec.Intersect(im.Bounds);if(rec.Width>=2 && rec.Height>=3)boxes.Add(rec);
        }
        return boxes;
    }
}
}
