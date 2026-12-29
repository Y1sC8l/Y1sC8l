"""Package a self-contained HTML including bundled dependencies, model and notices."""
import base64,hashlib,io,json,tarfile,urllib.request,zipfile,time,subprocess,sys,re
from pathlib import Path
root=Path('office40')
out=Path('deliverable')
subprocess.run([sys.executable,'qa33/bundle.py','web'],check=True)
base=(out/'ImageDocs-3.3.1.html').read_text('utf-8')
def read(path):return (root/path).read_text(encoding='utf-8-sig')
def get(url):
    for attempt in range(4):
        try:
            with urllib.request.urlopen(url,timeout=55) as response:return response.read()
        except Exception:
            if attempt==3:raise
            time.sleep(attempt+1)
licenses=[]
def package(name,version):
    meta=json.loads(get('https://registry.npmjs.org/'+name+'/'+version))
    data=get('https://registry.npmjs.org/'+name+'/-/'+name+'-'+version+'.tgz')
    expected=meta['dist']['integrity']
    algorithm,digest=expected.split('-',1)
    assert algorithm=='sha512' and base64.b64encode(hashlib.sha512(data).digest()).decode()==digest
    print('PACKAGE',name,version,expected)
    with tarfile.open(fileobj=io.BytesIO(data),mode='r:gz') as tar:
        entries={member.name[8:]:tar.extractfile(member).read() for member in tar if member.isfile() and member.name.startswith('package/')}
    notices=[(key,data) for key,data in entries.items() if re.search(r'(^|/)(LICENSE|NOTICE|COPYING)',key,re.I)]
    licenses.append((name+' '+version+'  https://www.npmjs.com/package/'+name+'\n').encode())
    for path,value in notices:licenses.append(path.encode()+b'\n'+value)
    assert notices,name
    return entries
def tag(id,data):
    return '<script id="'+id+'" type="application/octet-stream">'+base64.b64encode(data).decode()+'</script>\n'
def code(js):
    js=re.sub(r'(?m)^\s*//# sourceMappingURL=[^\n]*$', '',js)
    return '<script>\n'+re.sub(r'(?i)</script',lambda m:r'<\/script',js)+'\n</script>\n'
libs=''
for name,version,filename in [('jszip','3.10.1','dist/jszip.min.js'),('xlsx-js-style','1.2.0','dist/xlsx.bundle.js'),('pdf-lib','1.17.1','dist/pdf-lib.min.js')]:
    lib=package(name,version)
    libs+=code(lib[filename].decode('utf-8-sig'))
pdf=package('pdfjs-dist','4.10.38')
pack=io.BytesIO()
with zipfile.ZipFile(pack,'w',compression=zipfile.ZIP_DEFLATED) as z:
    for key,data in pdf.items():
        if key.startswith(('cmaps/','standard_fonts/')):z.writestr(key,data)
libs+=tag('oPdfFonts',pack.getvalue())+tag('oPdfJs',pdf['legacy/build/pdf.min.mjs'])+tag('oPdfWorker',pdf['legacy/build/pdf.worker.min.mjs'])
from font import build_font
encoded,license_text=build_font(('<script>'+base.split('<script id="dictionary" type="application/octet-stream">')[1].split('</script>')[0]+'</script>').encode(),base)
licenses.append(license_text)
libs+=tag('oLicenses',b'\n\n'.join(licenses))
def patch(needle,after):
    global base
    assert base.count(needle)==1,(needle,base.count(needle))
    base=base.replace(needle,after)
patch("default-src 'none';","default-src 'none'; font-src data: blob:;")
patch('<title>图片转 Excel、文字与 Word · 跨平台离线版 3.3.1</title>','<title>工具包离线版 4.0</title>')
patch('<b>图片转文档</b><span class="version">离线版 3.3.1</span></div>','<b>工具包离线版</b><span class="version">4.0</span></div><button id="oReturn">← 全部工具</button>')
base=base.replace('"WenQuanYi Micro Hei",sans-serif','"WenQuanYi Micro Hei","Desk Han SC",sans-serif').replace('"Noto Serif CJK SC",serif','"Noto Serif CJK SC","Desk Han SC",serif')
fontcss='@font-face{font-family:"Desk Han SC";font-weight:400;font-style:normal;font-display:swap;src:url(data:font/otf;base64,'+encoded+') format("opentype")}'
patch('</head>','<style>'+fontcss+read('office.css')+'</style></head>')
patch('hookView();hookEditor();hookActions();hookDocs();visibility();',read('bridge.js')+'\n hookView();hookEditor();hookActions();hookDocs();visibility();')
# Suspend original document-level shortcuts and file handling when a new tool is visible.
start=base.index('function Application(){',base.index('function WordKit(common,output)'))
a,b=base[:start],base[start:]
b=b.replace("document.addEventListener('","onOriginal('")
b=b.replace("function Application(){","function Application(){\n function onOriginal(type,handler,...opts){document.addEventListener(type,e=>{if(!document.body.classList.contains('oActive'))handler(e)},...opts)}")
base=a+b
extra=read('home.html')+'\n'+libs
for file in ['office-images.js','office-docs.js','desk.js','office-files.js']:
    extra+=code(read(file).replace("'宋体',serif","'宋体','Desk Han SC',serif").replace('"Noto Sans CJK SC",sans-serif','"Noto Sans CJK SC","Desk Han SC",sans-serif'))
patch('</body></html>',extra+'</body></html>')
target=out/'OfficeDesk-4.0.html'
target.write_bytes(base.encode('utf-8'))
print('STANDALONE HTML',target.stat().st_size,hashlib.sha256(target.read_bytes()).hexdigest())
