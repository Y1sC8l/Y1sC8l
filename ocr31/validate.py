"""Brand-new Chromium profile in a network namespace. Synthetic fixtures only."""
from pathlib import Path
import contextlib, json, os, platform, socket, shutil, sys, time
from playwright.sync_api import sync_playwright
BASE = Path(__file__).resolve().parent.parent
REPORT = BASE / 'report'
REPORT.mkdir(exist_ok=True)

@contextlib.contextmanager
def offline_chrome():
    mode=os.environ.get("OFFLINE_NET","browser")
    interfaces=[name for idx,name in socket.if_nameindex()]
    if mode=="namespace" and set(interfaces)!={"lo"}:
        raise RuntimeError("Network isolation not established")
    with sync_playwright() as p:
        browser=p.chromium.launch(executable_path=shutil.which("google-chrome"),
                      headless=True,args=["--disable-background-networking","--disable-sync","--no-first-run"])
        ctx=browser.new_context(offline=True,accept_downloads=True,locale='zh-CN',
                     viewport={'width':1440,'height':930},service_workers="block")
        requests=[]
        ctx.on('request',lambda q: requests.append(q.url[:140]) if q.url.startswith(('https:','http:','wss:','ws:')) else None)
        page=ctx.new_page()
        env={'kernel':platform.release(),'arch':platform.machine(),'interfaces':interfaces,'testMode':mode,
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
if __name__=="__main__":
    with offline_chrome() as (page,env,requests):
        print("VERIFY offline browser ready")
