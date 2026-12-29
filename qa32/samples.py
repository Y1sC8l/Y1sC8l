from PIL import Image, ImageFont, ImageDraw
from pathlib import Path
import os, json
here=Path('samples32')
here.mkdir(exist_ok=True)
win=os.name=='nt'
def font(px,bold=False):
    if win:
        return ImageFont.truetype('arialbd.ttf' if bold else 'arial.ttf',px)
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
(here/'values.json').write_text(json.dumps({'grid':rows,'notice':lines},ensure_ascii=False),encoding='utf-8')
