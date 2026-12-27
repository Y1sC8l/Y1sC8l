"""Produce a local, script-free reader for the synthetic test kit."""
import html, json, os
from collections import Counter
from pathlib import Path

base=Path(__file__).resolve().parent.parent
folder=base/"report"
esc=lambda s:html.escape(str(s),quote=True)
names={
 "stationery":"采购清单（内置示例）","ledger":"会员台账","ledger-small":"会员台账（缩至 53%）",
 "pale":"浅色边框","grain":"颗粒与压缩噪点","merged":"合并单元格","photo":"倾斜拍照模拟",
 "digits":"数字、小数、百分数","borderless":"无边框表格","stock-2":"库存与盘点时间",
 "schedule-2":"合并课程表","amounts-2":"千分位金额","compact-2":"紧凑排版",
 "long-ids-2":"长运单号","calc-payments":"收款记录","calc-merged":"物品领用表","calc-striped":"折扣明细",
}
def link(path,label):
    return ('<a href="'+esc(path.relative_to(folder).as_posix())+'">'+esc(label)+'</a>') if path.is_file() else ''
def percent(a,b):
    return f"{a*100/b:.2f}%" if b else "—"
def ratio(a,b):
    return str(a)+" / "+str(b)
def grid(headers,rows):
    return '<div class="scroll"><table><thead><tr>'+''.join('<th>'+esc(x)+'</th>' for x in headers)+'</tr></thead><tbody>'+''.join('<tr>'+''.join('<td>'+c+'</td>' for c in row)+'</tr>' for row in rows)+'</tbody></table></div>'

head="""<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'">
<title>图片转 Excel 3.1 · 离线测试记录</title>
<style>
*{box-sizing:border-box}body{margin:0 auto;max-width:1120px;padding:36px 24px;color:#18332d;background:#f6f9f8;font:15px/1.65 "Microsoft YaHei", "Noto Sans CJK SC",sans-serif}
h1{font-size:31px;letter-spacing:-.5px;margin:4px 0 8px}h2{font-size:22px;margin:36px 0 4px}h3{font-size:17px;margin-bottom:6px}
p{margin:5px 0 14px;color:#475e58}small{font-size:12px;color:#436a61;font-weight:bold;letter-spacing:1px}
section{border-top:1px solid #bbd1c9;margin-top:22px}.scroll{overflow-x:auto;border:1px solid #dae6e2;border-radius:12px;background:white}
table{border-collapse:collapse;width:100%;white-space:nowrap;font-variant-numeric:tabular-nums;font-size:14px}th,td{padding:10px 14px;text-align:left;border-bottom:1px solid #e5eeeb}th{background:#e9f2ef;color:#37524a}tr:last-child td{border:0}
a{color:#006552;text-decoration:underline;text-underline-offset:3px;margin-right:10px}code{word-break:break-all;font-size:13px}
.metrics{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:10px;margin:17px 0}.metrics div{background:#e1f1eb;padding:12px 18px;border-radius:10px}.metrics b{display:block;font-size:23px;color:#105f4b}.err{color:#a33b0a}.pass{color:#095a47}
@media print{body{padding:4px;background:#fff}.scroll{overflow:visible}table{font-size:10px}td,th{padding:4px}tr{break-inside:avoid}}
</style><main><small>3.1　/　跨平台离线版</small><h1>图片转 Excel 离线测试记录</h1><p><strong>本记录对应较早的 3.1 候选版，尚未包含后续的分格和短词复核改动。发行文件未完整复测。</strong></p>
<p>所有表格均为虚构样本。每种浏览器使用全新的配置，在 Ubuntu 24.04 云电脑上离线打开同一个本地 HTML 文件，自动识别后直接导出 Excel。没有手工改字或调整行列。浏览器采用下载方式保存工作簿。</p>
<p>按原坐标比较非空单元格的完整内容。有一个字不同，整格就算错。数字和日期按 Excel 数值及其显示格式还原，小数位和前导零也要一致。源表为空却导出文字时单独记作多填。结构比对检查行数、列数和合并范围。</p>
<p>部分表格使用相同内容测试缩小和拍照效果。结构一致只表示行列数和合并范围一致，未逐像素比较字体、底色和边框。下表可打开测试图片、原始值和实际导出文件。请完整解压测试包再查看。</p>
"""
parts=[head]
for key,name in (("chromium","Chrome"),("firefox","Firefox")):
    sub=folder/key
    if not (sub/"report.json").is_file(): continue
    data=json.loads((sub/"report.json").read_text(encoding="utf-8"))
    env=data["environment"]
    res=data["results"]
    counts=sum((Counter(x.get("counts",{})) for x in res),Counter())
    good=sum(x.get('complete',False) for x in res)
    parts.append("<section><h2>"+name+" "+esc(env["browser"])+"</h2>")
    mode="测试进程仅保留回环接口" if env.get("testMode")=="namespace" and env["interfaces"]==["lo"] else "浏览器离线模式"
    parts.append("<p>"+mode+"，浏览器网络状态为"+("在线" if env["online"] else "离线")+"，外部 HTTP 请求 "+str(data["requests"])+" 次。"+link(sub/"browser.png","查看界面")+"</p>")
    parts.append('<div class="metrics">'+''.join("<div>"+title+"<b>"+str(v)+"</b></div>" for title,v in [
        ("非空单元格正确率",percent(counts["right"],counts["total"])),("正确格数",ratio(counts["right"],counts["total"])),
        ("结构一致",ratio(good,len(res))),("漏填格数",counts["missing"]),("多填格数",counts["extra"])])+'</div>')
    parts.append("<p>含中文的单元格 "+ratio(counts["chineseOK"],counts["chinese"])+"，数值和数字编号 "+ratio(counts["numberOK"],counts["number"])+"，日期时间 "+ratio(counts["dateOK"],counts["date"])+"，其他 "+ratio(counts["otherOK"],counts["other"])+"。</p>")
    table=[];errors=[]
    for item in res:
        t=item["test"];title=names.get(t,t);stat=Counter(item.get("counts",{}))
        expected=folder/(t+"-input.xlsx")
        if not expected.exists():expected=sub/(t+"-source.xlsx")
        files=link(folder/(t+".png"),"图片")+link(folder/(t+".jpg"),"照片")+link(expected,"原表")+link(sub/(t+"-ocr.xlsx"),"导出")
        if t=="stationery":files=link(sub/"browser.png","界面")+files
        ok=item.get("complete",False)
        table.append([esc(title),'<span class="'+('pass' if ok else 'err')+'">'+("一致" if ok else "有差异")+'</span>',ratio(stat["right"],stat["total"]),str(stat["missing"]),str(stat["extra"]),str(stat["flagged"]),str(item.get("seconds","—")),files])
        for address,source,actual,raw,warn,_ in item.get("diff",[]):
            errors.append([esc(title),esc(address),esc(source or "（空）"),esc(actual or "（空）"),"是" if warn else "否"])
    parts.append(grid(["测试图片","结构","内容正确","漏填","多填","提示核对","识别秒数","对照文件"],table))
    parts.append("<h3>差异明细</h3>")
    parts.append(grid(["测试图片","单元格","原始内容","导出结果","是否提示"],errors) if errors else '<p>本轮没有发现内容差异。</p>')
    parts.append("<p>待核对是复查建议。即使内容正确，也可能出现提示。识别时间包含首次加载模型的开销，各设备表现会有差异。</p></section>")
    if env.get('controls'):
        parts.append("<p>已验证剪贴板粘贴、直接替换和清空图片。</p>")
    parts.append("<p>程序 SHA-256 <code>"+esc(data.get("sha256","见云端记录"))+"</code></p>")
    parts.append(link(sub/"report.json","完整机器记录"))
parts.append("<h2>适用范围</h2><p>以上结果仅针对这批测试图片和所列浏览器，未在银河麒麟或统信 UOS 实机上验证。拍照反光、过度压缩、手写、遮挡等情况仍可能导致漏格或错字。请对照原图复核金额、日期及长编号。</p></main></html>")
(folder/"离线测试报告.html").write_text("".join(parts),encoding="utf-8")
