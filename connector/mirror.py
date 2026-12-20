"""One local visual check per process. Optional dependencies live in mirror-env."""
import base64
import hashlib
import html
import io
import json
from pathlib import Path
import re
import sys
import uuid
from urllib.parse import urlsplit

VIEWS = {"desktop": (1440, 900), "mobile": (390, 844)}


def origin(url):
    if not isinstance(url, str) or not re.fullmatch(r"https?://(?:127\.0\.0\.1|localhost)(?::[0-9]{1,5})?(?:[/?#][^\s\\]*)?", url):
        raise ValueError("Použij lokální HTTP(S) adresu localhost nebo 127.0.0.1.")
    parts = urlsplit(url)
    return parts.scheme, parts.hostname, parts.port or (443 if parts.scheme == "https" else 80)


def scenario(args):
    url = args.get("url")
    origin(url)
    steps = args.get("steps", [])
    if not isinstance(steps, list) or len(steps) > 8:
        raise ValueError("Nejvýše osm kroků.")
    for step in steps:
        if (not isinstance(step, dict) or set(step) != {"action", "selector"}
                or step["action"] not in ("click", "visible", "help")
                or not isinstance(step["selector"], str) or not 1 <= len(step["selector"]) <= 240):
            raise ValueError("Krok musí mít action (click, visible, help) a selector.")
    return {"url": url, "steps": steps}


def capture(browser, spec, view, folder):
    from playwright.sync_api import Error
    width, height = VIEWS[view]
    ctx = browser.new_context(viewport=dict(width=width, height=height), is_mobile=view=="mobile",
                              has_touch=view=="mobile", device_scale_factor=1, reduced_motion="reduce",
                              service_workers="block", accept_downloads=False, locale="cs-CZ")
    allowed = origin(spec["url"])
    counts = dict(console=0, javascript=0, http=0, blocked=0, overflow=0)
    def route(request_route):
        req = request_route.request
        try:
            ok = origin(req.url) == allowed and req.method in ("GET", "HEAD")
        except ValueError:
            ok = False
        if ok:
            # Intercept each redirect separately to avoid following it off the local origin.
            try:
                request_route.fulfill(response=request_route.fetch(max_redirects=0, timeout=6000))
            except Error:
                counts["http"] += 1
                request_route.abort()
        else:
            counts["blocked"] += 1
            request_route.abort()

    def inc(key):
        counts[key] += 1

    ctx.route("**/*", route)
    ctx.route_web_socket("**/*", lambda ws: ws.close())
    page = ctx.new_page()
    page.set_default_timeout(2500)
    page.on("console", lambda msg: inc("console") if msg.type == "error" else None)
    page.on("pageerror", lambda _: inc("javascript"))
    page.on("response", lambda r: inc("http") if r.status >= 400 else None)
    ctx.tracing.start(screenshots=True, snapshots=True)
    failed = ""
    stage = "načtení stránky"
    try:
        try:
            page.goto(spec["url"], wait_until="domcontentloaded", timeout=8000)
            for i, step in enumerate(spec["steps"], 1):
                stage = "krok %d · %s" % (i, step["action"])
                element = page.locator(step["selector"])
                if step["action"] == "visible":
                    element.wait_for(state="visible")
                elif step["action"] == "click":
                    element.click()
                else:
                    element.fill("help")
                    element.press("Enter")
            stage = "vykreslení"
            page.wait_for_timeout(300)
            page.wait_for_function("document.fonts.status === 'loaded'")
        except Error:
            failed = stage
        if origin(page.url) != allowed:
            raise ValueError("Stránka opustila povolený lokální původ.")
        counts["overflow"] = page.evaluate("""width => Math.max(0,
            document.documentElement.scrollWidth - Math.min(width, document.documentElement.clientWidth))""", width)
        page.screenshot(path=str(folder / (view+".png")), animations="disabled", caret="hide",
                        mask=[page.locator('input[type=password]')], timeout=5000)
        trace = failed or any(counts.values())
        ctx.tracing.stop(path=str(folder / (view+".zip")) if trace else None)
        return dict(counts, failed=failed, trace=bool(trace))
    finally:
        ctx.close()


def difference(before, after):
    from PIL import Image, ImageChops
    with Image.open(before) as a, Image.open(after) as b:
        a, b = a.convert("RGB"), b.convert("RGB")
    if a.size != b.size:
        raise ValueError("Rozměry snímků se liší.")
    red, green, blue = ImageChops.difference(a, b).split()
    mask = ImageChops.lighter(red, ImageChops.lighter(green, blue)).point(lambda n: 255 if n > 16 else 0)
    marked = b.convert("L").point(lambda n: 12 + n * .30).convert("RGB")
    marked.paste((255, 88, 123), mask=mask)
    buf = io.BytesIO()
    marked.save(buf, "PNG")
    return round(100 * mask.histogram()[255] / (a.width*a.height), 3), buf.getvalue()


def report(folder, base, spec, stats, previous):
    def uri(data):
        return "data:image/png;base64," + base64.b64encode(data).decode()
    labels = {"console":"chyby konzole", "javascript":"výjimky JS", "http":"HTTP chyby",
              "blocked":"blokované požadavky", "overflow":"přesah v px"}
    sections, summary = [], {}
    for view, (w,h) in VIEWS.items():
        current, old = stats[view], previous[view]
        left, right = base/(view+".png"), folder/(view+".png")
        amount, marked = difference(left, right)
        findings = [f"{label} {old[k]} → {current[k]}" for k,label in labels.items() if old[k] or current[k]]
        if old["failed"] or current["failed"]:
            findings.append("Scénář " + (old["failed"] or "OK") + " → " + (current["failed"] or "OK"))
        regressions = [label for k,label in labels.items() if current[k]>old[k]]
        if current["failed"] and current["failed"] != old["failed"]:
            regressions.append(current["failed"])
        summary[view] = {"changed_percent":amount, "checks":findings, "needs_review":current["trace"],
                         "regressions":regressions}
        if current["trace"]:
            summary[view]["trace"] = str(folder / (view+".zip"))
        details = " · ".join(findings) or "Bez zachycených chyb či vodorovného přesahu"
        name = "Mobil" if view=="mobile" else "Desktop"
        sections.append(f'''<section><h2>{name} <small>{w} × {h}</small> <b>{amount:g} % změněno</b></h2>
<p>{html.escape(details)}</p><div class="frame" style="max-width:{w}px">
<img alt="Po úpravě" src="{uri(right.read_bytes())}"><img class="before" alt="Před úpravou" src="{uri(left.read_bytes())}">
<img hidden class="diff" alt="Změněné pixely" src="{uri(marked)}"></div>
<div class="controls">Před<input type="range" aria-label="Podíl původního snímku" value="50">Po
<button type="button" aria-pressed="false">Rozdíly</button></div></section>''')
    page = """<!doctype html><html lang="cs"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'">
<title>Abyssa · Mirror</title><style>
body{background:#0d1016;color:#edf0f9;font:16px/1.5 system-ui;margin:4vw auto;max-width:1440px;padding:0 4vw}
h1{font-size:clamp(34px,5vw,68px);margin:0;letter-spacing:-.05em}small,p{color:#a7b6cc;overflow-wrap:anywhere}
section{border-top:1px solid #374152;margin:36px 0}b,header{color:#76e3c1;font:600 15px monospace}b{margin-left:auto}
h2,.controls{display:flex;align-items:center;gap:12px;flex-wrap:wrap}.frame{position:relative;margin:auto;outline:1px solid #354050}
img{width:100%;display:block}img[hidden]{display:none}.before,.diff{position:absolute;inset:0}.before{clip-path:inset(0 50% 0 0)}
.controls{max-width:680px;margin:18px auto}input{flex:1;min-width:90px;accent-color:#76e3c1}
button{color:inherit;background:#202a38;border:1px solid #51637d;border-radius:6px;padding:10px 16px;cursor:pointer}
button[aria-pressed=true]{color:#ff8da4}</style><header>ABYSSA / MIRROR</header><h1>Kontrola změn</h1>
<p>Posuvník porovnává snímky. Růžová označuje změnu alespoň jednoho barevného kanálu o více než 16 z 255. Změna sama o sobě neznamená chybu.</p>"""
    page += "<p>" + html.escape(urlsplit(spec["url"]).path or "/") + " · " + str(len(spec["steps"])) + " kroků</p>"
    page += "".join(sections) + """<script>
for(const s of document.querySelectorAll('section')){
 const q=x=>s.querySelector(x), slider=q('input'), button=q('button');
 slider.oninput=()=>q('.before').style.clipPath='inset(0 '+(100-slider.value)+'% 0 0)';
 button.onclick=()=>{const show=q('.diff').hidden;q('.diff').hidden=!show;slider.disabled=show;button.setAttribute('aria-pressed',String(show))};
}</script></html>"""
    (folder/"Mirror.html").write_text(page, encoding="utf-8")
    return summary


def run(args, home=None, executable=None):
    from playwright.sync_api import sync_playwright
    project = hashlib.sha256(str(Path.cwd().resolve()).encode()).hexdigest()[:24]
    store = (home or Path.home()/".gothelper"/"mirror") / project
    token = args.get("baseline")
    if "baseline" in args:
        if not isinstance(token,str) or not re.fullmatch("[a-f0-9]{32}", token) or set(args)!={"baseline"}:
            raise ValueError("Pro opakování předej pouze baseline.")
        base = store/token
        if not (base/"baseline.json").is_file():
            raise ValueError("Výchozí snímek v této pracovní složce nenalezen.")
        saved = json.loads((base/"baseline.json").read_text(encoding="utf-8"))
        spec = scenario(saved["spec"])
    else:
        spec = scenario(args)
    ident = uuid.uuid4().hex
    folder = store/ident
    folder.mkdir(mode=0o700, parents=True)
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=executable)
        try:
            stats = {view:capture(browser,spec,view,folder) for view in VIEWS}
        finally:
            browser.close()
    if token is None:
        (folder/"baseline.json").write_text(json.dumps(dict(spec=spec, stats=stats)), encoding="utf-8")
        return {"baseline":ident, "folder":str(folder), "checks":stats}
    checks = report(folder, base, spec, stats, saved["stats"])
    issues = [name+" · "+item for name, result in checks.items() for item in result["regressions"]]
    return {"baseline":token, "report":str(folder/"Mirror.html"), "checks":checks,
            "feedback": ("Prověř zhoršení a po opravě zopakuj kontrolu se stejnou baseline: " + "; ".join(issues))
                        if issues else "Bez nového automatického nálezu. Porovnej vzhled se zadáním."}


if __name__ == "__main__":
    try:
        print(json.dumps(run(json.load(sys.stdin)), ensure_ascii=False))
    except ImportError:
        sys.exit("Chybí Playwright nebo Pillow. Viz connector/README.md.")
    except ValueError as exc:
        sys.exit(str(exc))
    except Exception as exc:
        sys.exit("Mirror: " + type(exc).__name__ + ". Ověř lokální web, Chromium a instalaci Mirror.")
