"""Actual local HTML and OCR. No access to a user's screen or files."""
from pathlib import Path
import json, socket, shutil, os
from playwright.sync_api import sync_playwright
import base64,zipfile
folder=Path('samples33').resolve()
target=Path('deliverable/ImageDocs-3.3.1.html').resolve()
assert set(n for i,n in socket.if_nameindex())=={'lo'}
with sync_playwright() as p:
    browser=p.chromium.launch(executable_path=shutil.which("google-chrome"),headless=True,args=['--disable-background-networking','--disable-sync','--no-first-run','--auto-select-tab-capture-source-by-title=FictionalScreen32','--enable-usermedia-screen-capturing'])
    print("CLOUD Chrome",browser.version)
    ctx=browser.new_context(offline=True,accept_downloads=True,locale='zh-CN',viewport={'width':1280,'height':804},service_workers='block')
    ctx.grant_permissions(["clipboard-read","clipboard-write"])
    net=[];errors=[]
    ctx.on("request",lambda r:net.append(r.url[:50]) if r.url.startswith(('http:','https:','ws:','wss:')) else None)
    page=ctx.new_page()
    page.on("pageerror",lambda e:errors.append(str(e)[:290]))
    page.on("dialog",lambda dialog:dialog.accept())
    page.set_default_timeout(16000)
    page.goto(target.as_uri(),wait_until="load",timeout=45000)
    assert not page.evaluate("navigator.onLine")
    assert page.locator('#initNotice').is_hidden(),errors
    page.evaluate("Object.defineProperty(window, 'showSaveFilePicker',{value:undefined,configurable:true})")
    def shot(name):
        page.screenshot(path=folder/(name+'.png'),timeout=7000)
    def mode(task,first=False):
        page.locator(('#startTabs' if first else '#resultTabs')+' [data-task='+task+']').click()
    def loaded():
        page.wait_for_function("""()=>!document.querySelector("#modal").hidden ||
            (document.querySelector("#busy").hidden&&!document.querySelector("#workspace").hidden&&document.querySelector("#sheet tbody td"))""",timeout=90000)
        if page.locator("#modal").is_visible():raise RuntimeError(page.locator("#modal").inner_text()[:400])
        print('CLOUD OCR',page.locator('#status').inner_text()[:90])
    def choose(name):
        page.locator('#pick').set_input_files(str(folder/(name+'.png')))
        page.wait_for_function("s=>document.querySelector('#fileLabel').textContent===s || !document.querySelector('#modal').hidden",arg=name+'.png',timeout=90000)
        loaded()
    def save(name):
        with page.expect_download(timeout=15000) as info:page.locator('#save').click()
        d=info.value
        assert d.suggested_filename.lower().endswith('.'+name.split('.')[-1])
        d.save_as(folder/name)
        print('CLOUD SAVE',name,(folder/name).stat().st_size)
    def savepng(name,selector=None):
        with page.expect_download(timeout=12000) as info:
            if selector:page.locator(selector).click()
            else:page.keyboard.press("Control+Shift+s")
        dl=info.value
        assert dl.suggested_filename.lower().endswith('.png')
        dl.save_as(folder/name)
        from PIL import Image
        with Image.open(folder/name) as im:
            print('CLOUD PNG',name,im.size)
            assert im.format=='PNG'
            im.load()
            return im.convert('RGB')
    try:
        assert page.locator('#snap').is_visible()
        shot('start')
        mode('word',True);choose('grid')
        shot('grid-view')
        save('grid.docx')
        page.locator('#wordStyle').select_option('photo')
        save('photo.docx')
        mode('excel');save('grid.xlsx')
        mode('text');save('grid.txt')
        choose('notice')
        shot('plain-view')
        save('notice.txt')
        page.locator('#copy').click()
        copied=page.evaluate("navigator.clipboard.readText()")
        assert copied.strip() and copied.replace("\r\n","\n")==page.locator('#plainText').input_value()
        print('CLOUD clipboard text OK')
        mode('word');shot('word-view');save('notice.docx')
        first=page.locator('#wordView [role=button]').first
        first.click()
        page.locator('#editDocText').fill('修订示例')
        page.locator('#editDocOK').click()
        save('revision.docx')
        mode('text')
        assert '修订示例' in page.locator("#plainText").input_value()
        page.locator('#plainText').fill("编辑后的文字\n含有 A & B < C 的符号")
        mode('word');save('draft.docx')
        for sample in ['flow','period','list','dark']:
            choose(sample)
            assert page.locator('#wordStyle').input_value()=='layout'
            assert page.locator('#joinLines').is_checked()
            save(sample+'.docx')
            if sample=='flow':
                page.locator('#joinLines').uncheck()
                save('separate.docx')
                page.locator('#joinLines').check()
        page.locator('#clearImage').click()
        page.wait_for_selector('#start',state='visible')
        mode('excel',True)
        choose('replay');save('replay.xlsx')
        print('REPLAY last run',page.locator('#sheet tbody').inner_text()[:160])
        page.locator('#clearImage').click()
        page.wait_for_selector('#start',state='visible')
        mode('excel',True)
        # Capture a cloud browser tab containing only the invented table.
        demo=ctx.new_page()
        png=base64.b64encode((folder/'grid.png').read_bytes()).decode('ascii')
        demo.set_content('<title>FictionalScreen32</title><body style="margin:0;background:white"><img style="position:absolute;left:100px;top:70px" src="data:image/png;base64,'+png+'"></body>')
        demo.wait_for_function("()=>document.images[0].complete")
        page.bring_to_front()
        # Prevent a stalled headless permission picker from blocking the rest of the check.
        hasAPI=page.evaluate("typeof navigator.mediaDevices?.getDisplayMedia==='function'")
        if hasAPI:
            page.evaluate("""()=>{
             const original=navigator.mediaDevices.getDisplayMedia.bind(navigator.mediaDevices);
             navigator.mediaDevices.getDisplayMedia=async o=>{
               const s=await original(o);
               window.lastTracks=s.getTracks();
               return s;
             }
            }""")
            page.locator('#snap').click()
        try:
            page.wait_for_selector('#takeScreen',state='visible',timeout=6500)
            print('CLOUD SOURCE browser tab API')
        except Exception:
            print('CLOUD SOURCE synthetic MediaStream only. Native picker unavailable.')
            page.reload(wait_until="load",timeout=45000)
            page.evaluate("""async data=>{
              const im=new Image();im.src="data:image/png;base64,"+data;await im.decode();
              const el=document.createElement('canvas');el.width=1280;el.height=804;
              const g=el.getContext('2d');
              const paint=()=>{g.fillStyle='white';g.fillRect(0,0,1280,804);g.drawImage(im,100,70)};
              paint();
              navigator.mediaDevices.getDisplayMedia=async ()=>{
                 window.stream=el.captureStream(8);
                 window.lastTracks=window.stream.getTracks();
                 setTimeout(paint,80);setTimeout(paint,220);
                 return window.stream;
              };
            }""",png)
            page.locator('#snap').click()
            page.wait_for_selector('#takeScreen',state='visible')
        assert page.evaluate("lastTracks.every(t=>t.readyState==='ended')")
        print('CLOUD screen tracks stopped')
        b=page.locator('#freeze').bounding_box()
        dims=page.locator('#freeze').evaluate("c=>[c.width,c.height]")
        print('CLOUD capture',dims)
        full=savepng('full.png','#screenPNG')
        assert full.size==tuple(dims)
        # A real tab may have a shorter inner height than Playwright's outer viewport.
        # Scale each pixel coordinate using the dimensions of the captured frame.
        sx=b['width']/dims[0];sy=b['height']/dims[1]
        assert dims[0]>=1062 and dims[1]>=456
        page.mouse.move(b['x']+sx*99,b['y']+sy*69)
        page.mouse.down()
        page.mouse.move(b['x']+sx*1062,b['y']+sy*456,steps=5)
        page.mouse.up()
        shot('selected')
        before=savepng('selected-before.png','#screenPNG')
        from PIL import ImageChops
        assert abs(before.width-963)<=3 and abs(before.height-387)<=3
        # Complete selection (no shaded overlay or handles in the PNG).
        assert any(ImageChops.difference(before,full.crop((x,y,x+before.width,y+before.height))).getbbox() is None
            for x in range(96,103) for y in range(66,73))
        print('CLOUD PNG exact comparison to selected full frame passed')
        page.locator('#screenOK').click();loaded()
        print('CLOUD cropped result',page.locator("#dims").inner_text(),page.locator('#sheet tbody tr').count())
        after=savepng('selected-after.png','#saveCapture')
        shortcut=savepng('selected-key.png')
        assert all(im.size==before.size and ImageChops.difference(im,before).getbbox() is None for im in (after,shortcut))
        print('CLOUD PNG before, after and keyboard pixel-identical')
        save('cropped.xlsx')
        assert page.locator('#sheet tbody tr').count()==6
        print('LIVE grid',page.locator('#sheet tbody').inner_text()[:160])
        assert page.locator('#sheet tbody td').count()==21
        assert '胶带' in page.locator('#sheet tbody').inner_text()
        page.locator('#clearImage').click()
        page.wait_for_selector('#start',state='visible')
        assert page.locator('#saveCapture').is_hidden()
        print('CLOUD clear OK')
        assert not net and not errors,(net,errors[:3])
    except Exception:
        print('CLOUD ERROR',errors[:5],page.locator('#status').inner_text()[:100],page.locator('#modal').inner_text()[:280] if page.locator('#modal').is_visible() else '')
        shot('failure')
        raise
    finally:
        print('CLOUD HTTP requests',len(net))
        ctx.close()
        browser.close()
