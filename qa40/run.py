"""Load the portable file or the copy extracted by the actual Windows EXE."""
import os,sys,socket,traceback,base64,shutil,io
from pathlib import Path
from PIL import Image
from playwright.sync_api import sync_playwright
from test_docs import test_docs
from test_images import test_images
from test_files import test_files
win=os.name=='nt'
if not win:assert {k for i,k in socket.if_nameindex()}=={'lo'}
target=Path(Path('tools-path.txt').read_text('utf-8-sig').strip()) if win else Path('deliverable/OfficeDesk-4.0.html').resolve()
folder=Path('samples33').resolve()
print('BROWSER target',target.name,target.stat().st_size,flush=True)
errors=[];network=[];failed=[]
with sync_playwright() as p:
    opts=dict(headless=True,args=['--disable-background-networking','--disable-sync','--no-first-run','--disable-extensions'])
    if win:
        edge=Path(os.environ['ProgramFiles(x86)'])/'Microsoft/Edge/Application/msedge.exe'
        if edge.exists():opts['executable_path']=str(edge)
        else:opts['channel']='chrome'
    else:opts['executable_path']=shutil.which('google-chrome')
    b=p.chromium.launch(**opts)
    print('BROWSER',opts.get('executable_path','Chrome'),b.version)
    ctx=b.new_context(offline=True,accept_downloads=True,locale='zh-CN',viewport={'width':1366,'height':842},service_workers='block')
    ctx.on('request',lambda r:network.append(r.url[:85]) if r.url.startswith(('https:','http:','wss:','ws:')) else None)
    page=ctx.new_page()
    page.on('pageerror',lambda e:(errors.append(str(e)[:400]),print('PAGE ERROR',str(e)[:400])))
    page.on('console',lambda m:print('CONSOLE',m.text[:260]) if m.type in ('warning','error') else None)
    page.on('dialog',lambda d:d.accept())
    page.set_default_timeout(16000)
    page.goto(target.as_uri(),wait_until='load',timeout=60000)
    assert not page.evaluate("navigator.onLine")
    print("LOADED",page.title(),page.evaluate("['Desk','OfficeDocs','OfficeImages','OfficeFiles','JSZip','XLSX','PDFLib','OBridge'].map(k=>typeof window[k])"))
    def snapshot(name):
        path=folder/(name+'.png')
        page.screenshot(path=path,timeout=9000)
        if name=='home' and not win:
            im=Image.open(path).convert('RGB');im.thumbnail((865,554));buf=io.BytesIO();im.save(buf,'JPEG',quality=76,optimize=True)
            print('HOMEJPEG',base64.b64encode(buf.getvalue()).decode())
    assert page.evaluate("""async()=>{const f=await document.fonts.load('16px "Desk Han SC"','工具包离线版');await document.fonts.ready;return f.length>0&&f[0].status==='loaded'}""")
    print('VERIFIED bundled CJK font offline')
    snapshot('home')
    cards=page.locator('[data-tool]:visible')
    assert cards.count()==16
    print('HOME',cards.all_text_contents())
    for w,h in [(320,650),(375,667),(390,840),(540,840),(768,1024),(800,600),(900,550),(1024,576),(1160,705),(1366,650),(1440,900),(1920,1080),(1366,842)]:
        page.set_viewport_size(dict(width=w,height=h))
        page.evaluate('()=>document.fonts.ready')
        clipped=cards.evaluate_all("""items=>items.filter(el=>{
           const r=el.getBoundingClientRect();
           return r.left<0||r.top<0||r.right>innerWidth+1||r.bottom>innerHeight+1||
             el.scrollWidth>el.clientWidth+1||el.scrollHeight>el.clientHeight+1;
        }).map(el=>el.dataset.tool)""")
        print('VIEW',w,h,'clipped',clipped)
        if w in (390,900):snapshot('size-'+str(w))
        assert not clipped and cards.count()==16
    search=page.locator('#oFind')
    for group in range(4):
        page.locator('#oG%d button'%group).click()
        assert cards.count()==4
        page.keyboard.press('Escape')
        assert cards.count()==16
    for term,key in [('公文','official'),('图片转 PDF','pdf'),('去重','organize'),('打码','redact'),('ＰＤＦ 转 ｗｏｒｄ','pdfRead')]:
        search.fill(term)
        assert page.locator('[data-tool='+key+']').is_visible()
    search.fill('<missing-tool>')
    assert page.locator('#oEmpty').is_visible()
    page.locator('#oShowAll').click()
    search.fill('公文')
    assert cards.count()==1
    page.keyboard.press('Enter')
    assert page.locator('#oName').inner_text()=='公文排版'
    page.locator('#oBack').click()
    for key in ['word','text','excel']:
        page.locator('[data-tool='+key+']').click()
        assert page.locator('#choose').is_visible()
        assert page.locator('#startTabs [data-task='+key+']').get_attribute('aria-pressed')=='true'
        page.locator('#oReturn').click()
        assert cards.count()==16
    page.locator('#oAbout').click()
    assert page.locator('#oLic').is_visible()
    page.locator('#oBrand').click()
    ids=cards.evaluate_all("nodes=>nodes.map(n=>n.dataset.tool)")
    web=[key for key in ids if key not in ('word','text','excel','snap')]
    assert len(web)==12
    for key in web:
        page.locator('[data-tool='+key+']').click()
        assert page.evaluate('Desk.current')==key and page.locator('#oTool button').count()>0
        assert not page.locator('#oInfo').inner_text()
        page.locator('#oBack').click()
        assert cards.count()==16
    for key in web:
        page.goto('about:blank')
        page.goto(target.as_uri()+'#tool='+key,timeout=60000)
        assert page.evaluate('Desk.current')==key and page.locator('#oTool button').count()>0
        assert not page.locator('#oInfo').inner_text() and not page.evaluate('location.hash')
    page.reload(timeout=60000)
    assert cards.count()==16
    print('VERIFIED home, 16 cards, 4 groups, search, OCR, all 12 direct links, 13 viewport sizes')
    for fn in [test_docs,test_images,test_files]:
        try:
            fn(page,folder)
            print("PASS",fn.__name__,flush=True)
        except Exception as e:
            failed.append(fn.__name__)
            print('FAILED',fn.__name__,str(e)[:550],flush=True)
            traceback.print_exc(limit=4)
            try:
                print("UI",page.locator('#oInfo').text_content(timeout=2500),page.locator('#oTool').inner_text(timeout=2500)[-420:])
                snapshot('error-'+fn.__name__)
            except Exception:pass
            page.reload(timeout=60000)
    print('OFFLINE HTTP',network,'page errors',errors,'failed',failed)
    ctx.close()
    b.close()
assert not (errors or network or failed)
