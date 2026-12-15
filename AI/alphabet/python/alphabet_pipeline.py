"""
LSL Alphabet (31 letters) recognition pipeline: alphabet_v2_combined + Unknown check (package 1.0.0).

Reference implementation (numpy only). The webcam demo (demo/alphabet_demo.py) uses ONLY this class, and the
C# port (csharp/AlphabetRecognizer.cs) follows it line by line. It is separate from the Numbers pipeline: its own
model, classes, features, thresholds and package file.

Input per camera frame: the hands MediaPipe Hand Landmarker found (VIDEO mode, up to 2 hands, confidence 0.3),
each 21 points (x, y in pixels of the MediaPipe input frame in SELFIE (mirrored) orientation, as the
development webcam delivers it; z as returned), in MediaPipe's order, plus frame size and time in seconds.

Per frame:
  1. hands with palm length >= 3% of max(W, H); ONE hand is used: the one closest to the previous frame's
     hand (wrist), or the largest when there is no previous hand
  2. depth converted to the shared convention; 87 features (unrot_zres: wrist-centred, palm-scaled points WITH
     orientation, depth, 15 joint-bend cosines, 12 tip distances); MLP 87-128-128-31 + softmax
  3. Unknown check: the frame passes when the model's top probability >= 0.4003 (= the 2% quantile of correct
     held-out-signer predictions; same policy as numbers Level 2). WEAK: number signs were still accepted 78%.
Over time (as the original alphabet demo): last 0.5 s of frames; a new confident letter that held for 2 frames
clears older frames; < 3 frames -> WAITING; averaged confidence < 60% -> UNKNOWN; >= half of the frames fail
the check -> UNKNOWN; else LETTER. No hand for 2 frames -> NO_HAND (history cleared).
"""
import hashlib
import struct
from collections import deque
from dataclasses import dataclass
from pathlib import Path

import numpy as np

PACKAGE_FILE = "alphabet_pipeline.bytes"
MAGIC = b"LSLABC01"
NO_HAND, UNKNOWN, LETTER, WAITING = "no_hand", "unknown", "letter", "waiting"
FINGERS = [[1, 2, 3, 4], [5, 6, 7, 8], [9, 10, 11, 12], [13, 14, 15, 16], [17, 18, 19, 20]]
TIPS = [4, 8, 12, 16, 20]


# --------------------------------------------------------------------------- package file
def write_package(path, blocks):
    """Same layout as the numbers package, different magic: MAGIC(8) | int32 payload_len | MD5(16) | blocks."""
    out = bytearray()
    for name, v in blocks.items():
        nb = name.encode()
        if isinstance(v, str):
            data, kind, count = v.encode(), 2, len(v.encode())
        elif v.dtype == np.int32:
            data, kind, count = v.astype("<i4").tobytes(), 1, v.size
        else:
            data, kind, count = v.astype("<f4").tobytes(), 0, v.size
        out += struct.pack("<i", len(nb)) + nb + struct.pack("<ii", kind, count) + data
    payload = bytes(out)
    Path(path).write_bytes(MAGIC + struct.pack("<i", len(payload)) + hashlib.md5(payload).digest() + payload)


def read_package(path):
    raw = Path(path).read_bytes()
    if raw[:8] != MAGIC:
        raise ValueError(f"{path}: not an alphabet pipeline package")
    n = struct.unpack("<i", raw[8:12])[0]
    md5, payload = raw[12:28], raw[28:28 + n]
    if len(payload) != n or hashlib.md5(payload).digest() != md5:
        raise ValueError(f"{path}: package is damaged (checksum mismatch)")
    blocks, i = {}, 0
    while i < n:
        ln = struct.unpack("<i", payload[i:i + 4])[0]
        name = payload[i + 4:i + 4 + ln].decode()
        kind, count = struct.unpack("<ii", payload[i + 4 + ln:i + 12 + ln])
        i += 12 + ln
        size = count if kind == 2 else 4 * count
        data = payload[i:i + size]
        i += size
        blocks[name] = data.decode() if kind == 2 else np.frombuffer(data, "<i4" if kind == 1 else "<f4").copy()
    return blocks


# --------------------------------------------------------------------------- features (port of training code)
def palm_length(h):
    return float(np.hypot(*(np.asarray(h)[9, :2] - np.asarray(h)[0, :2])))


def features(h, W, H):
    """87 'unrot_zres' features of one hand (train_landmarks.make_features(z_mode='res', orient='unrot') after
    train_letters.depth_to_padded_convention(pad_used=0)), float32."""
    h = np.asarray(h, np.float64)
    big = max(W, H)
    padded = W + 2 * np.round(0.5 * big)
    z = h[:, 2] * (W / padded)                      # depth_to_padded_convention, pad 0
    xy = h[:, :2] - h[0, :2]
    s = float(np.hypot(*xy[9]))
    nxy = xy / s
    parts = [nxy[1:].reshape(-1)]
    zz = (z - z[0]) * padded
    parts.append(np.clip(zz[1:] / max(s, 1e-6), -3, 3))
    for fin in FINGERS:
        chain = [0] + fin
        for a, b, c in zip(chain, chain[1:], chain[2:]):
            u, w = nxy[a] - nxy[b], nxy[c] - nxy[b]
            parts.append([float((u * w).sum() / (np.linalg.norm(u) * np.linalg.norm(w) + 1e-6))])
    parts.append(np.linalg.norm(nxy[TIPS], axis=1))
    parts.append([np.linalg.norm(nxy[4] - nxy[t]) for t in TIPS[1:]])
    parts.append([np.linalg.norm(nxy[a] - nxy[b]) for a, b in zip(TIPS[1:], TIPS[2:])])
    return np.concatenate([np.asarray(p, np.float64).reshape(-1) for p in parts]).astype(np.float32)


@dataclass
class FrameCheck:
    hand: np.ndarray = None          # the hand used ([21,3]) or None
    index: int = -1                  # its index in the input list
    probs: np.ndarray = None
    pred: int = -1
    msp: float = 0.0
    accepted: bool = False


@dataclass
class Result:
    kind: str                        # no_hand | unknown | letter | waiting
    letter: str = ""
    confidence: float = 0.0
    model_top: str = ""              # diagnostics only
    reason: str = ""
    failed_frames: int = 0
    checked_frames: int = 0
    avg_probs: np.ndarray = None
    frame: FrameCheck = None


class AlphabetPipeline:
    def __init__(self, package_dir=None):
        package_dir = Path(package_dir or Path(__file__).resolve().parents[1])
        b = read_package(package_dir / PACKAGE_FILE)
        self.version = b["version"]
        self.classes = b["classes"].split("\n")
        dims = b["layer_dims"]
        self.mu, self.sd = b["feature_mean"].astype(np.float64), b["feature_std"].astype(np.float64)
        self.layers = [(b[f"w{i}"].reshape(dims[i + 1], dims[i]).astype(np.float64), b[f"b{i}"].astype(np.float64))
                       for i in range(len(dims) - 1)]
        det, tmp, unk = b["detection"], b["temporal"], b["unknown"]
        self.max_hands, self.min_palm_frac = int(det[0]), float(det[4])
        self.window_s, self.min_frames, self.min_conf, self.missing_frames = float(tmp[0]), int(tmp[1]), float(tmp[2]), int(tmp[3])
        self.reset_conf, self.reset_agree = float(tmp[4]), int(tmp[5])
        self.msp_thr, self.fail_share = float(unk[0]), float(unk[1])
        self._selftest(b["selftest"].reshape(-1, int(b["selftest_width"][0])))
        self.reset()

    def classify(self, f):
        x = (f.astype(np.float64) - self.mu) / self.sd
        for i, (w, b) in enumerate(self.layers):
            x = w @ x + b
            if i < len(self.layers) - 1:
                x = np.maximum(x, 0)
        e = np.exp(x - x.max())
        return e / e.sum()

    def pick_hand(self, hands, W, H, prev_wrist):
        cands = []
        for i, h in enumerate(hands[:self.max_hands]):
            h = np.asarray(h, np.float64)
            pm = palm_length(h) / max(W, H)
            if pm >= self.min_palm_frac:
                cands.append((h, pm, i))
        if not cands:
            return None, -1
        if len(cands) == 1 or prev_wrist is None:
            c = max(cands, key=lambda c: c[1])
        else:
            c = min(cands, key=lambda c: np.hypot(*(c[0][0, :2] - prev_wrist)))
        return c[0], c[2]

    def check_frame(self, hands, W, H, prev_wrist=None):
        fc = FrameCheck()
        fc.hand, fc.index = self.pick_hand(hands, W, H, prev_wrist)
        if fc.hand is None:
            return fc
        fc.probs = self.classify(features(fc.hand, W, H))
        fc.pred = int(np.argmax(fc.probs))
        fc.msp = float(fc.probs[fc.pred])
        fc.accepted = fc.msp >= self.msp_thr
        return fc

    def reset(self):
        self.hist = deque()             # (t, probs, accepted)
        self.gone, self.prev_wrist = 0, None

    def process(self, hands, W, H, t):
        fc = self.check_frame(hands, W, H, self.prev_wrist)
        if fc.hand is not None:
            self.gone, self.prev_wrist = 0, fc.hand[0, :2].copy()
            p = fc.probs
            k = int(p.argmax())
            if self.hist and int(np.mean([q for _, q, _ in self.hist], 0).argmax()) != k and p.max() >= self.reset_conf \
                    and len(self.hist) >= self.min_frames \
                    and all(int(q.argmax()) == k for _, q, _ in list(self.hist)[-self.reset_agree:]):
                self.hist.clear()       # the sign changed: start fresh
            self.hist.append((t, p, fc.accepted))
            while self.hist and t - self.hist[0][0] > self.window_s:
                self.hist.popleft()
        else:
            self.prev_wrist = None
            self.gone += 1
            if self.gone >= self.missing_frames:
                self.hist.clear()
        r = Result(kind=WAITING, frame=fc)
        if fc.hand is None and self.gone >= self.missing_frames:
            r.kind, r.reason = NO_HAND, "no hand detected"
            return r
        if len(self.hist) < self.min_frames:
            return r
        r.avg_probs = np.mean([q for _, q, _ in self.hist], 0)
        top = int(np.argmax(r.avg_probs))
        r.model_top, r.confidence = self.classes[top], float(r.avg_probs[top])
        r.checked_frames = len(self.hist)
        r.failed_frames = sum(not a for _, _, a in self.hist)
        if r.confidence < self.min_conf:
            r.kind, r.reason = UNKNOWN, f"model unsure (maybe {r.model_top}, {100 * r.confidence:.0f}%)"
        elif r.failed_frames >= self.fail_share * r.checked_frames:
            r.kind, r.reason = UNKNOWN, f"not a known letter (model said {r.model_top})"
        else:
            r.kind, r.letter = LETTER, r.model_top
        return r

    def _selftest(self, rows):
        """Embedded frames with the results computed at build time; any mismatch -> refuse to run."""
        if len(rows) < 8:
            raise RuntimeError("alphabet pipeline package has no self-test frames")
        for row in rows:
            W, H = float(row[0]), float(row[1])
            fc = self.check_frame([row[2:65].reshape(21, 3)], W, H)
            if not (fc.pred == int(row[65]) and fc.accepted == bool(row[66]) and abs(fc.msp - float(row[67])) < 1e-4):
                raise RuntimeError("alphabet pipeline self-test failed: package and code do not match")
