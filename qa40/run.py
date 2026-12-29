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
    assert page.locator('.oTile').count()==12
    page.locator('#oFind').fill('公文')
    assert page.locator('.oTile').count()==1
    page.locator('.oTile').first.click()
    assert page.locator('#oName').inner_text()=='公文排版'
    page.locator('#oBack').click()
    page.locator('[data-tool=excel]').click()
    assert page.locator('#choose').is_visible()
    page.locator('#oReturn').click()
    for w,h in [(1016,720),(760,614),(390,840),(1366,842)]:
        page.set_viewport_size(dict(width=w,height=h))
        size=page.locator('#oDesk').evaluate("x=>[x.clientWidth,x.scrollWidth]")
        print("VIEW",w,h,size)
        assert size[1]<=size[0]+2
    print("VERIFIED home search, 12 launchers, original OCR entry and responsive widths")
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
