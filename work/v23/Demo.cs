using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ShiBiao {
static class Demo {
    internal static string[][] Values(){
        return new string[]{
            "编号|物品名称|数量|单价|金额|备注",
            "0001|中性笔|36|2.50|90.00|黑色",
            "0002|文件夹|12|6.80|81.60|蓝色",
            "0003|打印纸|3|24.00|72.00|A4",
            "0004|便签本|5|4.00|20.00|",
            "0005|订书机|2|16.50|33.00|小号",
            "0006|资料袋|10|1.80|18.00|透明",
            "|合计|68||314.60|"
        }.MapRows();
    }
    internal static string[][] MapRows(this string[] source){return Array.ConvertAll(source,s=>s.Split('|'));}
    internal static Picture Create() {
        return Render(Values(),new[]{150,224,120,140,160,160},68,30,28,1,false,false,"Microsoft YaHei");
    }
    internal static Picture Render(string[][] rows,int[] widths,int height,int fontSize,int border,int style,bool header,bool dark,string family){
        int width=0;foreach(int size in widths)width+=size;
        int w=width+border*2+2,h=height*rows.Length+border*2+2;
        using(var bmp=new Bitmap(w,h,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(bmp))
        using(var font=new Font(family,fontSize,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var bold=new Font(family,fontSize,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
        using(var pen=new Pen(ColorTranslator.FromHtml(dark?"#59606a":style==3?"#DFE3E7":"#8999A8"),fontSize>=26?2:1))
        using(var mark=new SolidBrush(ColorTranslator.FromHtml(dark?"#344455":header?"#115B55":"#E3F3F0")))
        using(var ink=new SolidBrush(ColorTranslator.FromHtml(dark?"#F9FBFE":"#182842"))){
            g.Clear(dark?ColorTranslator.FromHtml("#232A34"):Color.White);
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            if(style!=0||header)g.FillRectangle(mark,border,border,width,height);
            for(int y=0;y<rows.Length;y++){
                int x=border;
                for(int col=0;col<widths.Length;col++){
                    var box=new RectangleF(x,border+y*height,widths[col],height);
                    if(col<rows[y].Length)g.DrawString(rows[y][col],y==0?bold:font,y==0&&header?Brushes.White:ink,box,format);
                    x+=widths[col];
                }
            }
            if(style!=0){
                for(int y=0;y<=rows.Length;y++)g.DrawLine(pen,border,border+y*height,border+width,border+y*height);
                if(style!=2){
                    int x=border;
                    g.DrawLine(pen,x,border,x,border+rows.Length*height);
                    foreach(int cellWidth in widths){x+=cellWidth;g.DrawLine(pen,x,border,x,border+rows.Length*height);}
                }
            }
            byte[] p=new byte[w*h*4];
            var d=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,bmp.PixelFormat);
            Marshal.Copy(d.Scan0,p,0,p.Length);bmp.UnlockBits(d);
            return new Picture(w,h,p);
        }
    }
}
}
