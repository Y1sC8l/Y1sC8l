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
