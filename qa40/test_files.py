def test_files(page, folder):
    """Round-trip synthetic local files in the real, disconnected browser."""
    from pathlib import Path
    from io import BytesIO
    from zipfile import ZipFile
    from pypdf import PdfReader
    from openpyxl import load_workbook
    from docx import Document
    import re, json

    folder=Path(folder)
    out=folder/'file-results'
    out.mkdir(exist_ok=True,parents=True)
    grid,notice,flow=[folder/(n+'.png') for n in ('grid','notice','flow')]
    more=out/'second-sheet.png'
    more.write_bytes(grid.read_bytes())
    assert all(p.is_file() for p in [grid,notice,flow])
    def compact(t):
        return re.sub(r"\s+","",str(t))
    def idle():
        page.wait_for_function("()=>!document.querySelector('#oTool[aria-busy=true]')",timeout=150000)
    def log():
        if page.locator("#fxLog").count():
            return page.locator("#fxLog").inner_text(timeout=2500)[-650:]
        return ''
    def switch(tool,files,mode=None,pages=None,separate=False):
        idle()
        page.evaluate("name=>{window.Desk.open(name)}",tool)
        page.locator("#fxFiles").wait_for(state="attached")
        if mode:
            page.locator("#fxMode").select_option(value=mode)
        page.locator("#fxFiles").set_input_files(str(files[0]) if len(files)==1 else [str(f) for f in files])
        idle()
        if pages is not None:
            page.locator('#fxRange').fill(pages)
        if tool=='batch':
            page.locator('#fxSeparate').set_checked(separate)
    def convert(tool,mode,files,filename,pages=None,separate=False):
        print("FILES START",tool,mode,filename,flush=True)
        switch(tool,files,mode,pages,separate)
        target=out/filename
        try:
            with page.expect_download(timeout=145000 if tool!='pdf' else 30000) as d:
                page.locator('#fxGo').click()
            d.value.save_as(str(target))
            idle()
        except Exception:
            print("FILES ERROR",tool,mode,log(),flush=True)
            raise
        assert target.stat().st_size>10,(filename,log())
        print("FILES EXPORTED",filename,d.value.suggested_filename,target.stat().st_size,flush=True)
        return target

    def pdf(path,count):
        r=PdfReader(str(path) if isinstance(path,Path) else path)
        assert not r.is_encrypted and len(r.pages)==count,(path,len(r.pages),count)
        for p in r.pages:
            assert p.mediabox.width>0 and p.mediabox.height>0
            assert p.get_contents() is not None
        return r
    def image_sizes(p):
        xobj=p['/Resources'].get('/XObject',{})
        if hasattr(xobj,'get_object'):xobj=xobj.get_object()
        images=[a.get_object() for a in xobj.values() if a.get_object().get('/Subtype')=='/Image']
        return sorted((int(a['/Width']),int(a['/Height'])) for a in images)
    two=convert('pdf','images',[grid,notice],'scans.pdf')
    source=pdf(two,2)
    sizes=[image_sizes(s) for s in source.pages]
    assert all(sizes),sizes
    original=[p.rotation%360 for p in source.pages]
    changed=pdf(convert('pdf','rotate',[two],'turned.pdf','2'),2)
    assert [p.rotation%360 for p in changed.pages]==[original[0],(original[1]+90)%360]
    only=convert('pdf','delete',[two],'only-notice.pdf','1')
    assert image_sizes(pdf(only,1).pages[0])==sizes[1]
    joined=pdf(convert('pdf','merge',[two,only],'merged.pdf'),3)
    assert [image_sizes(p) for p in joined.pages]==[sizes[0],sizes[1],sizes[1]]
    parts=convert('pdf','split',[two],'split.zip')
    with ZipFile(parts) as z:
        names=[n for n in z.namelist() if n.lower().endswith('.pdf')]
        assert len(names)==2,names
        assert sorted(image_sizes(pdf(BytesIO(z.read(n)),1).pages[0]) for n in names)==sorted(sizes)
    print("VERIFIED five PDF actions, page order, rotation and individual pages",flush=True)

    def text_of_doc(path):
        doc=Document(path)
        paras=[p.text for p in doc.paragraphs]
        cells=[c.text for t in doc.tables for r in t.rows for c in r.cells]
        return compact(''.join(paras+cells))
    def grid_book(path,copies):
        wb=load_workbook(path,data_only=True)
        rows=[r for sh in wb.worksheets for r in sh.iter_rows(values_only=True) if any(v is not None for v in r)]
        values=[compact(v) for r in rows for v in r if v is not None]
        gold=json.loads((folder/'values.json').read_text('utf-8'))['grid'] if (folder/'values.json').exists() else None
        def norm(v):
            try:return float(v)
            except (ValueError,TypeError):return compact(v)
        if gold:
            ref=[norm(c) for r in gold for c in r if c!='']
            from collections import Counter
            expected=Counter(ref*copies)
            matched=sum((expected & Counter(norm(v) for v in values)).values())
            print('FILES OCR grid value overlap',path.name,matched,'of',len(ref)*copies,flush=True)
        assert len(values)>=18*copies and len(rows)>=5*copies and any(len(r)>=4 for r in rows),(path.name,values[:45])
        assert sum('物品' in v for v in values)>=copies and sum(norm(v)==38.4 for v in values)>=copies,(path.name,values[:45])
        return ''.join(values)
    read_doc=convert('pdfRead','docx',[two],'scan-notice.docx','2')
    t=text_of_doc(read_doc)
    assert '会议' in t and '三楼' in t and '物品' not in t,t[:240]
    read_book=convert('pdfRead','xlsx',[two],'scan-grid.xlsx','1')
    assert '会议' not in grid_book(read_book,1)
    both=convert('pdfRead','txt',[two],'scan-text.txt','1-2')
    txt=compact(both.read_text(encoding='utf-8-sig'))
    assert '物品' in txt and '会议' in txt,txt[:300]
    print('VERIFIED scanned PDF to DOCX, XLSX and TXT, including page selections',flush=True)

    word=convert('batch','docx',[notice,flow],'combined.docx')
    t=text_of_doc(word)
    assert '会议通知' in t and '办公室' in t and t.index('会议通知')<t.index('办公室'),t[:300]
    book=convert('batch','xlsx',[grid,more],'combined.xlsx')
    grid_book(book,2)
    txt=convert('batch','txt',[notice,flow],'combined.txt')
    t=compact(txt.read_text('utf-8-sig'))
    assert '会议通知' in t and '办公室' in t,t[:300]
    chunk=convert('batch','txt',[notice,flow],'batch-text.zip',separate=True)
    with ZipFile(chunk) as z:
        contents=[compact(z.read(n).decode('utf-8-sig')) for n in z.namelist() if n.lower().endswith('.txt')]
        assert len(contents)==2 and any('会议通知' in x for x in contents) and any('办公室' in x for x in contents),contents
    print('VERIFIED combined images to Word, Excel and text, separate text ZIP',flush=True)

    def search(files,term,ocr,names):
        switch('search',files)
        page.locator('#fxKey').fill(term)
        page.locator('#fxOcr').set_checked(ocr)
        page.locator('#fxGo').click()
        try:
            page.wait_for_function("""([term,names])=>{
                const s=document.getElementById('fxLog')?.textContent||'';
                return !document.querySelector('#oTool[aria-busy=true]') && s.includes(term) && names.every(n=>s.includes(n));
            }""",arg=[term,names],timeout=115000 if ocr else 15000)
        except Exception:
            print('FILES SEARCH ERROR',term,ocr,log(),flush=True)
            raise
        print('VERIFIED keyword',term,'OCR',ocr,'sources',names,flush=True)
    search([word,txt],'办公室',False,[word.name,txt.name])
    search([book],'物品',False,[book.name])
    search([only,notice],'会议',True,[only.name,notice.name])
