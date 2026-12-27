"""Obtain pinned public OCR components on the build host and build the offline app."""
from pathlib import Path
import io, re, json, hashlib, base64, zipfile, tarfile, urllib.request
import onnx
import onnx.helper as H
from onnx import TensorProto as T, numpy_helper
from time import sleep

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / "build"
RES = HERE.parent / ".assets31"
RES.mkdir(exist_ok=True)
OUT.mkdir(exist_ok=True)

def read_url(url):
    if not url.startswith("https://"):
        raise ValueError("HTTPS required")
    for retry in range(3):
        try:
            req = urllib.request.Request(url, headers={"User-Agent":"Offline-Sheet-Build/3.1"})
            with urllib.request.urlopen(req,timeout=70) as f:
                return f.read()
        except OSError:
            if retry == 2:
                raise
            sleep(2+2*retry)

def download_packages():
    wheel="rapidocr_onnxruntime-1.4.4-py3-none-any.whl"
    pkg="onnxruntime-web-1.18.0.tgz"
    meta=json.loads(read_url("https://pypi.org/pypi/rapidocr-onnxruntime/1.4.4/json"))
    wh=next(x for x in meta["urls"] if x["filename"]==wheel)
    if not wh["url"].startswith("https://files.pythonhosted.org/"):
        raise ValueError("wheel host")
    path=RES/wheel
    if not path.exists():
        path.write_bytes(read_url(wh["url"]))
    digest=hashlib.sha256(path.read_bytes()).hexdigest()
    if digest != wh["digests"]["sha256"] or digest!="971d7d5f223a7a808662229df1ef69893809d8457d834e6373d3854bc1782cbf":
        raise ValueError("wheel digest")
    dist=json.loads(read_url("https://registry.npmjs.org/onnxruntime-web/1.18.0"))["dist"]
    ort=RES/pkg
    if not ort.exists():
        ort.write_bytes(read_url("https://registry.npmjs.org/onnxruntime-web/-/"+pkg))
    integrity="sha512-"+base64.b64encode(hashlib.sha512(ort.read_bytes()).digest()).decode()
    if integrity!=dist["integrity"] or integrity!="sha512-o1UKj4ABIj1gmG7ae0RKJ3/GT+3yoF0RRpfDfeoe0huzRW4FDRLfbkDETmdFAvnJEXuYDE0YT+hhkia0352StQ==":
        raise ValueError("runtime digest")
    print("PACKAGE",wheel,digest)
    print("PACKAGE",pkg,integrity)
    return path,ort

def convert(data,rec):
    m=onnx.load_model_from_string(data)
    g=m.graph
    labels=next((x.value for x in m.metadata_props if x.key=="character"),"")
    if rec and len(labels.splitlines())<6000:
        raise ValueError("Missing recognition dictionary")
    const={n.output[0]:numpy_helper.to_array(n.attribute[0].t) for n in g.node if n.op_type=="Constant" and n.attribute and n.attribute[0].HasField("t")}
    print("PACKAGE", "rec" if rec else "det", g.name, m.ir_version, m.opset_import[0].version, len(labels.splitlines()), "operators", sorted(set(n.op_type for n in g.node)))
    m.ir_version=5
    m.opset_import[0].version=10
    for n in g.node:
        if n.op_type=="Resize":
            attrs={x.name:H.get_attribute_value(x) for x in n.attribute}
            if attrs.get("mode",b"nearest")!=b"nearest" or attrs.get("coordinate_transformation_mode",b"asymmetric")!=b"asymmetric" or attrs.get("nearest_mode",b"floor")!=b"floor" or len(n.input)!=3:
                raise ValueError(("unsupported Resize",attrs,len(n.input)))
            del n.attribute[:]
            n.attribute.append(H.make_attribute("mode","nearest"))
            del n.input[1]
        if n.op_type=="Clip":
            for key,idx in zip(("min","max"),n.input[1:]):
                if idx:
                    n.attribute.append(H.make_attribute(key,float(const[idx].item())))
            del n.input[1:]
    used={v for n in g.node for v in n.input}
    for n in list(g.node):
        if n.op_type=="Constant" and n.output[0] not in used:
            g.node.remove(n)
    if rec:
        out=g.output[0].name
        del g.output[:]
        g.node.extend([H.make_node("ArgMax",[out],["ids"],axis=2,keepdims=0),H.make_node("ReduceMax",[out],["scores"],axes=[2],keepdims=0)])
        g.output.extend([H.make_tensor_value_info("scores",T.FLOAT,["batch","seq"]),H.make_tensor_value_info("ids",T.INT64,["batch","seq"])])
    onnx.checker.check_model(m)
    return m.SerializeToString(),labels.encode("utf-8")

def assets():
    wh,rt=download_packages()
    files={}
    with zipfile.ZipFile(wh) as z:
        paths=z.namelist()
        print("PACKAGE", [x for x in paths if ".onnx" in x or "license" in x.lower()])
        for key in ("rec","det"):
            name=next(x for x in paths if x.endswith(key+"_infer.onnx"))
            model,labels=convert(z.read(name),key=="rec")
            files["weights-"+key]=model
            if key=="rec":
                files["dictionary"]=labels
        paddle=read_url("https://raw.githubusercontent.com/PaddlePaddle/PaddleOCR/v2.7.3/LICENSE")
        rapid=read_url("https://raw.githubusercontent.com/RapidAI/RapidOCR/main/LICENSE")
        if b"Apache License" not in paddle or b"Apache License" not in rapid:
            raise ValueError("Model license")
        files["paddle-permission"]=paddle+b"\n\n"+rapid
    with tarfile.open(rt,"r:gz") as z:
        def asset(path):
            return z.extractfile("package/"+path).read()
        runtime=asset("dist/ort.wasm.min.js").decode("utf-8")
        runtime=runtime.replace("//# sourceMappingURL=ort.wasm.min.js.map","").replace("r||=__filename","r||(r=__filename)").replace("i||=__filename","i||(i=__filename)")
        files["wasm-safe"]=asset("dist/ort-wasm.wasm")
        files["wasm-fast"]=asset("dist/ort-wasm-simd.wasm")
        files["ort-permission"]=read_url("https://raw.githubusercontent.com/microsoft/onnxruntime/v1.18.0/LICENSE")
        files["ort-notices"]=read_url("https://raw.githubusercontent.com/microsoft/onnxruntime/v1.18.0/ThirdPartyNotices.txt")
    for key,value in files.items():
        print("PACKAGE",key,len(value),hashlib.sha256(value).hexdigest())
    return runtime,files

def pack():
    runtime,files=assets()
    if not (HERE/"template.html").is_file():
        print("PACKAGE components validated")
        return
    head,foot=(HERE/"template.html").read_text(encoding="utf-8").split("<!--RESOURCES-->")
    texts={"ort-library":runtime,"engine":(HERE/"engine.js").read_text(encoding="utf-8"),"worker-main":(HERE/"worker-main.js").read_text(encoding="utf-8")}
    html=OUT/"图片转Excel跨平台离线版3.1.html"
    with html.open("w",encoding="utf-8",newline="\n") as f:
        f.write(head)
        for key,value in texts.items():
            if "</script" in value.lower():
                raise ValueError(key)
            f.write('<script id="'+key+'" type="text/plain">\n'+value+'\n</script>\n')
        for key,value in files.items():
            f.write('<script id="'+key+'" type="application/octet-stream">'+base64.b64encode(value).decode()+'</script>\n')
        f.write(foot)
    print("PACKAGE HTML",html.stat().st_size,hashlib.sha256(html.read_bytes()).hexdigest())
if __name__=="__main__":
    pack()
