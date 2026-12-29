using System;
using System.Collections.Generic;
using System.Threading;
using RectI=System.Drawing.Rectangle;
namespace ShiBiao {
// Secondary check for sharply separated glyphs. It only asks the editor to highlight a result.
// Votes are local to one image and discarded on return. No suggested number replaces OCR text.
static class NumericReview {
    sealed class Symbol {
        internal int W,H;
        internal byte[] Shape;
        internal char Consensus;
        internal readonly List<Mark> Labels=new List<Mark>();
    }
    struct Mark {
        internal int Row;
        internal char Digit;
        internal string Word;
    }
    sealed class Sample {
        internal TextPiece Piece;
        internal string Value;
        internal List<Symbol> Symbols;
    }
    sealed class Votes {
        readonly HashSet<int> rows=new HashSet<int>();
        readonly HashSet<string> distinct=new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<char,int> count=new Dictionary<char,int>();
        internal void Add(Symbol glyph){
            foreach(var m in glyph.Labels){
                rows.Add(m.Row);
                if(!distinct.Add(m.Digit+m.Word))continue;
                int n;
                count.TryGetValue(m.Digit,out n);
                count[m.Digit]=n+1;
            }
        }
        internal char Winner(bool identical){
            if(rows.Count>=3)foreach(var p in count)
                if((p.Value>=3&&p.Value*5>=distinct.Count*4)||
                   (identical&&p.Value>=2&&p.Value*3>=distinct.Count*2))return p.Key;
            return '\0';
        }
    }
    // Pixel area average on a fixed lattice. Keep punctuation separate from digit comparisons.
    static byte[] Feature(byte[] bits,int w,int h){
        if(h<7||w<2||w*5>h*6)return null;
        var sum=new int[48];
        int n=0;
        for(int j=0;j<h;j++)for(int i=0;i<w;i++,n++){
            if((bits[n>>3]&(1<<(n&7)))==0)continue;
            int l=i*6,r=l+6,t=j*8,b=t+8;
            for(int v=t/h;v*h<b;v++)for(int u=l/w;u*w<r;u++){
                int dx=Math.Min(r,(u+1)*w)-Math.Max(l,u*w);
                int dy=Math.Min(b,(v+1)*h)-Math.Max(t,v*h);
                sum[v*6+u]+=dx*dy;
            }
        }
        var feature=new byte[48];
        for(int i=0;i<48;i++)feature[i]=(byte)(sum[i]*255/(w*h));
        return feature;
    }
    static bool Close(Symbol a,Symbol b){
        if(a.Shape==null||b.Shape==null||Math.Abs(a.W-b.W)>2||Math.Abs(a.H-b.H)>2)return false;
        int error=0;
        for(int i=0;i<48;i++){
            error+=Math.Abs(a.Shape[i]-b.Shape[i]);
            if(error>1224)return false;
        }
        return true;
    }
    static List<Symbol> Split(Picture im,RectI box,int threshold,Dictionary<string,Symbol> index){
        var symbols=new List<Symbol>();
        int first=-1;
        byte[] gray=im.Pixels;
        for(int i=box.Left;i<=box.Right;i++){
            bool used=false;
            if(i<box.Right)for(int y=box.Top;y<box.Bottom;y++)
                if(gray[(y*im.W+i)*4]<threshold){used=true;break;}
            if(used){if(first<0)first=i;continue;}
            if(first<0)continue;
            int top=box.Bottom,bottom=box.Top;
            for(int y=box.Top;y<box.Bottom;y++)for(int x=first;x<i;x++)
                if(gray[(y*im.W+x)*4]<threshold){
                    top=Math.Min(top,y);bottom=Math.Max(bottom,y+1);
                }
            int w=i-first,h=bottom-top,n=0;
            if(w<=0||h<=0)return null;
            var bits=new byte[(w*h+7)/8];
            for(int y=top;y<bottom;y++)for(int x=first;x<i;x++,n++)
                if(gray[(y*im.W+x)*4]<threshold)bits[n>>3]|=(byte)(1<<(n&7));
            string key=w+"/"+h+"/"+Convert.ToBase64String(bits);
            Symbol symbol;
            if(!index.TryGetValue(key,out symbol)){
                symbol=new Symbol{W=w,H=h,Shape=Feature(bits,w,h)};
                index.Add(key,symbol);
            }
            symbols.Add(symbol);
            if(symbols.Count>36)return null;
            first=-1;
        }
        return symbols.Count==0?null:symbols;
    }
    // Spot an unrepresented minus, dot or digit without assigning a value to it.
    // The two cutoffs must independently give the same sequence of sizes.
    static string ExtraSymbol(Sample sample){
        var symbols=sample.Symbols;
        if(symbols.Count!=sample.Value.Length+1||symbols.Count<2||
           !System.Text.RegularExpressions.Regex.IsMatch(sample.Value,@"\A[+\-]?[0-9]+(?:[.,][0-9]+)*%?\z"))return "";
        int height=0;
        foreach(var s in symbols)height=Math.Max(height,s.H);
        if(height<9)return "";
        int digits=0;
        bool thin=false;
        char[] kinds=new char[symbols.Count];
        for(int i=0;i<symbols.Count;i++){
            int w=symbols[i].W,h=symbols[i].H;
            if(i==0&&h<=.32*height&&w>=.36*height&&w>=1.8*h){kinds[i]='-';continue;}
            if(h<.43*height&&w<.43*height&&w>=2&&i>0&&i<symbols.Count-1){kinds[i]='.';continue;}
            if(h<.70*height||w<.21*height||w>.97*height||(w<.35*height&&thin))return "";
            thin=w<.35*height;kinds[i]='d';digits++;
        }
        return digits>0?new string(kinds):"";
    }
    static void CheckPass(Picture image,List<TextPiece> pieces,int threshold,HashSet<TextPiece> warnings,HashSet<TextPiece> verified,Dictionary<TextPiece,string> extras,CancellationToken token){
        var index=new Dictionary<string,Symbol>(StringComparer.Ordinal);
        var samples=new List<Sample>();
        int budget=3600000;
        foreach(var p in pieces){
            token.ThrowIfCancellationRequested();
            RectI b=p.Box;
            if(b.Height<9||b.Width<1||!image.Bounds.Contains(b)||string.IsNullOrEmpty(p.Value)||p.Value.Length>48)continue;
            string text=p.Value.Replace(" ","");
            if(text.Length==0||text.Length>36)continue;
            bool digit=false,valid=true,ambiguous=false;
            foreach(char ch in text){
                if(ch>='0'&&ch<='9')digit=true;
                else if("OoIl".IndexOf(ch)>=0)ambiguous=true;
                else if("+%.,:/-".IndexOf(ch)<0){valid=false;break;}
            }
            if(!valid||!digit||b.Width*b.Height>72000)continue;
            if(samples.Count>=3000||index.Count>3000||budget<b.Width*b.Height)break;
            budget-=b.Width*b.Height;
            var symbols=Split(image,b,threshold,index);
            if(symbols==null)continue;
            samples.Add(new Sample{Piece=p,Value=text,Symbols=symbols});
            if(ambiguous||p.Disputed||p.Confidence<.94f||p.Lowest<.75f||symbols.Count!=text.Length)continue;
            for(int i=0;i<text.Length;i++)symbols[i].Labels.Add(new Mark{Row=p.Row,Digit=text[i],Word=text});
        }
        if(samples.Count<3)return;
        foreach(Symbol symbol in index.Values){
            token.ThrowIfCancellationRequested();
            var votes=new Votes();
            votes.Add(symbol);
            symbol.Consensus=votes.Winner(true);
            if(symbol.Consensus!='\0'||symbol.Shape==null||index.Count>=320)continue;
            foreach(Symbol other in index.Values)
                if(other!=symbol&&other.Labels.Count>0&&Close(symbol,other))votes.Add(other);
            symbol.Consensus=votes.Winner(false);
        }
        foreach(Sample sample in samples){
            bool equalLength=sample.Symbols.Count==sample.Value.Length,all=true,diff=false;
            for(int i=0;i<sample.Symbols.Count;i++){
                char label=sample.Symbols[i].Consensus;
                if(label=='\0'){all=false;continue;}
                if(equalLength&&label!=sample.Value[i])diff=true;
            }
            string shape=ExtraSymbol(sample),other;
            if(shape.Length!=0){
                if(extras.TryGetValue(sample.Piece,out other)&&other==shape)warnings.Add(sample.Piece);
                else extras[sample.Piece]=shape;
            }
            if(all&&equalLength&&!diff)verified.Add(sample.Piece);
            if(diff||(!equalLength&&all))warnings.Add(sample.Piece);
        }
    }
    internal static void Flag(Picture image,List<TextPiece> pieces,CancellationToken token){
        if(pieces.Count<3)return;
        var warnings=new HashSet<TextPiece>();
        var extras=new Dictionary<TextPiece,string>();
        var verified=new HashSet<TextPiece>();
        CheckPass(image,pieces,152,warnings,verified,extras,token);
        CheckPass(image,pieces,192,warnings,verified,extras,token);
        // A matching pass may veto only this guard. Earlier OCR warnings always survive.
        foreach(var p in warnings)if(!verified.Contains(p))p.Disputed=true;
    }
}
}
