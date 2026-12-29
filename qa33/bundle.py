"""Re-use the pinned and verified public 3.1 assets. No image processing here."""
from pathlib import Path
import sys,base64,hashlib,urllib.request,shutil,time,re
base=Path(__file__).resolve().parent.parent
out=base/'deliverable'
out.mkdir(exist_ok=True)
# A verified prior bundle supplies the same model resources during UI-only CI.
seed=Path('prior/工具包离线版4.0（跨平台）.html')
if seed.exists():
    data=seed.read_bytes()
    assert hashlib.sha256(data).hexdigest()=='3999de2283fe8311acfb8d2de6ba5efca0ed628b8ac3847cd1f61efd7a3a240e'
    print('Verified reference 4.0 model assets')
else:
    name='ImageToExcel-3.1.html'
    source=base/name
    for attempt in range(3):
        if source.is_file() and hashlib.sha256(source.read_bytes()).hexdigest()=='ffc4afb905d73cdabbe2501fd9812bfe837d40230b9b7623fd5eb83390d8cc59':
            break
        try:
            url='https://github.com/Y1sC8l/Y1sC8l/releases/download/v3.1/'+name
            with urllib.request.urlopen(url,timeout=40) as response,source.open('wb') as sink:
                shutil.copyfileobj(response,sink)
        except Exception:
            time.sleep(1)
    data=source.read_bytes()
    assert hashlib.sha256(data).hexdigest()=='ffc4afb905d73cdabbe2501fd9812bfe837d40230b9b7623fd5eb83390d8cc59'
def segment(key):
    start=data.index(('<script id="'+key+'" type=').encode())
    stop=data.index(b'</script>',start)
    return data[start:stop+9]
if sys.argv[1]=='windows':
    for key,target in [('paddle-permission','LICENSE.txt'),('weights-det','det10.onnx'),('weights-rec','rec10.onnx'),('dictionary','characters.txt')]:
        result=base64.b64decode(segment(key).split(b'>',1)[1].split(b'<')[0],validate=True)
        (base/'work'/target).write_bytes(result)
        print('MODEL',key,len(result),hashlib.sha256(result).hexdigest())
else:
    def read(f):
        return (base/'ocr33'/f).read_text(encoding='utf-8-sig').replace('\r\n','\n').rstrip('\n').encode('utf-8')
    head,tail=read('template.html').split(b'<!--RESOURCES-->')
    target=out/'ImageDocs-3.3.1.html'
    with target.open('wb') as dst:
        dst.write(head)
        dst.write(segment('ort-library')+b'\n')
        for key in ['engine','worker-main']:
            script=read(key+'.js')
            assert b'</script' not in script.lower()
            dst.write(('<script id="'+key+'" type="text/plain">\n').encode()+script+b'\n</script>\n')
        for key in ['dictionary','weights-rec','weights-det','wasm-safe','wasm-fast','ort-permission','ort-notices','paddle-permission']:
            dst.write(segment(key)+b'\n')
        dst.write(tail)
    print('BUILT',target.stat().st_size,hashlib.sha256(target.read_bytes()).hexdigest())
