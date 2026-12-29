from pathlib import Path
import json, os, unicodedata, re
from docx import Document
from openpyxl import load_workbook
from zipfile import ZipFile
from xml.etree import ElementTree as ET
from decimal import Decimal
folder=Path('samples33')
truth=json.loads((folder/'values.json').read_text(encoding='utf-8'))
errors=[]
def check(ok,case):
    if not ok:errors.append(case)
def norm(v):
    return ''.join(unicodedata.normalize('NFKC',str(v)).split())
def grid(name,get,merge,shape):
    cells=[(i,j,v) for i,row in enumerate(truth['grid']) for j,v in enumerate(row) if v]
    diff=[]
    for i,j,v in cells:
        w=get(i,j)
        if name.endswith('.xlsx') and isinstance(w,(float,int)):
            if Decimal(str(w))==Decimal(v):continue
        if norm(w)!=norm(v):diff.append((i+1,j+1,v,w))
    print('GRID',name,shape,'merge',merge,'matched',len(cells)-len(diff),'/',len(cells),'diff',diff)
    check(not diff and merge and shape==(6,4),name)
for path in sorted(folder.glob('*.docx')):
    with ZipFile(path) as z:
        assert not z.testzip()
        for name in z.namelist():
            if name.endswith(('.xml','.rels')):ET.fromstring(z.read(name))
        xml=z.read('word/document.xml').decode()
    d=Document(str(path))
    a=path.stem
    if a=='photo':
        check(len(d.inline_shapes)==1,a)
        continue
    check(not re.search(r'<w:(?:shd|background|highlight)\b',xml) and not d.inline_shapes,a+' background')
    if a=='grid':
        if not d.tables:errors.append(a);continue
        t=d.tables[0]
        grid(path.name,lambda i,j:t.cell(i,j).text,t.cell(0,0)._tc is t.cell(0,3)._tc,(len(t.rows),len(t.columns)))
        continue
    values=[p.text for p in d.paragraphs if p.text.strip()]
    print('DOC',a,len(values),'paragraphs',values,'tables',len(d.tables),'linebreaks',xml.count('<w:br/>'))
    if a=='dark':
        colors=re.findall(r'<w:color w:val="([A-Fa-f0-9]{6})"',xml)
        print('DARK font colors',colors)
        check(not any(sum(bytes.fromhex(x))>570 for x in colors),'light letters')
    if a in truth:
        expected=truth[a]
        print('CONTENT',a,norm(''.join(values))==norm(''.join(expected)),'PARAGRAPHS',list(map(norm,values))==list(map(norm,expected)))
        check(list(map(norm,values))==list(map(norm,expected)) and not any('\n' in s for s in values),a)
    elif a=='separate':check(len(values)==3,a)
    elif a=='revision':check(any('修订示例' in s for s in values),a)
    elif a=='draft':check(len(values)==2 and 'A & B < C' in values[1],a)
for path in sorted(folder.glob('*.xlsx')):
    ws=load_workbook(path).active
    grid(path.name,lambda i,j:ws.cell(i+1,j+1).value,'A1:D1' in str(ws.merged_cells),(ws.max_row,ws.max_column))
for f in sorted(folder.glob('*.txt')):
    print('TEXT',f.name,f.read_text(encoding='utf-8-sig')[:140].replace('\n',' | '))
for f in ['grid.docx','grid.xlsx','flow.docx','period.docx','dark.docx','list.docx','notice.docx','photo.docx','notice.txt','grid.txt']:
    check((folder/f).exists(),'missing '+f)
if os.name!='nt':
    for f in ('replay.xlsx','cropped.xlsx'):check((folder/f).exists(),'missing '+f)
print('CHECKS needing attention',errors)
if errors:raise SystemExit(1)
