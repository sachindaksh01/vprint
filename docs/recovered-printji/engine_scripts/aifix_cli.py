"""
PrintJi Design Fix — CLI wrapper for the C# app (one file per call, one JSON line out).

  python aifix_cli.py --in art.jpg --w 90 --h 55 --bleed 3 --dpi 300 --mode fill
                      --out card.pdf --jpg card_fixed.jpg --png preview.png
                      [--no-sharpen] [--no-denoise] [--no-marks]
"""
import os
import sys
import json
import argparse

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import aifix_engine as E   # noqa: E402


def main(argv=None):
    ap = argparse.ArgumentParser(description="Make an AI-generated JPG/PNG print-ready")
    ap.add_argument("--in", dest="src", required=True, help="source JPG/PNG")
    ap.add_argument("--w", type=float, required=True, help="trim width in mm")
    ap.add_argument("--h", type=float, required=True, help="trim height in mm")
    ap.add_argument("--bleed", type=float, default=3.0)
    ap.add_argument("--dpi", type=int, default=300)
    ap.add_argument("--mode", default="fill", choices=list(E.MODES))
    ap.add_argument("--out", help="print-ready PDF path")
    ap.add_argument("--jpg", help="also write the fixed JPG")
    ap.add_argument("--png", help="write a screen preview PNG (trim line drawn)")
    ap.add_argument("--no-sharpen", action="store_true")
    ap.add_argument("--no-denoise", action="store_true")
    ap.add_argument("--no-marks", action="store_true")
    ap.add_argument("--wm", action="store_true", help="stamp the image outputs with the DEMO watermark")
    ap.add_argument("--sr", action="store_true", help="use the AI upscaler (Real-ESRGAN) when enlarging")
    ap.add_argument("--sr-dir", dest="sr_dir", help="folder containing realesrgan-ncnn-vulkan.exe")
    ap.add_argument("--cmyk", action="store_true", help="convert to CMYK with 100%% GCR (neutrals = pure K)")
    ap.add_argument("--no-crisp", action="store_true", help="skip the K-plate text-edge solidify")
    ap.add_argument("--proof", action="store_true", help="soft-proof the preview PNGs in CMYK")
    ap.add_argument("--compare-png", dest="compare_png", help="also write the UNFIXED artwork preview (same geometry)")
    ap.add_argument("--page", type=int, default=0, help="0-based page when the source is a PDF")
    ap.add_argument("--trim-white", action="store_true", help="auto-trim uniform near-white borders")
    ap.add_argument("--sr-model", dest="sr_model", default="auto", choices=["auto", "photo", "art"],
                    help="AI upscale model: auto=balanced, photo=x4plus, art=flat poster art")
    ap.add_argument("--clean", type=float, default=-1.0,
                    help="clean-up strength 0..1 (0 off, .3 light, .6 medium, 1 strong); -1 = from --no-denoise")
    ap.add_argument("--no-auto-color", dest="no_auto_color", action="store_true",
                    help="skip the photo auto white-balance/levels")
    ap.add_argument("--face", action="store_true", help="restore faces (GFPGAN) — needs the face pack")
    ap.add_argument("--face-dir", dest="face_dir", help="folder containing the face pack")
    ap.add_argument("--icc", dest="icc", default=None,
                    help="press CMYK profile (path or file name); default = CorelDRAW's own, then ISO Coated v2 / FOGRA39 / ...")
    # ── press safety ──
    ap.add_argument("--ink-limit", dest="ink_limit", type=float, default=300.0,
                    help="total ink limit %% (coated 300, uncoated 270, newsprint 240); 0 = off")
    ap.add_argument("--no-rich-black", dest="no_rich_black", action="store_true",
                    help="leave big solid blacks on K alone (no CMY bed under them)")
    ap.add_argument("--no-skin-guard", dest="no_skin_guard", action="store_true",
                    help="allow skin to fall under the K-only neutral rule")
    # ── scan / phone-photo repair ──
    ap.add_argument("--deskew", action="store_true", help="straighten a crooked scan")
    ap.add_argument("--descreen", type=float, default=0.0,
                    help="remove the halftone screen of something already printed, 0..1 (0 = off)")
    ap.add_argument("--dust", action="store_true", help="remove dust and scratches")
    ap.add_argument("--perspective", action="store_true",
                    help="square up a card or page photographed at an angle")
    # ── background cutout ──
    ap.add_argument("--cutout", action="store_true",
                    help="take a plain background off (white studio sheet, flat colour)")
    ap.add_argument("--cutout-bg", dest="cutout_bg", default=None,
                    help="what goes behind the subject: transparent (default) or a colour like #FFFFFF")
    # ── the before/after sheet for the customer ──
    ap.add_argument("--sheet", help="one-page before/after sheet (.pdf, or .jpg / .png to send on WhatsApp)")
    ap.add_argument("--sheet-title", dest="sheet_title", help="the line at the top of the sheet (the shop's name)")
    ap.add_argument("--sheet-note", dest="sheet_note", help="the line at the bottom of the sheet")
    args = ap.parse_args(argv)

    try:
        if not os.path.isfile(args.src):
            raise FileNotFoundError(f"file not found: {args.src}")
        res = E.fix(args.src, args.w, args.h, bleed_mm=args.bleed, dpi=args.dpi, mode=args.mode,
                    sharpen=not args.no_sharpen, denoise=not args.no_denoise, marks=not args.no_marks,
                    out_pdf=args.out, out_jpg=args.jpg, preview_png=args.png, watermark=args.wm,
                    use_sr=args.sr, sr_dir=args.sr_dir, cmyk=args.cmyk, crisp=not args.no_crisp,
                    proof=args.proof, compare_png=args.compare_png, page=args.page,
                    trim_white=args.trim_white, sr_model=args.sr_model,
                    clean=args.clean, auto_color=not args.no_auto_color,
                    face=args.face, face_dir=args.face_dir, cmyk_profile=args.icc,
                    ink_limit=args.ink_limit, rich_black=not args.no_rich_black,
                    skin_guard=not args.no_skin_guard,
                    deskew=args.deskew, descreen=args.descreen, dust=args.dust,
                    perspective=args.perspective, cutout=args.cutout, cutout_bg=args.cutout_bg,
                    sheet=args.sheet, sheet_title=args.sheet_title, sheet_note=args.sheet_note)
        print(json.dumps(res))
        return 0
    except Exception as e:
        print(json.dumps({"ok": False, "error": str(e)}))
        print(f"[aifix] FAILED: {e}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
