def test_docs(page, folder):
    """Offline browser round trips, with only synthetic fixture data."""
    from docx import Document
    from openpyxl import Workbook, load_workbook
    from zipfile import ZipFile
    from xml.etree import ElementTree as ET
    from pathlib import Path
    folder = Path(folder) / "docs"
    folder.mkdir(exist_ok=True, parents=True)

    def switch(name):
        page.evaluate("name => { window.Desk.open(name); }", name)
        page.locator("#odDownload").wait_for(state="attached")
    def result():
        page.wait_for_function("() => { const b=document.getElementById('odDownload'); return !!b && !b.disabled && !!document.getElementById('odResult').innerText; }",timeout=20000)
    def download(filename):
        result()
        with page.expect_download(timeout=20000) as dl:
            page.locator("#odDownload").click()
        f=folder/filename
        dl.value.save_as(str(f))
        assert f.stat().st_size>150, filename
        return f
    def book(filename,rows):
        w=Workbook()
        sheet=w.active
        sheet.title="明细"
        for row in rows:sheet.append(row)
        f=folder/filename
        w.save(f)
        return str(f)
    def word(filename,lines):
        w=Document()
        for t in lines:w.add_paragraph(t)
        f=folder/filename
        w.save(f)
        return str(f)
    old=book("old.xlsx",[["编码","类别","金额"],["001","东区",15.5],["002","西区",39],["003","西区",80]])
    new=book("new.xlsx",[["编码","类别","金额"],["002","西区",39],["001","东区",16.5],["004","北区",90]])
    switch('compareExcel')
    for k,f in (('A',old),('B',new)):
        page.locator('#odFile'+k).set_input_files(f)
        page.wait_for_function("key=>document.querySelector('#odSheet'+key).textContent.includes('明细')",arg=k,timeout=16000)
    page.locator("#odMode").select_option("key")
    page.locator("#odKey").fill("A")
    page.locator("#odCompare").click()
    f=download("key-difference.xlsx")
    w=load_workbook(f)
    sh=w.active
    changes=[tuple(c.value for c in r) for r in sh.iter_rows(min_row=2)]
    assert {r[0] for r in changes}=={"新增","删除","变更"},changes
    edited=[r for r in changes if r[0]=="变更"]
    assert len(edited)==1 and edited[0][1:] == ("001","C2","C3","金额","15.5","16.5"),edited
    assert all(sh.cell(r,1).fill.patternType=="solid" for r in range(2,sh.max_row+1))
    assert len({sh.cell(r,1).fill.fgColor.rgb for r in range(2,sh.max_row+1)})==3
    page.locator("#odMode").select_option("position")
    page.locator("#odCompare").click()
    sh=load_workbook(download("position-difference.xlsx")).active
    assert sh["C2"].value=="A2" and sh["D2"].value=="A2",list(sh.values)
    print("VERIFIED spreadsheet compare by key and position, visible fill colors", flush=True)

    switch('organize')
    page.locator('#odBooks').set_input_files([old,new])
    for task,key,expected in (('merge','',6),('unique','A',4),('duplicates','A',4),('split','B',6),('batch','',6)):
        page.locator('#odTask').select_option(task)
        if key:page.locator('#odColumns').fill(key)
        if task=='batch':page.locator('#odBatch').fill("2")
        page.locator('#odBuild').click()
        wb=load_workbook(download(task+".xlsx"))
        assert sum(s.max_row-1 for s in wb.worksheets)==expected,(task,[s.max_row for s in wb.worksheets])
        if task=='unique':
            assert wb.active['A2'].value=="001" and wb.active['C2'].value==15.5
        if task=='duplicates':
            assert wb.active['A2'].value==2
        if task=='split':
            assert set(wb.sheetnames)=={'东区','西区','北区'} and wb['西区'].max_row==4
        if task=='batch':assert len(wb.worksheets)==3
    print("VERIFIED merge, deduplication, duplicate search, group split and row split",flush=True)

    before=word("before.docx",["北园培训安排","上午八点开始","地点为培训室","携带纸质讲义","结束"])
    after=word("after.docx",["北园培训安排","上午九点开始","地点为培训室","结束","请提前到场"])
    switch('compareWord')
    page.locator('#odOld').set_input_files(before)
    page.locator('#odNew').set_input_files(after)
    page.locator('#odDiff').click()
    f=download("changes.docx")
    changes=Document(f)
    runs=[run for p in changes.paragraphs for run in p.runs]
    removed=''.join(r.text for r in runs if r.font.strike)
    added=''.join(r.text for r in runs if r.underline)
    assert '八' in removed and '九' in added and '携带纸质讲义' in removed and '请提前到场' in added,(removed,added)
    print("VERIFIED editable Word markup, additions, deletions and character comparison",flush=True)

    switch('official')
    page.locator('#odSource').set_input_files(after)
    page.locator('#odImport').click()
    page.wait_for_function("()=>document.querySelector('#odDraft').value.includes('提前到场')",timeout=12000)
    page.locator('#odDraft').fill("春季活动通知\n各小组：\n一、活动安排\n（一）注意事项\n请准备 A&B <材料>。\n筹备组\n2025年3月5日")
    page.locator('#odSign').select_option('2')
    page.locator('#odFormat').click()
    f=download("official.docx")
    w=Document(f)
    assert w.paragraphs[0].text=="春季活动通知" and w.paragraphs[4].text=="请准备 A&B <材料>。"
    assert w.paragraphs[0].runs[0].font.size.pt==22 and w.paragraphs[4].runs[0].font.size.pt==16
    assert w.paragraphs[4].paragraph_format.first_line_indent.pt==32
    assert int(w.paragraphs[-1].alignment)==2
    with ZipFile(f) as z:
        root=ET.fromstring(z.read('word/document.xml'))
        assert b'PAGE' in z.read('word/footer1.xml')
        n='{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'
        faces=[x.get(n+'eastAsia') for x in root.iter(n+'rFonts')]
        assert faces[2]=='黑体' and faces[3]=='楷体_GB2312' and faces[4]=='仿宋_GB2312',faces
    print("VERIFIED Word import, pasted text, titles, alignment, body indent and page field",flush=True)
