"""Read actual XLSX and DOCX packages, including embedded PNG and merged ranges."""
from pathlib import Path
import json, os
from docx import Document
from openpyxl import load_workbook
from zipfile import ZipFile
from xml.etree import ElementTree as ET
folder=Path('samples32')
truth=json.loads((folder/'values.json').read_text(encoding='utf-8'))
for path in sorted(folder.glob('*.docx')):
    with ZipFile(path) as z:
        assert not z.testzip()
        for name in z.namelist():
            if name.endswith(('.xml','.rels')):ET.fromstring(z.read(name))
    d=Document(str(path))
    print('READBACK',path.name,'tables',len(d.tables),'pictures',len(d.inline_shapes),'paragraphs',len(d.paragraphs))
    if path.stem=='photo':
        assert len(d.inline_shapes)==1
    elif path.stem=='grid':
        assert d.tables
        tab=d.tables[0]
        expected=truth['grid']
        neq=[]
        for i,row in enumerate(expected):
            for j,s in enumerate(row):
                if not s:continue
                v=tab.cell(i,j).text
                if v!=s:neq.append([i,j,s,v])
        print('READBACK TABLE',len(tab.rows),len(tab.columns),'mismatches',neq[:10])
        print('READBACK MERGE',tab.cell(0,0)._tc is tab.cell(0,3)._tc)
        assert len(tab.rows)==6 and len(tab.columns)==4
    elif path.stem=='notice':
        values=[p.text for p in d.paragraphs if p.text.strip()]
        print('READBACK NOTICE',values[:6])
        assert values
    elif path.stem=='revision':
        assert any('修订示例' in p.text for p in d.paragraphs)
    elif path.stem=='draft':
        assert any('A & B < C' in p.text for p in d.paragraphs)
for f in sorted(folder.glob('*.txt')):
    print('TEXT',f.name,f.read_text(encoding='utf-8-sig')[:100].replace('\n',' | '))
sheet=load_workbook(folder/'grid.xlsx').active
print('READBACK XLSX',sheet.max_row,sheet.max_column,str(sheet.merged_cells))
assert (sheet.max_row,sheet.max_column)==(6,4)
assert all((folder/k).exists() for k in ['grid.docx','notice.docx','photo.docx','grid.txt','notice.txt'])
