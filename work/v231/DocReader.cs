using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {

// Keep each logical paragraph and each table editable. The text editor uses tabs for
// table boundaries, while unchanged cells preserve their exact internal breaks.
sealed class PageResult {
    internal Picture Page;
    internal List<WordPart> Parts=new List<WordPart>();
    internal int Review;
    internal bool HasTable {get{return Parts.Any(p=>p.Table!=null);}}
    static string Flat(string s){return (s??"").Replace("\r\n"," ").Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');}
    static string Lines(string s){return (s??"").Replace("\r\n","\n").Replace('\r','\n');}
    internal string Plain(){
        var rows=new List<string>();
        foreach(var part in Parts){
            if(part.Table==null)rows.Add(part.Text??"");
            else foreach(var row in part.Table.Data)rows.Add(String.Join("\t",row.Select(cell=>Flat(cell.Text))));
        }
        return String.Join("\r\n",rows);
    }
    internal List<WordPart> Edited(string text,out bool lostLayout){
        lostLayout=false;
        string raw=Lines(text);
        if(raw==Lines(Plain()))return Parts;
        var lines=raw.Split('\n');
        int expected=Parts.Sum(p=>p.Table==null?1:p.Table.Rows);
        var result=new List<WordPart>();
        if(lines.Length==expected){
            int i=0;
            foreach(var p in Parts){
                var b=new WordPart{Box=p.Box,Look=p.Look,Flow=p.Flow,FirstOffset=p.FirstOffset};
                if(p.Table==null)b.Text=lines[i++];
                else{
                    var t=b.Table=p.Table.Copy();
                    var covered=new bool[t.Rows,t.Cols];
                    for(int r=0;r<t.Rows;r++){
                        string[] cells=lines[i++].Split('\t');
                        if(cells.Length!=t.Cols){lostLayout=true;break;}
                        for(int c=0;c<t.Cols;c++){
                            var cell=t[r,c];
                            if(covered[r,c]&&cells[c]!=""){lostLayout=true;break;}
                            if(cells[c]!=Flat(cell.Text))cell.Text=cells[c];
                            if(cell.RowSpan>1||cell.ColSpan>1)
                                for(int y=r;y<Math.Min(r+cell.RowSpan,t.Rows);y++)
                                    for(int x=c;x<Math.Min(c+cell.ColSpan,t.Cols);x++)
                                        if(y!=r||x!=c)covered[y,x]=true;
                        }
                        if(lostLayout)break;
                    }
                }
                if(lostLayout)break;
                result.Add(b);
            }
            if(!lostLayout)return result;
        }
        // Adding a paragraph above/below a table must not flatten the entire
        // document. Anchor unchanged table rows to their original objects.
        lostLayout=false;
        var retained=new Dictionary<int,WordPart>();
        int from=0;
        foreach(var p in Parts.Where(b=>b.Table!=null)){
            var table=p.Table.Data.Select(r=>String.Join("\t",r.Select(c=>Flat(c.Text)))).ToArray();
            int at=from;
            while(at+table.Length<=lines.Length){
                int k=0;
                while(k<table.Length&&lines[at+k]==table[k])k++;
                if(k==table.Length)break;
                at++;
            }
            if(at+table.Length>lines.Length){lostLayout=true;retained.Clear();break;}
            retained[at]=p;from=at+table.Length;
        }
        result.Clear();
        // Only reuse the layout of exact matches; a new line entered by the
        // user is always its own paragraph, even if it resembles a soft wrap.
        int oldIndex=0;
        for(int i=0;i<lines.Length;i++){
            WordPart kept;
            if(retained.TryGetValue(i,out kept)){
                result.Add(kept);i+=kept.Table.Rows-1;
                oldIndex=Parts.IndexOf(kept)+1;continue;
            }
            int candidate=oldIndex;
            while(candidate<Parts.Count && candidate<oldIndex+12 && Parts[candidate].Table==null && Parts[candidate].Text!=lines[i]) candidate++;
            if(candidate<Parts.Count && Parts[candidate].Table==null && Parts[candidate].Text==lines[i]){
                result.Add(Parts[candidate]);oldIndex=candidate+1;
            }else result.Add(new WordPart{Text=lines[i],Look=new CellLook{Alignment=0}});
        }
        return result;
    }
}

static class DocReader {
    internal static PageResult Read(Picture image,Scan prior,bool textOnly,Action<string,int> update,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var output=new PageResult{Page=image};
        Action<string,int> status=update??delegate(string s,int n){};
        status("正在分析页面版式",4);
        using(var nn=new Neural()){
            InkMap map=null;
            if(!textOnly&&prior!=null){
                RectI bound=prior.Cuts.SourceArea;
                if(bound.IsEmpty||!Object.ReferenceEquals(image,prior.Input)){
                    bound=prior.Cuts.Box(0,0,prior.Cuts.Rows,prior.Cuts.Cols);
                    bound.Intersect(image.Bounds);
                    if(bound.IsEmpty)bound=image.Bounds;
                }
                if(prior.Table.Ruled||prior.Table.Cols>1){
                    output.Parts.Add(new WordPart{Table=prior.Table,Box=bound});
                }else{
                    foreach(var row in prior.Table.Data){
                        var cell=row[0];output.Parts.Add(new WordPart{Text=cell.Text,Box=cell.Box,Look=cell.Look});
                    }
                }
                output.Review+=prior.Table.Flags;
                if(!prior.Table.Ruled||!RoomOutside(bound,image)){
                    // Preserve manual grids and cell breaks. A single non-ruled
                    // column is a sequence of text lines, not a hard page grid.
                    if(!prior.Table.Ruled && prior.Table.Cols==1 && !prior.Cuts.Manual)
                        output.Parts=Paragraphs(output.Parts);
                    status("已读取表格内容",99);return output;
                }
            }
            map=new InkMap(image);
            if(!textOnly&&prior==null){
                Picture crop;
                Layout grid=ScreenGrid.Find(image,map,token,out crop);
                if(grid==null)grid=PhotoGrid.Find(map,image,token,out crop);
                if(grid!=null){
                    RectI bound=grid.SourceArea;
                    if(bound.IsEmpty)bound=image.Bounds;
                    var scan=GridInk.Read(crop,Object.ReferenceEquals(crop,image)?map:new InkMap(crop),grid,nn,false,
                        (s,n)=>status(s,7+63*n/100),token);
                    if(scan.Table.Count>0){
                        output.Parts.Add(new WordPart{Table=scan.Table,Box=bound});
                        output.Review+=scan.Table.Flags;
                        if(!RoomOutside(bound,image)){status("已读出表格",99);return output;}
                    }
                }
            }
            if(output.Parts.Count==0){
                double deg=map.Skew();
                if(deg!=0){image=image.Rotate(-deg);map=new InkMap(image);}
                if(!textOnly)ReadEmbeddedTables(image,map,output,nn,status,token);
            }
            token.ThrowIfCancellationRequested();
            bool mixed=output.HasTable;
            int start=mixed?72:14;
            status(mixed?"正在查找表格以外的文字":"正在查找段落和标题",start);
            var ignored=output.Parts.Where(p=>p.Table!=null).Select(p=>p.Box).ToList();
            var regions=nn.LocateFull(image,map.Negative,token);
            regions.RemoveAll(b=>ignored.Any(q=>q.Contains(Layout.Cx(b),Layout.Cy(b))));
            if(regions.Count>10000)throw new Exception("文字块过多，请分段截图。");
            var pieces=ExtractLines(map,regions,ignored,token);
            if(pieces.Count>10000)throw new Exception("文字过多，请分段截图。");
            token.ThrowIfCancellationRequested();
            nn.Recognize(image,pieces,(a,b)=>status("正在提取文字   "+a+" / "+b,start+4+(91-start)*a/b),token);
            token.ThrowIfCancellationRequested();
            output.Review+=pieces.Count(p=>p.NeedsReview||p.Disputed);
            BuildBlocks(output,pieces,image,map,textOnly);
            status("正在整理文档版式",99);
            return output;
        }
    }
    static bool RoomOutside(RectI t,Picture p){
        return t.Top>=10||p.H-t.Bottom>=10||t.Left>=24||p.W-t.Right>=24;
    }
    // Small tables inside a page may fall below the full-screen grid detector's coverage.
    static void ReadEmbeddedTables(Picture im,InkMap map,PageResult output,Neural nn,Action<string,int> report,CancellationToken token){
        var hs=map.Rules(false);if(hs.Count<3||hs.Count>400)return;
        var vs=map.Rules(true);if(vs.Count<3||vs.Count>240)return;
        int eps=Math.Max(4,Math.Min(12,Math.Min(im.W,im.H)/150));
        foreach(var left in vs){
            token.ThrowIfCancellationRequested();
            var y=hs.Where(h=>Math.Abs(h.From-left.At)<=eps&&h.At>=left.From-eps&&h.At<=left.To+eps).ToList();
            if(y.Count<3||Math.Abs(y.First().At-left.From)>eps||Math.Abs(y.Last().At-left.To)>eps)continue;
            int right=Layout.Median(y.Select(h=>h.To));
            if(right-left.At<60)continue;
            y.RemoveAll(h=>Math.Abs(h.To-right)>eps);
            if(y.Count<3)continue;
            int top=y.First().At,bottom=y.Last().At;
            var x=vs.Where(v=>v.At>=left.At&&v.At<=right+eps&&v.From<=top+eps&&v.To>=bottom-eps).ToList();
            if(x.Count<3||x.Count*y.Count>20000||Math.Abs(x.Last().At-right)>eps)continue;
            var gx=Layout.Compact(x.Select(v=>v.At),6);var gy=Layout.Compact(y.Select(v=>v.At),6);
            if(gx.Length<3||gy.Length<3)continue;
            var grid=new Layout{X=gx,Y=gy,GridX=true,GridY=true};
            var b=grid.Box(0,0,grid.Rows,grid.Cols);
            if(output.Parts.Any(p=>p.Box.IntersectsWith(b)))continue;
            var scan=GridInk.Read(im,map,grid,nn,false,(s,n)=>report("正在整理文中的表格",10+n/2),token);
            if(scan.Table.Count>0){
                output.Parts.Add(new WordPart{Table=scan.Table,Box=b});output.Review+=scan.Table.Flags;
            }
            if(output.Parts.Count>=8)return;
        }
    }
    static List<TextPiece> ExtractLines(InkMap map,List<RectI> regions,List<RectI> ignore,CancellationToken token){
        var pieces=new List<TextPiece>();
        var noGrid=new Layout();
        // Join duplicated/overlapping detector fragments at tile boundaries.
        var boxes=new List<RectI>();
        foreach(RectI b0 in regions.OrderBy(Layout.Cy)){
            var b=b0;
            for(int i=boxes.Count-1;i>=0;i--){
                var a=boxes[i];int min=Math.Min(a.Height,b.Height);
                if(Layout.Cy(b)-Layout.Cy(a)>Math.Max(240,min*3))break;
                if(Math.Abs(Layout.Cy(b)-Layout.Cy(a))>min*.45)continue;
                if(Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left)<min*.05)continue;
                b=RectI.Union(a,b);boxes.RemoveAt(i);
            }
            boxes.Add(b);
        }
        foreach(var b in boxes){
            token.ThrowIfCancellationRequested();
            int old=pieces.Count;
            Engine.Extract(map,b,0,0,noGrid,new List<RectI>{b},pieces);
            if(pieces.Count==old&&b.Width>=4&&b.Height>=6)pieces.Add(new TextPiece(b,0,0,map.Negative){Limit=b});
        }
        // On a plain background, unboxed lines missed by the detector also produce
        // clear horizontal bands. Ignore edges, full-width rules and textured areas.
        AddMissedRows(map,ignore,pieces,token);
        pieces.RemoveAll(p=>ignore.Any(b=>b.Contains(Layout.Cx(p.Box),Layout.Cy(p.Box))));
        var result=new List<TextPiece>();
        foreach(var p in pieces.OrderBy(p=>p.Box.Top)){
            List<TextPiece> split=SplitLong(p,map);
            result.AddRange(split);
        }
        return result;
    }
    static void AddMissedRows(InkMap map,List<RectI> skip,List<TextPiece> pieces,CancellationToken token){
        int w=map.W,h=map.H;
        int sample=0,quiet=0;
        for(int n=0;n<map.Gray.Length;n+=17){
            if(map.Negative?map.Gray[n]<65:map.Gray[n]>210)quiet++;
            sample++;
        }
        if(quiet<sample*.64&&pieces.Count>0)return;
        int first=-1,last=-1,pixels=0,left=w,right=-1;
        for(int y=0;y<=h;y++){
            if(y%128==0)token.ThrowIfCancellationRequested();
            int start=w,end=-1,mass=0;
            if(y<h)for(int x=0,k=w*y;x<w;x++){
                int pos=k+x;
                if(map.Mask[pos]==0||(map.Negative?map.Gray[pos]<75:map.Gray[pos]>192))continue;
                if(start==w)start=x;
                end=x;mass++;
            }
            if(mass>=2&&mass<w*.79){
                if(first<0)first=y;
                last=y;left=Math.Min(left,start);right=Math.Max(right,end);pixels+=mass;continue;
            }
            if(first<0||y<h&&y-last<2)continue;
            var band=RectI.FromLTRB(left,first,right+1,last+1);
            if(band.Height>=5&&band.Height<=Math.Max(110,h/7)&&band.Width>=Math.Max(4,band.Height*.43)
              &&pixels>=Math.Max(8,band.Height*.8)&&pixels<band.Width*band.Height*.68
              &&!skip.Any(t=>t.IntersectsWith(band))
              &&!pieces.Any(p=>Math.Min(p.Box.Bottom,band.Bottom)-Math.Max(p.Box.Top,band.Top)>=Math.Min(p.Box.Height,band.Height)*.32)){
                var pad=band;pad.Inflate(2,1);pad.Intersect(new RectI(0,0,w,h));
                pieces.Add(new TextPiece(band,0,0,map.Negative){Limit=pad});
            }
            left=w;right=-1;first=last=-1;pixels=0;
        }
    }
    // Split very long lines only at a local minimum of the vertical ink projection.
    static List<TextPiece> SplitLong(TextPiece p,InkMap map){
        var result=new List<TextPiece>();var b=p.Box;
        if(b.Width<=b.Height*34||b.Height<5){result.Add(p);return result;}
        int left=b.Left;
        while(b.Right-left>b.Height*34){
            int best=-1;double cost=double.MaxValue;
            int target=left+25*b.Height;
            for(int x=target-5*b.Height;x<=target+5*b.Height;x++){
                int ink=0;for(int y=b.Top;y<b.Bottom;y++)ink+=map.Mask[y*map.W+x];
                double score=ink+Math.Abs(x-target)/(double)(b.Height*12);
                if(score<cost){best=x;cost=score;}
            }
            if(best<=left||cost>=Math.Max(1,b.Height*.25))break;
            var seg=RectI.FromLTRB(left,b.Top,best,b.Bottom);
            result.Add(new TextPiece(seg,0,0,p.Inverse){Limit=seg});left=best;
        }
        var last=RectI.FromLTRB(left,b.Top,b.Right,b.Bottom);
        result.Add(new TextPiece(last,0,0,p.Inverse){Limit=last});
        return result;
    }
    static CellLook Style(Picture image,InkMap map,RectI b,int typical){
        int h=b.Height,w=b.Width;
        var look=new CellLook{Alignment=0,Heading=h>typical*1.28,InkHeight=h};
        int mid=Layout.Cx(b);
        if(Math.Abs(mid-image.W/2)<image.W*.065&&w<image.W*.83)look.Alignment=1;
        else if(b.Right>image.W*.83&&b.Left>image.W*.49)look.Alignment=2;
        var hist=new int[256];
        for(int y=b.Top;y<b.Bottom;y++)for(int x=b.Left;x<b.Right;x++)hist[map.Gray[y*map.W+x]]++;
        int bg=0;for(int i=1;i<256;i++)if(hist[i]>hist[bg])bg=i;
        bool inv=bg<125;
        long fr=0,fg=0,fb=0,br=0,bgC=0,bb=0;
        int n=0,paper=0;
        for(int y=b.Top;y<b.Bottom;y++)for(int x=b.Left;x<b.Right;x++){
            int k=y*map.W+x,px=k*4;
            int l=map.Gray[k];
            if((inv?l-bg:bg-l)>70){
                fb+=image.Pixels[px];fg+=image.Pixels[px+1];fr+=image.Pixels[px+2];n++;
            }else if(Math.Abs(l-bg)<=8){
                bb+=image.Pixels[px];bgC+=image.Pixels[px+1];br+=image.Pixels[px+2];paper++;
            }
        }
        if(n>0){
            look.Weight=n*100/Math.Max(1,w*h);
            look.Foreground=(fr/n).ToString("X2")+(fg/n).ToString("X2")+(fb/n).ToString("X2");
        }
        if(paper>0&&n>0&&(bg<225||br/paper-bb/paper>14||bb/paper-br/paper>14))
            look.Background=(br/paper).ToString("X2")+(bgC/paper).ToString("X2")+(bb/paper).ToString("X2");
        return look;
    }
    static readonly Regex ItemStart=new Regex(
        @"^\s*(?:[●○◎◆◇▪■□★☆•▶➤☐☑✓①-⑳]|[-*–—]\s+|[（(][一二三四五六七八九十百零〇两0-9０-９A-Za-z]{1,6}[）)]|[一二三四五六七八九十百零〇两0-9０-９]{1,6}[、）)]|[0-9０-９]{1,4}[.．](?![0-9０-９])|[A-Za-z][.．、）)]\s*|第[一二三四五六七八九十百千零〇两0-9０-９]+[章节条款篇项]|【[^】]{1,20}】)",
        RegexOptions.CultureInvariant);
    static int InkHeight(WordPart p){
        return p.Look!=null&&p.Look.InkHeight>0?p.Look.InkHeight:p.Box.Height;
    }
    static bool BodyLine(WordPart p){
        return p.Table==null&&p.Box.Width>0&&p.Box.Height>0&&!String.IsNullOrWhiteSpace(p.Text)&&
            p.Text.IndexOfAny(new[]{'\t','\r','\n'})<0&&(p.Look==null||!p.Look.Heading&&p.Look.Alignment!=2);
    }
    static bool Latin(char c){return (c>='A'&&c<='Z')||(c>='a'&&c<='z');}
    static bool SentenceEnd(string text){
        for(int i=text.Length-1;i>=0;i--){
            if(Char.IsWhiteSpace(text[i])||"”’）】」』\"')".IndexOf(text[i])>=0)continue;
            return "。！？；：;:!?.".IndexOf(text[i])>=0;
        }
        return false;
    }
    static bool CenterTitle(WordPart p,int n){
        return p.Look!=null&&p.Look.Alignment==1&&
            (p.Box.Width<10*n || p.Text.Length<=18&&p.Look.Weight>=26);
    }
    // Look at the local text column, not the overall page or the boundaries
    // of a wider table. The last line may be only one or two characters.
    static bool Wraps(List<WordPart> lines,int i,int pitch){
        var a=lines[i];var b=lines[i+1];
        if(!BodyLine(a)||!BodyLine(b)||ItemStart.IsMatch(b.Text))return false;
        int ah=InkHeight(a),bh=InkHeight(b);
        int n=Math.Max(5,Math.Max(ah,bh));
        if(CenterTitle(a,n)||CenterTitle(b,n))return false;
        if(Math.Min(ah,bh)<n*.64&&b.Text.Length>3)return false;
        int dy=Layout.Cy(b.Box)-Layout.Cy(a.Box);
        if(dy<n*.65||dy>n*2.58||dy>Math.Max(n*1.92,Math.Min(1.46*pitch,pitch+.92*n)))return false;
        if(b.Box.Top-a.Box.Bottom>n*1.52)return false;
        int shift=b.Box.Left-a.Box.Left;
        bool hanging=ItemStart.IsMatch(a.Text)&&shift>0&&shift<=n*3.6;
        // Positive shift starts a new, indented paragraph. A negative shift
        // normally means the preceding line had a first-line indent.
        if(shift>n*.85&&!hanging||shift< -n*3.75)return false;
        int right=Math.Max(a.Box.Right,b.Box.Right);
        int left=Math.Min(a.Box.Left,b.Box.Left);
        for(int j=Math.Max(0,i-4);j<Math.Min(lines.Count,i+6);j++){
            var q=lines[j];
            if(!BodyLine(q)||Math.Abs(q.Box.Left-a.Box.Left)>n*3.75||Math.Abs(InkHeight(q)-n)>n*.38)continue;
            right=Math.Max(right,q.Box.Right);left=Math.Min(left,q.Box.Left);
        }
        bool end=SentenceEnd(a.Text);
        if(!hanging&&b.Box.Left-left>n*1.15&&end)return false;
        int tail=right-a.Box.Right;
        // A full-width line may quite naturally end in a full stop. Punctuation
        // alone is not evidence of a new paragraph.
        if(end){
            if(tail>n*1.25||a.Box.Width<10*n||a.Text.Trim().Length<8)return false;
            if(a.Text.TrimEnd().EndsWith("：",StringComparison.Ordinal)||a.Text.TrimEnd().EndsWith(":",StringComparison.Ordinal))return false;
        }else if(tail>Math.Max(n*3.4,(right-left)*.16))return false;
        if(a.Box.Width<5*n&&a.Text.Trim().Length<6)return false;
        if(a.Look!=null&&b.Look!=null&&a.Look.Weight>=30&&b.Look.Weight+12<a.Look.Weight&&a.Text.Length<22)return false;
        return true;
    }
    // Join OCR soft wraps once, before the editor. Its Enter key, blank lines
    // and table tabs therefore remain authoritative at export time.
    static List<WordPart> Paragraphs(List<WordPart> lines){
        var distances=new List<int>();
        for(int i=1;i<lines.Count;i++){
            var a=lines[i-1];var b=lines[i];
            if(!BodyLine(a)||!BodyLine(b))continue;
            int n=Math.Max(InkHeight(a),InkHeight(b));
            int step=Layout.Cy(b.Box)-Layout.Cy(a.Box);
            if(step>=n*.8&&step<=n*2.45)distances.Add(step);
        }
        int pitch=Layout.Median(distances);
        var result=new List<WordPart>();
        for(int i=0;i<lines.Count;i++){
            var first=lines[i];
            if(i+1>=lines.Count||!Wraps(lines,i,pitch)){result.Add(first);continue;}
            int end=i+1;
            while(end+1<lines.Count&&Wraps(lines,end,pitch))end++;
            RectI box=first.Box;
            var s=new StringBuilder(first.Text.TrimEnd());
            for(int j=i+1;j<=end;j++){
                string next=lines[j].Text.TrimStart();
                if(j<end)next=next.TrimEnd();
                if(next.Length>0&&s.Length>0&&Latin(s[s.Length-1])&&Latin(next[0]))s.Append(' ');
                s.Append(next);box=RectI.Union(box,lines[j].Box);
            }
            var group=lines.GetRange(i,end-i+1);
            int offset=first.Box.Left-Layout.Median(group.Skip(1).Select(p=>p.Box.Left));
            int h=Layout.Median(group.Select(InkHeight));
            if(Math.Abs(offset)<h*.64)offset=0;
            var look=first.Look??new CellLook();
            result.Add(new WordPart{Text=s.ToString(),Box=box,Flow=true,FirstOffset=offset,
                Look=new CellLook{Alignment=0,InkHeight=h,Foreground=look.Foreground,Weight=look.Weight}});
            i=end;
        }
        return result;
    }
    static void AppendPiece(StringBuilder dst,string value,double gap,bool tabs){
        if(dst.Length>0&&value.Length>0){
            char a=dst[dst.Length-1],b=value[0];
            // Never add spaces just because the OCR detector clipped a Chinese
            // line into several pieces. Preserve explicit gaps between fields.
            if(tabs&&gap>=1.25)dst.Append('\t');
            else if(gap>.08&&Latin(a)&&Latin(b)||
                    gap>.24&&a<128&&b<128&&!Char.IsWhiteSpace(a)&&!Char.IsWhiteSpace(b))dst.Append(' ');
        }
        dst.Append(value);
    }
    // Infer a stable gutter from neighbouring rows, then use that same gutter
    // on both ends of the list. A long description can be split into several
    // OCR regions; it is still a single cell regardless of its character count.
    static bool PairTable(List<List<TextPiece>> rows,int first,int n,Picture image,InkMap map,out WordPart block){
        block=null;
        if(first+2>=rows.Count||rows[first].Count<2)return false;
        List<int> best=null;
        for(int seed=first;seed<first+3;seed++){
            var sample=rows[seed];
            if(sample.Count<2||sample.Count>12)continue;
            int split=1;
            for(int k=2;k<sample.Count;k++)
                if(sample[k].Box.Left-sample[k-1].Box.Right>sample[split].Box.Left-sample[split-1].Box.Right)split=k;
            int anchor=sample[split].Box.Left,endX=sample.Last().Box.Right;
            if(anchor-sample[split-1].Box.Right<n*.72)continue;
            var cuts=new List<int>();int shortCols=0,strong=0;
            for(int r=first;r<rows.Count&&r<first+10000;r++){
                var row=rows[r];if(row.Count<2||row.Count>12)break;
                if(r>first&&row[0].Box.Top-rows[r-1][0].Box.Bottom>n*2.25)break;
                int boundary=-1;bool otherColumn=false;
                for(int c=1;c<row.Count;c++){
                    int gap=row[c].Box.Left-row[c-1].Box.Right;
                    if(gap<n*.2)continue;
                    bool match=Math.Abs(row[c].Box.Left-anchor)<n*.9 ||
                        c==row.Count-1&&Math.Abs(row[c].Box.Right-endX)<n*.55&&row[c].Box.Left>sample[split-1].Box.Right&&
                        (Math.Abs(row[c].Box.Left-anchor)<n*2.1||row[c].Value.All(ch=>!Char.IsLetter(ch)));
                    if(match&&boundary<0)boundary=c;
                    else if(gap>n*1.15)otherColumn=true;
                }
                if(boundary<1||otherColumn)break;
                if(boundary==1&&ItemStart.Match(row[0].Value).Length==row[0].Value.TrimEnd().Length)break;
                int w1=row[boundary-1].Box.Right-row[0].Box.Left;
                int w2=row.Last().Box.Right-row[boundary].Box.Left;
                if(Math.Min(w1,w2)<n*13)shortCols++;
                if(row[boundary].Box.Left-row[boundary-1].Box.Right>=n*.72)strong++;
                cuts.Add(boundary);
                if(cuts.Count>=5&&shortCols==0)break;
            }
            if(cuts.Count<3||shortCols<cuts.Count*.55||strong<cuts.Count*.55)continue;
            if(best==null||cuts.Count>best.Count)best=cuts;
        }
        if(best==null)return false;
        var t=new Sheet(best.Count,2){Ruled=false};
        RectI bounds=RectI.Empty;
        for(int r=0;r<best.Count;r++){
            var row=rows[first+r];
            for(int c=0;c<2;c++){
                int begin=c==0?0:best[r],stop=c==0?best[r]:row.Count;
                var b=row[begin].Box;var text=new StringBuilder();int prev=0;
                var cell=t[r,c];
                for(int k=begin;k<stop;k++){
                    var p=row[k];AppendPiece(text,p.Value,(p.Box.Left-prev)/(double)n,false);
                    prev=p.Box.Right;b=RectI.Union(b,p.Box);
                    cell.Check|=p.NeedsReview||p.Disputed;
                }
                cell.Box=cell.OriginalBox=b;cell.Text=text.ToString();cell.Look=Style(image,map,b,n);
                cell.Look.Alignment=0;
                bounds=bounds.IsEmpty?b:RectI.Union(bounds,b);
            }
        }
        block=new WordPart{Table=t,Box=bounds};return true;
    }
    static void BuildBlocks(PageResult doc,List<TextPiece> pieces,Picture image,InkMap map,bool textOnly){
        var rows=new List<List<TextPiece>>();
        foreach(var p in pieces.Where(p=>!String.IsNullOrWhiteSpace(p.Value)).OrderBy(p=>Layout.Cy(p.Box))){
            var row=rows.LastOrDefault();
            if(row==null||Math.Abs(Layout.Cy(row[0].Box)-Layout.Cy(p.Box))>Math.Max(row[0].Box.Height,p.Box.Height)*.48){
                row=new List<TextPiece>();rows.Add(row);
            }
            row.Add(p);
        }
        int typical=Math.Max(6,Layout.Median(pieces.Select(p=>p.Box.Height)));
        foreach(var row in rows)row.Sort((a,b)=>a.Box.Left.CompareTo(b.Box.Left));
        var lines=new List<WordPart>();
        bool dual=rows.Count>=4&&rows.Count(row=>row.Count==2&&row[0].Box.Right<image.W*.53&&row[1].Box.Left>image.W*.47&&
            row[1].Box.Left-row[0].Box.Right>=typical*.85&&row[0].Value.Length>=8&&row[1].Value.Length>=8)>=rows.Count*.60;
        if(dual){
            var left=new List<WordPart>();var right=new List<WordPart>();
            foreach(var row in rows){
                foreach(var p in row){
                    var block=new WordPart{Text=p.Value,Box=p.Box,Look=Style(image,map,p.Box,typical)};
                    if(p.Box.Left<image.W*.37&&p.Box.Right>image.W*.63){
                        lines.AddRange(left);lines.AddRange(right);left.Clear();right.Clear();lines.Add(block);
                    }else if(Layout.Cx(p.Box)<image.W*.5)left.Add(block);else right.Add(block);
                }
            }
            lines.AddRange(left);lines.AddRange(right);
        }else{
            for(int j=0;j<rows.Count;j++){
                var row=rows[j];
                WordPart pair;
                if(!textOnly&&PairTable(rows,j,typical,image,map,out pair)){
                    lines.Add(pair);j+=pair.Table.Rows-1;continue;
                }
                if(!textOnly&&row.Count>=3&&row.Count<=24&&row.All(p=>p.Value.Length<=24)){
                    int end=j+1;int minGap=int.MaxValue;
                    int[] left=row.Select(p=>p.Box.Left).ToArray(),right=row.Select(p=>p.Box.Right).ToArray();
                    while(end<rows.Count&&rows[end].Count==row.Count&&rows[end].All(p=>p.Value.Length<=24)&&
                          rows[end][0].Box.Top-rows[end-1][0].Box.Bottom<typical*2.8){
                        for(int c=0;c<row.Count;c++){
                            left[c]=Math.Min(left[c],rows[end][c].Box.Left);
                            right[c]=Math.Max(right[c],rows[end][c].Box.Right);
                            if(c>0)minGap=Math.Min(minGap,left[c]-right[c-1]);
                        }
                        if(minGap<typical*.62)break;
                        end++;
                    }
                    if(end-j>=3){
                        var t=new Sheet(end-j,row.Count){Ruled=false};var area=row[0].Box;
                        for(int r=j;r<end;r++)for(int c=0;c<row.Count;c++){
                            var src=rows[r][c];var cell=t[r-j,c];
                            cell.Box=cell.OriginalBox=src.Box;cell.Text=src.Value;cell.Look=Style(image,map,src.Box,typical);
                            cell.Look.Alignment=0;cell.Check=src.NeedsReview;area=RectI.Union(area,src.Box);
                        }
                        lines.Add(new WordPart{Table=t,Box=area});j=end-1;continue;
                    }
                }
                var b=row[0].Box;
                var sb=new StringBuilder();int prev=0;
                foreach(var p in row){
                    AppendPiece(sb,p.Value,(p.Box.Left-prev)/(double)typical,true);
                    b=RectI.Union(b,p.Box);prev=p.Box.Right;
                }
                lines.Add(new WordPart{Box=b,Text=sb.ToString(),Look=Style(image,map,b,typical)});
            }
        }
        if(doc.Parts.Count!=0)lines=doc.Parts.Concat(lines).OrderBy(x=>x.Box.Top).ThenBy(x=>x.Box.Left).ToList();
        doc.Parts=Paragraphs(lines);
    }
}
}
