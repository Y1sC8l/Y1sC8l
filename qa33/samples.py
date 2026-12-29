from PIL import Image, ImageFont, ImageDraw
from pathlib import Path
import os, json
here=Path('samples33')
here.mkdir(exist_ok=True)
win=False
def font(px,bold=False):
    return ImageFont.truetype('/usr/share/fonts/opentype/noto/NotoSansCJK-'+('Bold' if bold else 'Regular')+'.ttc',px,index=2)
def save(image,name):
    image.save(here/(name+'.png'))
rows=[['Supply List' if win else '物品领用单','','',''],
      ['Item','Count','Price','Total'] if win else ['物品','数量','单价','小计'],
      ['Paper' if win else '白纸','12','3.20','38.40'],
      ['Pencil' if win else '铅笔','10','2.10','21.00'],
      ['Books' if win else '图书','15','4.50','67.50'],
      ['Tape' if win else '胶带','20','1.25','25.00']]
im=Image.new('RGB',(961,385),'white')
d=ImageDraw.Draw(im)
for r,row in enumerate(rows):
    for c,value in enumerate(row):
        if r==0 and c: continue
        x0=c*240; x1=x0+240 if r else 960; y=r*64
        d.rectangle([x0,y,x1,y+64],fill=['#DFEEFC','#E9F4EE'][r] if r<2 else 'white',outline='#465866')
        d.text(((x0+x1)//2,y+31),value,font=font(31 if r==0 else 26,r<=1),anchor='mm',fill='#14242B')
save(im,'grid')
notice=Image.new('RGB',(1030,465),'white')
d=ImageDraw.Draw(notice)
lines=['Meeting Notes','Read the report before Friday.','Room 306 at 10:30','Delivery team'] if win else ['会议通知','请各小组提前准备会议材料。','会议地点为三楼会议室。','会务组']
for i,(text,pos,size,anchor) in enumerate(zip(lines,[(515,68),(112,176),(74,246),(936,381)],[42,30,30,29],['mm','lm','lm','rm'])):
    d.text(pos,text,font=font(size,i==0),anchor=anchor,fill='#174F83' if i==0 else '#171E23')
save(notice,'notice')
values={'grid':rows,'notice':lines}
# Three physical lines with an ordinary wrap and a second, indented paragraph.
examples={
    'flow':['为了方便大家及时查阅资料，请各小组在周五之前整理好','本月的会议记录并交给办公室。','下次会议时间另行通知。'],
    'dark':['为了方便大家及时查阅资料，请各小组在周五之前整理好','本月的会议记录并交给办公室。','下次会议时间另行通知。'],
    'period':['请各小组在周五之前整理好会议记录并交给办公室存档。','需要查阅资料的同事可以提前预约。','下次会议时间另行通知。'],
    'list':['一、收集各小组的会议记录','二、核对各小组的上报时间','三、通知所有参会人员'],
}
for stem,body in examples.items():
    dark=stem=='dark'
    page=Image.new('RGB',(990,310),'#181818' if dark else '#FFFFFF')
    draw=ImageDraw.Draw(page)
    for i,t in enumerate(body):
        x,y=[(115,54),(55,101),(115,199)][i] if stem!='list' else (65,45+i*49)
        draw.text((x,y),t,font=font(30),anchor='lt',fill='#F8F8F8' if dark else '#101010')
    save(page,stem)
    values[stem]=body if stem=='list' else [body[0]+body[1],body[2]]
(here/'values.json').write_text(json.dumps(values,ensure_ascii=False),encoding='utf-8')
