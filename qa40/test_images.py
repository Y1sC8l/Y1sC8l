"""Exercise image tools on an isolated browser page with generated pixels only."""

def test_images(page, folder):
    import io
    import re
    import zipfile
    from pathlib import Path
    from PIL import Image, ImageChops, ImageDraw, ImageStat

    folder = Path(folder)
    folder.mkdir(exist_ok=True, parents=True)
    rows = Image.new("RGB", (720, 432), (232, 238, 245))
    draw = ImageDraw.Draw(rows)
    draw.rectangle((64, 104, 382, 220), fill=(233, 155, 40))
    draw.rectangle((440, 140, 608, 325), fill=(14, 124, 93))
    draw.text((144, 150), "FICTITIOUS-12345", fill=(41, 50, 100))
    for k in range(96):
        x = 24 + k*7
        draw.line((x, 345, x, 380), fill=(k*2, 45, 240-k*2), width=5)
    original = folder / "office-image-origin.png"
    rows.save(original)
    sheet = Image.new("RGB", rows.size)
    draw = ImageDraw.Draw(sheet)
    for y in range(sheet.height):
        value = 155 + y//6
        draw.line((0, y, sheet.width, y), fill=(value,)*3)
    for i in range(11):
        y = 65+i*29
        for x in range(115, 575, 25):
            draw.rectangle((x, y, x+17, y+10), fill=(52, 46, 44))
    paper = folder / "office-image-page.png"
    sheet.rotate(4, fillcolor=(203,)*3).save(paper)

    def get(name):
        return page.locator("#oi-" + name)

    def load(key, files):
        page.evaluate("k=>Desk.open(k)", key)
        get("files").set_input_files([str(p) for p in files])
        get("canvas").wait_for(state="visible", timeout=15000)
        page.wait_for_function("() => document.querySelector('#oi-canvas').width===720")

    def download(target):
        with page.expect_download(timeout=18000) as pending:
            get("out").click()
        dl = pending.value
        dest = folder / target
        dl.save_as(str(dest))
        return dest, dl.suggested_filename

    def corner(x, y):
        return page.evaluate("""([x,y])=>{
            const g=document.querySelector('#oi-canvas').getContext('2d');
            return [...g.getImageData(x,y,1,1).data]
        }""", [x, y])

    def drag(a, b):
        get("canvas").scroll_into_view_if_needed()
        box = get("canvas").bounding_box()
        def at(p):
            return (box["x"] + box["width"]*p[0]/720, box["y"] + box["height"]*p[1]/432)
        page.mouse.move(*at(a))
        page.mouse.down()
        page.mouse.move(*at(b), steps=6)
        page.mouse.up()

    load("convert", [original, paper])
    get("format").select_option("jpeg")
    get("quality").evaluate("el=>{el.value=70;el.dispatchEvent(new Event('input'))}")
    get("w").fill("360")
    get("prefix").fill("batch")
    path, name = download("office-image-convert.zip")
    assert name.endswith(".zip"), name
    with zipfile.ZipFile(path) as z:
        assert sorted(z.namelist()) == ["batch_001.jpg", "batch_002.jpg"], z.namelist()
        for entry in z.namelist():
            with Image.open(io.BytesIO(z.read(entry))) as im:
                im.load()
                assert im.format == "JPEG" and im.size == (360, 216), (im.format, im.size)
    get("reset").click()
    assert get("out").is_disabled() and get("canvas").is_hidden()
    print("IMAGES convert: 2 valid JPEG images, renamed and resized, ZIP opened")

    load("enhance", [paper])
    get("gray").check()
    get("refresh").click()
    page.wait_for_function("()=>!document.querySelector('#oi-before').disabled")
    msg = get("msg").inner_text()
    num = re.search(r"(-?\d+(?:\.\d+)?)°", msg)
    assert num and abs(float(num.group(1))-4) < .85, msg
    get("before").click()
    assert get("canvas").evaluate("el=>el.width") == 720
    get("before").click()
    path, name = download("office-image-enhance.png")
    with Image.open(path) as im:
        im = im.convert("RGB")
        assert im.width > 720 and im.height > 432, im.size
        assert im.getchannel("R").tobytes() == im.getchannel("B").tobytes()
        light = ImageStat.Stat(im.crop((180, 62, 540, 75))).mean[0]
        assert light >= 225, light
        assert im.convert("L").getextrema()[0] < 100
    print("IMAGES enhance:", msg, "paper luminance", round(light))

    load("redact", [original])
    assert get("out").is_disabled()
    drag((335, 206), (83, 119))
    assert corner(174, 158)==[0,0,0,255]
    get("undo").click()
    assert corner(174, 158)!=[0,0,0,255] and get("out").is_disabled()
    get("redo").click()
    get("mask").select_option("#ffffff")
    drag((448, 151), (574, 252))
    path, name = download("office-image-redacted.png")
    with Image.open(path) as im:
        assert im.format == "PNG" and getattr(im,"n_frames",1) == 1
        assert not im.getexif()
        rgba = im.convert("RGBA")
        assert rgba.crop((90,125,330,201)).getextrema()==((0,0),(0,0),(0,0),(255,255))
        assert rgba.crop((456,160,566,242)).getextrema()==((255,255),)*4
        assert rgba.getpixel((610,351))[:3] == rows.getpixel((610,351))
    print("IMAGES redact: undo, redo, two solid opaque regions, outside pixels intact")

    load("annotate", [original])
    drag((85, 110), (258, 175))
    get("mode").select_option("rect")
    drag((394, 119), (543, 253))
    get("mode").select_option("text")
    get("text").fill("SAMPLE")
    drag((320, 278), (320, 278))
    get("mode").select_option("mosaic")
    drag((183, 323), (543, 383))
    get("undo").click()
    assert "3 " in get("msg").inner_text(), get("msg").inner_text()
    get("redo").click()
    path, name = download("office-image-annotation.png")
    with Image.open(path) as im:
        diff=ImageChops.difference(rows, im.convert("RGB"))
        for region in [(79,107,265,180),(386,108,565,260),(312,275,560,321),(198,349,540,376)]:
            assert diff.crop(region).getbbox(), region
    print("IMAGES annotate: arrow, box, label, mosaic, undo/redo verified")
    return True
