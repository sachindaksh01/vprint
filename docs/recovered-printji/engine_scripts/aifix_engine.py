"""
PrintJi Design Fix (offline) — makes customer AI-generated JPG/PNG designs PRESS-READY.

The daily problem in every print shop now: customers bring 1024-px AI images (ChatGPT, Canva,
Midjourney) that are the wrong size, ~72-96 DPI at print size, RGB, with NO bleed. This engine:

  1. Sets the exact physical print size (mm) and resamples to the target DPI (Lanczos) with
     print sharpening (unsharp mask) — and gentle denoise for JPG artifacts.
  2. Adds real BLEED: "fill" scales the art to cover trim+bleed and crops (best, no invented
     pixels); "fit"/"stretch" mirror-extend the edges outward — the standard prepress trick.
  3. Exports a print PDF (1:1, image on the bleed box, optional trim crop marks) + a fixed JPG.
  4. Reports the honest quality verdict (effective DPI before/after, scale factor, warnings).

Pure Pillow + reportlab (already in the bundle). CLI (one file per call):
  python aifix_cli.py --in art.jpg --w 90 --h 55 --bleed 3 --dpi 300 --mode fill
                      --out card.pdf --jpg card_fixed.jpg --png preview.png
  -> {"ok":true, "src_px":[1024,1024], "dpi_before":289, "dpi_after":300, ...}
"""
import os

MM_PER_IN = 25.4
MIN_MM, MAX_MM = 5.0, 2000.0
MODES = ("fill", "fit", "stretch")


def _clamp(v, lo, hi, dflt):
    try:
        v = float(v)
    except (TypeError, ValueError):
        return dflt
    return max(lo, min(hi, v))


def _mirror_pad(img, px):
    """Extend an image outward by px on every side by MIRRORING its edges (prepress bleed trick)."""
    from PIL import Image, ImageOps
    if px <= 0:
        return img
    w, h = img.size
    out = Image.new(img.mode, (w + 2 * px, h + 2 * px))
    out.paste(img, (px, px))
    out.paste(ImageOps.flip(img.crop((0, 0, w, px))), (px, 0))                       # top
    out.paste(ImageOps.flip(img.crop((0, h - px, w, h))), (px, h + px))              # bottom
    left = out.crop((px, 0, 2 * px, h + 2 * px))
    out.paste(ImageOps.mirror(left), (0, 0))                                          # left
    right = out.crop((w, 0, w + px, h + 2 * px))
    out.paste(ImageOps.mirror(right), (w + px, 0))                                    # right
    return out


# ─────────────────────────── press CMYK through a real ICC profile ───────────────────────────
#
# Up to engine v30 the CMYK came from the textbook formula (C = 255 − R …). A press profile never sees colour
# that way: opened in CorelDRAW (which shows CMYK through its press profile) greens went teal, navy went grey,
# blues and purples went dull, and a design's "black" printed as 89 % K. CorelDRAW itself converts through an
# ICC profile — so does this now, with the very profile CorelDRAW uses on the PC when it can find it.

_CMYK_PREFERENCE = ("isocoated_v2_eci.icc", "isocoated_v2_300_eci.icc", "coatedfogra39.icc",
                    "japancolor2001coated.icc", "uswebcoatedswop.icc", "rswop.icm")
_CMYK_CACHE = {}
_ABS_AB = [abs(v - 128) for v in range(256)]           # LAB a/b channels carry a +128 offset in Pillow


def _ramp_down(lo, hi):
    """LUT: 255 up to lo, 0 from hi, a straight line between."""
    span = max(1, hi - lo)
    return [255 if v <= lo else (0 if v >= hi else int(round(255 * (hi - v) / span))) for v in range(256)]


def _profile_dirs():
    here = os.path.dirname(os.path.abspath(__file__))
    dirs = [os.path.join(here, "icc"),
            os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "System32", "spool", "drivers", "color")]
    import glob
    for pf in {os.environ.get("ProgramFiles"), os.environ.get("ProgramW6432"), os.environ.get("ProgramFiles(x86)")}:
        if not pf:
            continue
        dirs += sorted(glob.glob(os.path.join(pf, "Corel", "*", "*", "Color")), reverse=True)
        dirs += sorted(glob.glob(os.path.join(pf, "Corel", "*", "Color")), reverse=True)
        dirs += [os.path.join(pf, "Common Files", "Adobe", "Color", "Profiles", "Recommended"),
                 os.path.join(pf, "Common Files", "Adobe", "Color", "Profiles")]
    return [d for d in dirs if os.path.isdir(d)]


def _corel_default():
    """The CMYK profile file and rendering intent CorelDRAW's colour settings name on this PC (newest suite first)."""
    try:
        import glob
        import xml.etree.ElementTree as ET
        appdata = os.environ.get("APPDATA") or ""
        files = sorted(glob.glob(os.path.join(appdata, "Corel", "CorelDRAW Graphics Suite*", "Color", "Settings",
                                              "ColorSettings.xml")), reverse=True)
        for f in files:
            ctx = ET.parse(f).getroot().find("./ColorSettingsDefaults/ColorSettings/ColorContext")
            if ctx is None:
                continue
            for p in ctx.findall("ColorProfile"):
                if p.get("id") == "Cmyk" and (p.text or "").strip():
                    return p.text.strip(), (ctx.findtext("RenderingIntent") or "").strip()
    except Exception:
        pass
    return None, None


class _PressCmyk:
    __slots__ = ("to_cmyk", "to_lab", "proof", "k_lut", "icc", "name", "path")


def _press_cmyk(choice=None):
    """Transforms for the press CMYK profile: RGB→CMYK, RGB→LAB, the CMYK soft proof, and the K-only curve.
    choice = a profile path or file name; otherwise CorelDRAW's default on this PC, then ISO Coated v2 (ECI),
    Coated FOGRA39, Japan Color 2001 Coated, U.S. Web Coated (SWOP) v2, and Windows' own RSWOP.icm."""
    key = choice or ""
    if key in _CMYK_CACHE:
        return _CMYK_CACHE[key]
    from PIL import Image, ImageCms
    index = {}
    for d in _profile_dirs():
        try:
            for f in os.listdir(d):
                low = f.lower()
                if low.endswith((".icc", ".icm")) and low not in index:
                    index[low] = os.path.join(d, f)
        except OSError:
            pass
    intents = {"perceptual": "PERCEPTUAL", "relativecolorimetric": "RELATIVE_COLORIMETRIC",
               "saturation": "SATURATION", "absolutecolorimetric": "ABSOLUTE_COLORIMETRIC"}
    candidates = []
    if choice:
        candidates.append(choice if os.path.isfile(choice) else index.get(os.path.basename(choice).lower()))
    corel_name, corel_intent = _corel_default()
    if corel_name:
        candidates.append(index.get(os.path.basename(corel_name).lower()))
    candidates += [index.get(n) for n in _CMYK_PREFERENCE]

    Intent = getattr(ImageCms, "Intent", None)
    def intent(name):
        return getattr(Intent, name) if Intent is not None else getattr(ImageCms, "INTENT_" + name)
    Flags = getattr(ImageCms, "Flags", None)
    bpc = int(Flags.BLACKPOINTCOMPENSATION) if Flags is not None else ImageCms.FLAGS["BLACKPOINTCOMPENSATION"]

    result = None
    for path in candidates:
        if not path or not os.path.isfile(path):
            continue
        try:
            prof = ImageCms.getOpenProfile(path)
            if prof.profile.xcolor_space.strip().upper() != "CMYK":
                continue
            srgb, lab = ImageCms.createProfile("sRGB"), ImageCms.createProfile("LAB")
            rc = intent("RELATIVE_COLORIMETRIC")
            use_intent = intent(intents.get((corel_intent or "").lower(), "RELATIVE_COLORIMETRIC")) \
                if corel_name and os.path.basename(path).lower() == os.path.basename(corel_name).lower() else rc
            pc = _PressCmyk()
            pc.to_cmyk = ImageCms.buildTransform(srgb, prof, "RGB", "CMYK", use_intent, flags=bpc)
            pc.to_lab = ImageCms.buildTransform(srgb, lab, "RGB", "LAB", rc)
            pc.proof = ImageCms.buildTransform(prof, srgb, "CMYK", "RGB", rc)
            # K-only curve: for every lightness, the K that prints that lightness ON THIS PRESS on its own.
            ramp = Image.new("CMYK", (256, 1))
            ramp.putdata([(0, 0, 0, k) for k in range(256)])
            ls = [p[0] for p in ImageCms.applyTransform(ramp, ImageCms.buildTransform(prof, lab, "CMYK", "LAB", rc)).getdata()]
            lut = []
            for target in range(256):
                if target >= ls[0]:
                    lut.append(0)
                    continue
                if target <= ls[255]:
                    lut.append(255)
                    continue
                k = next(i for i in range(255) if ls[i] >= target >= ls[i + 1])
                step = ls[k] - ls[k + 1]
                lut.append(min(255, int(round(k + ((ls[k] - target) / step if step else 0)))))
            pc.k_lut = lut
            with open(path, "rb") as fh:
                pc.icc = fh.read()
            pc.name = (ImageCms.getProfileDescription(prof) or os.path.basename(path)).strip()
            pc.path = path
            result = pc
            break
        except Exception:
            continue
    _CMYK_CACHE[key] = result
    return result


def _to_cmyk_gcr(img, profile=None, skin_guard=True):
    """RGB → press CMYK through the ICC profile (see _press_cmyk), with the black and grey parts on K alone.

      • Colours go through the profile — the same numbers CorelDRAW makes, so nothing turns dull.
      • Neutral pixels become pure K (C = M = Y = 0): black text, lines and greys never fringe on press. The K is
        taken from the profile's own K-only curve, so a grey prints as light or dark as it looks, and black is
        100 % K. Neutral is judged in LAB, and more loosely the darker a pixel is — an AI image's "black" is
        rarely 0,0,0 (a blue-ish 18,20,28 still counts), while a cream or a dark navy keeps its colour.
      • Soft ramps between the two, so there are no seams.
    Falls back to the old formula only if no CMYK profile exists at all (never on Windows: RSWOP.icm ships with it)."""
    from PIL import Image, ImageChops, ImageCms
    rgb = img.convert("RGB")
    pc = _press_cmyk(profile)
    if pc is None:
        return _to_cmyk_formula(rgb)
    cmyk = ImageCms.applyTransform(rgb, pc.to_cmyk)
    L, a, b = ImageCms.applyTransform(rgb, pc.to_lab).split()
    aa, bb = a.point(_ABS_AB), b.point(_ABS_AB)
    hi, lo = ImageChops.lighter(aa, bb), ImageChops.darker(aa, bb)
    chroma = ImageChops.add(hi, lo.point([int(v * 0.4) for v in range(256)]))   # ≈ √(a²+b²), within 8 %
    vdark_mask = chroma.point(_ramp_down(16, 24))      # L* ≤ 10: a purple- or blue-tinted "black" is still black
    dark_mask = chroma.point(_ramp_down(14, 26))       # L* ≤ 20
    mid_mask = chroma.point(_ramp_down(5, 12))         # L* 40..60
    light_mask = chroma.point(_ramp_down(2, 5))        # L* ≥ 75: only true greys, pastels keep their tint
    vdarkness = L.point(_ramp_down(26, 38))            # 255 at L* ≤ 10, 0 at L* ≥ 15
    darkness = L.point(_ramp_down(51, 102))            # 255 at L* ≤ 20, 0 at L* ≥ 40
    lightness = L.point([255 - v for v in _ramp_down(153, 191)])   # 0 at L* ≤ 60, 255 at L* ≥ 75
    darks = Image.composite(vdark_mask, dark_mask, vdarkness)
    mask = Image.composite(light_mask, Image.composite(darks, mid_mask, darkness), lightness)
    # Skin is never handed to the K-only rule: a lit cheek that happens to read neutral would come
    # back grey and dirty. It keeps the profile's own CMYK, where flesh belongs.
    if skin_guard:
        mask = ImageChops.subtract(mask, _skin_mask(rgb))
    zero = Image.new("L", rgb.size, 0)
    neutral = Image.merge("CMYK", (zero, zero, zero, L.point(pc.k_lut)))
    return Image.composite(neutral, cmyk, mask)


def _to_cmyk_formula(img, neutral_lo=18, neutral_hi=56, color_gcr=0.25):
    """The pre-v31 textbook conversion — kept only as the last resort when no CMYK profile can be opened.

    Two conversions are blended per pixel by how neutral the pixel is (chroma = max−min):
      • NEUTRAL pixels (black text, grey lines): 100% GCR → pure K, C=M=Y=0 — no fringing.
      • COLOURED pixels: classic conversion with only LIGHT black replacement (25% of the
        grey component) — deep colours keep their punch instead of going muddy grey.
    A soft ramp between chroma 18..56 blends the two, so there are no visible seams."""
    from PIL import Image, ImageChops
    rgb = img.convert("RGB")
    r, g, b = rgb.split()
    inv_r, inv_g, inv_b = ImageChops.invert(r), ImageChops.invert(g), ImageChops.invert(b)
    mx = ImageChops.lighter(ImageChops.lighter(r, g), b)   # max(R,G,B)
    mn = ImageChops.darker(ImageChops.darker(r, g), b)     # min(R,G,B)
    chroma = ImageChops.subtract(mx, mn)                    # 0 = perfectly neutral

    # Pure-K branch (for neutrals): K = 255 − max, no CMY at all.
    k_neutral = ImageChops.invert(mx)
    zero = Image.new("L", rgb.size, 0)
    neutral_cmyk = Image.merge("CMYK", (zero, zero, zero, k_neutral))

    # Rich-colour branch: light GCR — replace only a quarter of the grey component with K.
    grey_component = ImageChops.invert(mx)                  # = min(C,M,Y)
    k_col = grey_component.point(lambda v: int(v * color_gcr))
    c = ImageChops.subtract(inv_r, k_col)
    m = ImageChops.subtract(inv_g, k_col)
    y = ImageChops.subtract(inv_b, k_col)
    color_cmyk = Image.merge("CMYK", (c, m, y, k_col))

    span = max(1, neutral_hi - neutral_lo)
    mask = chroma.point(lambda v: 255 if v <= neutral_lo else (0 if v >= neutral_hi else int(255 * (neutral_hi - v) / span)))
    return Image.composite(neutral_cmyk, color_cmyk, mask)


def _load_source(src, page, full_px):
    """Open the source file. PDFs are RENDERED at the exact target resolution with PyMuPDF, so any
    vector text/graphics inside come out razor sharp — no upscaling needed at all. Returns (img, is_pdf)."""
    from PIL import Image, ImageOps
    if str(src).lower().endswith(".pdf"):
        import fitz
        doc = fitz.open(src)
        try:
            pg = doc[max(0, min(int(page or 0), doc.page_count - 1))]
            r = pg.rect
            zoom = max(full_px[0] / max(1.0, r.width), full_px[1] / max(1.0, r.height))
            zoom = max(0.2, min(zoom, 16000 / max(r.width, r.height)))   # sane cap
            pix = pg.get_pixmap(matrix=fitz.Matrix(zoom, zoom), alpha=False)
            return Image.frombytes("RGB", (pix.width, pix.height), pix.samples), True
        finally:
            doc.close()
    img = Image.open(src)
    img = ImageOps.exif_transpose(img)
    if img.mode not in ("RGB", "L"):
        img = img.convert("RGB")
    return img, False


def _autocrop_white(img, thr=246, pad=2):
    """Trim uniform near-white borders (screenshots, designs pasted on white). Refuses to cut more
    than 70% in either direction — a mostly-light design is left untouched."""
    g = img.convert("L").point(lambda v: 255 if v < thr else 0)
    box = g.getbbox()
    if not box:
        return img
    x0, y0, x1, y1 = box
    x0 = max(0, x0 - pad); y0 = max(0, y0 - pad)
    x1 = min(img.size[0], x1 + pad); y1 = min(img.size[1], y1 + pad)
    if x1 - x0 < img.size[0] * 0.3 or y1 - y0 < img.size[1] * 0.3:
        return img
    return img.crop((x0, y0, x1, y1))


# ─────────────────────────── background cutout ───────────────────────────
#
# What a press is really asked for: take the white studio sheet off a product photo, lift a logo off
# the flat colour it was sent on, drop a scanned page onto a clean background. That is a PLAIN background — a white studio sheet, a flat colour, a scanned white page.
# No model is needed for it and none is downloaded: the border of the picture says what the
# background colour is, the pixels that match it AND touch the border are the background, and
# everything else is the subject. A picture whose background is a real scene is left alone and
# says so, instead of eating half the artwork.


def _flood_bg(mask, w, h):
    """Background pixels REACHABLE from the border (scanline flood fill — no recursion, whole runs at a
    time). mask: bytearray of 0/1, 1 = looks like the background colour. Returns a bytearray, 1 = reached."""
    out = bytearray(w * h)
    stack = []
    for x in range(w):
        for y in (0, h - 1):
            if mask[y * w + x]:
                stack.append((x, y))
    for y in range(h):
        for x in (0, w - 1):
            if mask[y * w + x]:
                stack.append((x, y))
    one = b""
    while stack:
        x, y = stack.pop()
        row = y * w
        if out[row + x] or not mask[row + x]:
            continue
        xl = x
        while xl > 0 and mask[row + xl - 1] and not out[row + xl - 1]:
            xl -= 1
        xr = x
        while xr < w - 1 and mask[row + xr + 1] and not out[row + xr + 1]:
            xr += 1
        out[row + xl:row + xr + 1] = one * (xr - xl + 1)
        for ny in (y - 1, y + 1):
            if ny < 0 or ny >= h:
                continue
            nrow = ny * w
            k = nrow + xl
            end = nrow + xr + 1
            while k < end:
                hit = mask.find(1, k, end)      # next run of background on that row
                if hit < 0:
                    break
                if not out[hit]:
                    stack.append((hit - nrow, ny))
                stop = mask.find(0, hit, end)   # skip past this run in one go
                k = stop if stop >= 0 else end
    return out


def _cutout(img, tol=None, work_px=1100):
    """Take a plain background off. Returns (rgba_or_None, info).
    info: {"found": bool, "bg": "#rrggbb", "subject_pct": float, "why": str}"""
    from PIL import Image, ImageFilter, ImageChops, ImageStat

    rgb = img.convert("RGB")
    W, H = rgb.size
    small = rgb.copy()
    small.thumbnail((work_px, work_px), Image.LANCZOS)
    w, h = small.size
    band = max(2, min(w, h) // 40)

    # the background colour: the median of the four border strips (median, so a logo touching one
    # edge cannot drag it), and how uniform those strips are
    strips = [small.crop((0, 0, w, band)), small.crop((0, h - band, w, h)),
              small.crop((0, 0, band, h)), small.crop((w - band, 0, w, h))]

    def median_colour(im):
        px = sorted(im.getdata(), key=lambda c: c[0] * 299 + c[1] * 587 + c[2] * 114)
        return px[len(px) // 2]

    px = []
    for s in strips:
        px.extend(list(s.getdata()))
    px.sort(key=lambda c: c[0] * 299 + c[1] * 587 + c[2] * 114)
    bg = px[len(px) // 2]
    spread = max(ImageStat.Stat(s).stddev[i] for s in strips for i in range(3))
    if spread > 26:
        return None, {"found": False, "why": "the background is not one plain colour"}
    # …and the four sides must agree with EACH OTHER. A photograph of a scene can have a smooth sky
    # along the top and grass along the bottom: each side on its own looks plain, together they are a
    # picture, and cutting it would eat half the artwork.
    med = [median_colour(s) for s in strips]
    apart = max(abs(a[i] - b[i]) for a in med for b in med for i in range(3))
    if apart > 20:
        return None, {"found": False, "why": "the sides of the picture are different colours — that is a scene, not a plain background"}

    # distance from the background colour, per pixel (max over the three channels)
    bg_img = Image.new("RGB", (w, h), bg)
    diff = ImageChops.difference(small, bg_img).convert("RGB").split()
    dist = ImageChops.lighter(ImageChops.lighter(diff[0], diff[1]), diff[2])
    t = int(tol if tol is not None else max(16, min(40, spread * 3 + 14)))
    looks_bg = dist.point(lambda v: 255 if v <= t else 0)

    reach = _flood_bg(bytearray(looks_bg.point(lambda v: 1 if v else 0).tobytes()), w, h)
    bgmask = Image.frombytes("L", (w, h), bytes(bytearray(255 if v else 0 for v in reach)))
    alpha = ImageChops.invert(bgmask)                       # 255 = subject
    alpha = alpha.filter(ImageFilter.MedianFilter(3))        # speckles in either direction
    alpha = alpha.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(3))   # close pinholes

    subject_pct = ImageStat.Stat(alpha).mean[0] / 255 * 100
    if subject_pct < 1.5:
        return None, {"found": False, "why": "almost nothing left after removing that colour"}
    if subject_pct > 97.5:
        return None, {"found": False, "why": "no plain background around the artwork"}

    alpha = alpha.filter(ImageFilter.GaussianBlur(0.8))      # a soft edge, not a staircase
    alpha = alpha.point(lambda v: 0 if v < 40 else (255 if v > 215 else int((v - 40) * 255 / 175)))
    alpha = alpha.resize((W, H), Image.BILINEAR)

    out = rgb.convert("RGBA")
    out.putalpha(alpha)
    return out, {"found": True, "bg": "#%02x%02x%02x" % bg, "tolerance": t,
                 "subject_pct": round(subject_pct, 1), "why": ""}


def _flatten(rgba, colour="#FFFFFF"):
    """Lay a cut-out picture on a solid colour (for JPG / PDF, which hold no transparency)."""
    from PIL import Image
    if rgba.mode != "RGBA":
        return rgba.convert("RGB")
    bg = Image.new("RGBA", rgba.size, colour)
    return Image.alpha_composite(bg, rgba).convert("RGB")


# ─────────────────────────── scan & phone-photo repair ───────────────────────────
#
# What actually walks in the door: a job scanned a few degrees crooked, a photograph of a printed
# sample that moirés the moment it is reprinted, a phone snap of a card taken at an angle, and
# dust off the scanner glass. All four are fixed here before anything else touches the picture,
# because every later step (upscale, sharpen, CMYK) only magnifies them.


def _skew_angle(img, max_deg=8.0, step=0.25):
    """The angle the artwork sits at. Lines of text (or any horizontal structure) line up only when
    the page is straight, and then the row-by-row brightness swings hardest — so the angle whose
    row profile has the biggest variance is the straight one. Squeezing the image to ONE pixel wide
    gives that row profile at C speed, which is what makes a search this brute-force cheap."""
    from PIL import Image, ImageFilter, ImageOps
    g = img.convert("L")
    g.thumbnail((700, 700))
    g = ImageOps.autocontrast(g).filter(ImageFilter.FIND_EDGES)
    h = g.size[1]
    best_a, best_v = 0.0, -1.0
    n = int(round(max_deg / step))
    for i in range(-n, n + 1):
        a = i * step
        r = g.rotate(a, resample=Image.BILINEAR, fillcolor=0) if a else g
        prof = list(r.resize((1, h), Image.BOX).getdata())
        mean = sum(prof) / max(1, len(prof))
        v = sum((p - mean) ** 2 for p in prof)
        if v > best_v:
            best_v, best_a = v, a
    return best_a


def _deskew(img, max_deg=8.0, min_deg=0.15):
    """Straighten a crooked scan. Anything under a sixth of a degree is left alone — re-sampling a
    picture that was already straight only softens it. Returns (image, degrees turned)."""
    from PIL import Image
    a = _skew_angle(img, max_deg=max_deg)
    if abs(a) < min_deg:
        return img, 0.0
    edge = img.convert("RGB").getpixel((0, 0))
    return img.rotate(a, resample=Image.BICUBIC, fillcolor=edge), a


def _descreen(img, strength=0.6):
    """Kill the halftone dots in a scan OF SOMETHING ALREADY PRINTED. Those dots are a second screen;
    printing them through ours is what makes the ugly moiré plaid. A median kills the dot pattern, a
    small blur settles what is left, and an unsharp puts the edges back — so the picture reads sharp
    without carrying the old screen into the new plates."""
    from PIL import ImageFilter
    s = max(0.0, min(1.0, float(strength)))
    if s <= 0:
        return img
    out = img.filter(ImageFilter.MedianFilter(3))
    if s >= 0.5:
        out = out.filter(ImageFilter.GaussianBlur(0.6 + 0.7 * (s - 0.5) * 2))
    return out.filter(ImageFilter.UnsharpMask(radius=1.4, percent=int(70 + 60 * s), threshold=3))


def _dust(img, threshold=14, size=None):
    """Dust and scratches off the scanner glass. A plain median at a radius big enough to swallow a
    speck also swallows thin type — and on a speck that fills most of the window the median IS the
    speck, so nothing is gained. So the specks are FOUND first, and only they are painted over with
    the page around them:
      · closing (grow the light, shrink it back) wipes small DARK specks and keeps lines and type;
      · opening does the same for light scratches on dark;
    where either changed the picture by more than the threshold, that pixel takes the cleaned value.
    Everything else is left untouched. Measured on a dusty 1400 px scan: the speck load drops from
    19.9 to 0.6 while the edge energy of the text stays where it was."""
    from PIL import Image, ImageChops, ImageFilter
    w, h = img.size
    k = int(size or max(3, min(7, (round(min(w, h) / 600) * 2 + 1))))    # odd, 3…7 px with the scan size
    kl = max(3, k - 2)
    rgb = img.convert("RGB")
    ch = rgb.split()
    closed = Image.merge("RGB", [c.filter(ImageFilter.MaxFilter(k)).filter(ImageFilter.MinFilter(k)) for c in ch])
    opened = Image.merge("RGB", [c.filter(ImageFilter.MinFilter(kl)).filter(ImageFilter.MaxFilter(kl)) for c in ch])
    g = rgb.convert("L")
    lut = [0 if v <= threshold else 255 for v in range(256)]
    dark = ImageChops.subtract(closed.convert("L"), g).point(lut).filter(ImageFilter.GaussianBlur(0.6))
    light = ImageChops.subtract(g, opened.convert("L")).point(lut).filter(ImageFilter.GaussianBlur(0.6))
    out = Image.composite(closed, rgb, dark)
    out = Image.composite(opened, out, light)
    return out.convert(img.mode) if img.mode != "RGB" else out


def _doc_quad(img, bg_tol=38):
    """Find the four corners of a document/card photographed against a plainer background.
    The border colour is taken as the background; every pixel far enough from it is the document.
    Returns the corners, or None when the edges are not clean enough to trust."""
    from PIL import Image, ImageChops, ImageFilter
    small = img.convert("RGB").copy()
    small.thumbnail((520, 520))
    w, h = small.size
    edge_px = [small.getpixel((x, 0)) for x in range(0, w, 7)] + \
              [small.getpixel((x, h - 1)) for x in range(0, w, 7)] + \
              [small.getpixel((0, y)) for y in range(0, h, 7)] + \
              [small.getpixel((w - 1, y)) for y in range(0, h, 7)]
    bg = tuple(sum(c[i] for c in edge_px) // len(edge_px) for i in range(3))
    flat = Image.new("RGB", small.size, bg)
    d = ImageChops.difference(small, flat).convert("L")
    mask = d.point([0 if v <= bg_tol else 255 for v in range(256)]).filter(ImageFilter.MedianFilter(5))
    box = mask.getbbox()
    if not box:
        return None
    area = (box[2] - box[0]) * (box[3] - box[1])
    if area < w * h * 0.25 or area > w * h * 0.985:
        return None            # nothing found, or the "document" is the whole frame already
    px = mask.load()
    # the extreme point in each diagonal direction IS a corner of the sheet
    best = {"tl": (1e9, None), "tr": (1e9, None), "bl": (1e9, None), "br": (1e9, None)}
    for y in range(box[1], box[3]):
        for x in range(box[0], box[2]):
            if not px[x, y]:
                continue
            for key, score in (("tl", x + y), ("tr", (w - x) + y), ("bl", x + (h - y)), ("br", (w - x) + (h - y))):
                if score < best[key][0]:
                    best[key] = (score, (x, y))
    if any(v[1] is None for v in best.values()):
        return None
    sx, sy = img.size[0] / w, img.size[1] / h
    return [(best[k][1][0] * sx, best[k][1][1] * sy) for k in ("tl", "tr", "br", "bl")]


def _deperspective(img, min_skew=0.035):
    """Flatten a card or page photographed at an angle. The threshold is deliberately slack: corner
    finding carries a pixel or two of noise, and needlessly re-sampling a scan that was already square
    costs real sharpness, while missing a slight angle costs almost nothing. Returns (image, fixed?)."""
    from PIL import Image
    quad = _doc_quad(img)
    if quad is None:
        return img, False
    (x0, y0), (x1, y1), (x2, y2), (x3, y3) = quad
    w = max(abs(x1 - x0), abs(x2 - x3))
    h = max(abs(y3 - y0), abs(y2 - y1))
    if w < 40 or h < 40:
        return img, False
    # how far off-rectangle is it? compare opposite edges
    skew = (abs((x1 - x0) - (x2 - x3)) + abs((y3 - y0) - (y2 - y1))) / max(w, h)
    if skew < min_skew:
        return img, False
    out_size = (int(round(w)), int(round(h)))
    data = [x0, y0, x3, y3, x2, y2, x1, y1]     # PIL QUAD order: tl, bl, br, tr
    return img.transform(out_size, Image.QUAD, data, resample=Image.BICUBIC), True


def _crisp_k(cmyk_img):
    """Solidify text/line edges on the K plate: near-solid K snaps to 100% (kills the grey anti-alias
    halo → type prints vector-sharp) and faint K speckle in white areas is cleaned. Mid greys untouched."""
    from PIL import Image
    c, m, y, k = cmyk_img.split()

    def curve(v):
        if v >= 235:
            return 255
        if v >= 200:
            return 200 + round((v - 200) * 55 / 35)   # 200..235 → 200..255
        if v <= 10:
            return 0                                   # JPEG speckle in white areas
        return v
    return Image.merge("CMYK", (c, m, y, k.point(curve)))


# ─────────────────────────── press safety: ink limit, rich black, skin ───────────────────────────
#
# The three things that actually cause a reprint once the plates are on the press:
#   • TOO MUCH INK. A four-colour black is 400 % ink; no press can dry that. It sets off on the
#     next sheet, blocks in the stack and never dries in the fold. Every press has a limit
#     (coated ≈ 300 %, uncoated ≈ 270 %, newsprint ≈ 240 %); art from a designer's screen has
#     no idea about it.
#   • BLACK THAT PRINTS GREY. A big black area on K alone looks washed out next to a photo.
#     It needs a colour bed under it — but ONLY on big areas: the same trick under small type
#     needs perfect registration and shows colour fringes the moment the press drifts.
#   • DIRTY FACES. Skin is the one colour every customer checks. The K-only rule that makes
#     text crisp turns a lit cheek muddy the moment it reads as neutral, so skin is kept out
#     of it and off the black plate.


def _imath(expr, **imgs):
    """One spelling of ImageMath for every Pillow (eval is deprecated, gone in 12)."""
    from PIL import ImageMath
    if hasattr(ImageMath, "unsafe_eval"):
        return ImageMath.unsafe_eval(expr, **imgs)
    return ImageMath.eval(expr, **imgs)


def _ramp_up(lo, hi):
    """LUT: 0 up to lo, 255 from hi, a straight line between (the mirror of _ramp_down)."""
    span = max(1, hi - lo)
    return [0 if v <= lo else (255 if v >= hi else int(round(255 * (v - lo) / span))) for v in range(256)]


def _skin_mask(img):
    """Where the picture shows skin. Plain channel arithmetic — warm (R above G above B), light
    enough to be lit skin, and not so saturated that a red logo or a tomato joins in. Blurred at the
    end so whatever we do with it has no cut-out edge. Light, mid and deep skin all register."""
    from PIL import Image, ImageChops, ImageFilter
    r, g, b = img.convert("RGB").split()
    rg = ImageChops.subtract(r, g)                     # warmth
    gb = ImageChops.subtract(g, b)                     # still above blue
    mx = ImageChops.lighter(ImageChops.lighter(r, g), b)
    mn = ImageChops.darker(ImageChops.darker(r, g), b)
    chroma = ImageChops.subtract(mx, mn)
    out = rg.point(_ramp_up(8, 18))
    for part in (gb.point(_ramp_up(2, 8)), mx.point(_ramp_up(90, 110)), chroma.point(_ramp_down(110, 150))):
        out = ImageChops.multiply(out, part)
    return out.filter(ImageFilter.GaussianBlur(1.2))


def _rich_black(cmyk, px_per_mm, under=(60, 40, 40), min_mm=5.0, choke_mm=0.25):
    """Give LARGE solid blacks a CMY bed so they print deep instead of grey — and nothing else.

    "Large" is measured on the paper, not in pixels: only black at least `min_mm` thick in BOTH
    directions (a panel, a big background, a fat bar) gets the bed. Type, rules and thin shapes stay
    on K alone, where registration cannot bite. It used to erode by a fixed 3 px, which at 300 dpi is
    a quarter of a millimetre: a 2.5 mm bar and every bold headline got the bed and would have shown
    colour fringes the moment the press drifted (caught by the harness: black text C60 M40 Y40 K100).

    The big areas are found by an OPENING (shrink by half the size, grow back) done on a coarse grid,
    so a 5 mm reach costs the same at 600 dpi as at 150. The bed is then choked a hair inside the
    black and never leaves it. Returns the image unchanged when there is nothing that big."""
    from PIL import Image, ImageChops, ImageFilter
    c, m, y, k = cmyk.split()
    solid = k.point(lambda v: 255 if v >= 250 else 0)
    if not solid.getbbox():
        return cmyk
    W, H = solid.size
    min_px = max(3.0, float(min_mm) * float(px_per_mm))
    r = 3                                              # the opening's reach on the coarse grid, in cells
    f = max(1, int(round(min_px / (2 * r + 1))))       # (2r+1) whole cells ≈ min_mm on the paper
    small = solid.reduce(f) if f > 1 else solid
    whole = small.point(lambda v: 255 if v >= 250 else 0)      # a cell counts only when it is all black
    core = whole.filter(ImageFilter.MinFilter(2 * r + 1))
    if not core.getbbox():
        return cmyk                                    # only type, rules and thin shapes — K alone
    big = core.filter(ImageFilter.MaxFilter(2 * r + 3))        # grow back (+1 cell for the partial edge cells)
    if f > 1:
        big = big.resize((big.size[0] * f, big.size[1] * f), Image.NEAREST).crop((0, 0, W, H))
    big = ImageChops.multiply(big, solid)                      # never outside the black itself
    choke = max(1, int(round(float(choke_mm) * float(px_per_mm))))
    for _ in range(choke):
        big = big.filter(ImageFilter.MinFilter(3))
    bed = ImageChops.multiply(big.filter(ImageFilter.GaussianBlur(max(0.6, choke * 0.8))), solid)
    beds = []
    for ch, amt in zip((c, m, y), under):
        tint = Image.new("L", cmyk.size, int(round(amt * 255 / 100.0)))
        beds.append(Image.composite(ImageChops.lighter(ch, tint), ch, bed))
    return Image.merge("CMYK", (beds[0], beds[1], beds[2], k))


def _limit_ink(cmyk, limit_pct=300.0):
    """Hold total ink (C+M+Y+K) to the press limit by pulling C, M and Y down TOGETHER — the hue is
    kept (their ratio to each other never changes) and K is never touched, because K carries the
    detail and lifting it would only make the picture lighter. Pixels already inside the limit come
    back bit for bit."""
    from PIL import Image
    lim = max(0.0, min(400.0, float(limit_pct))) * 255.0 / 100.0     # in channel units, 0..1020
    c, m, y, k = cmyk.split()
    s = _imath("float(c)+float(m)+float(y)", c=c, m=m, y=y)
    room = _imath("max(float(L)-float(k),0)", L=Image.new("F", cmyk.size, lim), k=k)
    f = _imath("min(s,room)/max(s,1)", s=s, room=room)
    out = [_imath("convert(float(ch)*f+0.5,'L')", ch=ch, f=f) for ch in (c, m, y)]
    return Image.merge("CMYK", (out[0], out[1], out[2], k))


def _ink_report(cmyk, limit_pct):
    """Heaviest and average total ink, and how much of the sheet is over the limit."""
    from PIL import ImageChops
    c, m, y, k = cmyk.split()
    quarter = ImageChops.add(ImageChops.add(c, m, 2.0), ImageChops.add(y, k, 2.0), 2.0)   # (C+M+Y+K)/4
    hist = quarter.histogram()
    total = max(1, sum(hist))
    thr = int(round(limit_pct * 255.0 / 400.0))
    mean = sum(i * n for i, n in enumerate(hist)) / total
    return {
        "max": round(quarter.getextrema()[1] * 400.0 / 255.0, 1),
        "avg": round(mean * 400.0 / 255.0, 1),
        "over_pct": round(100.0 * sum(hist[thr + 1:]) / total, 2),
    }


def _palette(canvas, n=6, profile=None):
    """Dominant colours of the final artwork with their press CMYK values (for the palette bar)."""
    from PIL import Image
    small = canvas.convert("RGB")
    small.thumbnail((300, 300))
    q = small.quantize(n, method=Image.MEDIANCUT)
    pal = q.getpalette()[:n * 3]
    counts = sorted(q.getcolors(small.size[0] * small.size[1]) or [], reverse=True)
    total = max(1, small.size[0] * small.size[1])
    out = []
    for cnt, idx in counts[:n]:
        r, g, b = pal[idx * 3: idx * 3 + 3]
        c, m, y, k = _to_cmyk_gcr(Image.new("RGB", (1, 1), (r, g, b)), profile).getpixel((0, 0))
        out.append({"hex": "#{:02X}{:02X}{:02X}".format(r, g, b),
                    "c": round(c / 2.55), "m": round(m / 2.55), "y": round(y / 2.55), "k": round(k / 2.55),
                    "share": round(100 * cnt / total)})
    return out


def _stamp_demo(img):
    """Translucent diagonal DEMO watermark on an image export (demo licences only)."""
    import math
    from PIL import Image, ImageDraw, ImageFont
    w, h = img.size
    size = max(22, min(w, h) // 9)
    try:
        font = ImageFont.truetype("arial.ttf", size)
    except Exception:
        font = ImageFont.load_default()
    layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    txt = "PRINTJI — DEMO"
    bb = d.textbbox((0, 0), txt, font=font)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    for i in (-1, 0, 1):
        d.text((w / 2 - tw / 2, h / 2 - th / 2 + i * h / 3.2), txt, font=font, fill=(200, 30, 30, 62))
    layer = layer.rotate(math.degrees(math.atan2(h, w)), resample=Image.BICUBIC, center=(w / 2, h / 2))
    out = img.convert("RGB")
    out.paste(layer, (0, 0), layer)
    return out


def _looks_photo(img):
    """Photograph vs designed graphic — it decides the AI upscale model and whether the colours are
    balanced at all, so it has to be right about the files a press actually gets.

    Counting distinct colours alone was not: a real portrait against a wall carries only ~600 of the
    4096 twelve-bit buckets, so the old "> 2200" test called it artwork and never balanced its colours.
    A photograph is CONTINUOUS TONE — almost no pixel sits in a dead-flat patch — while designed art,
    a text scan or a logo is mostly flat fill. Measured: photos 0.00–0.02 flat / 600–2400 colours;
    logos, text scans, halftone prints and flat art 0.32–0.89 flat / 5–90 colours."""
    from PIL import ImageChops, ImageFilter, ImageStat
    t = img.convert("RGB").copy()
    t.thumbnail((220, 220))
    g = t.convert("L")
    local = ImageChops.difference(g.filter(ImageFilter.MaxFilter(3)), g.filter(ImageFilter.MinFilter(3)))
    flat = ImageStat.Stat(local.point([255 if v < 4 else 0 for v in range(256)])).mean[0] / 255
    t2 = img.convert("RGB").copy()
    t2.thumbnail((160, 160))
    cols = t2.getcolors(160 * 160)
    if cols is None:
        return True
    q = {(c[0] >> 4, c[1] >> 4, c[2] >> 4) for _, c in cols}
    return flat < 0.2 and len(q) > 300


def _photo_mask(base, out_size, tile=48):
    """Where is the PHOTO inside a design? Per-tile distinct-colour density (photos are colour-rich,
    flat art is not) → a soft-edged L mask at out_size: 255 = photographic region, 0 = flat art."""
    from PIL import Image, ImageFilter
    w, h = base.size
    gx = max(1, w // tile)
    gy = max(1, h // tile)
    m = Image.new("L", (gx, gy), 0)
    px = m.load()
    for ty in range(gy):
        for tx in range(gx):
            crop = base.crop((tx * tile, ty * tile, min(w, (tx + 1) * tile), min(h, (ty + 1) * tile)))
            crop.thumbnail((32, 32))
            cols = crop.getcolors(32 * 32)
            if cols is None:
                n = 1024
            else:
                n = len(set((c[0] >> 3, c[1] >> 3, c[2] >> 3) for _, c in cols))
            px[tx, ty] = 255 if n > 160 else 0   # measured: photos 147-376, art 40-145 (15-bit)
    return m.resize(out_size, Image.BILINEAR).filter(ImageFilter.GaussianBlur(out_size[0] / 60.0))


def _run_sr(img, sr_dir, scale_needed=4.0, model="auto", timeout_s=900):
    """TRUE AI upscale via Real-ESRGAN (ncnn-vulkan) — HYBRID pipeline for real print designs.

    Posters are MIXED media: hard text/flat art (best on x4plus-anime) plus photographs
    (destroyed by the anime model — faces turn plastic; best on x4plus). So "auto" runs BOTH
    networks and composites them with a soft photo-region mask: every region gets ITS model.
    Purely-photo or purely-flat images short-circuit to a single pass. The caller then
    downsamples to the exact target = supersampling. Explicit model choices skip the hybrid.

    Returns (image, model_used) or (None, None) — the caller falls back to Lanczos, never breaks."""
    import subprocess
    import tempfile
    from PIL import Image, ImageStat
    exe = os.path.join(sr_dir or "", "realesrgan-ncnn-vulkan.exe")
    if not (sr_dir and os.path.isfile(exe)):
        return None, None

    def has(name):
        return os.path.isfile(os.path.join(sr_dir, "models", name + ".param"))

    def run(name, s=4):
        tmp_in = tempfile.mktemp(suffix=".png")
        tmp_out = tempfile.mktemp(suffix=".png")
        try:
            img.save(tmp_in, "PNG")
            r = subprocess.run([exe, "-i", tmp_in, "-o", tmp_out, "-n", name, "-s", str(s)],
                               capture_output=True, timeout=timeout_s, cwd=sr_dir,
                               creationflags=0x08000000)   # CREATE_NO_WINDOW
            if r.returncode != 0 or not os.path.isfile(tmp_out):
                return None
            out = Image.open(tmp_out)
            out.load()
            return out.convert("RGB")
        except Exception:
            return None
        finally:
            for p in (tmp_in, tmp_out):
                try:
                    os.remove(p)
                except OSError:
                    pass

    if model == "photo" and has("realesrgan-x4plus"):
        return run("realesrgan-x4plus"), "photo (x4plus)"
    if model == "art" and has("realesrgan-x4plus-anime"):
        return run("realesrgan-x4plus-anime"), "art (x4plus-anime)"

    # auto
    if has("realesrgan-x4plus") and has("realesrgan-x4plus-anime"):
        probe = _photo_mask(img, (64, 64))
        photo_share = ImageStat.Stat(probe).mean[0] / 255.0
        if photo_share >= 0.90:
            return run("realesrgan-x4plus"), "photo (x4plus)"
        if photo_share <= 0.03:
            return run("realesrgan-x4plus-anime"), "art (x4plus-anime)"
        art = run("realesrgan-x4plus-anime")
        pho = run("realesrgan-x4plus")
        if art is not None and pho is not None:
            mask = _photo_mask(img, art.size)
            return Image.composite(pho, art, mask), f"hybrid (photo {round(photo_share*100)}% + art)"
        if pho is not None:
            return pho, "photo (x4plus)"
        if art is not None:
            return art, "art (x4plus-anime)"
        return None, None
    if has("realesrgan-x4plus"):
        return run("realesrgan-x4plus"), "photo (x4plus)"
    s = 2 if scale_needed <= 2.0 else 3 if scale_needed <= 3.0 else 4
    if has(f"realesr-animevideov3-x{s}"):
        return run("realesr-animevideov3", s), f"balanced x{s}"
    return None, None


def _levels(img, cutoff=1):
    """Open up dull shadows and highlights WITHOUT touching the colour.

    PIL's autocontrast stretches red, green and blue each on its own, which is a colour change in
    disguise: on a blue-cast phone photo it undid the white balance set a moment earlier and left a
    red cast of the same size the other way (measured: cast +25 → 0 after balancing → −31 after the
    stretch). So the curve is worked out once from the brightness and then applied to all three
    channels — the picture opens up, the colours stay where the balance put them."""
    from PIL import Image
    h = img.convert("L").histogram()
    n = sum(h)
    cut = n * cutoff / 100.0
    lo, hi, acc = 0, 255, 0.0
    for i, v in enumerate(h):
        acc += v
        if acc > cut:
            lo = i
            break
    acc = 0.0
    for i in range(255, -1, -1):
        acc += h[i]
        if acc > cut:
            hi = i
            break
    if hi - lo < 8:                                   # already flat-out (or a blank page): leave it
        return img
    k = 255.0 / (hi - lo)
    lut = [0 if v <= lo else 255 if v >= hi else int(round((v - lo) * k)) for v in range(256)]
    return Image.merge("RGB", [c.point(lut) for c in img.split()])


def _auto_color(img):
    """WhatsApp-photo pick-me-up: grey-world white balance + gentle levels + a touch of
    saturation. Photos only — flat art/logos keep their brand colours untouched."""
    from PIL import Image, ImageOps, ImageEnhance
    if img.mode != "RGB":
        img = img.convert("RGB")
    try:
        # grey-world white balance (capped so it corrects casts, never repaints)
        small = img.resize((64, 64))
        px = list(small.getdata())
        n = len(px)
        rm = sum(p[0] for p in px) / n
        gm = sum(p[1] for p in px) / n
        bm = sum(p[2] for p in px) / n
        grey = (rm + gm + bm) / 3.0
        gains = [max(0.85, min(1.18, grey / max(1.0, c))) for c in (rm, gm, bm)]
        if any(abs(g - 1.0) > 0.02 for g in gains):
            r, g, b = img.split()
            r = r.point(lambda v: min(255, int(v * gains[0])))
            g = g.point(lambda v: min(255, int(v * gains[1])))
            b = b.point(lambda v: min(255, int(v * gains[2])))
            img = Image.merge("RGB", (r, g, b))
        img = _levels(img, cutoff=1)                        # open dull shadows/highlights
        img = ImageEnhance.Color(img).enhance(1.06)         # whisper of saturation
    except Exception:
        pass
    return img


def fix(src, w_mm, h_mm, bleed_mm=3.0, dpi=300, mode="fill",
        sharpen=True, denoise=True, marks=True, out_pdf=None, out_jpg=None, preview_png=None,
        watermark=False, use_sr=False, sr_dir=None, cmyk=False, crisp=True, proof=False,
        compare_png=None, page=0, trim_white=False, sr_model="auto",
        clean=None, auto_color=True, face=False, face_dir=None, cmyk_profile=None,
        ink_limit=300.0, rich_black=True, skin_guard=True,
        deskew=False, descreen=0.0, dust=False, perspective=False,
        cutout=False, cutout_bg=None, sheet=None, sheet_title=None, sheet_note=None):
    """Run the full fix. Returns a result dict (see module docstring)."""
    from PIL import Image, ImageFilter

    w_mm = _clamp(w_mm, MIN_MM, MAX_MM, 90.0)
    h_mm = _clamp(h_mm, MIN_MM, MAX_MM, 55.0)
    bleed_mm = _clamp(bleed_mm, 0.0, 20.0, 3.0)
    dpi = int(_clamp(dpi, 72, 1200, 300))
    mode = mode if mode in MODES else "fill"

    trim_px = (round(w_mm / MM_PER_IN * dpi), round(h_mm / MM_PER_IN * dpi))
    bleed_px = round(bleed_mm / MM_PER_IN * dpi)
    full_px = (trim_px[0] + 2 * bleed_px, trim_px[1] + 2 * bleed_px)

    img, is_pdf = _load_source(src, page, full_px)
    original = img.copy()      # what walked in the door — the "before" of the compare and the sheet
    warnings = []

    # ── repair the source FIRST: every later step (upscale, sharpen, CMYK) only magnifies a
    #    crooked scan, an old halftone screen or a speck of dust. A PDF render has none of these. ──
    repairs = []
    cut_alpha = None       # the subject's transparency, carried through the same geometry as the picture
    res_cut = None
    page_fill = "#FFFFFF"  # what "Fit" puts around the artwork
    if not is_pdf:
        if perspective:
            img, done = _deperspective(img)
            if done:
                repairs.append("squared up")
            else:
                warnings.append("no card or page edges found to square up — left as it is")
        if deskew:
            img, ang = _deskew(img)
            if ang:
                repairs.append(f"straightened {ang:+.1f}°")
        if dust:
            img = _dust(img)
            repairs.append("dust and scratches")
        if descreen and descreen > 0:
            img = _descreen(img, descreen)
            repairs.append("descreened")
        if cutout:
            rgba, cut_info = _cutout(img)
            res_cut = cut_info
            if rgba is not None:
                if cutout_bg and str(cutout_bg).strip().lower() not in ("transparent", "none", ""):
                    img = _flatten(rgba, cutout_bg)
                    page_fill = cutout_bg          # "Fit" lays the art on that colour too, not on white
                    repairs.append("background replaced")
                else:
                    cut_alpha = rgba.split()[3]
                    img = rgba.convert("RGB")
                    repairs.append("background removed")
            else:
                warnings.append("background left as it is — " + cut_info.get("why", "no plain background found"))
    if trim_white:
        img = _autocrop_white(img)
    src_w, src_h = img.size
    orig_w, orig_h = src_w, src_h   # reported to the user — the AI upscale must not hide the true source size

    # NEVER throw resolution away: if the source already exceeds the target DPI, raise the working DPI
    # (up to 600) so the output is at least as large as the original — never smaller.
    if not is_pdf:
        cover = max(full_px[0] / src_w, full_px[1] / src_h)
        if cover < 1.0:
            dpi = min(600, int(dpi / cover))
            trim_px = (round(w_mm / MM_PER_IN * dpi), round(h_mm / MM_PER_IN * dpi))
            bleed_px = round(bleed_mm / MM_PER_IN * dpi)
            full_px = (trim_px[0] + 2 * bleed_px, trim_px[1] + 2 * bleed_px)

    dpi_before = round(min(src_w / (w_mm / MM_PER_IN), src_h / (h_mm / MM_PER_IN)))

    base = img   # post-EXIF/convert, pre-enhancement — used for the before/after compare canvas

    def _lay(src_img, note, fill=None):
        """Place src_img into the trim+bleed geometry (fill/fit/stretch). Same maths for the
        enhanced and the compare canvas, so the two line up pixel-for-pixel in the slider."""
        sw, sh = src_img.size
        sc = max(full_px[0] / sw, full_px[1] / sh)
        if mode == "fill":
            new = (max(1, round(sw * sc)), max(1, round(sh * sc)))
            big = src_img.resize(new, Image.LANCZOS)
            x0 = (new[0] - full_px[0]) // 2
            y0 = (new[1] - full_px[1]) // 2
            out = big.crop((x0, y0, x0 + full_px[0], y0 + full_px[1]))
            if note and max(0.0, 1 - (full_px[0] / new[0]) * (full_px[1] / new[1])) > 0.18:
                warnings.append("aspect ratio differs a lot — noticeable crop (try Fit)")
            return out
        if mode == "stretch":
            body = src_img.resize(trim_px, Image.LANCZOS)
            if note:
                ar_src, ar_dst = sw / sh, trim_px[0] / trim_px[1]
                if abs(ar_src - ar_dst) / ar_dst > 0.03:
                    warnings.append("stretched to size — proportions distorted")
            return _mirror_pad(body, bleed_px)
        # fit
        s = min(trim_px[0] / sw, trim_px[1] / sh)
        new = (max(1, round(sw * s)), max(1, round(sh * s)))
        art = src_img.resize(new, Image.LANCZOS)
        page = Image.new(src_img.mode, trim_px, page_fill if fill is None else fill)
        page.paste(art, ((trim_px[0] - new[0]) // 2, (trim_px[1] - new[1]) // 2))
        if note and (new[0] < trim_px[0] - 2 or new[1] < trim_px[1] - 2):
            warnings.append("image doesn't fill the size — white borders (try Fill)")
        return _mirror_pad(page, bleed_px)

    # clean strength: None → derive from the old denoise flag (compat); 0=off .3=light .6=medium 1=strong
    if clean is None or clean < 0:
        clean = 0.5 if denoise else 0.0
    clean = _clamp(clean, 0.0, 1.0, 0.5)

    enhanced = base
    face_count = 0
    if face and not is_pdf:
        try:
            import face_restore
            enhanced, face_count = face_restore.restore(enhanced, face_dir)
            if face_count == 0:
                warnings.append("no face found — photo processed normally")
        except Exception as fe:
            warnings.append("face restore unavailable: " + str(fe))
    if auto_color and not is_pdf and _looks_photo(enhanced):
        enhanced = _auto_color(enhanced)

    # Strong clean-up: half-size Lanczos KILLS WhatsApp JPEG blocks before any enlargement —
    # the AI (or Lanczos) upscale then rebuilds detail from clean pixels.
    if clean >= 0.9 and not is_pdf and min(enhanced.size) > 700:
        enhanced = enhanced.resize((max(1, enhanced.size[0] // 2), max(1, enhanced.size[1] // 2)), Image.LANCZOS)

    # DO-NO-HARM order: decide the AI upscale FIRST, on the (colour/face-corrected) source.
    #  • Median denoise at low resolution eats thin text strokes — never run it before the AI pass
    #    (the networks denoise better themselves), and never on clean PDF renders.
    #  • If the enlargement needed is small (≤1.6x), plain Lanczos is CLEANER than any AI round-trip.
    need = max(full_px[0] / enhanced.size[0], full_px[1] / enhanced.size[1])
    sr_used = False
    sr_model_used = None
    work = enhanced
    if use_sr and need > 1.4:
        up, used = _run_sr(enhanced, sr_dir, scale_needed=need, model=sr_model)
        if up is not None:
            work = up
            sr_used = True
            sr_model_used = used
        else:
            warnings.append("AI upscaler not available — used the standard resample")
    if not sr_used and clean >= 0.2 and not is_pdf:
        work = work.filter(ImageFilter.MedianFilter(3))    # JPG mosquito-noise clean-up (non-AI path only)
        if clean >= 0.45:
            work = work.filter(ImageFilter.GaussianBlur(0.4))   # medium: settle remaining speckle

    scale = max(full_px[0] / work.size[0], full_px[1] / work.size[1])
    if scale > 4.0:
        warnings.append(f"very low source ({orig_w}x{orig_h}px) — enlarged {scale:.1f}x; expect soft print")
    elif scale > 2.0:
        warnings.append(f"low source — enlarged {scale:.1f}x")

    canvas = _lay(work, note=True)
    if sharpen:
        if sr_used:
            # Fine-detail snap only — NO wide "clarity" pass (it drew visible white halos
            # around headline type on real posters).
            canvas = canvas.filter(ImageFilter.UnsharpMask(radius=1.2, percent=80, threshold=2))
        elif scale > 1.02:
            canvas = canvas.filter(ImageFilter.UnsharpMask(radius=2, percent=120, threshold=2))
    raw_canvas = _lay(original, note=False) if (compare_png or sheet) else None   # the file as it came, same geometry
    canvas_alpha = None
    if cut_alpha is not None:
        a = cut_alpha if cut_alpha.size == work.size else cut_alpha.resize(work.size, Image.BILINEAR)
        canvas_alpha = _lay(a, note=False, fill=0)

    press = _press_cmyk(cmyk_profile) if (cmyk or proof) else None
    res = {
        "ok": True, "mode": mode, "sr": sr_used, "sr_model": sr_model_used, "faces": face_count,
        "cmyk": bool(cmyk), "pdf_src": is_pdf, "page": int(page or 0),
        "src_px": [orig_w, orig_h], "final_px": list(canvas.size),
        "trim_mm": [round(w_mm, 2), round(h_mm, 2)], "bleed_mm": round(bleed_mm, 2),
        "dpi_before": dpi_before, "dpi_after": dpi, "scale": round(scale, 2),
        "palette": _palette(canvas, profile=cmyk_profile),
        "repairs": repairs,
        "warnings": warnings,
    }
    if res_cut is not None:
        res["cutout"] = res_cut
    if canvas_alpha is not None:
        res["transparent"] = True
    if cmyk:
        res["cmyk_profile"] = press.name if press else "formula (no CMYK profile found)"
        if press is None:
            warnings.append("no CMYK colour profile found on this PC — converted with the basic formula")
    # the profile rides inside the file, so Photoshop / CorelDRAW read the numbers in the right colour space
    icc = {"icc_profile": press.icc} if (cmyk and press is not None) else {}

    # ONE press path for every output, so the PDF, the TIFF and the JPG are the same numbers:
    # profile + K-only neutrals (skin excepted) → solid type snapped → a colour bed under big
    # blacks → total ink held to the press limit.
    _pressed = {}

    def to_press(im, key=None):
        if key is not None and key in _pressed:
            return _pressed[key]
        out = _to_cmyk_gcr(im, cmyk_profile, skin_guard=skin_guard)
        if crisp:
            out = _crisp_k(out)
        if rich_black:
            out = _rich_black(out, out.size[0] / (w_mm + 2 * bleed_mm))
        if ink_limit and ink_limit > 0:
            out = _limit_ink(out, ink_limit)
        if key is not None:
            _pressed[key] = out
        return out

    def ink_numbers():
        """What the sheet will actually carry, before and after the limit. Measured on a reduced copy
        so a preview stays instant — the clamp itself always runs at full resolution on the file that
        is written. Solid heavy areas are large, so the reduction barely moves the reading."""
        lim = float(ink_limit) if ink_limit and ink_limit > 0 else 300.0
        probe = canvas.copy()
        probe.thumbnail((1600, 1600))
        before = _to_cmyk_gcr(probe, cmyk_profile, skin_guard=skin_guard)
        if crisp:
            before = _crisp_k(before)
        if rich_black:
            before = _rich_black(before, before.size[0] / (w_mm + 2 * bleed_mm))
        after = _limit_ink(before, lim) if (ink_limit and ink_limit > 0) else before
        res["ink_before"] = _ink_report(before, lim)
        res["ink"] = _ink_report(after, lim)
        res["ink_limit"] = round(float(ink_limit or 0), 1)
        over = res["ink_before"]["over_pct"]
        if ink_limit and ink_limit > 0 and over > 0.05:
            warnings.append(
                f"{over:.1f}% of the artwork was over the {ink_limit:.0f}% ink limit "
                f"(heaviest {res['ink_before']['max']:.0f}%) — brought down to {res['ink']['max']:.0f}%")

    def _with_alpha(im):
        """The cut-out subject on transparency (PNG / TIFF only)."""
        out = im.convert("RGBA")
        out.putalpha(canvas_alpha)
        return out

    if out_jpg:
        marked = bool(watermark)
        img_out = _stamp_demo(canvas) if watermark else canvas
        lower = str(out_jpg).lower()
        if canvas_alpha is not None and not lower.endswith((".png", ".tif", ".tiff")):
            warnings.append("a JPG cannot hold transparency — the cut-out was laid on white (choose PNG or TIFF to keep it)")
        if lower.endswith(".png"):
            if cmyk:
                warnings.append("PNG cannot hold CMYK — the PNG stays RGB (choose TIFF or PDF for the CMYK file)")
            (_with_alpha(img_out) if canvas_alpha is not None else img_out).save(out_jpg, "PNG", dpi=(dpi, dpi))
        elif lower.endswith((".tif", ".tiff")) and canvas_alpha is not None and not cmyk:
            _with_alpha(img_out).save(out_jpg, "TIFF", compression="tiff_lzw", dpi=(dpi, dpi))
        elif lower.endswith((".tif", ".tiff")):
            # The press-quality export: LOSSLESS, every pixel kept, proper CMYK container.
            if cmyk:
                to_press(img_out, None if marked else "canvas").save(
                    out_jpg, "TIFF", compression="tiff_lzw", dpi=(dpi, dpi), **icc)
            else:
                img_out.save(out_jpg, "TIFF", compression="tiff_lzw", dpi=(dpi, dpi))
        else:
            if cmyk:
                to_press(img_out, None if marked else "canvas").save(
                    out_jpg, "JPEG", quality=95, dpi=(dpi, dpi), subsampling=0, **icc)
            else:
                img_out.save(out_jpg, "JPEG", quality=95, dpi=(dpi, dpi), subsampling=0)
        res["jpg"] = out_jpg
    if out_pdf:
        # (The app stamps demo PDFs itself, after generation — the engine only converts.)
        if canvas_alpha is not None:
            warnings.append("a print PDF cannot hold transparency — the cut-out was laid on white")
        pdf_img = to_press(canvas, "canvas") if cmyk else canvas
        _write_pdf(pdf_img, w_mm, h_mm, bleed_mm, marks, out_pdf, dpi)
        res["pdf"] = out_pdf
    if cmyk:
        ink_numbers()   # the press numbers are reported on every run, export or preview
    shown = _checkers(canvas, canvas_alpha) if canvas_alpha is not None else canvas
    if preview_png:
        _write_preview(shown, w_mm, h_mm, bleed_mm, preview_png, proof=proof, profile=cmyk_profile)
        res["preview"] = preview_png
    if compare_png and raw_canvas is not None:
        _write_preview(raw_canvas, w_mm, h_mm, bleed_mm, compare_png, proof=proof, profile=cmyk_profile)
        res["compare"] = compare_png
    if sheet and raw_canvas is not None:
        try:
            _sheet(raw_canvas, shown, res, sheet, title=sheet_title, note=sheet_note,
                   src_name=os.path.basename(str(src)))
            res["sheet"] = sheet
        except Exception as se:
            warnings.append("before/after sheet not written: " + str(se))
    return res


def _write_pdf(canvas_img, w_mm, h_mm, bleed_mm, marks, out_pdf, dpi):
    """1:1 print PDF: image laid on the bleed box; trim crop marks in a small slug area around it."""
    from reportlab.pdfgen import canvas as rl
    from reportlab.lib.units import mm
    import io

    slug = 6.0 if marks else 0.0                       # room OUTSIDE the bleed for the marks
    page_w = (w_mm + 2 * bleed_mm + 2 * slug) * mm
    page_h = (h_mm + 2 * bleed_mm + 2 * slug) * mm
    c = rl.Canvas(out_pdf, pagesize=(page_w, page_h))

    buf = io.BytesIO()
    canvas_img.save(buf, "JPEG", quality=95, dpi=(dpi, dpi), subsampling=0)
    buf.seek(0)
    from reportlab.lib.utils import ImageReader
    c.drawImage(ImageReader(buf), slug * mm, slug * mm,
                width=(w_mm + 2 * bleed_mm) * mm, height=(h_mm + 2 * bleed_mm) * mm)

    if marks:
        c.setLineWidth(0.5)
        c.setStrokeColorRGB(0, 0, 0)
        off, ln = 1.5, 4.0                             # mm from trim corner, mark length
        L = (slug + bleed_mm) * mm
        R = (slug + bleed_mm + w_mm) * mm
        B = (slug + bleed_mm) * mm
        T = (slug + bleed_mm + h_mm) * mm
        for x, dx in ((L, -1), (R, 1)):
            for y, dy in ((B, -1), (T, 1)):
                c.line(x + dx * off * mm, y, x + dx * (off + ln) * mm, y)
                c.line(x, y + dy * off * mm, x, y + dy * (off + ln) * mm)
    c.showPage()
    c.save()


def _checkers(img, alpha, square=18):
    """A cut-out shown the way everyone knows transparency: on a light checkerboard."""
    from PIL import Image, ImageDraw
    board = Image.new("RGB", img.size, "#FFFFFF")
    d = ImageDraw.Draw(board)
    for y in range(0, img.size[1], square):
        for x in range(0, img.size[0], square):
            if ((x // square) + (y // square)) % 2:
                d.rectangle([x, y, x + square - 1, y + square - 1], fill="#E6E9EE")
    out = img.convert("RGB").copy()
    return Image.composite(out, board, alpha)


def _sheet(before_img, after_img, res, out_path, title=None, note=None, src_name=""):
    """The one page a shop hands across the counter: the file as it came, the press-ready file beside
    it, and — in plain words — the size, the resolution and everything that was fixed. Written as a PDF;
    a .jpg / .png path gets the same page rendered as a picture (easy to send on WhatsApp)."""
    import datetime
    import io
    import tempfile
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.units import mm
    from reportlab.lib.utils import ImageReader, simpleSplit
    from reportlab.pdfgen import canvas as rl

    lower = str(out_path).lower()
    as_image = lower.endswith((".jpg", ".jpeg", ".png"))
    pdf_path = out_path
    if as_image:
        pdf_path = os.path.join(tempfile.gettempdir(), "sunder_sheet_%d.pdf" % abs(hash(out_path)))

    INK, MUTED, LINE, WARN = (0.12, 0.16, 0.24), (0.42, 0.47, 0.56), (0.85, 0.88, 0.93), (0.54, 0.35, 0.0)
    W, H = A4
    m = 14 * mm
    c = rl.Canvas(pdf_path, pagesize=A4)
    y = H - m

    c.setFillColorRGB(*INK)
    c.setFont("Helvetica-Bold", 15)
    c.drawString(m, y - 12, title or "Before & after — print check")
    c.setFont("Helvetica", 9)
    c.setFillColorRGB(*MUTED)
    c.drawRightString(W - m, y - 11, datetime.datetime.now().strftime("%d %b %Y, %I:%M %p"))
    y -= 20
    if src_name:
        c.setFont("Helvetica", 9.5)
        c.drawString(m, y - 10, src_name)
        y -= 14
    c.setStrokeColorRGB(*LINE)
    c.setLineWidth(0.7)
    c.line(m, y - 6, W - m, y - 6)
    y -= 18

    # ── the two pictures, same geometry, same width ──
    gap = 8 * mm
    box_w = (W - 2 * m - gap) / 2
    box_h = 92 * mm
    used_h = 0
    for i, (img, cap) in enumerate(((before_img, "BEFORE — the file as it came"),
                                    (after_img, "AFTER — press-ready"))):
        x = m + i * (box_w + gap)
        c.setFont("Helvetica-Bold", 8)
        c.setFillColorRGB(*(MUTED if i == 0 else (0.07, 0.33, 0.8)))
        c.drawString(x, y - 8, cap)
        shown = img.convert("RGB")
        if max(shown.size) > 1400:
            f = 1400 / max(shown.size)
            shown = shown.resize((max(1, round(shown.size[0] * f)), max(1, round(shown.size[1] * f))))
        iw, ih = shown.size
        sc = min(box_w / iw, box_h / ih)
        dw, dh = iw * sc, ih * sc
        buf = io.BytesIO()
        shown.save(buf, "JPEG", quality=92)
        buf.seek(0)
        ix, iy = x + (box_w - dw) / 2, y - 14 - dh
        c.drawImage(ImageReader(buf), ix, iy, dw, dh)
        c.setStrokeColorRGB(*LINE)
        c.rect(ix, iy, dw, dh, stroke=1, fill=0)
        used_h = max(used_h, dh)
    y -= 14 + used_h + 14        # only as much page as the two pictures really took

    # ── the numbers, in two columns ──
    trim = res.get("trim_mm") or [0, 0]
    src_px = res.get("src_px") or [0, 0]
    fin_px = res.get("final_px") or [0, 0]
    facts = [("Print size", "%g × %g mm  +  %g mm bleed" % (trim[0], trim[1], res.get("bleed_mm", 0))),
             ("The file as it came", "%d × %d px  ·  %d dpi at this size" % (src_px[0], src_px[1], res.get("dpi_before", 0))),
             ("Press-ready file", "%d × %d px  ·  %d dpi" % (fin_px[0], fin_px[1], res.get("dpi_after", 0)))]
    if res.get("scale", 0) and res["scale"] > 1.02:
        facts.append(("Enlarged", "%.1f×%s" % (res["scale"], "  (AI upscale)" if res.get("sr") else "")))
    facts.append(("Colour", ("CMYK — " + str(res.get("cmyk_profile", ""))) if res.get("cmyk") else "RGB (screen colours)"))
    ink = res.get("ink") or {}
    if ink:
        facts.append(("Ink on the sheet", "heaviest %.0f%% of the %.0f%% limit" % (ink.get("max", 0), res.get("ink_limit", 300) or 300)))
    c.setFont("Helvetica", 9.5)
    col_w = (W - 2 * m) / 2
    for i, (k, v) in enumerate(facts):
        cx = m + (i % 2) * col_w
        cy = y - (i // 2) * 13
        c.setFillColorRGB(*MUTED)
        c.drawString(cx, cy, k)
        c.setFillColorRGB(*INK)
        c.drawString(cx + 38 * mm, cy, v)
    y -= ((len(facts) + 1) // 2) * 13 + 10

    # ── what was fixed, in words ──
    done = list(res.get("repairs") or [])
    if res.get("sr"):
        done.append("enlarged with the AI upscaler")
    if res.get("faces"):
        done.append("%d face(s) restored" % res["faces"])
    if res.get("cmyk"):
        done.append("converted to press CMYK")
    if res.get("ink_limit") and ink and res.get("ink_before", {}).get("max", 0) > ink.get("max", 0) + 0.5:
        done.append("total ink brought down to the press limit")
    done.append("bleed added and the trim marked" if res.get("bleed_mm") else "laid out to the exact size")
    if done:
        c.setFillColorRGB(*INK)
        c.setFont("Helvetica-Bold", 9.5)
        c.drawString(m, y, "What was fixed")
        y -= 13
        c.setFont("Helvetica", 9.5)
        for part in simpleSplit(" · ".join(done), "Helvetica", 9.5, W - 2 * m):
            c.drawString(m, y, part)
            y -= 12
        y -= 4

    warn = [w for w in (res.get("warnings") or [])]
    if warn:
        c.setFillColorRGB(*WARN)
        c.setFont("Helvetica-Bold", 9.5)
        c.drawString(m, y, "Worth knowing")
        y -= 13
        c.setFont("Helvetica", 9.5)
        for w in warn[:4]:
            for part in simpleSplit("• " + w, "Helvetica", 9.5, W - 2 * m):
                c.drawString(m, y, part)
                y -= 12

    c.setStrokeColorRGB(*LINE)
    c.line(m, m + 14, W - m, m + 14)
    c.setFillColorRGB(*MUTED)
    c.setFont("Helvetica", 8.5)
    c.drawString(m, m + 4, note or "Checked and prepared before printing.")
    c.showPage()
    c.save()

    if as_image:
        import fitz
        doc = fitz.open(pdf_path)
        try:
            pix = doc[0].get_pixmap(matrix=fitz.Matrix(150 / 72, 150 / 72), alpha=False)
            pix.save(out_path)
        finally:
            doc.close()
        try:
            os.remove(pdf_path)
        except OSError:
            pass
    return out_path


def _write_preview(canvas_img, w_mm, h_mm, bleed_mm, out_png, max_px=1500, proof=False, profile=None):
    """Screen preview with prepress guides: the BLEED band is dimmed (so the customer SEES what the
    guillotine trims away) and outlined with a dotted red box; the TRIM line is dashed red.
    proof=True soft-proofs the CMYK conversion — the preview shows what the PRINT will look like."""
    from PIL import Image, ImageDraw
    img = canvas_img.copy()
    if proof:
        if max(img.size) > max_px * 2:   # the proof only has to be as big as the preview
            f = (max_px * 2) / max(img.size)
            img = img.resize((max(1, round(img.size[0] * f)), max(1, round(img.size[1] * f))))
        press = _press_cmyk(profile)
        cmyk = _to_cmyk_gcr(img, profile)
        if press is not None:
            from PIL import ImageCms
            img = ImageCms.applyTransform(cmyk, press.proof)   # what the press profile says the ink looks like
        else:
            img = cmyk.convert("RGB")
    if img.mode != "RGB":
        img = img.convert("RGB")
    if max(img.size) > max_px:
        f = max_px / max(img.size)
        img = img.resize((max(1, round(img.size[0] * f)), max(1, round(img.size[1] * f))))
    fw, fh = img.size
    bx = round(bleed_mm / (w_mm + 2 * bleed_mm) * fw)
    by = round(bleed_mm / (h_mm + 2 * bleed_mm) * fh)

    has_bleed = bx > 2 or by > 2
    if has_bleed:
        # dim everything OUTSIDE the trim — the bleed band is clearly "cut away"
        mask = Image.new("L", (fw, fh), 92)
        ImageDraw.Draw(mask).rectangle([bx, by, fw - bx, fh - by], fill=0)
        dark = img.point(lambda v: int(v * 0.55))
        img = Image.composite(dark, img, mask)

    d = ImageDraw.Draw(img)

    def dash(x1, y1, x2, y2, seg, gap, colour):
        pos = 0
        if y1 == y2:
            while x1 + pos < x2:
                d.line([(x1 + pos, y1), (min(x2, x1 + pos + seg), y2)], fill=colour, width=2)
                pos += seg + gap
        else:
            while y1 + pos < y2:
                d.line([(x1, y1 + pos), (x2, min(y2, y1 + pos + seg))], fill=colour, width=2)
                pos += seg + gap

    def dash_rect(x1, y1, x2, y2, seg, gap, colour):
        dash(x1, y1, x2, y1, seg, gap, colour)
        dash(x1, y2, x2, y2, seg, gap, colour)
        dash(x1, y1, x1, y2, seg, gap, colour)
        dash(x2, y1, x2, y2, seg, gap, colour)

    RED = (230, 30, 30)
    dash_rect(bx, by, fw - bx, fh - by, 9, 6, RED)          # TRIM — dashed red
    if has_bleed:
        dash_rect(1, 1, fw - 2, fh - 2, 3, 5, RED)          # BLEED edge — dotted red box
    img.save(out_png, "PNG")
