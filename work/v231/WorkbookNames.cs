using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ShiBiao {
static class WorkbookNames {
    // Never take a value from the first data record for the output name.
    static readonly Regex Invalid=new Regex(@"[\x00-\x1f\x7f<>:""/\\|?*\[\]\u200b-\u200f\u202a-\u202e\u2066-\u2069\ufeff\ufffe\uffff]+");
    static readonly Regex Device=new Regex(@"^(?:con|prn|aux|nul|com[0-9¹²³]|lpt[0-9¹²³]|conin\$|conout\$)\s*(?:\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Generated=new Regex(@"^(?:codex[-_ ]?clipboard|clipboard|screen[-_ ]?(?:shot|capture|recording)|snipaste|pixpin|wxwork|mmexport|image[-_ ]?\d|img[-_ ]?\d|dsc[f_ -]?\d|pxl[-_ ]?\d|scan[-_ ]?\d|photo[-_ ]?\d|(?:微信|企业微信|QQ|钉钉|飞书|粘贴的|屏幕|手机|电脑|网页|长)?(?:截图|截屏|图片|快照|屏幕截图|屏幕快照|照片|图像)(?:[\s_\-（(0-9]|$)|未命名|无标题|新建工作表|新建表格|识别结果|截图识别结果)",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
    static readonly Regex Opaque=new Regex(@"^(?:[0-9a-f]{12,}|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|(?=[a-z0-9]{16,}$)(?=[a-z0-9]*[0-9])[a-z0-9]+)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Suffix=new Regex(@"(?:[\s_-]*(?:识别结果|转换结果|表格识别结果|图片转Excel))+$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Title=new Regex(@"(?:表|清单|台账|明细|记录|汇总|统计|名单|名册|报销单|出库单|入库单|结算单|对账单|菜单|食谱|计划|安排|预算|目录|报告|schedule|report|summary|ledger|list)(?:[（(][^()（）]{1,10}[）)])?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex EndsWithNumber=new Regex(@"^(.+)（([0-9]{1,3})）$");
    static string Limit(string value,int max){
        if(value.Length<=max)return value;
        int end=max;
        if(end>0&&char.IsHighSurrogate(value[end-1]))end--;
        return value.Substring(0,end).TrimEnd(' ','.','\'');
    }
    static string Basic(string text,int limit){
        string v=Invalid.Replace(text??""," ");
        v=Regex.Replace(v,@"\s+"," ").Trim(' ','.','\'');
        return Limit(v,limit);
    }
    internal static string Clean(string raw){
        string name=Basic(raw,180);
        name=Regex.Replace(name,@"(?:\.(?:xlsx?|xlsm|csv))+$","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).Trim(' ','.','\'');
        if(Device.IsMatch(name))name="表格 "+name;
        return Limit(name,96);
    }
    internal static string Tab(string file){
        string v=Basic(Path.GetFileNameWithoutExtension(file),31);
        if(v.Length==0||string.Equals(v,"History",StringComparison.OrdinalIgnoreCase))return "表格";
        return v;
    }
    static string Source(string raw){
        string name=Clean(raw);
        name=Suffix.Replace(name,"").Trim(' ','-','_','.');
        name=Regex.Replace(name,@"[\s_-]+(?:[0-9a-f]{16,}|[0-9]{12,})$","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).TrimEnd();
        if(name.Length==0||name.Length>36||!name.Any(char.IsLetter)||Generated.IsMatch(name)||Opaque.IsMatch(name))return "";
        if(Regex.IsMatch(name,@"^(?:image|img|photo|picture|scan|table|pxl|dsc|dscf|dcim|img_e|screenshot|截图|表格|图片|照片|文件|工作簿|文档|扫描件)(?:[ _\-()（）.0-9年月日]*)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return "";
        if(Regex.IsMatch(name,@"^[0-9年月日时分秒\-_.()（） ]+$"))return "";
        return name;
    }
    static string Heading(Sheet table){
        if(table==null||table.Cols<2||table.Rows<2)return "";
        var row=table.Data[0].Where(v=>!String.IsNullOrWhiteSpace(v.Text)).ToList();
        if(row.Count!=1||row[0].Check||row[0].Confidence<.90||row[0].ColSpan<Math.Max(2,table.Cols*.65))return "";
        string raw=row[0].Text.Trim();
        if(raw.Length<2||raw.Length>30||raw.IndexOfAny(new[]{'\r','\n','@','＠','=','+','￥','$','|','：',':'})>=0||
           Regex.IsMatch(raw,@"[0-9]{7,}")||!Title.IsMatch(raw))return "";
        return Source(raw);
    }
    internal static string Suggest(Sheet table,string file,string label,DateTime today){
        string fromImage=Source(String.IsNullOrEmpty(file)?label:Path.GetFileNameWithoutExtension(file));
        if(fromImage.Length>0)return fromImage;
        string caption=Heading(table);
        if(caption.Length>0)return caption;
        return "表格 "+today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    }
    static bool Occupied(string folder,string candidate){
        string path=Path.Combine(folder??"",candidate);
        return File.Exists(path)||Directory.Exists(path);
    }
    internal static string Available(string folder,string stem,string extension){
        if(String.IsNullOrEmpty(folder)||!Occupied(folder,stem+extension))return stem;
        int seq=2;
        Match m=EndsWithNumber.Match(stem);
        if(m.Success){
            int n=int.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
            if(n>=2){seq=n+1;stem=m.Groups[1].Value;}
        }
        for(int i=seq;i<seq+500;i++){
            string candidate=stem+"（"+i.ToString(CultureInfo.InvariantCulture)+"）";
            if(!Occupied(folder,candidate+extension))return candidate;
        }
        return stem+" "+DateTime.Now.ToString("HHmmss",CultureInfo.InvariantCulture);
    }
}
}
