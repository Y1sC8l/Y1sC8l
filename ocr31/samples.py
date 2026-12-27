"""Reproducible invented tables with distinct fonts, blanks, dates and lighting."""
import datetime as dt
import random, string
from pathlib import Path
from functools import lru_cache
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from openpyxl.utils.cell import range_boundaries
import numpy as np

FONT="/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc"
BOLD="/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc"
ZEN="/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc"
SERIF="/usr/share/fonts/truetype/liberation2/LiberationSerif-Regular.ttf"
@lru_cache(None)
def typeface(style,px):
    path={"serif":SERIF,"zen":ZEN,"bold":BOLD,"sans":FONT}[style]
    if not Path(path).is_file():
        path=FONT
    return ImageFont.truetype(path,px,index=2 if "NotoSansCJK" in path else 0)

def render(rows,widths,row_height,*,font=24,background=255,rule=145,border=1,header=True,shade=False,merged=(),align=None,margin=0,style="sans",serif=False):
    nr,nc=len(rows),len(widths)
    assert all(len(r)==nc for r in rows)
    H=[row_height]*nr if isinstance(row_height,int) else row_height
    X=[margin];Y=[margin]
    for val in widths:X.append(X[-1]+val)
    for val in H:Y.append(Y[-1]+val)
    im=Image.new("RGB",(X[-1]+margin+1,Y[-1]+margin+1),(background,)*3)
    draw=ImageDraw.Draw(im)
    mark={}
    for address in merged:
        c,r,c2,r2=range_boundaries(address)
        for ri in range(r-1,r2):
            for ci in range(c-1,c2):
                mark[ri,ci]=(r-1,c-1,r2,c2)
    edges=[]
    for i,row in enumerate(rows):
        for j,txt in enumerate(row):
            ri,ci,r2,c2=mark.get((i,j),(i,j,i+1,j+1))
            if ri!=i or ci!=j:
                assert txt==""
                continue
            x,y,x2,y2=X[j],Y[i],X[c2],Y[r2]
            title=(c2-ci==nc)
            cap=header and i==0
            fill=(211,234,244) if title else ((224,240,236) if cap and shade else (background,)*3)
            draw.rectangle((x,y,x2,y2),fill=fill)
            if border:
                edges.append((x,y,x2,y2))
            if not txt:
                continue
            face="bold" if cap or title else ("serif" if serif and txt.isascii() else style)
            sz=font+(3 if title else 0)
            ft=typeface(face,sz)
            while draw.textlength(txt,font=ft)>x2-x-10 and sz>12:
                sz-=1;ft=typeface(face,sz)
            l,t,r,b=draw.textbbox((0,0),txt,font=ft)
            anchor="center" if not align or cap or title else align[j]
            px={"left":x+6-l,"right":x2-6-r,"center":round((x+x2-l-r)/2)}[anchor]
            py=round((y+y2-t-b)/2)
            draw.text((px,py),txt,font=ft,fill=(23,32,42))
    for rect in edges:
        draw.rectangle(rect,outline=(rule,)*3,width=border)
    return im

def interference(im,sigma=5,quality=83,skew=False):
    import io
    if skew:
        w,h=im.size
        a,b=round(w*.10),round(h*.09)
        pad=Image.new("RGB",(w+2*a,h+2*b),"#d3d2d0");pad.paste(im,(a,b))
        im=pad.transform(pad.size,Image.Transform.PERSPECTIVE,(1.036,-.035,6,.016,.969,-4,.000037,-.000023),resample=Image.Resampling.BICUBIC,fillcolor="#d0d0d0")
    g=np.array(im,dtype=np.float32)
    h,w=g.shape[:2]
    rng=np.random.default_rng(70219)
    v=np.linspace(0,-34,h)[:,None]+np.linspace(-4,7,w)[None,:]+rng.normal(0,sigma,(h,w))
    g+=v[:,:,None]
    buf=io.BytesIO()
    Image.fromarray(np.clip(g,0,255).astype(np.uint8)).save(buf,"JPEG",quality=quality,subsampling=1)
    buf.seek(0)
    return Image.open(buf).convert("RGB")

def make_fixtures(folder):
    cases=[]
    def register(key,im,rows,merges=None,jpeg=False):
        dest=folder/(key+(".jpg" if jpeg else ".png"))
        im.save(dest,**({"quality":88} if jpeg else {}))
        cases.append(dict(name=key,file=dest,rows=rows,merges=list(merges or [])))
    ledger=[]
    team=["海风队","蓝鲸队","彩虹队","灯塔队","远山队","星光队"]
    for i in range(34):
        when=dt.datetime(2025,3,2,8,17)+dt.timedelta(minutes=37*i,hours=24*(i//7))
        fee=(i*137+165)%17800
        ledger.append([team[(i//4)%len(team)],"会员",str(108+i*23),when.strftime("%Y/%m/%d %H:%M"),"0",f"{fee/100:.2f}",f"{(fee+200)/100:.2f}"])
    im=render(ledger,[149,108,123,262,90,152,152],37,font=24,header=False,rule=222,align=["left","left"]+["right"]*5,serif=True)
    register("ledger",im,ledger)
    register("ledger-small",im.resize((round(im.width*.53),round(im.height*.53)),Image.Resampling.BILINEAR),ledger)
    invoice=[["物料编号","项目","数量","单价","合计","库位"]]
    for i,label in enumerate(["记号笔","订书钉","彩色卡纸","文件袋","橡皮","固体胶","信封","图钉","便利贴","白板刷"]):
        price=35+i*110;qty=(i*7+1)%17+1
        invoice.append([f"{810+i:05}",label,str(qty),f"{price/100:.2f}",f"{qty*price/100:.2f}","" if i%3==0 else "库房"+str(i+1)])
    info=dict(widths=[164,204,110,140,152,144],row_height=48,font=23,rule=224,margin=10)
    register("pale",render(invoice,**info),invoice)
    register("grain",interference(render(invoice,**{**info,"rule":166,"style":"zen"}),sigma=7,quality=79),invoice,jpeg=True)
    menu=[
        ["春日餐单","","","",""],
        ["分类","星期一","星期二","星期三","星期四"],
        ["热菜","香菇鸡丁","葱烧豆腐","糖醋鱼片","青椒牛柳"],
        ["","荷兰豆","南瓜炖肉","芹菜肉丝","土豆鸡块"],
        ["素菜","凉拌黄瓜","清炒菠菜","家常茄子","木耳山药"],
        ["主食","红豆饭","南瓜馒头","花生米饭","蔬菜面"],
        ["","小花卷","杂粮饭","烧饼","玉米饼"],
        ["汤品","冬瓜汤","紫菜蛋汤","银耳汤","萝卜汤"],
        ["点心","椰蓉面包","芝麻饼","小蛋卷",""],
        ["饮品","温牛奶","橙汁","酸梅汤",""]]
    merges=["A1:E1","A3:A4","A6:A7","E9:E10"]
    im=render(menu,[114,213,212,199,203],[62]+[51]*9,font=25,rule=72,merged=merges)
    register("merged",im,menu,merges)
    register("photo",interference(im,4,85,True),menu,merges,True)
    dial=[["序号","读数","偏差","比例","样品编号"]]
    for i in range(10):
        dial.append([str(i+1),str(i)*3+"."+str(i)*2,("-" if i%2 else "")+f"{(i+1)*1.25:.2f}",f"{(i+1)*5}.0%",f"{i:03}"+str(9500+i*13)])
    register("digits",render(dial,[130,186,171,157,241],50,font=26,rule=175,shade=True),dial)
    no_lines=[["场地","项目","日期","人数"],["西区","投篮","03/08","23"],["东区","跳绳","03/09","17"],["南区","足球","03/10","45"],["北区","排球","03/11","36"]]
    register("borderless",render(no_lines,[172,180,202,150],66,font=28,border=0,margin=22),no_lines)
    return cases


def additional_fixtures(folder):
    """Tables not used to fit thresholds, including wide columns and repeated fields."""
    data=[]
    def reg(label,im,rows,merges=()):
        path=folder/(label+".png")
        im.save(path)
        data.append(dict(name=label,file=path,rows=rows,merges=list(merges)))
    seasons=["春","夏","秋","冬"]
    areas=["甲区","乙区","丙区","丁区","戊区","己区"]
    good=["木尺","信纸","口罩","书架","墨水","毛巾","小剪刀","长尾夹","跳绳","双面胶","马克笔","帆布包"]
    rnd=random.Random(390571)
    books=[["库区","批次编码","名称","期初","入库","出库","结存","最后盘点"]]
    for i,item in enumerate(good):
        initial=rnd.randrange(30,5000)
        inc=rnd.randrange(3,421)
        out=rnd.randrange(2,min(150,initial))
        stamp=dt.datetime(2024,2,26,10,21,17)+dt.timedelta(hours=i*14,minutes=26*i)
        books.append([areas[i//2],"00"+str(4700+i*17),item,str(initial),str(inc),str(out),str(initial+inc-out),stamp.strftime("%Y-%m-%d %H:%M:%S")])
    reg("stock-2",render(books,[129,157,145,102,98,110,114,329],53,font=24,rule=201,shade=True,margin=12),books)
    cal=[
      ["周末课程安排表","","","","",""],
      ["时间","场地","内容","教室","人数","备注"],
      ["上午","东馆","绘画","A101","12","带画笔"],
      ["","","围棋","A102","21",""],
      ["","西馆","书法","B201","19","毛笔"],
      ["","","朗读","B202","8",""],
      ["下午","北馆","民乐","C301","10","有乐谱"],
      ["","","舞蹈","C302","22",""],
      ["","南馆","排球","D401","31","室内"],
      ["","","跳远","D402","15",""]]
    merged=["A1:F1","A3:A6","A7:A10","B3:B4","B5:B6","B7:B8","B9:B10"]
    reg("schedule-2",render(cal,[125,132,150,143,138,178],55,font=24,merged=merged,rule=126,style="zen"),cal,merged)
    spending=[["科目","一季度","二季度","三季度","四季度","净增减"]]
    for i,label in enumerate(["材料","文印","运费","日用品","耗材","工具","安装","设备","维修"]):
        num=[rnd.randint(57,876401)/100 for _ in range(4)]
        spending.append([label]+[f"{n:,.2f}" for n in num]+[f"{num[-1]-num[0]:,.2f}"])
    reg("amounts-2",render(spending,[145,172,172,172,172,196],51,font=25,rule=188,serif=True,align=["left"]+["right"]*5),spending)
    check=[["小组","操作员","时间","原值","差值","现值"]]
    for i in range(17):
        v=rnd.randint(80,1300)
        d=rnd.randint(-32,96)
        check.append([areas[i%6],"组员"+str(i+1),(dt.datetime(2023,10,3,9,54)+dt.timedelta(minutes=i*41)).strftime("%Y/%m/%d %H:%M"),f"{v/10:.1f}",f"{d/10:.1f}",f"{(v+d)/10:.1f}"])
    im=render(check,[141,141,306,142,126,142],45,rule=216,font=23,margin=0)
    reg("compact-2",im.resize((round(im.width*.68),round(im.height*.68)),Image.Resampling.BICUBIC),check)
    signs=[["序列","编码","名称","运单","单价"]]
    for idx,item in enumerate(good[:9]):
        signs.append([str(idx+1),"PE-"+str(510+idx),item,str(7100335732000000+idx*91133),f"{rnd.randint(0,900)/20:.2f}"])
    reg("long-ids-2",render(signs,[97,162,172,342,147],48,rule=195,font=23,margin=6),signs)
    return data


def office_fixtures(folder):
    """Create native XLSX workbooks first. Render using LibreOffice Calc, rasterize with Poppler."""
    from openpyxl import Workbook
    from openpyxl.utils import get_column_letter
    from openpyxl.styles import Font, PatternFill, Border, Side, Alignment
    import subprocess as sp
    import tempfile
    folder=folder.resolve()
    cases=[]
    def render_book(name,values,col_widths,types,merges=None,resolution=144,border="969696",zebra=False):
        merges=merges or []
        wb=Workbook()
        ws=wb.active
        ws.title="样表"
        ws.sheet_view.showGridLines=False
        for j,width in enumerate(col_widths):
            ws.column_dimensions[get_column_letter(j+1)].width=width
        line=Side(style="thin",color=border)
        endrow=1 if merges and merges[0].startswith("A1:") else 0
        for i,row in enumerate(values):
            ws.row_dimensions[i+1].height=30 if i<=endrow else 25
            for j,txt in enumerate(row):
                cell=ws.cell(i+1,j+1)
                kind=types[j] if i>endrow else "str"
                if txt!="":
                    if kind=="currency":
                        cell.value=float(txt)
                        cell.number_format="0.00"
                    elif kind=="integer":
                        cell.value=int(txt)
                    elif kind=="when":
                        cell.value=dt.datetime.strptime(txt,"%Y/%m/%d %H:%M")
                        cell.number_format="yyyy/mm/dd hh:mm"
                    else:
                        cell.value=txt
                        cell.number_format="@"
                header=i<=endrow
                cell.font=Font(name=("Noto Sans CJK SC" if kind=="str" else "Liberation Serif"),size=12 if header else 11.5,bold=header,color="172536")
                cell.alignment=Alignment(horizontal="center" if header else ("right" if kind!="str" else "center"),vertical="center",indent=0)
                cell.border=Border(left=line,right=line,top=line,bottom=line)
                if header or (zebra and i%2):
                    cell.fill=PatternFill("solid",fgColor=("DAEBF5" if header else "F3F7FD"))
        for rng in merges:ws.merge_cells(rng)
        original=folder/(name+"-input.xlsx")
        wb.save(original)
        with tempfile.TemporaryDirectory() as tmp:
            pdfsettings='pdf:calc_pdf_Export:{"SinglePageSheets":{"type":"boolean","value":"true"}}'
            sp.run(["soffice","--headless","-env:UserInstallation="+Path(tmp).resolve().as_uri(),"--convert-to",pdfsettings,"--outdir",str(folder),str(original)],check=True,timeout=75)
        pdf=original.with_suffix(".pdf")
        out=folder/(name+".png")
        sp.run(["pdftoppm","-r",str(resolution),"-png","-singlefile",str(pdf),str(out.with_suffix(""))],check=True,timeout=35)
        im=Image.open(out)
        print("VERIFY rendered workbook",name,im.size,len(values),len(values[0]),resolution)
        if not 200<im.width<4300 or not 120<im.height<5600:
            raise ValueError("Check printed output")
        cases.append(dict(name=name,rows=values,merges=merges,file=out))
    names=["南湖馆","图书馆","展览馆","体育馆"]
    ledger=[["地点","批号","日期时间","数量","单价","金额"]]
    rng=random.Random(94179)
    for i in range(23):
        units=rng.randint(1,35);value=rng.randint(5,3509)
        when=dt.datetime(2025,2,11,10,35)+dt.timedelta(hours=5*i,minutes=3*i)
        ledger.append([names[i%4],str(i+701).zfill(6),when.strftime("%Y/%m/%d %H:%M"),str(units),f"{value*.01:.2f}",f"{units*value*.01:.2f}"])
    render_book("calc-payments",ledger,[15,14,30,10,14,16],["str","str","when","integer","currency","currency"],resolution=144,border="CBCBCB")
    orders=[["后勤物品领用表","","","","",""],["组别","货品","件数","发放点","批次","备注"]]
    labels=["彩纸","水彩笔","印台","毛刷","卷尺","工作服","量杯","围裙","纸盒","卡套","拖把","杯垫"]
    for i,name in enumerate(labels):
        orders.append(["小组"+str(i//3+1) if i%3==0 else "",name,str(3+i*2),names[(i+1)%4],str(780+i*7),["","","待复核","已确认",""][i%5]])
    render_book("calc-merged",orders,[15,17,13,17,15,19],["str","str","integer","str","integer","str"],["A1:F1","A3:A5","A6:A8","A9:A11","A12:A14"],resolution=132,border="676767")
    records=[["区域","折扣前","折扣后","已收款","待收款","说明"]]
    for i in range(17):
        base=rng.randint(90,81000)
        now=base-rng.randint(0,80)
        paid=(now if i%4==1 else 0 if i%3==1 else rng.randrange(now+1))
        records.append(["展区"+str(i+1)]+[f"{n/100:.2f}" for n in (base,now,paid,now-paid)]+["结清" if paid==now else ""])
    render_book("calc-striped",records,[18,17,17,17,17,17],["str","currency","currency","currency","currency","str"],resolution=110,border="A2BED1",zebra=True)
    return cases
