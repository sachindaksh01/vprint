"""
PrintJi Press — what an offset job needs before the plates are made (one JSON line out, like aifix_cli):

  python press_cli.py seps --in plate.pdf --page 0 --dpi 50.8 --out planes.raw [--tac 300]
        the four plates of one page as the RIP would separate them (C, M, Y, K planes, 255 = solid ink),
        with the coverage of each and the heaviest total ink

  python press_cli.py scan --in job.pdf [--tac 300]
        what in the file is not press-ready: RGB colours, RGB pictures, black built from four inks, spot inks,
        RGB transparency groups, total ink per page

  python press_cli.py fix --in job.pdf --out fixed.pdf [--cmyk] [--kblack] [--richtext] [--profile x.icc]
        the same file made press-ready, vectors kept as vectors:
          --cmyk      every RGB colour, picture and gradient through the press ICC profile
          --kblack    black and grey on the K plate alone (with --cmyk: as part of the conversion;
                      alone: only the RGB neutrals are touched)
          --richtext  black TEXT and fine shapes built from four inks → K only (big solids keep their bed)

  python press_cli.py bleed --in job.pdf --out bled.pdf --mm 3
        every page with bleed around it, its own edges mirrored outward; the old page becomes the TrimBox

The colour science is aifix_engine's (the press profile CorelDRAW uses on this PC, K-only neutrals from the
profile's own K curve). The PDF work is PyMuPDF plus a content-stream rewriter of our own: MuPDF's cleaner
would re-write every stream, and a customer's file must come back untouched except where it was wrong.
"""
import argparse
import json
import math
import os
import re
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

JPEG_Q = 88            # a CMYK JPEG carries four full planes: at 88 it stays near the size of what it replaces
FINE_MM = 5.0          # black thinner than this (either way) is type or a rule: K alone. Thicker keeps its bed.
MM_PER_PT = 25.4 / 72.0


def out(d):
    sys.stdout.write(json.dumps(d) + "\n")
    sys.stdout.flush()


# ───────────────────────────── PDF object source → Python ─────────────────────────────

class Name(str):
    __slots__ = ()


class Ref(int):
    __slots__ = ()


class Hex(str):          # a string we only ever carry (hex or literal), kept as its source text
    __slots__ = ()


_OBJ = re.compile(r"""
    (?P<ws>[\x00\t\n\x0c\r ]+|%[^\r\n]*)
  | (?P<ref>\d+[\x00\t\n\x0c\r ]+\d+[\x00\t\n\x0c\r ]+R(?![A-Za-z0-9]))
  | (?P<num>[+-]?(?:\d+\.?\d*|\.\d+))
  | (?P<name>/[^\x00\t\n\x0c\r ()<>\[\]{}/%]*)
  | (?P<dopen><<)|(?P<dclose>>>)|(?P<aopen>\[)|(?P<aclose>\])
  | (?P<hex><[0-9A-Fa-f\x00\t\n\x0c\r ]*>)
  | (?P<lp>\()
  | (?P<kw>[A-Za-z]+)
""", re.X)


def _str_end(s, pos, bs="\\", lp="(", rp=")"):
    """The index just past the literal string that opens at pos (nested parentheses, escapes)."""
    depth, i, n = 0, pos, len(s)
    while i < n:
        c = s[i]
        if c == bs:
            i += 2
            continue
        if c == lp:
            depth += 1
        elif c == rp:
            depth -= 1
            if depth == 0:
                return i + 1
        i += 1
    return n


def _name(raw):
    if "#" not in raw:
        return Name(raw)
    return Name(re.sub(r"#([0-9A-Fa-f]{2})", lambda m: chr(int(m.group(1), 16)), raw))


def parse_obj(text):
    """The first PDF object in a piece of object source: dict → dict, array → list, /N → Name, 'n 0 R' → Ref."""
    pos = 0
    n = len(text)

    def value():
        nonlocal pos
        while pos < n:
            m = _OBJ.match(text, pos)
            if m is None:
                pos += 1
                continue
            kind = m.lastgroup
            if kind == "ws":
                pos = m.end()
                continue
            if kind == "lp":
                end = _str_end(text, pos)
                v = Hex(text[pos:end])
                pos = end
                return v
            pos = m.end()
            if kind == "ref":
                return Ref(int(m.group().split()[0]))
            if kind == "num":
                t = m.group()
                return float(t) if "." in t else int(t)
            if kind == "name":
                return _name(m.group()[1:])
            if kind == "hex":
                return Hex(m.group())
            if kind == "kw":
                t = m.group()
                if t == "true":
                    return True
                if t == "false":
                    return False
                if t == "null":
                    return None
                if t in ("stream", "endobj"):
                    pos = n
                    return StopIteration
                return None
            if kind == "dopen":
                d = {}
                while True:
                    k = value()
                    if k is StopIteration or k is _DCLOSE:
                        return d
                    if not isinstance(k, Name):
                        continue
                    v = value()
                    if v is StopIteration or v is _DCLOSE:
                        return d
                    d[str(k)] = v
            if kind == "dclose":
                return _DCLOSE
            if kind == "aopen":
                a = []
                while True:
                    v = value()
                    if v is StopIteration or v is _ACLOSE:
                        return a
                    if v is _DCLOSE:
                        continue
                    a.append(v)
            if kind == "aclose":
                return _ACLOSE
        return StopIteration

    v = value()
    return None if v in (StopIteration, _DCLOSE, _ACLOSE) else v


_DCLOSE, _ACLOSE = object(), object()


def ser(v):
    """Python → PDF object source (the inverse of parse_obj)."""
    if isinstance(v, bool):
        return "true" if v else "false"
    if v is None:
        return "null"
    if isinstance(v, Ref):
        return "%d 0 R" % int(v)
    if isinstance(v, Name):
        return "/" + "".join(c if (33 <= ord(c) <= 126 and c not in "()<>[]{}/%#") else "#%02X" % ord(c) for c in v)
    if isinstance(v, Hex):
        return str(v)
    if isinstance(v, int):
        return str(v)
    if isinstance(v, float):
        return num(v)
    if isinstance(v, dict):
        return "<<" + "".join("/" + k + " " + ser(x) for k, x in v.items()) + ">>"
    if isinstance(v, (list, tuple)):
        return "[" + " ".join(ser(x) for x in v) + "]"
    return str(v)


def num(v):
    """A number the way a content stream wants it: no exponent, no trailing zeros."""
    s = "%.4f" % v
    if "." in s:
        s = s.rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


class Pdf:
    """The document plus a cache of parsed objects."""

    def __init__(self, doc):
        self.doc = doc
        self._cache = {}

    def obj(self, xref):
        xref = int(xref)
        if xref not in self._cache:
            try:
                self._cache[xref] = parse_obj(self.doc.xref_object(xref, compressed=False))
            except Exception:
                self._cache[xref] = None
        return self._cache[xref]

    def forget(self, xref):
        self._cache.pop(int(xref), None)

    def res(self, v):
        """Follow references until a real value."""
        hops = 0
        while isinstance(v, Ref) and hops < 20:
            v = self.obj(v)
            hops += 1
        return v

    def is_stream(self, xref):
        try:
            return bool(self.doc.xref_is_stream(int(xref)))
        except Exception:
            return False

    # ── colour spaces ──
    def cs_kind(self, v, spots=None):
        """rgb / cmyk / gray / indexed / other — what a colour space really is, whatever its resource name."""
        v = self.res(v)
        if isinstance(v, Name):
            s = str(v)
            if s in ("DeviceRGB", "RGB", "CalRGB"):
                return "rgb"
            if s in ("DeviceCMYK", "CMYK"):
                return "cmyk"
            if s in ("DeviceGray", "G", "CalGray"):
                return "gray"
            return "other"
        if isinstance(v, list) and v:
            head = self.res(v[0])
            head = str(head) if isinstance(head, Name) else ""
            if head == "ICCBased" and len(v) > 1:
                d = self.res(v[1])
                n_ = d.get("N") if isinstance(d, dict) else None
                return {1: "gray", 3: "rgb", 4: "cmyk"}.get(n_, "other")
            if head == "CalRGB":
                return "rgb"
            if head == "CalGray":
                return "gray"
            if head in ("DeviceRGB", "DeviceCMYK", "DeviceGray"):
                return self.cs_kind(Name(head))
            if head in ("Indexed", "I"):
                return "indexed"
            if head == "Separation" and len(v) > 1:
                nm = self.res(v[1])
                if spots is not None and isinstance(nm, Name) and str(nm) not in ("All", "None", "Black", "Cyan", "Magenta", "Yellow"):
                    spots.add(str(nm))
                return "other"
            if head == "DeviceN" and len(v) > 1:
                names = self.res(v[1])
                if spots is not None and isinstance(names, list):
                    for nm in names:
                        nm = self.res(nm)
                        if isinstance(nm, Name) and str(nm) not in ("All", "None", "Black", "Cyan", "Magenta", "Yellow"):
                            spots.add(str(nm))
                return "other"
        return "other"

    def cs_comps(self, v):
        """How many values a colour takes in this space (None = it depends: a pattern)."""
        v = self.res(v)
        if isinstance(v, Name):
            return {"DeviceRGB": 3, "RGB": 3, "CalRGB": 3, "DeviceCMYK": 4, "CMYK": 4, "DeviceGray": 1, "G": 1, "CalGray": 1}.get(str(v))
        if isinstance(v, list) and v:
            head = self.res(v[0])
            head = str(head) if isinstance(head, Name) else ""
            if head == "ICCBased" and len(v) > 1:
                d = self.res(v[1])
                n_ = d.get("N") if isinstance(d, dict) else None
                return n_ if isinstance(n_, int) else None
            if head in ("CalRGB", "Lab"):
                return 3
            if head in ("CalGray", "Indexed", "I", "Separation"):
                return 1
            if head == "DeviceN" and len(v) > 1:
                names = self.res(v[1])
                return len(names) if isinstance(names, list) else None
        return None

    def page_resources(self, page_xref):
        """The page's /Resources, inherited from the page tree when the page has none of its own."""
        x, hops = int(page_xref), 0
        while x and hops < 30:
            d = self.obj(x)
            if not isinstance(d, dict):
                return {}
            r = self.res(d.get("Resources"))
            if isinstance(r, dict):
                return r
            p = d.get("Parent")
            x = int(p) if isinstance(p, Ref) else 0
            hops += 1
        return {}


# ───────────────────────────── the press colour ─────────────────────────────

class Colour:
    """RGB → press CMYK for single colours (vector fills, gradient stops, palettes), cached."""

    def __init__(self, profile=None, kblack=True):
        import aifix_engine as E
        self.E = E
        self.profile = profile
        self.kblack = kblack
        self.pc = E._press_cmyk(profile)
        self._rgb = {}
        self._rich = {}

    @property
    def profile_name(self):
        return self.pc.name if self.pc is not None else "built-in formula"

    def rgb(self, v, kblack=None):
        """(r, g, b) 0..1 → ((c, m, y, k) 0..1, k_only)"""
        kb = self.kblack if kblack is None else kblack
        key = (int(round(min(1.0, max(0.0, v[0])) * 255)), int(round(min(1.0, max(0.0, v[1])) * 255)),
               int(round(min(1.0, max(0.0, v[2])) * 255)), kb)
        hit = self._rgb.get(key)
        if hit is None:
            from PIL import Image, ImageCms
            px = Image.new("RGB", (1, 1), key[:3])
            if kb or self.pc is None:
                c, m, y, k = self.E._to_cmyk_gcr(px, self.profile, skin_guard=False).getpixel((0, 0))
            else:
                c, m, y, k = ImageCms.applyTransform(px, self.pc.to_cmyk).getpixel((0, 0))
            if kb and max(c, m, y) <= 2:
                c = m = y = 0
            if kb and c == 0 and m == 0 and y == 0 and k >= 250:
                k = 255                          # black is black: 100 % K, not 98
            hit = ((c / 255.0, m / 255.0, y / 255.0, k / 255.0), c == 0 and m == 0 and y == 0)
            self._rgb[key] = hit
        return hit

    def rich_to_k(self, v, text=True):
        """A CMYK colour that is really a black or a grey built from several inks → the K that prints the same
        lightness on its own; None when it is a colour (or already K alone). Text takes every such neutral; a fine
        shape only when black is its backbone — a CMY patch in a colour bar is somebody's intent. The registration
        colour (all four solid) is never touched: it must stay on every plate."""
        c, m, y, k = v
        if c + m + y <= 0.02:
            return None
        if min(c, m, y, k) >= 0.98:
            return None
        if not text and k < 0.3:
            return None
        key = (int(round(c * 255)), int(round(m * 255)), int(round(y * 255)), int(round(k * 255)))
        if key in self._rich:
            return self._rich[key]
        res = None
        if self.pc is None:
            if max(c, m, y) - min(c, m, y) <= 0.15 and k >= 0.6:
                res = (0.0, 0.0, 0.0, 1.0)
        else:
            from PIL import Image, ImageCms
            px = Image.new("CMYK", (1, 1), key)
            rgb = ImageCms.applyTransform(px, self.pc.proof)
            c2, m2, y2, k2 = self.E._to_cmyk_gcr(rgb, self.profile, skin_guard=False).getpixel((0, 0))
            if max(c2, m2, y2) <= 2 and k2 >= 26:           # neutral, and dark enough to matter (≥ 10 % K)
                # a four-ink black is darker than K alone can print: anything at the K curve's end is plain black
                res = (0.0, 0.0, 0.0, 1.0 if (k2 >= 235 or k >= 0.85) else round(k2 / 255.0, 3))
        self._rich[key] = res
        return res


# ───────────────────────────── content streams ─────────────────────────────

_WS = b"\x00\t\n\x0c\r "
_TOK = re.compile(rb"""
    (?:[\x00\t\n\x0c\r ]+|%[^\r\n]*)+
  | (?P<name>/[^\x00\t\n\x0c\r ()<>\[\]{}/%]*)
  | (?P<dopen><<)|(?P<dclose>>>)
  | (?P<hex><[^>]*>)
  | (?P<aopen>\[)|(?P<aclose>\])
  | (?P<lp>\()
  | (?P<reg>[^\x00\t\n\x0c\r ()<>\[\]{}/%]+)
""", re.X)
_NUM0 = frozenset(b"+-.0123456789")
_ID = re.compile(rb"(?<![^\x00\t\n\x0c\r \]>])ID[\x00\t\n\x0c\r ]")
_EI = re.compile(rb"[\x00\t\n\x0c\r ]EI(?=[\x00\t\n\x0c\r ]|$)")


def _bstr_end(data, pos):
    depth, i, n = 0, pos, len(data)
    while i < n:
        c = data[i]
        if c == 0x5C:
            i += 2
            continue
        if c == 0x28:
            depth += 1
        elif c == 0x29:
            depth -= 1
            if depth == 0:
                return i + 1
        i += 1
    return n


def lex(data):
    """(kind, start, end) for every token of a content stream. kind: num name str hex aopen aclose dopen dclose
    op inline. An inline image (BI … ID … EI) comes as ONE token so its binary can never be read as operators."""
    pos, n, match = 0, len(data), _TOK.match
    while pos < n:
        m = match(data, pos)
        if m is None:
            pos += 1
            continue
        kind = m.lastgroup
        end = m.end()
        if kind is None:
            pos = end
            continue
        if kind == "reg":
            if data[pos] in _NUM0:
                yield ("num", pos, end)
            elif end - pos == 2 and data[pos:end] == b"BI":
                mi = _ID.search(data, end)
                me = _EI.search(data, mi.end()) if mi else None
                end = me.end() if me else n
                yield ("inline", pos, end)
            else:
                yield ("op", pos, end)
        elif kind == "lp":
            end = _bstr_end(data, pos)
            yield ("str", pos, end)
        else:
            yield (kind, pos, end)
        pos = end


GRAY0 = ("gray", (0.0,))
OTHER = ("other", None)
_FILL_PAINT = frozenset((b"f", b"F", b"f*", b"B", b"B*", b"b", b"b*"))
_PATH_END = _FILL_PAINT | frozenset((b"S", b"s", b"n"))
_TEXT_SHOW = frozenset((b"Tj", b"TJ", b"'", b'"'))


class GS:
    """What the graphics state holds of interest to a plate: the colours as the file asked for them (fill, stroke),
    as they should come out (base) and as the stream we are writing has them right now (eff); and the colour space
    each was set in — its kind, its resource name, how many values a colour in it takes."""
    __slots__ = ("fill", "base", "eff", "kfix", "kfine", "f_space", "f_name", "f_dirty", "f_n", "f_inh",
                 "stroke", "s_space", "s_name", "s_dirty", "s_n", "s_inh", "scale", "tr")

    def __init__(self):
        self.fill = self.base = self.eff = GRAY0
        self.kfix = None                      # the K-only colour this fill becomes under text …
        self.kfine = None                     # … and under fine shapes
        self.f_space, self.f_name, self.f_dirty, self.f_n, self.f_inh = "gray", None, False, 1, False
        self.stroke = GRAY0
        self.s_space, self.s_name, self.s_dirty, self.s_n, self.s_inh = "gray", None, False, 1, False
        self.scale = 1.0
        self.tr = 0                           # text rendering mode: 3 = invisible (an OCR layer), 7 = clip only

    def copy(self):
        g = GS.__new__(GS)
        for a in GS.__slots__:
            setattr(g, a, getattr(self, a))
        return g

    def inherited(self):
        """The state a form starts with when it is drawn from here: the same colours — but a colour space's name
        belongs to the caller's resources and means nothing inside the form."""
        g = self.copy()
        g.f_inh = g.f_name is not None
        g.s_inh = g.s_name is not None
        return g


UNKNOWN = ("inh", ())          # a colour (or "unknown": a colour space) that is not the same wherever a form is drawn


def unknown_gs():
    """What a form may count on when nothing is known about who draws it."""
    g = GS()
    g.fill = g.base = g.eff = g.stroke = UNKNOWN
    g.f_space = g.s_space = "unknown"
    g.f_n = g.s_n = None
    g.scale = float("inf")
    return g


def merge_gs(a, b):
    """What two places that draw the same form agree on. The form is written once, for all of them, so it may rely
    on nothing else: a colour only one of them has set is not known, a fine shape must be fine at the largest size."""
    if a is None:
        return b.copy()
    g = a.copy()
    if (a.fill, a.base) != (b.fill, b.base):
        g.fill = g.base = g.eff = UNKNOWN
        g.kfix = g.kfine = None
    if (a.f_space, a.f_n, a.f_dirty, a.f_name is not None) != (b.f_space, b.f_n, b.f_dirty, b.f_name is not None):
        g.f_space, g.f_name, g.f_dirty, g.f_n, g.f_inh = "unknown", None, False, None, False
    if a.stroke != b.stroke:
        g.stroke = UNKNOWN
    if (a.s_space, a.s_n, a.s_dirty, a.s_name is not None) != (b.s_space, b.s_n, b.s_dirty, b.s_name is not None):
        g.s_space, g.s_name, g.s_dirty, g.s_n, g.s_inh = "unknown", None, False, None, False
    g.scale = max(a.scale, b.scale)
    if a.tr != b.tr:
        g.tr = 0
    return g


class State:
    """What carries from one content stream of a page to the next: Illustrator splits a page into many streams and
    a q in one is closed by a Q in a later one."""
    __slots__ = ("gs", "stack", "in_text")

    def __init__(self, gs=None):
        self.gs = gs if gs is not None else GS()
        self.stack = []
        self.in_text = False

    def sig(self):
        """Everything a stream's rewrite depends on, as one value: two pages that reach a shared stream in the same
        state get the same stream out of it."""
        return (tuple(getattr(self.gs, a) for a in GS.__slots__),
                tuple(tuple(getattr(g, a) for a in GS.__slots__) for g in self.stack), self.in_text)

    def snap(self):
        st = State(self.gs.copy())
        st.stack = [g.copy() for g in self.stack]
        st.in_text = self.in_text
        return st


class Unsafe(Exception):
    """The stream does something the tracker did not foresee — a colour with the wrong number of values for the
    space we believe is current. Nothing of that page (or form) is rewritten: an unconverted page is a nuisance,
    a wrongly converted one is a reprint."""


def emit(col, stroke=False):
    kind, v = col
    if kind == "cmyk":
        return ("%s %s %s %s %s" % (num(v[0]), num(v[1]), num(v[2]), num(v[3]), "K" if stroke else "k")).encode()
    if kind == "rgb":
        return ("%s %s %s %s" % (num(v[0]), num(v[1]), num(v[2]), "RG" if stroke else "rg")).encode()
    if kind == "gray":
        return ("%s %s" % (num(v[0]), "G" if stroke else "g")).encode()
    return b""


class Counts:
    KEYS = ("rgb_ops", "rgb_black_text", "rich_text", "rich_fine", "rgb_images", "rgb_shadings", "rgb_inline",
            "rgb_groups", "left_shadings", "left_images", "unsafe", "blend")

    def __init__(self):
        for k in self.KEYS:
            setattr(self, k, 0)
        self.spots = set()

    def as_dict(self):
        d = {k: getattr(self, k) for k in self.KEYS}
        d["spots"] = sorted(self.spots)
        return d

    def add(self, other):
        for k in self.KEYS:
            setattr(self, k, getattr(self, k) + getattr(other, k))
        self.spots |= other.spots
        return self

    @staticmethod
    def left_alone(spots=None, blend=False):
        """The count of a page (or form) nothing was done to."""
        c = Counts()
        c.unsafe = 1
        c.blend = 1 if blend else 0
        if spots:
            c.spots |= spots
        return c


class Rewriter:
    """One content stream in, the press-ready stream out (or None when nothing had to change)."""

    def __init__(self, pdf, colour, cmyk, kblack, richtext):
        self.pdf, self.colour = pdf, colour
        self.cmyk, self.kblack, self.richtext = cmyk, kblack, richtext
        self.forms = []            # (xref, the state it is drawn in, was our colour space the file's?) met on the way
        self.clean = True          # the stream ended between two operators, no path half built

    # what an RGB colour becomes (None = it stays as the file has it)
    def target(self, col):
        if col[0] != "rgb":
            return None
        cm, k_only = self.colour.rgb(col[1], self.kblack)
        if self.cmyk or (self.kblack and k_only):
            return ("cmyk", cm)
        return None

    def kfix_of(self, base, text):
        if not self.richtext or base[0] != "cmyk":
            return None
        k = self.colour.rich_to_k(base[1], text)
        return ("cmyk", k) if k is not None else None

    def run(self, data, resources, st, counts):
        pdf = self.pdf
        gs, stack = st.gs, st.stack
        cs_res = pdf.res(resources.get("ColorSpace")) if isinstance(resources, dict) else None
        xo_res = pdf.res(resources.get("XObject")) if isinstance(resources, dict) else None
        cs_res = cs_res if isinstance(cs_res, dict) else {}
        xo_res = xo_res if isinstance(xo_res, dict) else {}
        kinds = {}

        def space(name):                          # resource name → (kind, values per colour)
            if name not in kinds:
                v = Name(name) if name in ("DeviceRGB", "DeviceCMYK", "DeviceGray", "Pattern") else cs_res.get(name)
                kinds[name] = (pdf.cs_kind(v, counts.spots), pdf.cs_comps(v)) if v is not None else ("other", None)
            return kinds[name]

        outp, pos = [], 0
        self.clean = True
        ops = []                                  # operands since the last operator
        in_text = st.in_text
        path_start = None
        subs = None                               # sub-path boxes while a fine-shape candidate is being built
        cur = None

        def put(upto, piece):
            nonlocal pos
            outp.append(data[pos:upto])
            outp.append(piece)
            pos = upto

        def replace(start, end, piece):
            nonlocal pos
            outp.append(data[pos:start])
            outp.append(piece)
            pos = end

        def floats(k):
            try:
                return [float(data[s:e]) for (_, s, e) in ops[-k:]] if len(ops) >= k and all(o[0] == "num" for o in ops[-k:]) else None
            except ValueError:
                return None

        def wrote_device():
            """We put a device colour operator into the stream: is it still in the colour space the file is in?"""
            if gs.f_name is not None or gs.f_space != gs.eff[0]:
                gs.f_dirty = True

        def restore_before(where):
            """Put the fill back to what the file meant before something else uses it."""
            if gs.eff != gs.base and gs.base[0] in ("cmyk", "rgb", "gray"):
                put(where, emit(gs.base) + b" ")
                gs.eff = gs.base
                wrote_device()

        def set_colour(col, start, end, device, via_sc, fill):
            """A colour was set at data[start:end]."""
            tgt = self.target(col)
            if col[0] == "rgb" and min(col[1]) < 0.999:      # RGB white is "no ink" whatever the RIP does with it
                counts.rgb_ops += 1
            name = gs.f_name if fill else gs.s_name
            dirty = gs.f_dirty if fill else gs.s_dirty
            inh = gs.f_inh if fill else gs.s_inh
            out_col = col
            if tgt is not None:
                replace(start, end, emit(tgt, not fill))
                out_col = tgt
                dirty = True                             # DeviceCMYK now stands where the file is in another space
            elif via_sc and dirty:
                # the file's sc relies on the space it believes current, and ours is another one by now
                if name is not None and not inh:
                    put(start, b"/" + name + (b" cs " if fill else b" CS "))      # say the space again
                    dirty = False
                elif col[0] in ("cmyk", "rgb", "gray"):
                    replace(start, end, emit(col, not fill))      # the same colour, said with its device operator
                    dirty = name is not None
                else:
                    raise Unsafe("a colour in a space the stream no longer has current")
            elif device:
                dirty = False                            # the file's own device operator: both agree again
            if fill:
                gs.fill, gs.base, gs.eff, gs.f_dirty = col, out_col, out_col, dirty
                gs.kfix = self.kfix_of(out_col, True)
                gs.kfine = self.kfix_of(out_col, False)
            else:
                gs.stroke, gs.s_dirty = col, dirty

        for kind, s, e in lex(data):
            if kind != "op":
                if kind == "inline":
                    restore_before(s)
                    head = data[s:min(e, s + 400)]
                    if re.search(rb"/(?:CS|ColorSpace)\s*/(?:RGB|DeviceRGB)", head):
                        counts.rgb_inline += 1
                    ops = []
                else:
                    ops.append((kind, s, e))
                continue
            op = data[s:e]
            first = ops[0][1] if ops else s

            if op in (b"m", b"re"):
                if path_start is None:
                    path_start = first
                    subs = [] if (gs.kfine is not None) else None
                if subs is not None:
                    v = floats(4 if op == b"re" else 2)
                    if v is None:
                        subs = None
                    elif op == b"re":
                        x0, x1 = sorted((v[0], v[0] + v[2]))
                        y0, y1 = sorted((v[1], v[1] + v[3]))
                        subs.append([x0, y0, x1, y1])
                        cur = None
                    else:
                        cur = [v[0], v[1], v[0], v[1]]
                        subs.append(cur)
            elif op in (b"l", b"c", b"v", b"y"):
                if subs is not None:
                    v = floats({b"l": 2, b"c": 6, b"v": 4, b"y": 4}[op])
                    if v is None or cur is None:
                        subs = None
                    else:
                        for i in range(0, len(v), 2):
                            x, y = v[i], v[i + 1]
                            if x < cur[0]:
                                cur[0] = x
                            if x > cur[2]:
                                cur[2] = x
                            if y < cur[1]:
                                cur[1] = y
                            if y > cur[3]:
                                cur[3] = y
            elif op in _PATH_END:
                if op in _FILL_PAINT and path_start is not None:
                    fine = False
                    if gs.kfine is not None and subs:
                        lim = FINE_MM / (MM_PER_PT * max(gs.scale, 1e-9))
                        fine = all(min(b[2] - b[0], b[3] - b[1]) < lim for b in subs)
                    want = gs.kfine if fine else gs.base
                    if fine:
                        counts.rich_fine += 1
                    if want != gs.eff and want[0] in ("cmyk", "rgb", "gray") and pos <= path_start:
                        put(path_start, emit(want) + b" ")
                        gs.eff = want
                        wrote_device()
                path_start, subs, cur = None, None, None
            elif op == b"Tr":
                v = floats(1)
                if v is not None:
                    gs.tr = int(v[0])
            elif op in _TEXT_SHOW:
                if in_text and gs.tr not in (3, 7):
                    if gs.fill[0] == "rgb":
                        _, k_only = self.colour.rgb(gs.fill[1], True)
                        if k_only and max(gs.fill[1]) <= 0.35:
                            counts.rgb_black_text += 1
                    if gs.kfix is not None:
                        counts.rich_text += 1
                    want = gs.kfix if gs.kfix is not None else gs.base
                    if want != gs.eff and want[0] in ("cmyk", "rgb", "gray"):
                        put(first, emit(want) + b" ")
                        gs.eff = want
                        wrote_device()
            elif op == b"BT":
                in_text = True
            elif op == b"ET":
                in_text = False
            elif op == b"q":
                stack.append(gs.copy())
            elif op == b"Q":
                if stack:
                    old = stack.pop()
                    for a in GS.__slots__:
                        setattr(gs, a, getattr(old, a))
            elif op == b"cm":
                v = floats(6)
                if v is not None:
                    det = abs(v[0] * v[3] - v[1] * v[2])
                    if det > 0:
                        gs.scale *= math.sqrt(det)
            elif op in (b"rg", b"k", b"g"):
                n_ = {b"rg": 3, b"k": 4, b"g": 1}[op]
                v = floats(n_)
                if v is not None:
                    kind_ = {3: "rgb", 4: "cmyk", 1: "gray"}[n_]
                    gs.f_space, gs.f_name, gs.f_n, gs.f_inh = kind_, None, n_, False
                    set_colour((kind_, tuple(v)), ops[-n_][1], e, True, False, True)
            elif op in (b"RG", b"K", b"G"):
                n_ = {b"RG": 3, b"K": 4, b"G": 1}[op]
                v = floats(n_)
                if v is not None:
                    kind_ = {3: "rgb", 4: "cmyk", 1: "gray"}[n_]
                    gs.s_space, gs.s_name, gs.s_n, gs.s_inh = kind_, None, n_, False
                    set_colour((kind_, tuple(v)), ops[-n_][1], e, True, False, False)
            elif op in (b"cs", b"CS"):
                if ops and ops[-1][0] == "name":
                    raw = data[ops[-1][1] + 1:ops[-1][2]]
                    nm = str(_name(raw.decode("latin-1")))
                    k, comps = space(nm)
                    init = {"rgb": ("rgb", (0.0, 0.0, 0.0)), "cmyk": ("cmyk", (0.0, 0.0, 0.0, 1.0)), "gray": GRAY0}.get(k, OTHER)
                    if op == b"cs":
                        gs.f_space, gs.f_name, gs.f_dirty, gs.f_n, gs.f_inh = k, raw, False, comps, False
                        gs.fill = init
                        if k == "rgb" and self.cmyk:
                            # every sc under this space becomes a device operator; the space's own initial colour
                            # (black) is black in DeviceCMYK too — on K alone
                            replace(ops[-1][1], e, b"/DeviceCMYK cs")
                            gs.base = gs.eff = ("cmyk", (0.0, 0.0, 0.0, 1.0))
                            gs.f_dirty = True
                        else:
                            gs.base = gs.eff = init
                        gs.kfix = self.kfix_of(gs.base, True)
                        gs.kfine = self.kfix_of(gs.base, False)
                    else:
                        gs.s_space, gs.s_name, gs.s_dirty, gs.s_n, gs.s_inh = k, raw, False, comps, False
                        gs.stroke = init
                        if k == "rgb" and self.cmyk:
                            replace(ops[-1][1], e, b"/DeviceCMYK CS")
                            gs.s_dirty = True
            elif op in (b"sc", b"scn", b"SC", b"SCN"):
                fill = op in (b"sc", b"scn")
                sp = gs.f_space if fill else gs.s_space
                if sp == "unknown":
                    raise Unsafe("a colour set in a space that depends on who draws the form")
                expect = gs.f_n if fill else gs.s_n
                nums = len(ops) > 0 and all(o[0] == "num" for o in ops)
                if nums and expect is not None and len(ops) != expect:
                    raise Unsafe("%d values for a colour space that takes %d" % (len(ops), expect))
                want_n = {"rgb": 3, "cmyk": 4, "gray": 1}.get(sp, 0)
                col = OTHER
                if nums and want_n and len(ops) == want_n:
                    v = floats(want_n)
                    if v is not None:
                        col = (sp, tuple(v))
                set_colour(col, first, e, False, True, fill)
            elif op == b"Do":
                restore_before(first)
                if ops and ops[-1][0] == "name":
                    nm = str(_name(data[ops[-1][1] + 1:ops[-1][2]].decode("latin-1")))
                    ref = xo_res.get(nm)
                    if isinstance(ref, Ref):
                        self.forms.append((int(ref), gs.inherited(), bool(gs.f_dirty or gs.s_dirty)))
            ops = []

        st.in_text = in_text
        self.clean = not ops and path_start is None
        if not outp:
            return None
        outp.append(data[pos:])
        return b"".join(outp)


# ───────────────────────────── the document walk ─────────────────────────────

def _mat_scale(m):
    try:
        if isinstance(m, list) and len(m) >= 4:
            det = abs(float(m[0]) * float(m[3]) - float(m[1]) * float(m[2]))
            return math.sqrt(det) if det > 0 else 1.0
    except Exception:
        pass
    return 1.0


def mask_forms(pdf):
    """Forms that only make a soft mask (their luminosity is used, they are never printed) and everything they
    draw: left alone, or the mask would change."""
    doc = pdf.doc
    roots = set()
    for x in range(1, doc.xref_length()):
        try:
            src = doc.xref_object(x, compressed=True)
        except Exception:
            continue
        if "/Luminosity" not in src and "/Alpha" not in src:
            continue
        if re.search(r"/S\s*/(?:Luminosity|Alpha)", src):
            for m in re.finditer(r"/G (\d+) 0 R", src):
                roots.add(int(m.group(1)))
    seen = set()
    todo = list(roots)
    while todo:
        x = todo.pop()
        if x in seen:
            continue
        seen.add(x)
        d = pdf.obj(x)
        if not isinstance(d, dict):
            continue
        r = pdf.res(d.get("Resources"))
        xo = pdf.res(r.get("XObject")) if isinstance(r, dict) else None
        if isinstance(xo, dict):
            for v in xo.values():
                if isinstance(v, Ref):
                    todo.append(int(v))
    return seen


SAFE_BM = ("Normal", "Compatible")
SOFT_BM = ("Multiply", "Darken")       # they only ever add ink, and add it the same way in RGB and in CMYK


class Reach:
    """What a page (or a form) can put on the plate through its resources: the forms and tiling patterns, the
    pictures, the gradients — and how it blends. `risky`: a blend mode whose result hangs on the numbers behind a
    colour (Screen, Difference, Overlay …): to those, black on K alone is not black, so nothing on such a page is
    converted. `soft`: anything see-through at all — its blend space is only changed after a look."""
    __slots__ = ("forms", "images", "shadings", "risky", "soft")

    def __init__(self):
        self.forms, self.images, self.shadings = set(), set(), set()
        self.risky = self.soft = False

    def take(self, o):
        self.forms |= o.forms
        self.images |= o.images
        self.shadings |= o.shadings
        self.risky = self.risky or o.risky
        self.soft = self.soft or o.soft


class Layout:
    """The file's forms as a tree, read from the resource dictionaries alone (so it names everything a stream COULD
    draw): what each page can reach, and an order in which every form comes after all that can draw it."""

    def __init__(self, pdf):
        self.pdf = pdf
        self._own = {}           # form → (Reach of its own resources, the forms those name)
        self._full = {}          # form → Reach with everything below it
        self._res = {}           # id(resource dictionary) → (Reach with everything below, the forms it names, itself)
        doc = pdf.doc
        self.pages = [self.of_resources(pdf.page_resources(doc.page_xref(pno))) for pno in range(doc.page_count)]
        self.order = self._order()

    def _gstate(self, g, r):
        pdf = self.pdf
        if not isinstance(g, dict):
            return
        bm = pdf.res(g.get("BM"))
        for b in (bm if isinstance(bm, list) else [bm]):
            b = pdf.res(b)
            if isinstance(b, Name):
                if str(b) in SOFT_BM:
                    r.soft = True
                elif str(b) not in SAFE_BM:
                    r.risky = True
        for k in ("ca", "CA"):
            v = g.get(k)
            if isinstance(v, (int, float)) and not isinstance(v, bool) and v < 0.999:
                r.soft = True
        if isinstance(pdf.res(g.get("SMask")), dict):
            r.soft = True

    def _read(self, res):
        """One resource dictionary, not followed further."""
        pdf = self.pdf
        r, kids = Reach(), []
        if not isinstance(res, dict):
            return r, kids
        eg = pdf.res(res.get("ExtGState"))
        if isinstance(eg, dict):
            for v in eg.values():
                self._gstate(pdf.res(v), r)
        xo = pdf.res(res.get("XObject"))
        if isinstance(xo, dict):
            for v in xo.values():
                d = pdf.obj(v) if isinstance(v, Ref) else None
                if not isinstance(d, dict):
                    continue
                sub = str(d.get("Subtype", ""))
                if sub == "Image":
                    r.images.add(int(v))
                    if "SMask" in d or d.get("SMaskInData") not in (None, 0):
                        r.soft = True
                elif sub == "Form":
                    kids.append(int(v))
        pt = pdf.res(res.get("Pattern"))
        if isinstance(pt, dict):
            for v in pt.values():
                d = pdf.obj(v) if isinstance(v, Ref) else None
                if not isinstance(d, dict):
                    continue
                if d.get("PatternType") == 1:
                    kids.append(int(v))
                else:
                    r.shadings.add(int(v))
                    if isinstance(d.get("Shading"), Ref):
                        r.shadings.add(int(d["Shading"]))
                    self._gstate(pdf.res(d.get("ExtGState")), r)
        sh = pdf.res(res.get("Shading"))
        if isinstance(sh, dict):
            r.shadings.update(int(v) for v in sh.values() if isinstance(v, Ref))
        return r, kids

    def form(self, x):
        hit = self._own.get(x)
        if hit is None:
            d = self.pdf.obj(x)
            hit = self._own[x] = self._read(self.pdf.res(d.get("Resources")) if isinstance(d, dict) else None)
        return hit

    def below(self, x):
        """The form itself and everything it can reach."""
        hit = self._full.get(x)
        if hit is None:
            hit = Reach()
            seen, todo = {x}, [x]
            while todo:
                f = todo.pop()
                r, kids = self.form(f)
                hit.forms.add(f)
                hit.take(r)
                for k in kids:
                    if k not in seen:
                        seen.add(k)
                        todo.append(k)
            self._full[x] = hit
        return hit

    def of_resources(self, res):
        hit = self._res.get(id(res))
        if hit is None:
            own, kids = self._read(res)
            r = Reach()
            r.take(own)
            for k in kids:
                r.take(self.below(k))
            hit = self._res[id(res)] = (r, kids, res)
        return hit[0]

    def _order(self):
        doc = self.pdf.doc
        roots = [k for (_, kids, _) in self._res.values() for k in kids]
        for x in range(1, doc.xref_length()):
            try:
                if not doc.xref_is_stream(x):
                    continue
                src = doc.xref_object(x, compressed=True)
            except Exception:
                continue
            if "/Subtype/Form" in src or "/PatternType 1" in src:
                roots.append(x)
        post, seen = [], set()
        for root in roots:
            if root in seen:
                continue
            seen.add(root)
            stack = [(root, iter(self.form(root)[1]))]
            while stack:
                node, it = stack[-1]
                for k in it:
                    if k not in seen:
                        seen.add(k)
                        stack.append((k, iter(self.form(k)[1])))
                        break
                else:
                    post.append(node)
                    stack.pop()
        post.reverse()
        return post


class Walked:
    """What the walk found and decided."""
    __slots__ = ("per_page", "rest", "layout", "skip", "left_pages", "no_images", "no_shadings", "mask_images",
                 "mask_shadings", "groups")


def new_stream(doc, data):
    x = doc.get_new_xref()
    doc.update_object(x, "<<>>")
    doc.update_stream(x, data)
    return x


def walk(pdf, colour, cmyk, kblack, richtext, write):
    """Every page's content and every form it draws, through the rewriter.

    Three rules keep one page from being paid for with another:
      · a page's streams are one program. A stream several pages share is rewritten in place only when every one of
        them wants the same thing from it; a page that differs gets a copy of its own.
      · a form is written once, so it is rewritten from what ALL the places that draw it agree on (merge_gs).
      · a page that is left alone — a blend mode that reads the numbers behind a colour, a stream the tracker cannot
        follow — keeps everything it draws exactly as it is: forms, pictures, gradients.
    """
    doc = pdf.doc
    lay = Layout(pdf)
    skip = mask_forms(pdf)
    rw = Rewriter(pdf, colour, cmyk, kblack, richtext)

    # ── 1. the pages
    P = []
    runs = {}                      # (stream, the state it is entered in, its resources) → its rewrite, or "unsafe"
    frozen = set()                 # forms nothing may touch
    for pno in range(doc.page_count):
        px = doc.page_xref(pno)
        res = pdf.page_resources(px)
        reach = lay.pages[pno]
        try:
            cxs = list(doc[pno].get_contents())
        except Exception:
            cxs = []
        rec = {"px": px, "res": res, "cxs": cxs, "counts": Counts(), "outs": [], "calls": [], "left": None, "whole": None}
        P.append(rec)
        if reach.risky and write:
            rec["left"] = "blend"
            rec["counts"] = Counts.left_alone(blend=True)
            frozen |= reach.forms
            continue
        counts = rec["counts"]
        st = State()
        try:
            whole = False
            for cx in cxs:
                key = (cx, st.sig(), id(res))
                hit = runs.get(key)
                if hit is None:
                    c = Counts()
                    try:
                        rw.forms = []
                        new = rw.run(doc.xref_stream(cx) or b"", res, st, c)
                        hit = (new, st.snap(), c, rw.forms, rw.clean)
                    except Unsafe:
                        hit = "unsafe"
                    runs[key] = hit
                elif hit != "unsafe":
                    st = hit[1].snap()
                if hit == "unsafe":
                    raise Unsafe()
                if not hit[4]:
                    whole = True           # an operator in one stream, its operands (or its path) in another
                    break
                rec["outs"].append((cx, hit[0]))
                counts.add(hit[2])
                rec["calls"].extend(hit[3])
            if whole:                      # read the page's streams as the one program they are
                counts = rec["counts"] = Counts()
                rw.forms = []
                rec["whole"] = (rw.run(b"\n".join((doc.xref_stream(cx) or b"") for cx in cxs), res, State(), counts),)
                rec["outs"], rec["calls"] = [], rw.forms
        except Exception:                  # Unsafe, or a stream that cannot be read
            rec["left"] = "unsafe"
            rec["counts"] = Counts.left_alone(counts.spots)
            rec["outs"], rec["calls"], rec["whole"] = [], [], None
            frozen |= reach.forms
        if reach.risky:
            rec["counts"].blend = 1        # (a scan: the findings stand, the page is marked)

    # ── 2. who draws which form, and from what state
    calls, callers, drawn = {}, {}, {}

    def note(who, lst):
        for x, g, dirty in lst:
            calls[x] = merge_gs(calls.get(x), g)
            callers.setdefault(x, []).append((who, dirty))
            drawn.setdefault(who, []).append(x)

    for pno, rec in enumerate(P):
        if not rec["left"]:
            note(("p", pno), rec["calls"])

    # ── 3. the forms, each after all that can draw it
    F = {}
    for x in lay.order:
        if x in skip:
            continue
        d = pdf.obj(x)
        if not isinstance(d, dict) or not pdf.is_stream(x):
            continue
        is_pattern = d.get("PatternType") == 1
        if str(d.get("Subtype", "")) != "Form" and not is_pattern:
            continue
        rec = F[x] = {"counts": Counts(), "new": None, "left": None, "pattern": is_pattern, "d": d}
        if x in frozen:
            rec["left"] = "frozen"
            continue
        g = calls[x].copy() if x in calls else GS()
        g.scale *= _mat_scale(pdf.res(d.get("Matrix")))
        res = pdf.res(d.get("Resources"))
        try:
            rw.forms = []
            rec["new"] = rw.run(doc.xref_stream(x) or b"", res if isinstance(res, dict) else {}, State(g), rec["counts"])
            note(("f", x), rw.forms)
        except Exception:
            rec["left"] = "unsafe"
            rec["new"] = None
            rec["counts"] = Counts.left_alone(rec["counts"].spots)
            frozen |= lay.below(x).forms - {x}

    # ── 4. a form that stays as it is must be drawn from the colour space the file had at that point: whoever
    #       draws it from another one (ours) is left as it is too
    todo = [x for x, rec in F.items() if rec["left"]]
    while todo:
        x = todo.pop()
        for who, dirty in callers.get(x, ()):
            if not dirty:
                continue
            rec = P[who[1]] if who[0] == "p" else F[who[1]]
            if rec["left"]:
                continue
            rec["left"] = "unsafe"
            rec["counts"] = Counts.left_alone(rec["counts"].spots)
            if who[0] == "f":
                rec["new"] = None
                todo.append(who[1])

    # ── 5. write
    if write:
        users = {}
        for pno, rec in enumerate(P):
            whole = rec["whole"]
            if whole is not None and not rec["left"] and whole[0] is not None:
                doc.xref_set_key(rec["px"], "Contents", "%d 0 R" % new_stream(doc, whole[0]))
                pdf.forget(rec["px"])
                continue
            asis = bool(rec["left"]) or whole is not None
            for i, cx in enumerate(rec["cxs"]):
                users.setdefault(cx, []).append((pno, i, None if asis else rec["outs"][i][1]))
        repl = {}
        for cx, lst in users.items():
            wants = {}
            for pno, i, want in lst:
                wants.setdefault(want, []).append((pno, i))
            if len(wants) == 1:
                want = next(iter(wants))
                if want is not None:
                    doc.update_stream(cx, want)
                continue
            # the stream no longer means the same on every page that uses it: what most pages want stays in place,
            # each other page gets a copy of its own
            stay = max(wants, key=lambda w: len(wants[w]))
            orig = doc.xref_stream(cx) or b""
            if stay is not None:
                doc.update_stream(cx, stay)
            for want, who in wants.items():
                if want is stay:
                    continue
                nx = new_stream(doc, orig if want is None else want)
                for pno, i in who:
                    repl.setdefault(pno, {})[i] = nx
        for pno, m in repl.items():
            rec = P[pno]
            doc.xref_set_key(rec["px"], "Contents", "[" + " ".join("%d 0 R" % m.get(i, cx) for i, cx in enumerate(rec["cxs"])) + "]")
            pdf.forget(rec["px"])
        for x, rec in F.items():
            if rec["new"] is not None and not rec["left"]:
                doc.update_stream(x, rec["new"])

    # ── 6. transparency groups that blend in RGB: a K-only black comes back from one as four inks
    def rgb_group(d):
        g = pdf.res(d.get("Group")) if isinstance(d, dict) else None
        return isinstance(g, dict) and "CS" in g and pdf.cs_kind(g.get("CS")) == "rgb"

    groups = []
    for rec in P:
        pd = pdf.obj(rec["px"])
        if not rec["left"] and rgb_group(pd):
            rec["counts"].rgb_groups += 1
            groups.append((rec["px"], pd))
    for x, rec in F.items():
        if not rec["left"] and not rec["pattern"] and rgb_group(rec["d"]):
            rec["counts"].rgb_groups += 1
            groups.append((x, rec["d"]))

    # ── 7. what a form found is counted on the first page that draws it
    W = Walked()
    seen = set()
    W.per_page = []
    for pno, rec in enumerate(P):
        c = rec["counts"]
        todo = [] if rec["left"] else list(drawn.get(("p", pno), ()))
        while todo:
            x = todo.pop()
            if x in seen or x not in F:
                continue
            seen.add(x)
            c.add(F[x]["counts"])
            if not F[x]["left"]:
                todo.extend(drawn.get(("f", x), ()))
        W.per_page.append(c)
    W.rest = Counts()
    for x, rec in F.items():
        if x not in seen:
            W.rest.add(rec["counts"])

    W.layout, W.skip, W.groups = lay, skip, groups
    W.left_pages = set(pno for pno, rec in enumerate(P) if rec["left"])
    W.mask_images, W.mask_shadings = set(), set()
    for x in skip:                         # what only builds a soft mask is never printed, and must not change
        b = lay.below(x)
        W.mask_images |= b.images
        W.mask_shadings |= b.shadings
    W.no_images, W.no_shadings = set(W.mask_images), set(W.mask_shadings)
    for pno in W.left_pages:
        W.no_images |= lay.pages[pno].images
        W.no_shadings |= lay.pages[pno].shadings
    for x, rec in F.items():
        if rec["left"]:
            b = lay.below(x)
            W.no_images |= b.images
            W.no_shadings |= b.shadings
    return W


def _shot(doc, pno, dpi):
    from PIL import Image
    p = doc[pno].get_pixmap(dpi=dpi, alpha=False)
    return Image.frombytes("RGB", (p.width, p.height), p.samples)


def _moved(a, b, level, pct):
    """Do two drawings of a page differ by more than `level` (of 255, any channel) on more than `pct` % of it?"""
    from PIL import ImageChops
    if a.size != b.size:
        return True
    r, g, bl = ImageChops.difference(a, b).split()
    h = ImageChops.lighter(ImageChops.lighter(r, g), bl).histogram()
    return 100.0 * sum(h[level + 1:]) / max(1, sum(h)) > pct


def switch_groups(pdf, W, big=False):
    """RGB transparency groups → DeviceCMYK, where that does not change the picture. A page with nothing see-through
    on it blends nothing, so its groups are switched outright. A page that does blend is drawn both ways first (all
    else is converted by now): when the two drawings differ to the eye, its groups stay as they are — and are
    reported as left, because a RIP re-separates everything inside an RGB group (a K-only black comes out as four
    inks). That is why a faint difference is not enough to keep one: measured on real jobs, soft shadows and
    feathered pictures move a channel by 20–35 of 255 on a few per cent of a page and nobody can tell, while one
    flat colour laid half see-through over another moves by 35+ over its whole area."""
    import fitz
    doc = pdf.doc
    lay = W.layout
    site, orig = {}, {}
    for owner, d in W.groups:
        ref = d.get("Group")
        s = (int(ref), "CS") if isinstance(ref, Ref) else (owner, "Group/CS")
        site[owner] = s
        if s not in orig:
            orig[s] = doc.xref_get_key(s[0], s[1])[1]
    if not site:
        return

    todo = []
    for pno in range(doc.page_count):
        if pno in W.left_pages or not lay.pages[pno].soft:
            continue
        mine = set(site[o] for o in ({doc.page_xref(pno)} | lay.pages[pno].forms) if o in site)
        if mine:
            todo.append((pno, mine))
    keep = set()
    probe = None
    if todo and not big:
        # A fresh reading of the document as it stands now. This one's own drawing cache still holds the pictures
        # as they were before they were converted — drawn from it, every page with a picture would seem to move.
        try:
            probe = fitz.open("pdf", doc.tobytes(garbage=0, deflate=False))
        except Exception:
            probe = None
    for n, (pno, mine) in enumerate(todo):
        if probe is None or n >= 400:
            keep |= mine
            continue
        try:
            a = _shot(probe, pno, 50)
            for s in mine:
                probe.xref_set_key(s[0], s[1], "/DeviceCMYK")
            b = _shot(probe, pno, 50)
            if _moved(a, b, 40, 1.0) or _moved(a, b, 24, 8.0):
                keep |= mine
        except Exception:
            keep |= mine
        for s in mine:
            try:
                probe.xref_set_key(s[0], s[1], orig[s])
            except Exception:
                pass
    if probe is not None:
        probe.close()
    for s in orig:
        if s not in keep:
            doc.xref_set_key(s[0], s[1], "/DeviceCMYK")
            pdf.forget(s[0])


# ───────────────────────────── gradients ─────────────────────────────
#
# A gradient is a function from a position (0..1 along the axis) to a colour. Converting only its end stops and
# letting the RIP run between them in CMYK gives a different middle (yellow → magenta passes through salmon instead
# of orange). So the ramp is walked in RGB, 256 steps, each step through the profile, and written back as a sampled
# function — the gradient the customer saw, in press inks.

RAMP = 256


class _NoEval(Exception):
    pass


def eval_fn(pdf, fn, t, cache):
    """The outputs of a PDF function (types 0 one-input, 2 and 3; or an array of one-output functions) at t."""
    fn = pdf.res(fn) if not isinstance(fn, Ref) else fn
    if isinstance(fn, list):
        outv = []
        for f in fn:
            outv.extend(eval_fn(pdf, f, t, cache))
        return outv
    x = int(fn) if isinstance(fn, Ref) else None
    d = pdf.obj(x) if x is not None else fn
    if not isinstance(d, dict):
        raise _NoEval()
    ft = d.get("FunctionType")
    dom = pdf.res(d.get("Domain")) or [0, 1]
    t = min(max(t, float(dom[0])), float(dom[1]))
    if ft == 2:
        c0 = [float(v) for v in (pdf.res(d.get("C0")) or [0.0])]
        c1 = [float(v) for v in (pdf.res(d.get("C1")) or [1.0])]
        n_ = float(d.get("N", 1))
        tn = t ** n_ if (t > 0 or n_ > 0) else 0.0
        return [a_ + tn * (b_ - a_) for a_, b_ in zip(c0, c1)]
    if ft == 3:
        fs = pdf.res(d.get("Functions")) or []
        bounds = [float(v) for v in (pdf.res(d.get("Bounds")) or [])]
        enc = [float(v) for v in (pdf.res(d.get("Encode")) or [])]
        if not fs or len(enc) < 2 * len(fs):
            raise _NoEval()
        k = 0
        while k < len(bounds) and t >= bounds[k]:
            k += 1
        k = min(k, len(fs) - 1)
        lo = float(dom[0]) if k == 0 else bounds[k - 1]
        hi = float(dom[1]) if k == len(fs) - 1 else bounds[k]
        e0, e1 = enc[2 * k], enc[2 * k + 1]
        u = e0 if hi == lo else e0 + (t - lo) * (e1 - e0) / (hi - lo)
        return eval_fn(pdf, fs[k], u, cache)
    if ft == 0 and x is not None:
        size = pdf.res(d.get("Size"))
        rng = [float(v) for v in (pdf.res(d.get("Range")) or [])]
        bps = d.get("BitsPerSample")
        if not (isinstance(size, list) and len(size) == 1 and bps in (8, 16) and len(rng) >= 2):
            raise _NoEval()
        m = len(rng) // 2
        if x not in cache:
            cache[x] = pdf.doc.xref_stream(x) or b""
        raw = cache[x]
        n_ = int(size[0])
        enc = [float(v) for v in (pdf.res(d.get("Encode")) or [0, n_ - 1])]
        dec = [float(v) for v in (pdf.res(d.get("Decode")) or rng)]
        span = float(dom[1]) - float(dom[0])
        e = enc[0] if span == 0 else enc[0] + (t - float(dom[0])) * (enc[1] - enc[0]) / span
        e = min(max(e, 0.0), n_ - 1.0)
        i0 = int(e)
        i1 = min(i0 + 1, n_ - 1)
        fr = e - i0
        step = bps // 8
        top = float((1 << bps) - 1)

        def sample(i, j):
            o = (i * m + j) * step
            if o + step > len(raw):
                return 0.0
            v = raw[o] if step == 1 else (raw[o] << 8) | raw[o + 1]
            return dec[2 * j] + (v / top) * (dec[2 * j + 1] - dec[2 * j])
        return [sample(i0, j) * (1 - fr) + sample(i1, j) * fr for j in range(m)]
    raise _NoEval()


def ramp_object(pdf, colour, fn, domain, made, write):
    """A new sampled function holding the RGB ramp `fn` in press CMYK; None when the ramp cannot be read."""
    key = (int(fn) if isinstance(fn, Ref) else ser(fn), tuple(domain))
    if key in made:
        return made[key]
    doc = pdf.doc
    cache = {}
    d0, d1 = float(domain[0]), float(domain[1])
    data = bytearray()
    try:
        for i in range(RAMP):
            t = d0 + (d1 - d0) * i / (RAMP - 1)
            v = eval_fn(pdf, fn, t, cache)
            if len(v) != 3:
                raise _NoEval()
            cm, _ = colour.rgb(v)
            data.extend(int(round(c * 255)) for c in cm)
    except (_NoEval, Exception):
        made[key] = None
        return None
    if not write:
        made[key] = 0
        return 0
    x = doc.get_new_xref()
    doc.update_object(x, "<</FunctionType 0/Domain[%s %s]/Range[0 1 0 1 0 1 0 1]/Size[%d]/BitsPerSample 8>>" % (num(d0), num(d1), RAMP))
    doc.update_stream(x, bytes(data))
    made[key] = x
    return x


def convert_shadings(pdf, colour, write, counts, leave=()):
    """Every gradient whose colours come from an RGB ramp → the same ramp in press CMYK. A mesh that carries its
    colours point by point in its stream is counted and left for the RIP. `leave`: gradients that must stay as they
    are — they shape a soft mask (its luminosity is the mask), or sit on a page that is left alone."""
    doc = pdf.doc
    made = {}
    for x in range(1, doc.xref_length()):
        if x in leave:
            continue
        try:
            src = doc.xref_object(x, compressed=True)
        except Exception:
            continue
        if "/ShadingType" not in src:
            continue
        d = pdf.obj(x)
        if not isinstance(d, dict):
            continue
        if "ShadingType" in d:
            targets = [("", d)]
        else:
            sh = d.get("Shading")
            targets = [("Shading/", sh)] if isinstance(sh, dict) and "ShadingType" in sh else []
        for prefix, sd in targets:
            if pdf.cs_kind(sd.get("ColorSpace"), counts.spots) != "rgb":
                continue
            counts.rgb_shadings += 1
            fn = sd.get("Function")
            new = None
            if fn is not None and sd.get("ShadingType") != 1:      # axial, radial, or a mesh coloured from a ramp
                dom = pdf.res(sd.get("Domain"))
                if not (isinstance(dom, list) and len(dom) == 2):
                    dom = [0, 1]
                new = ramp_object(pdf, colour, fn, dom, made, write)
            if new is None:
                counts.left_shadings += 1
                continue
            if write:
                doc.xref_set_key(x, prefix + "Function", "%d 0 R" % new)
                doc.xref_set_key(x, prefix + "ColorSpace", "/DeviceCMYK")
                bg = pdf.res(sd.get("Background"))
                if isinstance(bg, list) and len(bg) == 3:
                    cm, _ = colour.rgb([float(v) for v in bg])
                    doc.xref_set_key(x, prefix + "Background", "[%s]" % " ".join(num(c) for c in cm))
                pdf.forget(x)


# ───────────────────────────── pictures ─────────────────────────────

def image_xrefs(pdf, skip, leave=()):
    """Every picture in the file, except those that only build a soft mask or sit on a page that is left alone."""
    doc = pdf.doc
    masked = set(leave)
    for f in skip:
        d = pdf.obj(f)
        r = pdf.res(d.get("Resources")) if isinstance(d, dict) else None
        xo = pdf.res(r.get("XObject")) if isinstance(r, dict) else None
        if isinstance(xo, dict):
            masked.update(int(v) for v in xo.values() if isinstance(v, Ref))
    found = []
    for x in range(1, doc.xref_length()):
        if x in masked:
            continue
        try:
            if doc.xref_is_stream(x) and "/Subtype/Image" in doc.xref_object(x, compressed=True):
                found.append(x)
        except Exception:
            continue
    return found


def convert_images(pdf, colour, kblack, write, counts, skip, leave=()):
    doc = pdf.doc
    E = colour.E
    if True:
        for x in image_xrefs(pdf, skip, leave):
            d = pdf.obj(x)
            if not isinstance(d, dict) or d.get("ImageMask") is True:
                continue
            csv = d.get("ColorSpace")
            kind = pdf.cs_kind(csv, counts.spots)
            if kind == "indexed":
                arr = pdf.res(csv)
                if not (isinstance(arr, list) and len(arr) >= 4 and pdf.cs_kind(arr[1]) == "rgb"):
                    continue
                counts.rgb_images += 1
                if not write:
                    continue
                try:
                    look = arr[3]
                    if isinstance(look, Ref):
                        pal = doc.xref_stream(int(look)) or b""
                    else:
                        pal = _pdf_string_bytes(str(pdf.res(look)))
                    hival = int(pdf.res(arr[2]))
                    nb = bytearray()
                    for i in range(hival + 1):
                        r, g, b = (pal[i * 3 + j] if i * 3 + j < len(pal) else 0 for j in range(3))
                        cm, _ = colour.rgb((r / 255.0, g / 255.0, b / 255.0))
                        nb.extend(int(round(c * 255)) for c in cm)
                    doc.xref_set_key(x, "ColorSpace", "[/Indexed /DeviceCMYK %d <%s>]" % (hival, nb.hex()))
                    pdf.forget(x)
                except Exception:
                    counts.left_images += 1
                continue
            if kind != "rgb":
                continue
            counts.rgb_images += 1
            if not write:
                continue
            try:
                from PIL import ImageCms
                dec = pdf.res(d.get("Decode"))
                plain = dec is None or (isinstance(dec, list) and [float(v) for v in dec] == [0.0, 1.0] * (len(dec) // 2))
                if isinstance(pdf.res(d.get("Mask")), list) or not plain:
                    counts.left_images += 1      # a colour-key mask or a real Decode array is tied to the RGB values
                    continue
                img = _own_samples(pdf, x)
                if img is None:
                    counts.left_images += 1
                    continue
                # Word and PowerPoint store a see-through picture already blended into a matte colour: take the
                # matte out first, or the edges would be converted as the wrong colour
                sm_ref = d.get("SMask")
                sm = pdf.res(sm_ref)
                unmatte = None
                if isinstance(sm, dict) and "Matte" in sm:
                    matte = pdf.res(sm.get("Matte"))
                    alpha = _own_samples(pdf, int(sm_ref), "L") if isinstance(sm_ref, Ref) else None
                    if not (isinstance(matte, list) and len(matte) == 3) or alpha is None:
                        counts.left_images += 1
                        continue
                    img = _unmatte(E, img, alpha, [float(v) for v in matte])
                    unmatte = int(sm_ref)
                if kblack or colour.pc is None:
                    cm = E._to_cmyk_gcr(img, colour.profile)
                else:
                    cm = ImageCms.applyTransform(img, colour.pc.to_cmyk)
                filt = pdf.res(d.get("Filter"))
                was_jpeg = (isinstance(filt, Name) and str(filt) in ("DCTDecode", "JPXDecode")) or \
                           (isinstance(filt, list) and any(str(pdf.res(f)) in ("DCTDecode", "JPXDecode") for f in filt))
                if was_jpeg:
                    import io
                    buf = io.BytesIO()
                    cm.save(buf, "JPEG", quality=JPEG_Q, optimize=True)
                    doc.update_stream(x, buf.getvalue(), compress=False)
                    doc.xref_set_key(x, "Filter", "/DCTDecode")
                    # Pillow writes CMYK JPEGs the Adobe way (inverted, APP14 marker): the PDF must say so
                    doc.xref_set_key(x, "Decode", "[1 0 1 0 1 0 1 0]")
                else:
                    doc.update_stream(x, cm.tobytes(), compress=True)
                    doc.xref_set_key(x, "Decode", "null")
                doc.xref_set_key(x, "DecodeParms", "null")
                doc.xref_set_key(x, "ColorSpace", "/DeviceCMYK")
                doc.xref_set_key(x, "BitsPerComponent", "8")
                doc.xref_set_key(x, "Width", str(cm.size[0]))
                doc.xref_set_key(x, "Height", str(cm.size[1]))
                if unmatte is not None:
                    doc.xref_set_key(unmatte, "Matte", "null")
                    pdf.forget(unmatte)
                pdf.forget(x)
            except Exception:
                counts.left_images += 1


def _own_samples(pdf, x, mode="RGB"):
    """A picture's own samples as a PIL image — without its soft mask, whatever MuPDF would make of the pair."""
    import io
    import fitz
    from PIL import Image
    doc = pdf.doc
    try:
        info = doc.extract_image(x)
        im = Image.open(io.BytesIO(info["image"]))
        im.load()
        if im.mode in ("RGB", "L", "P", "RGBA", "LA", "1"):
            return im.convert(mode)
    except Exception:
        pass
    try:
        pix = fitz.Pixmap(doc, x)
        if pix.alpha:
            pix = fitz.Pixmap(pix, 0)
        want = fitz.csRGB if mode == "RGB" else fitz.csGRAY
        if pix.colorspace is None or pix.colorspace.n != want.n:
            pix = fitz.Pixmap(want, pix)
        return Image.frombytes(mode, (pix.width, pix.height), pix.samples)
    except Exception:
        return None


def _unmatte(E, img, alpha, matte):
    """c = m + (c' − m) / α — the picture as it was before it was blended into the matte colour m."""
    from PIL import Image
    if alpha.size != img.size:
        alpha = alpha.resize(img.size, Image.BILINEAR)
    outc = []
    for ch, m in zip(img.split(), matte):
        outc.append(E._imath("convert(min(max((float(c) - m) * 255.0 / max(float(a), 1.0) + m, 0), 255), 'L')",
                             c=ch, a=alpha, m=float(m) * 255.0))
    return Image.merge("RGB", outc)


def _pdf_string_bytes(src):
    """A palette given as a PDF string (literal or hex) → its bytes."""
    src = src.strip()
    if src.startswith("<"):
        h = re.sub(r"[^0-9A-Fa-f]", "", src)
        if len(h) % 2:
            h += "0"
        return bytes.fromhex(h)
    body = src[1:-1] if src.startswith("(") else src
    outb = bytearray()
    i, n = 0, len(body)
    esc = {"n": 10, "r": 13, "t": 9, "b": 8, "f": 12, "(": 40, ")": 41, "\\": 92}
    while i < n:
        c = body[i]
        if c == "\\" and i + 1 < n:
            nx = body[i + 1]
            if nx in esc:
                outb.append(esc[nx])
                i += 2
            elif nx in "01234567":
                j = i + 1
                while j < n and j < i + 4 and body[j] in "01234567":
                    j += 1
                outb.append(int(body[i + 1:j], 8) & 255)
                i = j
            elif nx in "\r\n":
                i += 2
            else:
                outb.append(ord(nx) & 255)
                i += 2
        else:
            outb.append(ord(c) & 255)
            i += 1
    return bytes(outb)


# ───────────────────────────── ink on the plates ─────────────────────────────

def separations(page, dpi):
    """The page as the RIP separates it: a CMYK image (PIL), 255 = solid ink. DeviceCMYK and grey pass through
    untouched; RGB goes through MuPDF's ICC conversion — so an RGB black shows up on all four plates, as it will."""
    import fitz
    from PIL import Image
    pix = page.get_pixmap(matrix=fitz.Matrix(dpi / 72.0, dpi / 72.0), colorspace=fitz.csCMYK, alpha=False)
    return Image.frombytes("CMYK", (pix.width, pix.height), pix.samples)


def ink_facts(cm, tac):
    from PIL import ImageChops, ImageStat
    c, m, y, k = cm.split()
    cov = [round(v / 255.0, 4) for v in ImageStat.Stat(cm).mean]
    quarter = ImageChops.add(ImageChops.add(c, m, 2.0), ImageChops.add(y, k, 2.0), 2.0)       # (C+M+Y+K)/4
    hist = quarter.histogram()
    total = max(1, sum(hist))
    thr = int(round(tac * 255.0 / 400.0))
    top = max(i for i, n in enumerate(hist) if n) if any(hist) else 0
    return cov, round(top * 400.0 / 255.0, 1), round(100.0 * sum(hist[thr + 1:]) / total, 2)


def cmd_seps(a):
    import fitz
    doc = fitz.open(a.src)
    if doc.needs_pass:
        out({"ok": False, "error": "password-protected"})
        return 2
    page = doc[max(0, min(doc.page_count - 1, a.page))]
    cm = separations(page, a.dpi)
    cov, tac_max, over = ink_facts(cm, a.tac)
    w, h = cm.size
    with open(a.out, "wb") as f:
        f.write(b"SEP1" + struct.pack("<III", w, h, 4))
        for plane in cm.split():
            f.write(plane.tobytes())
    out({"ok": True, "w": w, "h": h, "cov": cov, "tac_max": tac_max, "tac_over": over, "pages": doc.page_count})
    return 0


# ───────────────────────────── scan / fix ─────────────────────────────

def _scan_doc(doc, profile, tac, ink=True, max_ink_pages=40):
    pdf = Pdf(doc)
    colour = Colour(profile, True)
    W = walk(pdf, colour, True, True, True, write=False)
    per_page, rest = W.per_page, W.rest
    extra = Counts()
    convert_shadings(pdf, colour, False, extra, W.mask_shadings)
    # pictures: counted per page (a picture used on five pages is five problems on the plates). Pages that share
    # one resource dictionary share the answer — a 1,500-page file with one dictionary is read once, not 1,500 times.
    per_res = {}
    pages = []
    for pno, c in enumerate(per_page):
        d = c.as_dict()
        reach = W.layout.pages[pno]
        hit = per_res.get(id(reach))
        if hit is None:
            rgb_img, spots = 0, set()
            for x in reach.images:
                if x in W.mask_images:
                    continue
                od = pdf.obj(x)
                if not isinstance(od, dict) or od.get("ImageMask") is True:
                    continue
                kind = pdf.cs_kind(od.get("ColorSpace"), spots)
                if kind == "rgb":
                    rgb_img += 1
                elif kind == "indexed":
                    arr = pdf.res(od.get("ColorSpace"))
                    if isinstance(arr, list) and len(arr) >= 4 and pdf.cs_kind(arr[1]) == "rgb":
                        rgb_img += 1
            hit = per_res[id(reach)] = (rgb_img, spots)
        c.spots |= hit[1]
        d["rgb_images"] = hit[0]
        d["spots"] = sorted(c.spots)
        d["n"] = pno + 1
        if ink and pno < max_ink_pages:
            try:
                cov, tac_max, over = ink_facts(separations(doc[pno], 36.0), tac)
                d["cov"], d["tac_max"], d["tac_over"] = cov, tac_max, over
            except Exception:
                pass
        pages.append(d)
    return {
        "pages": pages,
        "rgb_shadings": extra.rgb_shadings,
        "left_shadings": extra.left_shadings,
        "spots": sorted(set().union(*[set(p["spots"]) for p in pages], extra.spots, rest.spots)) if pages else sorted(extra.spots),
        "other": rest.as_dict(),
        "profile": colour.profile_name,
    }


def cmd_scan(a):
    import fitz
    try:
        fitz.TOOLS.mupdf_display_errors(False)
    except Exception:
        pass
    doc = fitz.open(a.src)
    if doc.needs_pass:
        out({"ok": False, "error": "password-protected"})
        return 2
    r = _scan_doc(doc, a.profile, a.tac)
    r["ok"] = True
    out(r)
    return 0


def cmd_fix(a):
    import fitz
    try:
        fitz.TOOLS.mupdf_display_errors(False)
    except Exception:
        pass
    doc = fitz.open(a.src)
    if doc.needs_pass:
        out({"ok": False, "error": "password-protected"})
        return 2
    pdf = Pdf(doc)
    colour = Colour(a.profile, a.kblack)
    W = walk(pdf, colour, a.cmyk, a.kblack, a.richtext, write=True)
    extra = Counts()
    if a.cmyk:
        convert_shadings(pdf, colour, True, extra, W.no_shadings)
        convert_images(pdf, colour, a.kblack, True, extra, W.skip, W.no_images)
        try:
            big = os.path.getsize(a.src) > 400 * 1024 * 1024
        except OSError:
            big = True
        switch_groups(pdf, W, big)
    total = Counts()
    for c in W.per_page + [W.rest, extra]:
        total.add(c)
    # The result is written beside its final name and only takes that name once it is whole and has been read back:
    # a fix that fails or is stopped half way leaves nothing (and no older good copy overwritten) where the
    # customer's file is expected.
    part = a.out + ".part"
    try:
        doc.save(part, garbage=1, deflate=True)
        doc.close()
        # read the result back the way the scan reads any file: what is left is what the fix could not do
        back = fitz.open(part)
        try:
            after = _scan_doc(back, a.profile, a.tac, ink=False)
        finally:
            back.close()
        left = {k: sum(p.get(k, 0) for p in after["pages"]) + after["other"].get(k, 0)
                for k in ("rgb_ops", "rgb_black_text", "rich_text", "rich_fine", "rgb_images", "rgb_inline", "rgb_groups")}
        left["rgb_shadings"] = after["rgb_shadings"]
        left["unsafe"] = total.unsafe
        left["blend"] = total.blend
        look = look_check(a.src, part)
        if any(l.get("n") == 0 for l in look):
            out({"ok": False, "error": "the converted copy did not come out whole (it cannot be opened, or pages are missing) - nothing was saved"})
            return 1
        os.replace(part, a.out)
    finally:
        try:
            if os.path.exists(part):
                os.remove(part)
        except OSError:
            pass
    out({"ok": True, "pages": len(W.per_page), "changed": total.as_dict(), "left": left, "profile": colour.profile_name,
         "look": look})
    return 0


def look_check(src_path, out_path, limit=200):
    """Did any page change more than a colour conversion should? Both files drawn small and compared: a K-only
    black is lighter than an RGB one, a bright blue goes duller — but nothing may appear, vanish, invert or change
    its hue. Returns [{n, pct}] for the pages where more than 0.5 % of the area changed grossly; n = 0 stands for
    the file as a whole (it cannot be opened, or pages were gained or lost)."""
    import fitz
    from PIL import Image, ImageChops
    bad = []
    a = b = None
    try:
        a = fitz.open(src_path)
        try:
            b = fitz.open(out_path)
            n = b.page_count
        except Exception:
            return [{"n": 0, "pct": 100.0}]
        if n != a.page_count or n == 0:
            return [{"n": 0, "pct": 100.0}]
        pages = range(n) if n <= limit else sorted(set(int(i * (n - 1) / (limit - 1)) for i in range(limit)))
        for pno in pages:
            pa = a[pno].get_pixmap(dpi=60, alpha=False)
            pb = b[pno].get_pixmap(dpi=60, alpha=False)
            if (pa.width, pa.height) != (pb.width, pb.height):
                bad.append({"n": pno + 1, "pct": 100.0})
                continue
            A = Image.frombytes("RGB", (pa.width, pa.height), pa.samples)
            B = Image.frombytes("RGB", (pb.width, pb.height), pb.samples)
            light = ImageChops.difference(A.convert("L"), B.convert("L")).histogram()
            r, g, bl = ImageChops.difference(A, B).split()
            chan = ImageChops.lighter(ImageChops.lighter(r, g), bl).histogram()
            # lightness: 90 of 255 (K-only black against RGB black is ~35). One channel: 150 — the press cannot print
            # a pure RGB blue or green, and their honest conversion moves a channel by up to ~115
            gross = 100.0 * max(sum(light[90:]), sum(chan[150:])) / max(1, sum(light))
            if gross > 0.5:
                bad.append({"n": pno + 1, "pct": round(gross, 1)})
    except Exception:
        pass
    finally:
        for d in (a, b):
            try:
                if d is not None:
                    d.close()
            except Exception:
                pass
    return bad


def _page_box(pdf, px, key):
    """A page box as [x0, y0, x1, y1]; MediaBox and CropBox are inherited through the page tree. None when absent."""
    x, hops = int(px), 0
    while x and hops < 30:
        d = pdf.obj(x)
        if not isinstance(d, dict):
            return None
        v = pdf.res(d.get(key))
        if isinstance(v, list) and len(v) == 4:
            try:
                a = [float(pdf.res(n)) for n in v]
            except Exception:
                return None
            return [min(a[0], a[2]), min(a[1], a[3]), max(a[0], a[2]), max(a[1], a[3])]
        if key not in ("MediaBox", "CropBox"):
            return None
        p = d.get("Parent")
        x = int(p) if isinstance(p, Ref) else 0
        hops += 1
    return None


def _raw_key(doc, px, key):
    """A page key as the file writes it ("12 0 R", "<<…>>"), looked for up the page tree; None when nobody has it."""
    x, hops = int(px), 0
    while x and hops < 30:
        t, v = doc.xref_get_key(x, key)
        if t not in ("null", "undefined"):
            return v
        t, v = doc.xref_get_key(x, "Parent")
        x = int(v.split()[0]) if t == "xref" else 0
        hops += 1
    return None


def cmd_bleed(a):
    """Every page with `mm` of bleed around it, the page's own edges mirrored outward; the old page is the TrimBox.

    It is done inside the file, not by placing the pages into a new one: the page's boxes grow by the bleed, and one
    new stream in front of the page's own draws the mirrored strips from the page's content (kept as a form).
    Nothing else changes — a layer that is switched off stays off, form fields, notes, links and bookmarks stay.
    A page that already says where it is cut (a TrimBox inside the page) is left as it is.

    Where the bled page starts: at 0, 0 like every page a press tool expects — the page's content is moved by the
    bleed for that. A page with notes, links or form fields is not moved (they are placed by coordinates of their
    own and would stay behind): there the page box grows outward instead, and starts below zero."""
    import fitz
    try:
        fitz.TOOLS.mupdf_display_errors(False)
    except Exception:
        pass
    doc = fitz.open(a.src)
    if doc.needs_pass:
        out({"ok": False, "error": "password-protected"})
        return 2
    pdf = Pdf(doc)
    lap = 0.5
    mirrored = had = 0
    done = []                                     # (page, bleed in its own units) — for the look afterwards
    # Two anti-aliased edges that meet exactly leave a hairline on screen. So the mirror stands a hair INSIDE the
    # trim: the mirrored copy then reaches under the page itself and the join is covered. (The bleed starts 0.35 mm
    # into the picture instead of at its very edge — it is cut off anyway.)
    for pno in range(doc.page_count):
        px = doc.page_xref(pno)
        pd = pdf.obj(px)
        media = _page_box(pdf, px, "MediaBox")
        if media is None or not isinstance(pd, dict):
            continue
        crop = _page_box(pdf, px, "CropBox") or media
        x0, y0, x1, y1 = max(crop[0], media[0]), max(crop[1], media[1]), min(crop[2], media[2]), min(crop[3], media[3])
        w, h = x1 - x0, y1 - y0
        if w <= 1 or h <= 1:
            continue
        trim = _page_box(pdf, px, "TrimBox")
        if trim is not None and max(trim[0] - x0, trim[1] - y0, x1 - trim[2], y1 - trim[3]) > 0.5:
            had += 1
            continue
        uu = pd.get("UserUnit")
        b = (a.mm / MM_PER_PT) / (float(uu) if isinstance(uu, (int, float)) and not isinstance(uu, bool) and uu > 0 else 1.0)
        try:
            cxs = list(doc[pno].get_contents())
            data = b"\n".join((doc.xref_stream(cx) or b"") for cx in cxs)
        except Exception:
            continue
        res_raw = _raw_key(doc, px, "Resources") or "<<>>"
        grp_raw = _raw_key(doc, px, "Group") if "Group" in pd else None

        # the page's content, once more, as a form the strips can draw
        fx = doc.get_new_xref()
        doc.update_object(fx, "<</Type/XObject/Subtype/Form/BBox[%s %s %s %s]/Resources %s%s>>" % (
            num(x0), num(y0), num(x1), num(y1), res_raw, ("/Group " + grp_raw) if grp_raw else ""))
        doc.update_stream(fx, data)

        # the page gets resources of its own (it may share them with other pages) with that form in them
        if res_raw.strip().endswith(" R"):
            res_raw = doc.xref_object(int(res_raw.split()[0]), compressed=True)
        doc.xref_set_key(px, "Resources", res_raw)
        t, v = doc.xref_get_key(px, "Resources/XObject")
        if t == "xref":
            doc.xref_set_key(px, "Resources/XObject", doc.xref_object(int(v.split()[0]), compressed=True))
        elif t != "dict":
            doc.xref_set_key(px, "Resources/XObject", "<<>>")
        name, k = "SunderBleed", 0
        while doc.xref_get_key(px, "Resources/XObject/" + name)[0] not in ("null", "undefined"):
            k += 1
            name = "SunderBleed%d" % k
        doc.xref_set_key(px, "Resources/XObject/" + name, "%d 0 R" % fx)

        def strip(sx, sy, sw, sh, m):
            return ("q %s %s %s %s re W n %s cm /%s Do Q\n" % (num(sx), num(sy), num(sw), num(sh), m, name)).encode()
        g = b + lap
        L, R, B, T = num(2 * (x0 + lap)), num(2 * (x1 - lap)), num(2 * (y0 + lap)), num(2 * (y1 - lap))    # the mirror lines, doubled
        extra = (strip(x0 - b, y0 - b, g, g, "-1 0 0 -1 %s %s" % (L, B)) + strip(x1 - lap, y0 - b, g, g, "-1 0 0 -1 %s %s" % (R, B))
                 + strip(x0 - b, y1 - lap, g, g, "-1 0 0 -1 %s %s" % (L, T)) + strip(x1 - lap, y1 - lap, g, g, "-1 0 0 -1 %s %s" % (R, T))
                 + strip(x0 - b, y0, g, h, "-1 0 0 1 %s 0" % L) + strip(x1 - lap, y0, g, h, "-1 0 0 1 %s 0" % R)
                 + strip(x0, y0 - b, w, g, "1 0 0 -1 0 %s" % B) + strip(x0, y1 - lap, w, g, "1 0 0 -1 0 %s" % T))
        annots = pdf.res(pd.get("Annots"))
        depth, balanced = 0, True
        for kind, s_, e_ in lex(data):                 # a Q too many would close the move below half way down the page
            if kind == "op":
                op = data[s_:e_]
                if op == b"q":
                    depth += 1
                elif op == b"Q":
                    depth -= 1
                    if depth < 0:
                        balanced = False
                        break
        if balanced and not (isinstance(annots, list) and annots):
            pre = new_stream(doc, ("q 1 0 0 1 %s %s cm\n" % (num(b - x0), num(b - y0))).encode() + extra)
            post = new_stream(doc, b"\nQ\n")
            doc.xref_set_key(px, "Contents", "[" + " ".join("%d 0 R" % x for x in [pre] + cxs + [post]) + "]")
            box = "[0 0 %s %s]" % (num(w + 2 * b), num(h + 2 * b))
            trim = "[%s %s %s %s]" % (num(b), num(b), num(b + w), num(b + h))
        else:
            sx = new_stream(doc, extra)
            doc.xref_set_key(px, "Contents", "[" + " ".join("%d 0 R" % x for x in [sx] + cxs) + "]")
            box = "[%s %s %s %s]" % (num(x0 - b), num(y0 - b), num(x1 + b), num(y1 + b))
            trim = "[%s %s %s %s]" % (num(x0), num(y0), num(x1), num(y1))
        doc.xref_set_key(px, "MediaBox", box)
        doc.xref_set_key(px, "CropBox", "null")
        doc.xref_set_key(px, "BleedBox", box)
        doc.xref_set_key(px, "TrimBox", trim)
        pdf.forget(px)
        mirrored += 1
        done.append((pno, b * (float(uu) if isinstance(uu, (int, float)) and not isinstance(uu, bool) and uu > 0 else 1.0)))

    npages = doc.page_count
    part = a.out + ".part"
    try:
        doc.save(part, garbage=1, deflate=True)
        doc.close()
        # the page inside the trim must be the page that came in
        bad = []
        try:
            s, d = fitz.open(a.src), fitz.open(part)
            try:
                if s.page_count != d.page_count:
                    bad.append(0)
                step = max(1, len(done) // 200)
                for pno, bpt in done[::step]:
                    A = _shot(s, pno, 40)
                    r = d[pno].rect
                    p = d[pno].get_pixmap(dpi=40, alpha=False, clip=fitz.Rect(r.x0 + bpt, r.y0 + bpt, r.x1 - bpt, r.y1 - bpt))
                    from PIL import Image
                    Bm = Image.frombytes("RGB", (p.width, p.height), p.samples)
                    if Bm.size != A.size:
                        Bm = Bm.resize(A.size)
                    if _moved(A, Bm, 110, 2.0):
                        bad.append(pno + 1)
            finally:
                s.close()
                d.close()
        except Exception:
            bad.append(0)
        if bad:
            out({"ok": False, "error": "the page changed when the bleed was added (page %s) - nothing was saved" % ", ".join(str(n) for n in bad[:5])})
            return 1
        os.replace(part, a.out)
    finally:
        try:
            if os.path.exists(part):
                os.remove(part)
        except OSError:
            pass
    out({"ok": True, "pages": npages, "mirrored": mirrored, "had_trim": had})
    return 0


def main(argv=None):
    ap = argparse.ArgumentParser(description="PrintJi press tools")
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("seps")
    s.add_argument("--in", dest="src", required=True)
    s.add_argument("--page", type=int, default=0)
    s.add_argument("--dpi", type=float, default=50.8)
    s.add_argument("--out", required=True)
    s.add_argument("--tac", type=float, default=300.0)
    s = sub.add_parser("scan")
    s.add_argument("--in", dest="src", required=True)
    s.add_argument("--tac", type=float, default=300.0)
    s.add_argument("--profile")
    s = sub.add_parser("fix")
    s.add_argument("--in", dest="src", required=True)
    s.add_argument("--out", required=True)
    s.add_argument("--cmyk", action="store_true")
    s.add_argument("--kblack", action="store_true")
    s.add_argument("--richtext", action="store_true")
    s.add_argument("--profile")
    s.add_argument("--tac", type=float, default=300.0)
    s = sub.add_parser("bleed")
    s.add_argument("--in", dest="src", required=True)
    s.add_argument("--out", required=True)
    s.add_argument("--mm", type=float, default=3.0)
    a = ap.parse_args(argv)
    try:
        return {"seps": cmd_seps, "scan": cmd_scan, "fix": cmd_fix, "bleed": cmd_bleed}[a.cmd](a)
    except Exception as ex:
        import traceback
        out({"ok": False, "error": str(ex) or ex.__class__.__name__, "trace": traceback.format_exc()[-600:]})
        return 1


if __name__ == "__main__":
    sys.exit(main())
