#!/usr/bin/env python3
"""Генерация картинок через Cloudflare Workers AI (REST /ai/run).

  python3 tools/cf_image.py tools/cf/request.json out/

Заявка: {"name": "...", "model": "@cf/black-forest-labs/flux-1-schnell", "steps": 8,
         "style": "общая приставка к промту", "items": [{"file": "luck", "prompt": "...", "seeds": [1, 2, 3]}]}
Результат: out/<name>/<file>_<seed>.png и out/<name>/report.txt. Токен в журнал не пишется.
"""
import sys, os, json, base64, urllib.request, urllib.error, io, time

def env(*names):
    for n in names:
        v = os.environ.get(n, "").strip()
        if v: return v
    return ""

TOKEN = env("CF_API_TOKEN", "CF_API_TOKEN_ALT1", "CF_API_TOKEN_ALT2", "CF_API_TOKEN_ALT3")
ACC = env("CF_ACCOUNT_ID", "CF_ACCOUNT_ID_ALT1", "CF_ACCOUNT_ID_ALT2")

def multipart(payload, refs):
    """FLUX.2: поля формой, образцы — input_image_0…3 (до 512×512)."""
    b = "----cfimg" + str(int(time.time() * 1000)); parts = []
    for k, v in payload.items():
        parts.append(f'--{b}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode())
    for i, path in enumerate(refs[:4]):
        data = open(path, "rb").read()
        parts.append(f'--{b}\r\nContent-Disposition: form-data; name="input_image_{i}"; filename="r{i}.png"\r\nContent-Type: image/png\r\n\r\n'.encode() + data + b"\r\n")
    parts.append(f"--{b}--\r\n".encode())
    return b"".join(parts), "multipart/form-data; boundary=" + b

def run(model, payload, refs=None):
    url = f"https://api.cloudflare.com/client/v4/accounts/{ACC}/ai/run/{model}"
    if refs is not None: body, ctype = multipart(payload, refs)
    else: body, ctype = json.dumps(payload).encode(), "application/json"
    req = urllib.request.Request(url, data=body, method="POST",
                                 headers={"Authorization": "Bearer " + TOKEN, "Content-Type": ctype})
    with urllib.request.urlopen(req, timeout=180) as r:
        body = r.read(); ct = r.headers.get("Content-Type", "")
    if "json" in ct:
        j = json.loads(body)
        if not j.get("success", True): raise RuntimeError(str(j.get("errors"))[:300])
        res = j.get("result", j)
        img = res.get("image") if isinstance(res, dict) else None
        if not img: raise RuntimeError("нет image в ответе: " + str(list(res.keys()) if isinstance(res, dict) else type(res)))
        return base64.b64decode(img)
    return body   # некоторые модели (SDXL) отдают картинку сразу

def main():
    req = json.load(open(sys.argv[1], encoding="utf-8")); out = os.path.join(sys.argv[2], req["name"])
    os.makedirs(out, exist_ok=True)
    log = []
    if not TOKEN or not ACC:
        log.append("НЕТ СЕКРЕТОВ: token=%s account=%s" % (bool(TOKEN), bool(ACC)))
        open(os.path.join(out, "report.txt"), "w").write("\n".join(log)); print(log[-1]); sys.exit(1)
    model = req.get("model", "@cf/black-forest-labs/flux-1-schnell"); style = req.get("style", "")
    ok = 0
    for it in req["items"]:
        for seed in it.get("seeds", [1]):
            prompt = (style + " " + it["prompt"]).strip()
            p = {"prompt": prompt}
            if req.get("use_seed"): p["seed"] = seed   # flux-1-schnell seed не принимает: варианты и так разные
            if "steps" in req: p["steps"] = req["steps"]
            for extra in ("width", "height", "negative_prompt", "guidance"):  # steps у klein фиксирован
                if extra in req: p[extra] = req[extra]
            name = f"{it['file']}_{seed}"
            for attempt in range(3):
                try:
                    refs = it.get("refs", req.get("refs")) if req.get("multipart") else None
                    data = run(model, p, [os.path.join(os.path.dirname(sys.argv[1]), r) for r in refs] if refs is not None else None)
                    try:
                        from PIL import Image
                        Image.open(io.BytesIO(data)).save(os.path.join(out, name + ".png"))
                    except Exception:
                        open(os.path.join(out, name + ".jpg"), "wb").write(data)
                    ok += 1; log.append("ок   " + name); break
                except urllib.error.HTTPError as e:
                    msg = e.read()[:300].decode("utf-8", "replace")
                    log.append(f"HTTP {e.code} {name}: {msg}")
                    if e.code in (429, 500, 502, 503): time.sleep(10 * (attempt + 1)); continue
                    break
                except Exception as e:
                    log.append(f"ошибка {name}: {e}"); time.sleep(5)
            print(log[-1], flush=True)
    log.append(f"готово: {ok}")
    open(os.path.join(out, "report.txt"), "w", encoding="utf-8").write("\n".join(log))
    if ok == 0: sys.exit(1)

main()
