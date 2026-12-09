"""
PrintJi Counter — the two jobs the C# side cannot do alone (one JSON line out, like aifix_cli):

  python counter_cli.py face --in photo.jpg --face-dir <pack>      faces in a picture (YuNet from the face pack)
  python counter_cli.py kb --in file.pdf --out small.pdf --kb 200   a PDF made no bigger than N KB (PyMuPDF)

The base engine has PIL + PyMuPDF only; cv2 lives in the optional face pack (face/deps), loaded only for "face".
"""
import io
import json
import os
import sys
import argparse


def out(d):
    sys.stdout.write(json.dumps(d) + "\n")
    sys.stdout.flush()


def cmd_face(a):
    from PIL import Image, ImageOps
    deps = os.path.join(a.face_dir or "", "deps")
    if os.path.isdir(deps) and deps not in sys.path:
        sys.path.insert(0, deps)
    try:
        import numpy as np
        import cv2
    except Exception as ex:  # the pack is not there
        out({"ok": False, "error": "face pack not installed: " + str(ex)})
        return 2
    model = os.path.join(a.face_dir or "", "yunet.onnx")
    if not os.path.isfile(model):
        out({"ok": False, "error": "yunet.onnx missing"})
        return 2
    img = Image.open(a.src)
    img = ImageOps.exif_transpose(img).convert("RGB")
    w, h = img.size
    # YuNet likes a modest size: scale down, scale the boxes back up
    scale = 1.0
    if max(w, h) > 1600:
        scale = 1600.0 / max(w, h)
        small = img.resize((int(w * scale), int(h * scale)))
    else:
        small = img
    sw, sh = small.size
    bgr = cv2.cvtColor(np.array(small), cv2.COLOR_RGB2BGR)
    det = cv2.FaceDetectorYN.create(model, "", (sw, sh), score_threshold=0.6)
    det.setInputSize((sw, sh))
    _, faces = det.detect(bgr)
    found = []
    if faces is not None:
        for f in faces:
            x, y, fw, fh = [float(v) / scale for v in f[0:4]]
            found.append([round(x), round(y), round(fw), round(fh), round(float(f[14]), 3)])
    found.sort(key=lambda r: -(r[2] * r[3]))
    out({"ok": True, "w": w, "h": h, "faces": found})
    return 0


def cmd_kb(a):
    import fitz
    target = int(a.kb) * 1024
    src = a.src
    # 1) the cheap way: rewrite the file tidily (dead objects out, streams deflated)
    doc = fitz.open(src)
    tidy = doc.tobytes(garbage=4, deflate=True, clean=True)
    doc.close()
    if len(tidy) <= target:
        with open(a.out, "wb") as f:
            f.write(tidy)
        out({"ok": True, "bytes": len(tidy), "raster": False, "fits": True})
        return 0
    # 2) the sure way: every page becomes a JPEG, smaller and softer until it fits — but a small vector PDF (text,
    #    lines) only GROWS as pictures: then the tidied file is the answer, "as small as it goes"
    steps = [(150, 80), (120, 72), (110, 62), (100, 55), (90, 48), (80, 42), (72, 38), (64, 34), (56, 30), (50, 26), (44, 22)]
    best = None
    src_doc = fitz.open(src)
    for dpi, q in steps:
        new = fitz.open()
        for page in src_doc:
            pix = page.get_pixmap(dpi=dpi, colorspace=fitz.csRGB, alpha=False)
            jpg = pix.tobytes("jpeg", jpg_quality=q)
            r = page.rect
            p = new.new_page(width=r.width, height=r.height)
            p.insert_image(r, stream=jpg)
        buf = new.tobytes(garbage=4, deflate=True)
        new.close()
        if best is None or len(buf) < len(best[2]):
            best = (dpi, q, buf)
        if len(buf) <= target:
            break
    src_doc.close()
    dpi, q, buf = best
    raster = len(buf) < len(tidy)
    if not raster:
        buf = tidy
    with open(a.out, "wb") as f:
        f.write(buf)
    out({"ok": True, "bytes": len(buf), "raster": raster, "dpi": dpi if raster else 0, "quality": q if raster else 0, "fits": len(buf) <= target})
    return 0


def main(argv=None):
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    f = sub.add_parser("face")
    f.add_argument("--in", dest="src", required=True)
    f.add_argument("--face-dir", dest="face_dir", required=True)
    k = sub.add_parser("kb")
    k.add_argument("--in", dest="src", required=True)
    k.add_argument("--out", dest="out", required=True)
    k.add_argument("--kb", dest="kb", type=int, required=True)
    a = ap.parse_args(argv)
    try:
        return cmd_face(a) if a.cmd == "face" else cmd_kb(a)
    except Exception as ex:
        out({"ok": False, "error": str(ex)})
        return 1


if __name__ == "__main__":
    sys.exit(main())
