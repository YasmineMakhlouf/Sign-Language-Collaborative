"""
LSL Numbers 0-10 recognition pipeline — numbers_v2_handcount + Unknown Level 2 (package 1.0.0).

Reference implementation (numpy only). The webcam demo uses ONLY this class, and the C# port
(csharp/NumbersRecognizer.cs) follows it line by line. The classifier, the Unknown Level 2 rejection, the
finger consistency check and the temporal smoothing are one unit: there is no public way to get a number
without the rejection.

Input per camera frame: the hands MediaPipe Hand Landmarker found (VIDEO mode, up to 2 hands, confidence
0.3), each 21 points (x, y in pixels of the MediaPipe input frame in SELFIE (mirrored) orientation, as the
development webcam delivers it; z as returned), in MediaPipe's order,
plus the frame size and a timestamp in seconds.

Per frame:
  1. keep hands with palm length (wrist -> middle knuckle) >= 3% of max(W, H); at most 2
  2. features (28): per hand 11 finger-extension / thumb-folding measures, hands ordered left-to-right on
     screen; second-hand flag; 5 relative values; MLP 28-128-128-11 + softmax
  3. Unknown Level 2 (frame passes when ALL hold):
       margin (top - second probability) >= 0.1633
       hand shape (wrist-centred, palm-scaled, rotated upright; one hand also mirrored) within 1.392 of the
       5th nearest development photo of the predicted number with the same hand count
       finger check: a predicted one-hand 2 needs the ring-finger extension inside the labelled 2s' range
Over time (as the original demo):
  hand count stable over the last 10 frames (>= 70%); frames of the last 0.5 s with that count averaged;
  < 3 frames -> WAITING; averaged confidence < 60% -> UNKNOWN; >= half of those frames fail the check ->
  UNKNOWN; else NUMBER. No hand for 2 frames -> NO_HAND (history cleared). Hand count changing -> HANDS_CHANGING.
"""
import hashlib
import struct
from collections import deque
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np

PACKAGE_FILE = "numbers_pipeline.bytes"
MAGIC = b"LSLNUM01"
NO_HAND, UNKNOWN, NUMBER, WAITING, HANDS_CHANGING = "no_hand", "unknown", "number", "waiting", "hands_changing"
FINGER_COLS = {"thumb": 0, "index": 5, "middle": 6, "ring": 7, "little": 8}


# --------------------------------------------------------------------------- package file
def write_package(path, blocks):
    """blocks: dict name -> np.float32 array | np.int32 array | str. Layout (little-endian):
    MAGIC(8) | int32 payload_len | 16-byte MD5 of payload | payload = blocks:
    int32 name_len, name utf8, int32 kind (0 float32, 1 int32, 2 utf8), int32 count, data."""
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
        raise ValueError(f"{path}: not a numbers pipeline package")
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
    return float(np.hypot(*(h[9, :2] - h[0, :2])))


def extension_features(h):
    """11 measures of one hand [21,>=2] (train_numbers_v2.extension_features), float64."""
    xy = np.asarray(h, np.float64)[:, :2]

    def dd(a, b):
        return float(np.hypot(*(a - b)))
    palm = dd(xy[9], xy[0]) + 1e-6
    c = xy[[0, 5, 9, 13, 17]].mean(0)
    th = xy[4]
    f = [dd(th, c) / palm, (dd(th, c) - dd(xy[5], c)) / palm, dd(th, xy[5]) / palm, dd(th, xy[17]) / palm,
         dd(th, xy[0]) / palm]
    for m, t in ((5, 8), (9, 12), (13, 16), (17, 20)):
        f.append(dd(xy[t], xy[0]) / (dd(xy[m], xy[0]) + 1e-6))
    f.append(np.mean([dd(xy[t], c) / palm for t in (8, 12, 16, 20)]))
    f.append(dd(xy[8], xy[20]) / palm)
    return np.array(f, np.float64)


def order_hands(hands):
    """Single hand -> slot 0; two hands -> the one further left on screen (smaller wrist x) first."""
    if len(hands) == 2 and hands[1][0, 0] < hands[0][0, 0]:
        return [hands[1], hands[0]]
    return list(hands)


def model_features(hands):
    h = order_hands(hands)
    f1 = extension_features(h[0])
    f2 = extension_features(h[1]) if len(h) > 1 else np.zeros(11)
    rel = np.zeros(5)
    if len(h) > 1:
        a, b = np.asarray(h[0], np.float64), np.asarray(h[1], np.float64)
        pa, pb = palm_length(a), palm_length(b)
        v = (b[0, :2] - a[0, :2]) / ((pa + pb) / 2)
        da, db = a[9, :2] - a[0, :2], b[9, :2] - b[0, :2]
        ang = np.arctan2(db[0], -db[1]) - np.arctan2(da[0], -da[1])
        rel = np.array([v[0], v[1], np.log(pb / pa), np.cos(ang), np.sin(ang)])
    return np.concatenate([f1, f2, [1.0 if len(h) > 1 else 0.0], rel]).astype(np.float32)


def upright_shape(h):
    """42 values: wrist-centred, palm-scaled, rotated so wrist -> middle knuckle points up."""
    xy = np.asarray(h, np.float64)[:, :2] - np.asarray(h, np.float64)[0, :2]
    xy = xy / (np.hypot(*xy[9]) + 1e-6)
    a = np.arctan2(xy[9, 0], -xy[9, 1])
    c, s = np.cos(-a), np.sin(-a)
    return np.stack([c * xy[:, 0] - s * xy[:, 1], s * xy[:, 0] + c * xy[:, 1]], 1).reshape(-1)


def shape_vectors(hands):
    """[(vector 84)], plus the mirrored variant for one hand."""
    h = order_hands(hands)
    a = upright_shape(h[0])
    b = upright_shape(h[1]) if len(h) > 1 else np.zeros(42)
    out = [np.concatenate([a, b])]
    if len(h) == 1:
        m = a.reshape(21, 2).copy()
        m[:, 0] *= -1
        out.append(np.concatenate([m.reshape(-1), b]))
    return out


def finger_states(f11):
    """Display only: (thumb, index, middle, ring, little) extended? from the 11 measures of one hand."""
    return [bool(f11[0] > 0.55)] + [bool(v > 1.30) for v in f11[5:9]]


# --------------------------------------------------------------------------- results
@dataclass
class FrameCheck:
    n_hands: int
    hands: list                     # kept hands (MediaPipe order), each [21,3]
    kept_index: list                # indices into the input list
    probs: np.ndarray = None
    pred: int = -1
    margin: float = 0.0
    shape_dist: float = float("inf")
    finger_ok: bool = True
    finger_note: str = ""
    accepted: bool = False
    features: np.ndarray = None


@dataclass
class Result:
    kind: str                       # no_hand | unknown | number | waiting | hands_changing
    number: int = -1                # 0-10 when kind == number
    confidence: float = 0.0         # averaged probability of the model's top number
    model_top: int = -1             # model's top number (also when Unknown)
    reason: str = ""
    failed_frames: int = 0
    checked_frames: int = 0
    avg_probs: np.ndarray = None
    stable_hands: int = None
    hand_share: float = 0.0
    frame: FrameCheck = None
    details: dict = field(default_factory=dict)


# --------------------------------------------------------------------------- pipeline
class NumbersPipeline:
    def __init__(self, package_dir=None):
        package_dir = Path(package_dir or Path(__file__).resolve().parents[1])
        b = read_package(package_dir / PACKAGE_FILE)
        self.version = b["version"]
        self.classes = b["classes"].split("\n")
        dims = b["layer_dims"]
        self.mu, self.sd = b["feature_mean"].astype(np.float64), b["feature_std"].astype(np.float64)
        self.layers = []
        for i in range(len(dims) - 1):
            self.layers.append((b[f"w{i}"].reshape(dims[i + 1], dims[i]).astype(np.float64), b[f"b{i}"].astype(np.float64)))
        det, tmp, unk = b["detection"], b["temporal"], b["unknown_l2"]
        self.max_hands, self.min_palm_frac = int(det[0]), float(det[4])
        self.window_s, self.min_frames, self.min_conf = float(tmp[0]), int(tmp[1]), float(tmp[2])
        self.missing_frames, self.hc_frames, self.hc_agree = int(tmp[3]), int(tmp[4]), float(tmp[5])
        self.margin_thr, self.max_dist, self.k, self.fail_share = float(unk[0]), float(unk[1]), int(unk[2]), float(unk[3])
        fc = b["finger_check"].reshape(-1, 4)
        self.finger_bounds = {int(r[0]): [] for r in fc}
        for r in fc:
            self.finger_bounds[int(r[0])].append((int(r[1]), float(r[2]), float(r[3])))
        refs, idx = b["refs"].reshape(-1, int(b["ref_dim"][0])).astype(np.float64), b["refs_index"].reshape(-1, 4)
        self.refs = {(int(c), int(h)): refs[o:o + n] for c, h, o, n in idx}
        self._selftest(b["selftest"].reshape(-1, int(b["selftest_width"][0])))
        self.reset()

    # ---- frame stage
    def filter_hands(self, hands, W, H):
        kept, idx = [], []
        for i, h in enumerate(hands):
            h = np.asarray(h, np.float64)
            if palm_length(h) / max(W, H) >= self.min_palm_frac and len(kept) < self.max_hands:
                kept.append(h)
                idx.append(i)
        return kept, idx

    def classify(self, f):
        x = (f.astype(np.float64) - self.mu) / self.sd
        for i, (w, b) in enumerate(self.layers):
            x = w @ x + b
            if i < len(self.layers) - 1:
                x = np.maximum(x, 0)
        e = np.exp(x - x.max())
        return e / e.sum()

    def check_frame(self, hands, W, H):
        kept, idx = self.filter_hands(hands, W, H)
        fc = FrameCheck(len(kept), kept, idx)
        if not kept:
            return fc
        fc.features = model_features(kept)
        fc.probs = self.classify(fc.features)
        s = np.sort(fc.probs)
        fc.pred, fc.margin = int(np.argmax(fc.probs)), float(s[-1] - s[-2])
        ref = self.refs.get((fc.pred, len(kept)))
        if ref is not None:
            fc.shape_dist = min(float(np.sort(np.linalg.norm(ref - q, axis=1))[self.k - 1]) for q in shape_vectors(kept))
        if len(kept) == 1 and fc.pred in self.finger_bounds:
            for col, lo, hi in self.finger_bounds[fc.pred]:
                v = float(fc.features[col])
                if not lo <= v <= hi:
                    fc.finger_ok = False
                    fc.finger_note = f"{[k for k, c in FINGER_COLS.items() if c == col][0]} {v:.2f} not in {lo:.2f}-{hi:.2f}"
        fc.accepted = fc.margin >= self.margin_thr and fc.shape_dist <= self.max_dist and fc.finger_ok
        return fc

    # ---- temporal stage
    def reset(self):
        self.hist = deque()             # (t, probs, n_hands, accepted)
        self.counts = deque(maxlen=self.hc_frames)
        self.gone = 0

    def stable_count(self):
        if not self.counts:
            return None, 0.0
        vals, cnt = np.unique(list(self.counts), return_counts=True)
        share = float(cnt.max() / len(self.counts))
        return (int(vals[cnt.argmax()]) if share >= self.hc_agree else None), share

    def process(self, hands, W, H, t):
        """One camera frame -> Result. hands: list of [21,3] arrays (pixels, MediaPipe order)."""
        fc = self.check_frame(hands, W, H)
        self.counts.append(fc.n_hands)
        if fc.n_hands:
            self.gone = 0
            self.hist.append((t, fc.probs, fc.n_hands, fc.accepted))
        else:
            self.gone += 1
            if self.gone >= self.missing_frames:
                self.hist.clear()
        while self.hist and t - self.hist[0][0] > self.window_s:
            self.hist.popleft()
        n, share = self.stable_count()
        r = Result(kind=WAITING, stable_hands=n, hand_share=share, frame=fc)
        if fc.n_hands == 0 and self.gone >= self.missing_frames:
            r.kind, r.reason = NO_HAND, "no hand detected"
            return r
        if n is None:
            r.kind, r.reason = HANDS_CHANGING, "number of hands is changing"
            return r
        use = [(p, a) for _, p, k, a in self.hist if k == n]
        if len(use) < self.min_frames:
            return r
        r.avg_probs = np.mean([p for p, _ in use], 0)
        r.model_top = int(np.argmax(r.avg_probs))
        r.confidence = float(r.avg_probs[r.model_top])
        r.checked_frames = len(use)
        r.failed_frames = sum(not a for _, a in use)
        if r.confidence < self.min_conf:
            r.kind, r.reason = UNKNOWN, f"model unsure (maybe {r.model_top}, {100 * r.confidence:.0f}%)"
        elif r.failed_frames >= self.fail_share * len(use):
            r.kind, r.reason = UNKNOWN, f"not a known number (model said {r.model_top})"
        else:
            r.kind, r.number = NUMBER, r.model_top
        return r

    # ---- integrity
    def _selftest(self, rows):
        """Embedded frames with the decisions computed when the package was built; any mismatch -> refuse."""
        if len(rows) < 8:
            raise RuntimeError("numbers pipeline package has no self-test frames")
        for row in rows:
            n, W, H = int(row[0]), float(row[1]), float(row[2])
            hands = [row[3 + 63 * j:3 + 63 * (j + 1)].reshape(21, 3) for j in range(n)]
            pred, acc, margin, dist = int(row[129]), bool(row[130]), float(row[131]), float(row[132])
            fc = self.check_frame(hands, W, H)
            ok = fc.pred == pred and fc.accepted == acc and abs(fc.margin - margin) < 1e-4 and \
                (abs(fc.shape_dist - dist) < 1e-3 or (np.isinf(fc.shape_dist) and dist > 1e8))
            if not ok:
                raise RuntimeError("numbers pipeline self-test failed: package and code do not match")
