using System;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace ShiBiao {
sealed class PageLayout {
    readonly Sheet table;
    internal readonly int[] Widths,Heights;
    internal readonly int[,] Owner;
    readonly int normal;
    internal bool Portrait {get{return Widths.Sum()*5.25<Heights.Sum()*1.12;}}
    internal bool OnePage {get{return Widths.Sum()<=166&&Heights.Sum()<=1080;}}
    readonly List<string> fonts=new List<string>();
    readonly List<string> fills=new List<string>();
    readonly List<string> borders=new List<string>();
    readonly List<string> styles=new List<string>();
    internal PageLayout(Sheet t){
        table=t;
        Widths=new int[t.Cols];Heights=new int[t.Rows];Owner=new int[t.Rows,t.Cols];
        normal=Layout.Median(t.Data.SelectMany(row=>row).Where(x=>x.Look.InkHeight>4&&!x.Look.Heading&&x.Text.Length>0).Select(x=>x.Look.InkHeight));
        if(normal<6)normal=20;
        for(int r=0;r<t.Rows;r++)for(int c=0;c<t.Cols;c++)Owner[r,c]=r*t.Cols+c;
        for(int r=0;r<t.Rows;r++)for(int c=0;c<t.Cols;c++){
            Cell cell=t[r,c]; if(cell.RowSpan==1&&cell.ColSpan==1)continue;
            for(int y=r;y<Math.Min(t.Rows,r+cell.RowSpan);y++)
                for(int x=c;x<Math.Min(t.Cols,c+cell.ColSpan);x++)Owner[y,x]=r*t.Cols+c;
        }
        for(int c=0;c<t.Cols;c++){
            int width=Layout.Median(t.Data.Where(a=>a[c].ColSpan==1 && a[c].Box.Width>0).Select(a=>a[c].Box.Width));
            int length=t.Data.Max(a=>(int)Math.Ceiling(Export.VisibleWidth(a[c].Text)*1.16/Math.Max(1,a[c].ColSpan)));
            Widths[c]=Math.Min(80,Math.Max(Math.Max(7,2+length),(int)Math.Round(width*2.32/normal)));
        }
        for(int r=0;r<t.Rows;r++){
            int height=Layout.Median(t.Data[r].Where(cell=>cell.RowSpan==1&&cell.Box.Height>0).Select(cell=>cell.Box.Height));
            int min=17;
            for(int c=0;c<t.Cols;c++){
                Cell cell=t[r,c];if(cell.Text.Length==0)continue;
                int size=Size(cell),available=Math.Max(3,Widths.Skip(c).Take(cell.ColSpan).Sum()-1);
                int lines=cell.Text.Split('\n').Sum(line=>Math.Max(1,(int)Math.Ceiling(Export.VisibleWidth(line)*1.08*size/11/available)));
                min=Math.Max(min,(int)Math.Ceiling((size*1.26*lines+3)/cell.RowSpan));
            }
            Heights[r]=Math.Min(400,Math.Max(min,Math.Min(150,(int)Math.Round(11.3*height/normal))));
        }
        fonts.Add("<font><sz val=\"11\"/><color rgb=\"FF151515\"/><name val=\"宋体\"/><charset val=\"134\"/></font>");
        fills.Add("<fill><patternFill patternType=\"none\"/></fill>");
        fills.Add("<fill><patternFill patternType=\"gray125\"/></fill>");
        borders.Add("<border><left/><right/><top/><bottom/><diagonal/></border>");
        styles.Add("<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>");
    }
    internal int Size(Cell c){
        if(c.ColSpan>1 && (c.Look.Heading||c.ColSpan==table.Cols))
            return Math.Min(22,Math.Max(15,(int)Math.Round(11.0*c.Look.InkHeight/normal)));
        if(c.Look.InkHeight>normal*1.28&&c.Look.InkHeight<normal*1.9)return 13;
        return 11;
    }
    internal bool Bold(Cell cell){
        return cell.RowSpan>1 || (cell.ColSpan==1&&cell.Look.Weight>=27) || (cell.ColSpan>1&&cell.Look.Weight>=31);
    }
    internal string Fill(Cell c){
        string rgb=c.Look.Background;if(rgb=="FFFFFF"||rgb=="000000")return rgb;
        var z=new StringBuilder();
        for(int i=0;i<=4;i+=2){
            int component=Convert.ToInt32(rgb.Substring(i,2),16);
            z.Append(Math.Min(255,((component+8)/16)*16).ToString("X2"));
        }
        return z.ToString();
    }
    static int Registry(List<string> items,string value){
        int i=items.IndexOf(value);if(i>=0)return i;
        items.Add(value);return items.Count-1;
    }
    int Edge(bool left,bool right,bool top,bool bottom){
        var b=new StringBuilder("<border>");
        string[] names={"left","right","top","bottom"};bool[] edge={left,right,top,bottom};
        for(int i=0;i<4;i++) {
            b.Append("<"+names[i]);
            if(edge[i])b.Append(" style=\"thin\"><color rgb=\"FF"+(table.Ruled?"222222":"B3BDC1")+"\"/></"+names[i]+">");else b.Append("/>");
        }
        b.Append("<diagonal/></border>");return Registry(borders,b.ToString());
    }
    internal int Style(int r,int c,int numFmt){
        int ix=Owner[r,c],rr=ix/table.Cols,cc=ix%table.Cols;
        Cell root=table[rr,cc];
        string rgb=Fill(root);
        int font=Registry(fonts,"<font>"+(Bold(root)?"<b/>":"")+"<sz val=\""+Size(root)+"\"/><color rgb=\"FF"+root.Look.Foreground+"\"/><name val=\"宋体\"/><charset val=\"134\"/></font>");
        int fill=rgb=="FFFFFF"?0:Registry(fills,"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF"+rgb+"\"/><bgColor indexed=\"64\"/></patternFill></fill>");
        int border=Edge(c==cc,c==cc+root.ColSpan-1,r==rr,r==rr+root.RowSpan-1);
        string align=(root.Look.Alignment==1||root.ColSpan>1)?"center":root.Look.Alignment==0?"left":"right";
        return Registry(styles,"<xf numFmtId=\""+numFmt+"\" fontId=\""+font+"\" fillId=\""+fill+"\" borderId=\""+border+"\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\" applyBorder=\"1\" applyNumberFormat=\"1\"><alignment horizontal=\""+align+"\" vertical=\"center\" wrapText=\"1\"/></xf>");
    }
    static string Group(string tag,List<string> list){return "<"+tag+" count=\""+list.Count+"\">"+string.Concat(list)+"</"+tag+">";}
    internal string WriteStyles(List<string> formats){
        var num=new List<string>();
        for(int i=0;i<formats.Count;i++)num.Add("<numFmt numFmtId=\""+(164+i)+"\" formatCode=\""+formats[i]+"\"/>");
        return "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"+
          (num.Count==0?"":Group("numFmts",num))+Group("fonts",fonts)+Group("fills",fills)+Group("borders",borders)+
          "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"+
          Group("cellXfs",styles)+"<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>";
    }
}
}
