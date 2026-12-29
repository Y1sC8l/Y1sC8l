using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using RectI=System.Drawing.Rectangle;

namespace ShiBiao {
sealed class Picture {
    internal readonly int W,H;
    internal readonly byte[] Pixels;
    internal Picture(int w,int h,byte[] pixels) { W=w;H=h;Pixels=pixels; }
    internal RectI Bounds {get { return new RectI(0,0,W,H); }}
    internal static Picture Open(string file) {
        if (!File.Exists(file)) throw new FileNotFoundException("无法读取这个本地文件。");
        using (FileStream stream = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)) {
            BitmapDecoder d = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = d.Frames[0];
            int orient=1;
            try {
                var m=frame.Metadata as BitmapMetadata;
                if(m!=null) orient=Convert.ToInt32(m.GetQuery("/app1/ifd/{ushort=274}")??m.GetQuery("/ifd/{ushort=274}")??1);
            } catch {}
            Picture result=FromSource(frame);
            switch(orient) {
                case 2:return result.Flip();
                case 3:return result.Turn(2);
                case 4:return result.Turn(2).Flip();
                case 5:return result.Turn(1).Flip();
                case 6:return result.Turn(1);
                case 7:return result.Turn(3).Flip();
                case 8:return result.Turn(3);
                default:return result;
            }
        }
    }
    internal static Picture FromSource(BitmapSource src) {
        int w=src.PixelWidth,h=src.PixelHeight;
        if(w<8||h<8 || (long)w*h>110000000L) throw new Exception("图片尺寸超出处理范围，请截取表格区域再试。");
        double k=Math.Min(1,Math.Min(7200.0/Math.Max(w,h),Math.Sqrt(16000000.0/(w*h))));
        if(k<1)src=new TransformedBitmap(src,new ScaleTransform(k,k));
        src=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
        w=src.PixelWidth;h=src.PixelHeight;
        byte[] data=new byte[w*h*4];
        src.CopyPixels(data,w*4,0);
        for(int i=0;i<data.Length;i+=4) {
            int a=data[i+3]; if(a==255)continue;
            for(int c=0;c<3;c++)data[i+c]=(byte)(255-((255-data[i+c])*a+127)/255);
            data[i+3]=255;
        }
        return new Picture(w,h,data);
    }
    internal BitmapSource Source() {
        BitmapSource src=BitmapSource.Create(W,H,96,96,PixelFormats.Bgra32,null,Pixels,4*W);
        src.Freeze(); return src;
    }
    internal Picture Crop(RectI box) {
        box.Intersect(Bounds);
        if (box.Width<2||box.Height<2) throw new Exception("选区太小，请重新框选。");
        byte[] data=new byte[4*box.Width*box.Height];
        for(int y=0;y<box.Height;y++)Buffer.BlockCopy(Pixels,4*((y+box.Y)*W+box.X),data,4*y*box.Width,4*box.Width);
        return new Picture(box.Width,box.Height,data);
    }
    internal Picture Flip() {
        return Remap(W,H,0,1,0,-1,0,W-1);
    }
    internal Picture Turn(int quarter) {
        if(quarter==1)return Remap(H,W,-1,0,1,0,H-1,0);
        if(quarter==2)return Remap(W,H,0,-1,0,-1,H-1,W-1);
        if(quarter==3)return Remap(H,W,1,0,-1,0,0,W-1);
        return this;
    }
    Picture Remap(int w,int h,int yx,int yy,int xy,int xx,int startY,int startX) {
        byte[] p=new byte[Pixels.Length];
        int z=0;
        int step=(yx*W+xx)*4;
        for(int y=0;y<h;y++) {
            int s=((startY+y*yy)*W+startX+y*xy)*4;
            for(int x=0;x<w;x++,s+=step,z+=4){
                p[z]=Pixels[s];p[z+1]=Pixels[s+1];p[z+2]=Pixels[s+2];p[z+3]=Pixels[s+3];
            }
        }
        return new Picture(w,h,p);
    }
    internal Picture Rectify(Point[] points){
        if(points==null || points.Length!=4)throw new ArgumentException("需要四个角点。");
        for(int j=0;j<4;j++){
            var first=points[(j+1)%4]-points[j];var second=points[(j+2)%4]-points[(j+1)%4];
            if(first.Length<20 || Vector.CrossProduct(first,second)<.12*first.Length*second.Length)
                throw new ArgumentException("请将四个圆点分别拖到表格的四角。角点之间不能交叉或靠得太近。");
        }
        Point a=points[0],b=points[1],c=points[2],d=points[3];
        double desiredW=Math.Max((b-a).Length,(d-c).Length),desiredH=Math.Max((d-a).Length,(b-c).Length);
        double ratio=Math.Min(1,Math.Min(7200/Math.Max(desiredW,desiredH),Math.Sqrt(16000000/(desiredW*desiredH))));
        int w=(int)Math.Round(desiredW*ratio),h=(int)Math.Round(desiredH*ratio);
        // Map the unit square to the four corners in clockwise order.
        Vector i=b-c,jj=d-c,delta=(a-b)+(c-d);
        double denom=Vector.CrossProduct(i,jj);
        double g=Vector.CrossProduct(delta,jj)/denom,k=Vector.CrossProduct(i,delta)/denom;
        double xx=b.X-a.X+g*b.X,xy=d.X-a.X+k*d.X;
        double yx=b.Y-a.Y+g*b.Y,yy=d.Y-a.Y+k*d.Y;
        var p=new byte[w*h*4];
        for(int y=0;y<h;y++){
            double v=(y+.5)/h;int pos=y*w*4;
            for(int x=0;x<w;x++,pos+=4){
                double u=(x+.5)/w,scale=1/(g*u+k*v+1);
                double px=(xx*u+xy*v+a.X)*scale-.5;
                double py=(yx*u+yy*v+a.Y)*scale-.5;
                if(px< -1||py< -1||px>W||py>H){
                    p[pos]=p[pos+1]=p[pos+2]=p[pos+3]=255;
                    continue;
                }
                px=Math.Max(0,Math.Min(W-1,px));py=Math.Max(0,Math.Min(H-1,py));
                int ix=(int)px,iy=(int)py;
                int q=(iy*W+ix)*4,dx=ix==W-1?0:4,dy=iy==H-1?0:W*4;
                double fx=px-ix,fy=py-iy;
                for(int n=0;n<3;n++,q++){
                    double top=Pixels[q]*(1-fx)+Pixels[q+dx]*fx,bottom=Pixels[q+dy]*(1-fx)+Pixels[q+dy+dx]*fx;
                    p[pos+n]=(byte)Math.Round(top*(1-fy)+bottom*fy);
                }
                p[pos+3]=255;
            }
        }
        return new Picture(w,h,p);
    }
    internal Picture Rotate(double degrees) {
        double rad=degrees*Math.PI/180;
        int w=(int)Math.Ceiling(W*Math.Abs(Math.Cos(rad))+H*Math.Abs(Math.Sin(rad)));
        int h=(int)Math.Ceiling(H*Math.Abs(Math.Cos(rad))+W*Math.Abs(Math.Sin(rad)));
        byte[] result=new byte[w*h*4];
        using(var a=ToBitmap())
        using(var b=new System.Drawing.Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        using(var g=System.Drawing.Graphics.FromImage(b)){
            g.Clear(System.Drawing.Color.White);
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.TranslateTransform(w*.5f,h*.5f);g.RotateTransform((float)degrees);
            g.DrawImage(a,-W*.5f,-H*.5f,W,H);
            var d=b.LockBits(new RectI(0,0,w,h),System.Drawing.Imaging.ImageLockMode.ReadOnly,b.PixelFormat);
            Marshal.Copy(d.Scan0,result,0,result.Length);b.UnlockBits(d);
        }
        return new Picture(w,h,result);
    }
    internal System.Drawing.Bitmap ToBitmap() {
        var b=new System.Drawing.Bitmap(W,H,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var d=b.LockBits(Bounds,System.Drawing.Imaging.ImageLockMode.WriteOnly,b.PixelFormat);
        Marshal.Copy(Pixels,0,d.Scan0,Pixels.Length);b.UnlockBits(d);return b;
    }
    internal void SavePng(string p) {
        using(var b=ToBitmap())b.Save(p,System.Drawing.Imaging.ImageFormat.Png);
    }
}
}
