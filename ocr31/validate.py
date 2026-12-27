"""Brand-new Chromium profile in a network namespace. Synthetic fixtures only."""
from pathlib import Path
import contextlib, json, os, platform, socket, shutil, sys, time
from playwright.sync_api import sync_playwright
BASE = Path(__file__).resolve().parent.parent
REPORT = BASE / 'report'
REPORT.mkdir(exist_ok=True)

@contextlib.contextmanager
def offline_chrome(engine='chromium'):
    mode=os.environ.get("OFFLINE_NET","browser")
    interfaces=[name for idx,name in socket.if_nameindex()]
    if mode=="namespace" and set(interfaces)!={"lo"}:
        raise RuntimeError("Network isolation not established")
    with sync_playwright() as p:
        if engine=='firefox':
            browser=p.firefox.launch(headless=True)
        else:
            browser=p.chromium.launch(executable_path=shutil.which("google-chrome"),
                    headless=True,args=["--disable-background-networking","--disable-sync","--no-first-run"])
        ctx=browser.new_context(offline=True,accept_downloads=True,locale='zh-CN',
                     viewport={'width':1440,'height':930},service_workers="block")
        requests=[]
        ctx.on('request',lambda q: requests.append(q.url[:140]) if q.url.startswith(('https:','http:','wss:','ws:')) else None)
        page=ctx.new_page()
        env={'engine':engine,'kernel':platform.release(),'arch':platform.machine(),'interfaces':interfaces,'testMode':mode,
             'browser':browser.version,'online':page.evaluate("navigator.onLine"),
             'wasm':page.evaluate("typeof WebAssembly==='object' && typeof BigInt64Array==='function'")}
        print("VERIFY browser",json.dumps(env))
        assert not env['online'] and env['wasm']
        try:
            yield page,env,requests
        finally:
            ctx.close()
            browser.close()
            print("VERIFY outgoing HTTP requests",len(requests))
            if requests:
                raise RuntimeError("Unexpected external request")

from openpyxl import load_workbook, Workbook
from openpyxl.utils import get_column_letter
from datetime import datetime, time as clocktime
import re, traceback, hashlib
from collections import Counter

def display(cell):
    val=cell.value
    if val is None: return ""
    if isinstance(val,datetime):
        fmt=cell.number_format
        def part(x,t): return str(x).zfill(2 if (t+t) in fmt else 1)
        sep="/" if "/" in fmt else "-"
        d_fmt=fmt.split(" ")[0]
        return f"{val.year}{sep}{str(val.month).zfill(2 if 'mm' in d_fmt else 1)}{sep}{part(val.day,'d')} {part(val.hour,'h')}:{val.minute:02}"+(f":{val.second:02}" if "ss" in fmt else "")
    if isinstance(val,(int,float)):
        fmt=cell.number_format
        precision=re.search(r"\.(0+)",fmt)
        dp=len(precision.group(1)) if precision else 0
        pct="%" in fmt
        return format(val*(100 if pct else 1),("," if "," in fmt else "")+"."+str(dp)+"f")+("%" if pct else "")
    return str(val)

def address(i,j):
    return get_column_letter(j+1)+str(i+1)

def demo():
    return dict(name="stationery",file=None,merges=[],rows=[
      ['编号','物品名称','数量','单价','金额','备注'],
      ['0001','中性笔','36','2.50','90.00','黑色'],
      ['0002','文件夹','12','6.80','81.60','蓝色'],
      ['0003','打印纸','3','24.00','72.00','A4'],
      ['0004','便签本','5','4.00','20.00','白色'],
      ['0005','订书机','2','16.50','33.00','小号'],
      ['0006','资料袋','10','1.80','18.00','透明']])

def package():
    return next((BASE/'build').glob('*.html'))

def visit(page):
    faults=[]
    page.on("pageerror",lambda e:faults.append(str(e)[:550]))
    page.on('dialog',lambda d:d.accept())
    page.on('console',lambda msg: print("BROWSER", msg.type, msg.text[:520]) if msg.type=="error" else None)
    page.set_default_timeout(25000)
    page.goto(package().as_uri(),wait_until="load",timeout=65000)
    print("VERIFY page",page.title(),page.url.startswith("file:"),page.evaluate("navigator.onLine"))
    assert "3.1" in page.title() and not page.evaluate("navigator.onLine")
    if not page.locator("#initNotice").is_hidden():
        raise RuntimeError("Startup failed "+page.locator("#initNotice").inner_text()+" "+str(faults))
    return faults

def kind(s):
    if re.fullmatch(r"\d{4}[-/]\d{1,2}[-/]\d{1,2}\s+\d{1,2}:\d{2}(:\d{2})?",s): return "date"
    if re.fullmatch(r"[-+]?[\d.,]+%?",s): return "number"
    if re.search("[\u3400-\u9fff]",s): return "chinese"
    return "other"

def compare(spec,out,screen,elapsed):
    wb=load_workbook(out,data_only=False)
    ws=wb.active
    rows=spec["rows"]
    R,C=len(rows),len(rows[0])
    actual=(ws.max_row,ws.max_column)
    abook=Workbook()
    for row in rows: abook.active.append(row)
    for ref in spec["merges"]: abook.active.merge_cells(ref)
    abook.save(REPORT/(spec["name"]+"-source.xlsx"))
    merges=sorted(map(str,ws.merged_cells.ranges))
    counts=Counter()
    errors=[]
    for i in range(max(R,actual[0])):
        for j in range(max(C,actual[1])):
            key=address(i,j)
            source=rows[i][j] if i<R and j<C else ""
            cell=ws.cell(i+1,j+1)
            got=display(cell)
            raw=screen.get(key,{"v":"","warn":False,"hint":""})
            if cell.data_type=="f":
                raise ValueError("Unexpected formula")
            if source:
                k=kind(source)
                counts["total"]+=1
                counts[k]+=1
                if got==source:
                    counts["right"]+=1
                    counts[k+"OK"]+=1
                if raw["v"]==source: counts["screenOK"]+=1
                if not got: counts["missing"]+=1
            else:
                counts['empty']+=1
                if got:counts["extra"]+=1
            if raw["warn"]:counts["flagged"]+=1
            if got!=raw["v"]:counts["exportDiff"]+=1
            if got!=source or raw["v"]!=source:
                if raw["warn"]:counts["flaggedWrong"]+=1
                errors.append([key,source,got,raw["v"],raw["warn"],raw["hint"] if raw["warn"] else ""])
    result=dict(test=spec["name"],shape=[R,C],got=list(actual),merges=spec["merges"],gotMerges=merges,
          complete=(R,C)==actual and sorted(spec["merges"])==merges,seconds=round(elapsed,2),counts=dict(counts),diff=errors)
    print("BENCH",spec["name"],"dims",actual,"structure",result['complete'],"s",round(elapsed,2),json.dumps(dict(counts)))
    details=Counter(raw["hint"].split("。")[0] for raw in screen.values() if raw["warn"])
    if details:print("FLAGS",spec["name"],json.dumps(dict(details.most_common(6)),ensure_ascii=False))
    print("MEASURE",spec["name"],"misses",json.dumps([e[:3] for e in errors[:22]],ensure_ascii=False))
    if errors: print("DETAILS",spec["name"],json.dumps(errors[:9],ensure_ascii=False))
    (REPORT/(spec["name"]+"-cells.json")).write_text(json.dumps(screen,ensure_ascii=False,indent=1),encoding="utf-8")
    return result

def test_one(page,spec):
    name=spec['name']
    if page.locator('#workspace').is_visible():
        page.locator('#clearImage').click()
        page.wait_for_selector('#workspace',state='hidden')
    start=time.monotonic()
    print("TEST",name,"start")
    if spec["file"] is None:
        page.locator("#demo").click()
    else:
        page.locator("#pick").set_input_files(str(spec["file"]))
    page.wait_for_function("""()=>!document.getElementById('modal').hidden ||
        (document.getElementById('busy').hidden && document.querySelector('#sheet tbody td')!==null && !document.getElementById('workspace').hidden)""",timeout=170000)
    if page.locator("#modal").is_visible():
        raise RuntimeError("OCR "+page.locator("#modal").inner_text()[:630])
    elapsed=time.monotonic()-start
    print("TEST",name,"status",page.locator("#status").inner_text())
    raw=page.locator("#sheet tbody td").evaluate_all("""tds=>tds.map(v=>[+v.dataset.r,+v.dataset.c,v.textContent,v.classList.contains('suspect'),v.title])""")
    screen={address(r,c):dict(v=s,warn=b,hint=h) for r,c,s,b,h in raw}
    if name=="stationery":
        page.screenshot(path=str(REPORT/"browser.png"))
    # Use the real browser download branch rather than a native system file picker.
    if page.evaluate("typeof window.showSaveFilePicker==='function'"):
        page.evaluate("Object.defineProperty(window,'showSaveFilePicker',{value:undefined,configurable:true})")
    with page.expect_download(timeout=22000) as download:
        page.locator("#save").click()
    dest=REPORT/(name+"-ocr.xlsx")
    d=download.value
    d.save_as(dest)
    print("TEST",name,"file",d.suggested_filename,"bytes",dest.stat().st_size)
    return compare(spec,dest,screen,elapsed)


def check_ui(page,scenarios):
    """Paste a generated bitmap, replace it in-place and clear without reloading."""
    import base64
    files={c["name"]:c for c in scenarios}
    if page.locator("#workspace").is_visible():
        page.locator("#clearImage").click()
        page.wait_for_selector("#workspace",state="hidden")
    page.context.grant_permissions(["clipboard-read","clipboard-write"])
    image=base64.b64encode(files["pale"]["file"].read_bytes()).decode('ascii')
    page.evaluate("""async (s)=>{
        const data=Uint8Array.from(atob(s),c=>c.charCodeAt(0));
        const item=new ClipboardItem({"image/png":new Blob([data],{type:"image/png"})});
        await navigator.clipboard.write([item])
    }""",image)
    page.keyboard.press("Control+v")
    page.wait_for_function("""()=>document.querySelector("#sheet tbody td")!==null && document.querySelector("#busy").hidden""",timeout=50000)
    h=page.locator('#sheet tbody tr').count()
    before=page.locator('#outputName').input_value()
    if h!=len(files['pale']['rows']) or not before:
        raise RuntimeError("Paste validation failed")
    print("VERIFY clipboard",h,"rows",before)
    with page.expect_file_chooser() as select:
        page.locator("#replace").click()
    select.value.set_files(str(files["merged"]["file"]))
    page.wait_for_function("""()=>document.querySelector('#fileLabel').textContent.includes("merged") && document.querySelector('#busy').hidden""",timeout=50000)
    assert page.locator('#sheet tbody tr').count()==len(files["merged"]["rows"])
    after=page.locator('#outputName').input_value()
    assert after and after!=before
    page.locator('#clearImage').click()
    page.wait_for_selector('#workspace',state='hidden')
    assert page.locator('#sheet td').count()==0 and page.locator('#pick').input_value()==""
    print("VERIFY replace clear OK",after)
    return {"paste":True,"replace":True,"clear":True,"names":[before,after]}

def main():
    from samples import make_fixtures,additional_fixtures,office_fixtures
    specs=[demo()]+make_fixtures(REPORT)+additional_fixtures(REPORT)+office_fixtures(REPORT)
    run_cases(specs,'chromium')
    if (BASE/'.firefox-ready').is_file():
        run_cases(specs,'firefox')

def run_cases(specs,engine):
    global REPORT
    REPORT=BASE/'report'/engine
    REPORT.mkdir(exist_ok=True)
    results=[]
    with offline_chrome(engine) as (page,env,requests):
        faults=visit(page)
        for spec in specs:
            try:
                results.append(test_one(page,spec))
            except Exception as error:
                print("TEST FAILED",spec["name"],str(error)[:700],faults[:3])
                try:
                    page.screenshot(path=str(REPORT/(spec["name"]+"-failure.png")),timeout=7000)
                    print("TEST UI",page.locator('body').inner_text(timeout=3000)[-620:])
                except Exception:
                    pass
                traceback.print_exc()
                results.append(dict(test=spec["name"],error=str(error)[:640]))
                page.reload(wait_until="load",timeout=45000)
        if engine=='chromium' and not any('error' in r for r in results):
            try:
                env['controls']=check_ui(page,specs)
            except Exception as e:
                print('TEST UI ERROR',str(e)[:580])
                traceback.print_exc()
                faults.append(str(e)[:300])
        report=dict(environment=env,requests=len(requests),sha256=hashlib.sha256(package().read_bytes()).hexdigest(),results=results,errors=faults)
        (REPORT/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
        totals=sum((Counter(r.get("counts",{})) for r in results),Counter())
        print("RESULT",engine,json.dumps(dict(totals)),len(results),"cases")
        if faults or requests or any("error" in r for r in results):
            raise RuntimeError(("Browser test failed",faults[:2]))
if __name__=="__main__":
    main()
