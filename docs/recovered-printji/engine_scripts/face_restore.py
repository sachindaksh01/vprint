"""
PrintJi — face restore (GFPGAN v1.4 ONNX + YuNet detector).

The face pack folder (--face-dir) contains:
    GFPGANv1.4.onnx        the restorer (Apache-2.0, TencentARC)
    yunet.onnx             OpenCV-zoo face detector (MIT)
    deps/                  numpy + opencv-python-headless + onnxruntime site-packages

Everything loads lazily from the pack, so the base engine stays small. The public
entry is restore(pil_img, face_dir) -> (pil_img, face_count): every detected face is
aligned to 512, restored, and pasted back under a feathered ellipse mask.
"""
import os
import sys

_TEMPLATE = [  # FFHQ 512 five-point template (eye L, eye R, nose, mouth L, mouth R)
    (192.98138, 239.94708), (318.90277, 240.1936), (256.63416, 314.01935),
    (201.26117, 371.41043), (313.08905, 371.15118),
]


def _load_deps(face_dir):
    deps = os.path.join(face_dir, "deps")
    if os.path.isdir(deps) and deps not in sys.path:
        sys.path.insert(0, deps)
    import numpy  # noqa: F401
    import cv2
    import onnxruntime
    return cv2, onnxruntime


def restore(pil_img, face_dir):
    """Restore every face; returns (PIL image, faces_restored). Raises on missing pack."""
    if not face_dir or not os.path.isfile(os.path.join(face_dir, "GFPGANv1.4.onnx")):
        raise RuntimeError("face pack not installed")
    cv2, ort = _load_deps(face_dir)
    import numpy as np
    from PIL import Image

    rgb = pil_img.convert("RGB")
    img = cv2.cvtColor(np.array(rgb), cv2.COLOR_RGB2BGR)
    h, w = img.shape[:2]

    det = cv2.FaceDetectorYN.create(os.path.join(face_dir, "yunet.onnx"), "", (w, h),
                                    score_threshold=0.7)
    det.setInputSize((w, h))
    _, faces = det.detect(img)
    if faces is None or len(faces) == 0:
        return pil_img, 0

    sess = ort.InferenceSession(os.path.join(face_dir, "GFPGANv1.4.onnx"),
                                providers=["CPUExecutionProvider"])
    in_name = sess.get_inputs()[0].name
    tpl = np.array(_TEMPLATE, dtype=np.float32)

    done = 0
    for f in faces[:8]:                      # a group photo is fine; cap the work
        lm = f[4:14].reshape(5, 2).astype(np.float32)
        # order safety: eyes by x, mouths by x (person-left/right naming varies)
        eyes = sorted(lm[0:2], key=lambda p: p[0])
        mouth = sorted(lm[3:5], key=lambda p: p[0])
        src5 = np.array([eyes[0], eyes[1], lm[2], mouth[0], mouth[1]], dtype=np.float32)

        m, _ = cv2.estimateAffinePartial2D(src5, tpl, method=cv2.LMEDS)
        if m is None:
            continue
        crop = cv2.warpAffine(img, m, (512, 512), borderMode=cv2.BORDER_REFLECT)

        x = crop[:, :, ::-1].astype(np.float32) / 255.0     # BGR→RGB, 0..1
        x = (x - 0.5) / 0.5
        x = x.transpose(2, 0, 1)[None]
        try:
            y = sess.run(None, {in_name: x})[0][0]
        except Exception:
            continue
        y = y.clip(-1, 1)
        y = ((y + 1) * 0.5 * 255.0).transpose(1, 2, 0).astype(np.uint8)   # RGB
        restored = y[:, :, ::-1]                                          # back to BGR

        # feathered ellipse mask → no hard seams on the paste-back
        mask = np.zeros((512, 512), dtype=np.float32)
        cv2.ellipse(mask, (256, 272), (200, 232), 0, 0, 360, 1.0, -1)
        mask = cv2.GaussianBlur(mask, (0, 0), 22)

        inv = cv2.invertAffineTransform(m)
        back = cv2.warpAffine(restored, inv, (w, h), flags=cv2.INTER_LINEAR)
        mback = cv2.warpAffine(mask, inv, (w, h), flags=cv2.INTER_LINEAR)[:, :, None]
        img = (back.astype(np.float32) * mback + img.astype(np.float32) * (1 - mback)).astype(np.uint8)
        done += 1

    out = Image.fromarray(cv2.cvtColor(img, cv2.COLOR_BGR2RGB))
    return out, done
