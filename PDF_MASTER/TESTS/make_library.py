"""Builds the Curves test library: one PDF per feature the analysis and conversion must handle.

Dev tool only (needs PyMuPDF, which Vprint does not ship). Fonts come from this PC
(C:/Windows/Fonts and Ghostscript's URW fonts), so the PDFs are generated locally and
never committed: font licences do not allow redistributing them.

    python PDF_MASTER/TESTS/make_library.py <out-dir>
"""
import os
import sys
import zlib

import fitz  # PyMuPDF

OUT = sys.argv[1] if len(sys.argv) > 1 else "pdf-library"
os.makedirs(OUT, exist_ok=True)
WIN = "C:/Windows/Fonts/"
A4 = fitz.paper_rect("a4")


def font(path):
    return path if os.path.exists(path) else None


def save(doc, name):
    doc.save(os.path.join(OUT, name), garbage=3, deflate=True)
    print("wrote", name)


# 1 — embedded TrueType, bold, sizes, rotation, spacing, stroke / invisible render modes
doc = fitz.open()
p = doc.new_page(width=A4.width, height=A4.height)
p.insert_font(fontname="ar", fontfile=WIN + "arial.ttf")
p.insert_font(fontname="arb", fontfile=WIN + "arialbd.ttf")
p.insert_font(fontname="geo", fontfile=WIN + "georgia.ttf")
p.insert_text((50, 80), "Arial 24 pt - Vprint test", fontname="ar", fontsize=24)
p.insert_text((50, 120), "Arial Bold 18 pt", fontname="arb", fontsize=18, color=(0.8, 0, 0))
p.insert_text((50, 160), "Georgia 14 pt serif", fontname="geo", fontsize=14, color=(0, 0, 0.6))
p.insert_text((300, 400), "Rotated 90", fontname="ar", fontsize=20, rotate=90)
p.insert_text((50, 220), "Outline only (stroke)", fontname="arb", fontsize=28, render_mode=1, color=(0, 0.5, 0), border_width=0.03)
p.insert_text((50, 270), "Fill + stroke", fontname="arb", fontsize=28, render_mode=2, color=(0, 0, 0), fill=(1, 0.8, 0))
p.insert_text((50, 320), "Invisible text (OCR layer)", fontname="ar", fontsize=12, render_mode=3)
p.insert_text((50, 700), "6 pt small print at the foot of the page", fontname="ar", fontsize=6)
save(doc, "01_truetype_fonts.pdf")

# 2 — OpenType CFF (.otf)
otf = [f for f in os.listdir(WIN) if f.lower().endswith(".otf")]
if otf:
    doc = fitz.open()
    p = doc.new_page(width=A4.width, height=A4.height)
    p.insert_font(fontname="otf", fontfile=WIN + otf[0])
    p.insert_text((50, 100), "OpenType CFF font 0123", fontname="otf", fontsize=30)
    save(doc, "02_opentype_cff.pdf")

# 3 — Hindi (Devanagari), shaped with HarfBuzz through a Story
nirmala = font(WIN + "Nirmala.ttf") or font(WIN + "NIRMALA.TTF")
if nirmala:
    doc = fitz.open()
    p = doc.new_page(width=A4.width, height=A4.height)
    css = "@font-face {font-family: nm; src: url(%s);} * {font-family: nm;}" % nirmala.replace("\\", "/")
    arch = fitz.Archive(os.path.dirname(nirmala))
    html = "<p style='font-size:28px'>नमस्ते विप्रिंट — शादी का कार्ड</p><p style='font-size:18px'>श्री गणेशाय नमः । क्षत्रिय, द्वार, प्रिंटिंग प्रेस</p>"
    p.insert_htmlbox(fitz.Rect(40, 40, 550, 400), html, css=css, archive=arch)
    save(doc, "03_hindi_devanagari.pdf")

# 4 — fonts that are not embedded (Base-14 Helvetica + a "premium" brand font reference)
doc = fitz.open()
p = doc.new_page(width=A4.width, height=A4.height)
p.insert_text((50, 100), "Helvetica, not embedded", fontname="helv", fontsize=24)
p.insert_font(fontname="brand", fontfile=WIN + "arial.ttf")
p.insert_text((50, 160), "Premium brand font, missing", fontname="brand", fontsize=24)
for xref in range(1, doc.xref_length()):
    o = doc.xref_object(xref)
    if "/FontDescriptor" in o and "/FontFile2" in o:
        k = doc.xref_get_key(xref, "FontFile2")
        doc.xref_set_key(xref, "FontFile2", "null")
        doc.xref_set_key(xref, "FontName", "/BrandSerif-Black")
    if "/BaseFont" in o and "Arial" in o:
        doc.xref_set_key(xref, "BaseFont", "/BrandSerif-Black")
save(doc, "04_missing_fonts.pdf")


# 5..9 — hand-written PDF objects for colour, shading, transparency, clipping and images
def raw_pdf(name, w, h, content, resources, extra=()):
    """`extra` = list of (obj_num, body) for objects 5+; 1=catalog 2=pages 3=page 4=content."""
    objs = {1: b"<< /Type /Catalog /Pages 2 0 R >>",
            2: b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            3: (b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 %d %d] /TrimBox [9 9 %d %d] /BleedBox [0 0 %d %d] /Resources %s /Contents 4 0 R >>"
                % (w, h, w - 9, h - 9, w, h, resources.encode())),
            4: b"<< /Length %d >>\nstream\n" % len(content) + content + b"\nendstream"}
    for n, body in extra:
        objs[n] = body
    out = bytearray(b"%PDF-1.6\n%\xe2\xe3\xcf\xd3\n")
    offs = {}
    for n in sorted(objs):
        offs[n] = len(out)
        out += b"%d 0 obj\n" % n + objs[n] + b"\nendobj\n"
    x = len(out)
    out += b"xref\n0 %d\n0000000000 65535 f \n" % (max(objs) + 1)
    for n in range(1, max(objs) + 1):
        out += b"%010d 00000 n \n" % offs[n] if n in offs else b"0000000000 65535 f \n"
    out += b"trailer\n<< /Size %d /Root 1 0 R >>\nstartxref\n%d\n%%%%EOF\n" % (max(objs) + 1, x)
    open(os.path.join(OUT, name), "wb").write(out)
    print("wrote", name)


def stream(dict_body, data, flate=True):
    if flate:
        data = zlib.compress(data)
        dict_body += b" /Filter /FlateDecode"
    return b"<< " + dict_body + b" /Length %d >>\nstream\n" % len(data) + data + b"\nendstream"


# 5 — CMYK, RGB, gray, a spot colour, overprint
content = b"""
0 0 0 1 k 40 700 200 80 re f
0.1 0.9 0.8 0 k 260 700 200 80 re f
1 0 0 rg 40 600 200 80 re f
0.5 g 260 600 200 80 re f
/CS1 cs 1 scn 40 480 200 90 re f
/GSop gs 0 1 0 0 k 120 520 200 90 re f
0 0 0 1 K 4 w 40 380 m 460 380 l S
"""
raw_pdf("05_cmyk_rgb_spot_overprint.pdf", 595, 842, content,
        "<< /ColorSpace << /CS1 [/Separation /PANTONE#20186#20C /DeviceCMYK 5 0 R] >> /ExtGState << /GSop << /OP true /op true /OPM 1 >> >> >>",
        [(5, b"<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 1 0.81 0.04] /N 1 >>")])

# 6 — axial + radial gradients (shading types 2, 3) and a mesh-like type 4 free-form shading
content = b"""
q 40 600 250 150 re W n /Sh1 sh Q
q 330 600 220 220 re W n /Sh2 sh Q
q /Sh3 sh Q
"""
mesh = bytes([0, 40, 100, 255, 0, 0,  0, 200, 100, 0, 255, 0,  0, 120, 250, 0, 0, 255])
raw_pdf("06_gradients.pdf", 595, 842, content,
        "<< /Shading << /Sh1 5 0 R /Sh2 6 0 R /Sh3 7 0 R >> >>",
        [(5, b"<< /ShadingType 2 /ColorSpace /DeviceCMYK /Coords [40 0 290 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0 0] /C1 [0 0 1 0] /N 1 >> /Extend [true true] >>"),
         (6, b"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [440 710 0 440 710 110] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 1 0] /C1 [0.6 0 0.4] /N 1 >> >>"),
         (7, stream(b"/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 /Decode [0 255 0 255 0 1 0 1 0 1]", mesh, flate=False))])

# 7 — transparency: constant alpha, blend mode, soft mask (luminosity group)
smask_form = stream(b"/Type /XObject /Subtype /Form /BBox [0 0 595 842] /Group << /S /Transparency /CS /DeviceGray >> /Resources << /Shading << /S 9 0 R >> >>",
                    b"/S sh", flate=False)
content = b"""
1 0 0 rg 60 560 220 220 re f
/GSa gs 0 0 1 rg 160 460 220 220 re f
/GSm gs 0 1 0 rg 300 560 220 220 re f
/GSsm gs 0 0 0 rg 60 120 460 200 re f
"""
raw_pdf("07_transparency.pdf", 595, 842, content,
        "<< /ExtGState << /GSa << /ca 0.5 /CA 0.5 >> /GSm << /BM /Multiply >> /GSsm << /SMask << /S /Luminosity /G 8 0 R >> >> >> >>",
        [(8, smask_form),
         (9, b"<< /ShadingType 2 /ColorSpace /DeviceGray /Coords [60 0 520 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >> >>")])

# 8 — clipping: an image and text inside a star clip, a vector illustration of many curves
import math
star = []
for i in range(10):
    r = 150 if i % 2 == 0 else 60
    a = math.pi / 2 + i * math.pi / 5
    star.append((300 + r * math.cos(a), 600 + r * math.sin(a)))
path = b"%.2f %.2f m " % star[0] + b" ".join(b"%.2f %.2f l" % s for s in star[1:]) + b" h W n"
pix = bytearray()
for y in range(64):
    for x in range(64):
        pix += bytes([x * 4, y * 4, 128])
curves = b""
for i in range(120):
    a = i * 0.21
    curves += b"%.2f %.2f m %.2f %.2f %.2f %.2f %.2f %.2f c S\n" % (300, 250, 300 + 160 * math.cos(a), 250 + 160 * math.sin(a), 300 + 90 * math.cos(a + 1), 250 + 90 * math.sin(a + 1), 300 + 180 * math.cos(a + 0.5), 250 + 180 * math.sin(a + 0.5))
content = b"q " + path + b" q 300 0 0 300 150 450 cm /Im1 Do Q Q\n0 0.4 0.8 RG 0.3 w\n" + curves
raw_pdf("08_clipping_vectors.pdf", 595, 842, content,
        "<< /XObject << /Im1 5 0 R >> >>",
        [(5, stream(b"/Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace /DeviceRGB /BitsPerComponent 8", bytes(pix)))])

# 9 — raster images: RGB JPEG at high DPI, a low-DPI gray picture, a PNG with alpha (soft mask)
doc = fitz.open()
p = doc.new_page(width=A4.width, height=A4.height)
pm = fitz.Pixmap(fitz.csRGB, fitz.IRect(0, 0, 900, 600), 0)
for y in range(0, 600, 4):
    pm.set_rect(fitz.IRect(0, y, 900, y + 4), (y * 255 // 600, 120, 255 - y * 255 // 600))
p.insert_image(fitz.Rect(40, 40, 340, 240), stream=pm.tobytes("jpeg"))
g = fitz.Pixmap(fitz.csGRAY, fitz.IRect(0, 0, 40, 40), 0)
g.set_rect(g.irect, (90,))
p.insert_image(fitz.Rect(360, 40, 560, 240), pixmap=g)
a = fitz.Pixmap(fitz.csRGB, fitz.IRect(0, 0, 200, 200), 1)
a.set_rect(a.irect, (255, 0, 0, 120))
p.insert_image(fitz.Rect(40, 280, 240, 480), pixmap=a)
save(doc, "09_images.pdf")

# 10 — many pages: mixed text and shapes (large-document path)
doc = fitz.open()
for i in range(60):
    p = doc.new_page(width=A4.width, height=A4.height)
    p.insert_font(fontname="ar", fontfile=WIN + "arial.ttf")
    p.insert_text((50, 80), "Page %d of 60" % (i + 1), fontname="ar", fontsize=30)
    for j in range(30):
        p.draw_rect(fitz.Rect(50 + j * 15, 120 + j * 20, 120 + j * 15, 150 + j * 20), color=(0, 0, 0), fill=(j / 30, 0.3, 1 - j / 30))
save(doc, "10_sixty_pages.pdf")

# 11 — a mixed real-world style card: TrueType + Hindi + CMYK + transparency + image, two pages
doc = fitz.open()
for n in range(2):
    p = doc.new_page(width=255, height=153)  # 90 x 54 mm visiting card
    p.insert_font(fontname="arb", fontfile=WIN + "arialbd.ttf")
    p.draw_rect(p.rect, color=None, fill=(0.05, 0.2, 0.45))
    p.insert_text((14, 40), "VPRINT PRESS" if n == 0 else "Back side", fontname="arb", fontsize=16, color=(1, 1, 1))
    p.draw_circle((210, 110), 30, color=None, fill=(1, 0.6, 0), fill_opacity=0.6)
save(doc, "11_visiting_card_two_pages.pdf")
