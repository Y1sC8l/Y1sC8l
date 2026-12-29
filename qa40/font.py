"""Embed a renamed OFL subset as a fallback for workstations without CJK fonts."""
import io,sys,base64
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools import subset
def build_font(data,html):
    f=TTFont('/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc',fontNumber=2,recalcTimestamp=False)
    wanted=set(range(32,127))|set(range(0x2000,0x2070))|set(range(0x3000,0x3040))|set(range(0xff01,0xff61))
    for a in range(0xa1,0xf8):
        wanted.update(map(ord,b''.join(bytes([a,b]) for b in range(0xa1,0xff)).decode('gb2312','ignore')))
    wanted.update(map(ord,html[:60000]+html[-150000:]))
    wanted.update(map(ord,base64.b64decode(data.split(b'>',1)[1].split(b'<',1)[0]).decode('utf-8-sig')))
    for path in [*Path('office40').glob('*'),*Path('work/v231').glob('*.cs'),Path('work/v231/Main.xaml'),Path('work/v231/catalog.json'),Path('work/v231/Guide.txt')]:
        wanted.update(map(ord,path.read_text('utf-8-sig')))
    wanted.update(map(ord,'✓↗↑↓←→▪•〇①②③④⑤⑥⑦⑧⑨⑩'))
    opt=subset.Options()
    opt.layout_features=[]
    opt.hinting=False
    opt.drop_tables+=['BASE','GDEF','GPOS','GSUB','VORG','vhea','vmtx']
    s=subset.Subsetter(options=opt)
    s.populate(unicodes=wanted)
    s.subset(f)
    names={1:'Desk Han SC',2:'Regular',3:'DeskHanSC-Regular-4.0',4:'Desk Han SC',6:'DeskHanSC-Regular',16:'Desk Han SC',17:'Regular'}
    for rec in list(f['name'].names):
        if rec.nameID in names:
            f['name'].removeNames(nameID=rec.nameID)
    for key,name in names.items():
        f['name'].setName(name,key,3,1,1033)
    if 'CFF ' in f:
        cf=f['CFF '].cff;cf.fontNames=['DeskHanSC-Regular']
        top=cf.topDictIndex[0];top.FamilyName='Desk Han SC';top.FullName='Desk Han SC'
    out=io.BytesIO();f.save(out)
    raw=out.getvalue()
    assert all(ord(c) in f.getBestCmap() for c in '工具包离线版批量截图对比处理')
    Path('deliverable/DeskHan.otf').write_bytes(raw)
    print('CJK subset',len(f.getBestCmap()),len(raw))
    license=b'Desk Han SC - renamed subset of Noto Sans CJK SC Regular (SIL OFL 1.1)\n'+Path('/usr/share/doc/fonts-noto-cjk/copyright').read_bytes()
    Path('deliverable/DeskHan-LICENSE.txt').write_bytes(license)
    return base64.b64encode(raw).decode('ascii'),license
