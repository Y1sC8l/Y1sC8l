using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Text.RegularExpressions;
using System.Collections.Generic;
namespace ShiBiao {
static class Export {
    const string S="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string P="http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly CultureInfo inv=CultureInfo.InvariantCulture;
    static readonly Regex NumberRx=new Regex(@"^-?(?:0|[1-9]\d*|[1-9]\d{0,2}(?:,\d{3})+)(?:\.\d{1,10})?%?$",RegexOptions.CultureInvariant);
    static readonly Regex Identifier=new Regex("编号|货号|证件|电话|手机|工号|学号|证号|单号|卡号|账号|代码|编码|邮编|条码|订单号|物料号|^ID$",RegexOptions.IgnoreCase);
    static readonly Regex EscapeRx=new Regex("_(?=[xX][0-9a-fA-F]{4}_)");
    internal static string Letter(int col) {
        string s=""; for(int n=col+1;n!=0;n=(n-1)/26)s=(char)('A'+(n-1)%26)+s;return s;
    }
    static string Safe(string s) {
        s=s??"";
        if(s.Length>32767)throw new InvalidDataException("一个单元格超过 Excel 允许的 32767 个字符，请拆分后再保存。");
        return EscapeRx.Replace(Regex.Replace(s,@"[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]",""),"_x005F_");
    }
    static bool Number(string s,out string raw,out string format) {
        raw=null;format=null;
        if(string.IsNullOrEmpty(s)||s.Length>28||!NumberRx.IsMatch(s)||s.Any(c=>c>127))return false;
        bool percent=s.EndsWith("%",StringComparison.Ordinal),group=s.Contains(",");
        string v=s.TrimEnd('%').Replace(",","");
        if(v.Count(char.IsDigit)>15 || (!v.Contains(".")&&v.TrimStart('-').Length>=10))return false;
        decimal d;
        if(!decimal.TryParse(v,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,inv,out d))return false;
        if(percent)d/=100;
        raw=d.ToString(inv);
        int dp=v.IndexOf('.');
        format=(group?"#,##0":"0")+(dp==-1?"":"."+new string('0',v.Length-dp-1))+(percent?"%":"");
        return true;
    }
    // Convert only unambiguous year-first timestamps. Keep invalid dates and ID columns as text.
    static readonly Regex StampRx=new Regex(@"\A([0-9]{4})([-/])([0-9]{1,2})\2([0-9]{1,2}) ([0-9]{1,2}):([0-9]{2})(?::([0-9]{2}))?\z",RegexOptions.CultureInvariant);
    static bool Timestamp(string s,out string raw,out string format){
        raw=null;format=null;
        if(String.IsNullOrEmpty(s)||s.Length<13||s.Length>19)return false;
        Match m=StampRx.Match(s);if(!m.Success)return false;
        int year=int.Parse(m.Groups[1].Value,inv),month=int.Parse(m.Groups[3].Value,inv),day=int.Parse(m.Groups[4].Value,inv);
        int hour=int.Parse(m.Groups[5].Value,inv),minute=int.Parse(m.Groups[6].Value,inv);
        bool secs=m.Groups[7].Success;
        int second=secs?int.Parse(m.Groups[7].Value,inv):0;
        if(year<1900||(year==1900&&month<3)||month<1||month>12||day<1||day>DateTime.DaysInMonth(year,month)||hour>23||minute>59||second>59)return false;
        DateTime dt=new DateTime(year,month,day,hour,minute,second,DateTimeKind.Unspecified);
        raw=dt.ToOADate().ToString("R",inv);
        string sep=m.Groups[2].Value;
        format="yyyy"+sep+new string('m',m.Groups[3].Length)+sep+new string('d',m.Groups[4].Length)+" "+new string('h',m.Groups[5].Length)+":mm"+(secs?":ss":"");
        return true;
    }
    static void Add(ZipArchive z,string name,string xml){
        var item=z.CreateEntry(name,CompressionLevel.Optimal);
        using(var w=new StreamWriter(item.Open(),new UTF8Encoding(false)))w.Write(xml);
    }
    internal static void Save(Sheet table,string file,bool header,bool allText,bool csv,bool original=false) {
        string dir=Path.GetDirectoryName(Path.GetFullPath(file));
        string temp=Path.Combine(dir,".shibiao-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                if(csv){
                    using(var writer=new StreamWriter(fs,new UTF8Encoding(true)))writer.Write(Delimited(table,true));
                } else WriteBook(table,fs,header,allText,original,WorkbookNames.Tab(file));
            }
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        } finally {if(File.Exists(temp))try{File.Delete(temp);}catch{}}
    }
    internal static string Protect(string s){
        if(string.IsNullOrEmpty(s))return "";
        string raw,fmt;
        string v=s.TrimStart();
        if(v.Length>0 && "=+-@＝＋－＠".IndexOf(v[0])>=0 && !Number(s,out raw,out fmt))return "'"+s;
        return s;
    }
    internal static string Delimited(Sheet t,bool csv) {
        var sb=new StringBuilder();
        for(int r=0;r<t.Rows;r++){
            if(r!=0)sb.Append("\r\n");
            for(int c=0;c<t.Cols;c++){
                if(c!=0)sb.Append(csv?',':'\t');
                string s=Protect(t[r,c].Text);
                if(csv || s.IndexOfAny(new char[]{'\t','\n','\r','"'})>=0) sb.Append('"').Append(s.Replace("\"","\"\"")).Append('"');
                else sb.Append(s);
            }
        }
        return sb.ToString();
    }
    internal static int VisibleWidth(string s) {return (s??"").Split('\n').Max(line=>line.Sum(c=>c>255?2:1));}
    static void WriteBook(Sheet t,Stream stream,bool header,bool allText,bool original,string tab){
        string label=System.Security.SecurityElement.Escape(Safe(tab));
        var plan=original?new PageLayout(t):null;
        if(original)header=false;
        using(var z=new ZipArchive(stream,ZipArchiveMode.Create,true)){
            Add(z,"[Content_Types].xml","<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            Add(z,"_rels/.rels","<Relationships xmlns=\""+P+"\"><Relationship Id=\"rId1\" Type=\""+R+"/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add(z,"xl/workbook.xml","<workbook xmlns=\""+S+"\" xmlns:r=\""+R+"\"><bookViews><workbookView activeTab=\"0\"/></bookViews><sheets><sheet name=\""+label+"\" sheetId=\"1\" r:id=\"rId1\"/></sheets><calcPr calcMode=\"auto\" fullCalcOnLoad=\"1\"/></workbook>");
            Add(z,"xl/_rels/workbook.xml.rels","<Relationships xmlns=\""+P+"\"><Relationship Id=\"rId1\" Type=\""+R+"/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\""+R+"/styles\" Target=\"styles.xml\"/></Relationships>");
            var formats=new List<string>();
            var merges=new List<string>();
            int[] widths=new int[t.Cols];bool[] idCols=new bool[t.Cols];
            for(int c=0;c<t.Cols;c++){
                widths[c]=Math.Min(65,Math.Max(11,4+t.Data.Max(row=>VisibleWidth(row[c].Text)/Math.Max(1,row[c].ColSpan))));
                if(plan!=null)widths[c]=plan.Widths[c];
                idCols[c]=t.Data.Take(Math.Min(4,t.Rows)).Where(row=>row[c].ColSpan==1&&row[c].Text.Length>0).Take(1).Any(row=>Identifier.IsMatch(row[c].Text));
            }
            string end=Letter(t.Cols-1)+t.Rows.ToString(inv);
            using(var s=z.CreateEntry("xl/worksheets/sheet1.xml",CompressionLevel.Optimal).Open())
            using(var x=XmlWriter.Create(s,new XmlWriterSettings{Encoding=new UTF8Encoding(false),CloseOutput=false})){
                x.WriteStartElement("worksheet",S);
                x.WriteRaw("<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr><dimension ref=\"A1:"+end+"\"/><sheetViews><sheetView workbookViewId=\"0\" showGridLines=\"0\">");
                if(header&&t.Rows>1)x.WriteRaw("<pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/>");
                x.WriteRaw("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"21\"/><cols>");
                for(int c=0;c<t.Cols;c++)x.WriteRaw("<col min=\""+(c+1)+"\" max=\""+(c+1)+"\" width=\""+widths[c]+"\" customWidth=\"1\"/>");
                x.WriteRaw("</cols><sheetData>");
                for(int r=0;r<t.Rows;r++){
                    int lines=1;bool first=r==0&&header;
                    for(int c=0;c<t.Cols;c++)lines=Math.Max(lines,t[r,c].Text.Split('\n').Sum(a=>Math.Max(1,(VisibleWidth(a)+widths[c]-4)/(widths[c]-3))));
                    x.WriteRaw("<row r=\""+(r+1)+"\" ht=\""+(original?plan.Heights[r]:Math.Min(400,(first?26:22)+(lines-1)*17))+"\" customHeight=\"1\">");
                    for(int c=0;c<t.Cols;c++){
                        var cell=t[r,c]; string text=cell.Text;
                        string name=Letter(c)+(r+1);
                        string raw=null,fmt=null;
                        bool numeric=!allText && !idCols[c] && (Number(text,out raw,out fmt)||Timestamp(text,out raw,out fmt));
                        int style=first?1:0;
                        if(numeric){
                            int f=formats.IndexOf(fmt);
                            if(f==-1){f=formats.Count;formats.Add(fmt);}
                            style=2+f*2+(first?1:0);
                        }
                        if(original)style=plan.Style(r,c,numeric?164+formats.IndexOf(fmt):49);
                        x.WriteStartElement("c",S);x.WriteAttributeString("r",name);x.WriteAttributeString("s",style.ToString(inv));
                        if(numeric)x.WriteElementString("v",S,raw);
                        else if(!string.IsNullOrEmpty(text)){
                            x.WriteAttributeString("t","inlineStr");x.WriteStartElement("is",S);x.WriteStartElement("t",S);
                            x.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");
                            x.WriteString(Safe(text));x.WriteEndElement();x.WriteEndElement();
                        }
                        x.WriteEndElement();
                        if(cell.ColSpan>1||cell.RowSpan>1)merges.Add(name+":"+Letter(c+cell.ColSpan-1)+(r+cell.RowSpan));
                    }
                    x.WriteRaw("</row>");
                }
                x.WriteRaw("</sheetData>");
                if(merges.Count>0){
                    x.WriteRaw("<mergeCells count=\""+merges.Count+"\">");
                    foreach(var merge in merges)x.WriteRaw("<mergeCell ref=\""+merge+"\"/>");
                    x.WriteRaw("</mergeCells>");
                }
                if(original)x.WriteRaw("<printOptions horizontalCentered=\"1\"/><pageMargins left=\"0.32\" right=\"0.32\" top=\"0.38\" bottom=\"0.38\" header=\"0.15\" footer=\"0.15\"/><pageSetup paperSize=\"9\" orientation=\""+(plan.Portrait?"portrait":"landscape")+"\" fitToWidth=\"1\" fitToHeight=\""+(plan.OnePage?"1":"0")+"\"/>");
                else x.WriteRaw("<pageMargins left=\"0.3\" right=\"0.3\" top=\"0.5\" bottom=\"0.5\" header=\"0.2\" footer=\"0.2\"/><pageSetup paperSize=\"9\" orientation=\""+(widths.Sum()>95?"landscape":"portrait")+"\" fitToWidth=\"1\" fitToHeight=\"0\"/>");
                x.WriteEndElement();
            }
            if(original){Add(z,"xl/styles.xml",plan.WriteStyles(formats));return;}
            var sb=new StringBuilder("<styleSheet xmlns=\""+S+"\">");
            sb.Append("<numFmts count=\""+formats.Count+"\">");
            for(int i=0;i<formats.Count;i++)sb.Append("<numFmt numFmtId=\""+(164+i)+"\" formatCode=\""+formats[i]+"\"/>");
            sb.Append("</numFmts><fonts count=\"2\"><font><sz val=\"11\"/><color rgb=\"FF1E2D3D\"/><name val=\"微软雅黑\"/></font><font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"微软雅黑\"/></font></fonts>");
            sb.Append("<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF106754\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>");
            sb.Append("<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border><border>");
            foreach(string pos in new[]{"left","right","top","bottom"})sb.Append("<"+pos+" style=\"thin\"><color rgb=\"FFD6E1DF\"/></"+pos+">");
            sb.Append("<diagonal/></border></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs><cellXfs count=\""+(2+formats.Count*2)+"\">");
            for(int i=-1;i<formats.Count;i++)for(int head=0;head<2;head++){
                sb.Append("<xf xfId=\"0\" fontId=\""+head+"\" fillId=\""+(head*2)+"\" borderId=\"1\" numFmtId=\""+(i<0?49:164+i)+"\" applyNumberFormat=\"1\" applyFill=\"1\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\""+(head==1?"center":i<0?"left":"right")+"\" vertical=\"center\" wrapText=\"1\"/></xf>");
            }
            sb.Append("</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");
            Add(z,"xl/styles.xml",sb.ToString());
        }
    }
}
}
