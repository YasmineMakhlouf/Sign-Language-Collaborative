"""
LSL Health (Cough, Fever, Oxygen, Pain) recognition pipeline: health_v1_handshape + the user-approved PREVIEW
position rule (package 1.0.0).

Reference implementation (numpy only). It reproduces, without changes, what demo/health_recorder.py shows as the
"FINAL SIGN - PREVIEW" (ShapeModel + PreviewRecognizer + health_position.FaceTracker). The C# port
(csharp/HealthRecognizer.cs) follows it line by line. Separate from the Numbers and Alphabet pipelines: its own
model, classes, thresholds and package file.

Model: runs/final/health_v1_handshape/model.pt (unchanged weights) - MLP 87-128-128-4 on the 87 'unrot_zres' hand
features (the alphabet features), classes Cough 0, Fever 1, Oxygen 2, Pain 3. It sees the HAND SHAPE only.

Input per camera frame (same frame convention as the numbers / alphabet packages: the upright picture in the
orientation the development webcam delivers, i.e. SELFIE / mirrored; x, y in pixels of that picture):
  hands  MediaPipe Hand Landmarker (VIDEO, up to 2 hands, confidence 0.3): each 21 x (x px, y px, z as returned)
  face   MediaPipe Face Landmarker (VIDEO, 1 face, confidence 0.3): 478 x (x px, y px, z*W) or None
  pose   MediaPipe Pose Landmarker lite (VIDEO, 1 pose, confidence 0.3): 33 x (x px, y px, z*W, visibility) or None
  W, H, t (seconds)

Per frame (exactly as the recorder preview):
  1. hand = the hand with the longest palm (wrist -> middle knuckle), no size filter.
  2. face frame (FaceTracker): live face mesh; else the last live face for 1.0 s ('held'); else a face frame
     estimated from Pose (eyes 2/5, mouth 9/10, visibility > 0.5) with the scale k and the forehead / nose / mouth /
     chin offsets learned online (median of the last 60 frames where face and pose were both found; start values
     from runs/health_position/pose_fallback_defaults.json); else none. Updated on every frame.
  3. hand shape: p = softmax(MLP(features(hand))). If max(p) < 0.759145 (2% policy threshold,
     runs/health/shape_unknown_threshold.json), the hand turned round about its wrist -> middle-knuckle axis is
     classified too and used ONLY if it is a confident Fever (Fever is valid with the palm or the back toward the
     forehead; turning swaps Pain and Oxygen, so never for them).
  4. frame label: below the threshold -> Unknown; Pain -> Pain (no position check); Cough / Fever / Oxygen need
     the mouth / forehead / mouth AND nose point(s) INSIDE the convex hull of the 21 hand points, and a face frame
     (else Unknown, never another sign).
Over time: frames of the last 0.5 s; no hand for 2 frames -> NO_HAND (history cleared); < 3 frames -> WAITING;
the most frequent label must hold >= half of the frames (else UNKNOWN 'unstable'); a sign label -> SIGN.
confidence (reporting only, never used for the decision) = mean shape probability of that label over the frames
that voted for it.

STATUS (see README): PREVIEW rule, uncalibrated - positions are checked by the definitions only (a hand merely NEAR
the face is Unknown). Not validated on real full-frame recordings yet.
"""
import hashlib
import struct
from dataclasses import dataclass
from pathlib import Path

import numpy as np

PACKAGE_FILE = "health_pipeline.bytes"
MAGIC = b"LSLHLT01"
NO_HAND, UNKNOWN, SIGN, WAITING = "no_hand", "unknown", "sign", "waiting"
FINGERS = [[1, 2, 3, 4], [5, 6, 7, 8], [9, 10, 11, 12], [13, 14, 15, 16], [17, 18, 19, 20]]
TIPS = [4, 8, 12, 16, 20]
PALM = [0, 5, 9, 13, 17]
# face mesh indices (health_position): eyes 33 / 263, face top 10, chin 152; refs forehead 151, nose 1,
# mouth = mean(13, 14), chin 152. Pose: eyes 5 (person's right) / 2, mouth 9 / 10.
EYE_A, EYE_B, FACE_TOP, CHIN = 33, 263, 10, 152
REF_NAMES = ["forehead", "nose", "mouth", "chin"]
COVER_NAMES = ["forehead", "nose", "mouth"]
FACE_POINTS = 478
POSE_POINTS = 33


# --------------------------------------------------------------------------- package file
def write_package(path, blocks):
    """Same layout as the numbers / alphabet packages, own magic: MAGIC(8) | int32 payload_len | MD5(16) | blocks."""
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
        raise ValueError(f"{path}: not a health pipeline package")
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


# --------------------------------------------------------------------------- hand features (as the alphabet package)
def palm_length(h):
    return float(np.hypot(*(np.asarray(h)[9, :2] - np.asarray(h)[0, :2])))


def features(h, W, H):
    """87 'unrot_zres' features of one hand (train_landmarks.make_features(z_mode='res', orient='unrot') after
    train_letters.depth_to_padded_convention(pad_used=0)), float32. Identical to the alphabet package."""
    h = np.asarray(h, np.float64)
    big = max(W, H)
    padded = W + 2 * np.round(0.5 * big)
    z = h[:, 2] * (W / padded)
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


def turn_round(hand):
    """health_position.turn_round: the hand turned round about its wrist -> middle-knuckle axis (palm <-> back)."""
    h = np.asarray(hand, np.float64).copy()
    o = h[0, :2]
    u = (h[9, :2] - o) / (np.linalg.norm(h[9, :2] - o) + 1e-9)
    v = np.array([-u[1], u[0]])
    rel = h[:, :2] - o
    h[:, :2] = o + np.outer(rel @ u, u) - np.outer(rel @ v, v)
    h[:, 2] = h[0, 2] - (h[:, 2] - h[0, 2])
    return h


# --------------------------------------------------------------------------- geometry (cv2-free)
def convex_hull(pts):
    """Monotone chain; counter-clockwise hull without collinear points."""
    p = sorted(set(map(tuple, np.asarray(pts, np.float64)[:, :2])))
    if len(p) <= 2:
        return np.array(p)

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for q in p:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], q) <= 0:
            lower.pop()
        lower.append(q)
    for q in reversed(p):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], q) <= 0:
            upper.pop()
        upper.append(q)
    return np.array(lower[:-1] + upper[:-1])


def inside_hull(point, hull):
    """True when the point is inside the convex hull or on its edge (cv2.pointPolygonTest(...) >= 0)."""
    n = len(hull)
    if n < 3:
        return False
    for i in range(n):
        a, b = hull[i], hull[(i + 1) % n]
        if (b[0] - a[0]) * (point[1] - a[1]) - (b[1] - a[1]) * (point[0] - a[0]) < 0:
            return False
    return True


# --------------------------------------------------------------------------- face frame
@dataclass
class FaceFrame:
    origin: np.ndarray = None
    ex: np.ndarray = None
    ey: np.ndarray = None
    unit: float = 0.0
    refs: dict = None
    source: str = "none"             # live | held | pose | none

    def to_face(self, P):
        d = np.asarray(P, np.float64)[..., :2] - self.origin
        return np.stack([d @ self.ex, d @ self.ey], -1) / self.unit


def face_frame_from_mesh(F):
    a, b = F[EYE_A, :2], F[EYE_B, :2]
    origin = (a + b) / 2
    ex = (b - a) / (np.linalg.norm(b - a) + 1e-9)
    ey = np.array([-ex[1], ex[0]])
    if (F[CHIN, :2] - origin) @ ey < 0:
        ey = -ey
    unit = float(np.linalg.norm(F[FACE_TOP, :2] - F[CHIN, :2])) + 1e-9
    refs = {"forehead": F[151, :2], "nose": F[1, :2], "mouth": F[[13, 14], :2].mean(0), "chin": F[152, :2]}
    return FaceFrame(origin, ex, ey, unit, refs, "live")


def pose_face_scale(F, Pz):
    e = (Pz[2, :2] + Pz[5, :2]) / 2
    m = (Pz[9, :2] + Pz[10, :2]) / 2
    return float(np.linalg.norm(F[FACE_TOP, :2] - F[CHIN, :2]) / (np.linalg.norm(m - e) + 1e-9))


def face_frame_from_pose(Pz, k, ref_face):
    a, b = Pz[5, :2], Pz[2, :2]
    origin = (a + b) / 2
    ex = (b - a) / (np.linalg.norm(b - a) + 1e-9)
    ey = np.array([-ex[1], ex[0]])
    mouth = (Pz[9, :2] + Pz[10, :2]) / 2
    if (mouth - origin) @ ey < 0:
        ey = -ey
    unit = k * float(np.linalg.norm(mouth - origin)) + 1e-9
    refs = {n: origin + unit * (x * ex + y * ey) for n, (x, y) in ref_face.items()}
    return FaceFrame(origin, ex, ey, unit, refs, "pose")


class FaceTracker:
    """health_position.FaceTracker."""

    def __init__(self, hold_s, vis, history, k0, ref0):
        self.hold_s, self.vis, self.history = hold_s, vis, history
        self.k0, self.ref0 = k0, ref0
        self.reset()

    def reset(self):
        self.last, self.last_t = None, None
        self.k, self.ref_face = self.k0, dict(self.ref0)
        self._ks, self._refs = [], []

    def _pose_ok(self, Pz):
        return Pz is not None and min(Pz[[2, 5, 9, 10], 3]) > self.vis

    def update(self, F, Pz, t):
        if F is not None:
            ff = face_frame_from_mesh(F)
            self.last, self.last_t = ff, t
            if self._pose_ok(Pz):
                self._ks = (self._ks + [pose_face_scale(F, Pz)])[-self.history:]
                self.k = float(np.median(self._ks))
                pf = face_frame_from_pose(Pz, self.k, {})
                self._refs = (self._refs + [{n: pf.to_face(r) for n, r in ff.refs.items()}])[-self.history:]
                self.ref_face = {n: np.median([r[n] for r in self._refs], 0) for n in ff.refs}
            return ff
        if self.last is not None and t - self.last_t <= self.hold_s:
            h = self.last
            return FaceFrame(h.origin, h.ex, h.ey, h.unit, h.refs, "held")
        if self._pose_ok(Pz) and self.k and self.ref_face:
            return face_frame_from_pose(Pz, self.k, self.ref_face)
        return FaceFrame()


# --------------------------------------------------------------------------- pipeline
@dataclass
class FrameCheck:
    hand: np.ndarray = None          # the hand used ([21,3]) or None
    index: int = -1
    probs: np.ndarray = None         # shape probabilities used (turned-round ones when turned)
    pred: int = -1
    msp: float = 0.0
    turned: bool = False
    face_source: str = "none"
    label: str = ""                  # frame label: a class name or 'Unknown' ('' without a hand)
    why: str = ""


@dataclass
class Result:
    kind: str                        # no_hand | unknown | sign | waiting
    sign: str = ""
    confidence: float = 0.0
    model_top: str = ""              # diagnostics only
    reason: str = ""
    checked_frames: int = 0
    agreeing_frames: int = 0
    frame: FrameCheck = None


class HealthPipeline:
    def __init__(self, package_dir=None):
        package_dir = Path(package_dir or Path(__file__).resolve().parents[1])
        b = read_package(package_dir / PACKAGE_FILE)
        self.version = b["version"]
        self.classes = b["classes"].split("\n")
        dims = b["layer_dims"]
        self.mu, self.sd = b["feature_mean"].astype(np.float64), b["feature_std"].astype(np.float64)
        self.layers = [(b[f"w{i}"].reshape(dims[i + 1], dims[i]).astype(np.float64), b[f"b{i}"].astype(np.float64))
                       for i in range(len(dims) - 1)]
        self.thr = float(b["unknown"][0])
        tmp = b["temporal"]
        self.window_s, self.min_frames, self.missing_frames, self.majority = float(tmp[0]), int(tmp[1]), int(tmp[2]), float(tmp[3])
        fc = b["face"]
        pd_ = b["pose_defaults"].astype(np.float64)
        ref0 = {n: pd_[1 + 2 * i:3 + 2 * i].copy() for i, n in enumerate(REF_NAMES)}
        self.tracker = FaceTracker(float(fc[0]), float(fc[1]), int(fc[2]), float(pd_[0]), ref0)
        self.regions = {}
        for line in b["regions"].split("\n"):
            name, regs = line.split(":")
            self.regions[name] = [r for r in regs.split(",") if r]
        self.turn_class = self.classes.index(b["turn_class"])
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

    @staticmethod
    def pick_hand(hands):
        best, bi, bl = None, -1, -1.0
        for i, h in enumerate(hands):
            h = np.asarray(h, np.float64).reshape(21, 3)
            pl = palm_length(h)
            if pl > bl:
                best, bi, bl = h, i, pl
        return best, bi

    def shape(self, hand, W, H):
        """-> (probs, turned): the recorder's ShapeModel (incl. the Fever-only turned-round retry)."""
        p = self.classify(features(hand, W, H))
        if p.max() < self.thr:
            pt = self.classify(features(turn_round(hand), W, H))
            if int(pt.argmax()) == self.turn_class and pt.max() >= self.thr:
                return pt, True
        return p, False

    def frame_label(self, hand, p, ff):
        k = int(np.argmax(p))
        sign = self.classes[k]
        if p[k] < self.thr:
            return "Unknown", "unfamiliar hand shape"
        req = self.regions[sign]
        if not req:
            return sign, "no position check"
        if ff is None or ff.source == "none":
            return "Unknown", f"{sign} shape, face not found"
        hull = convex_hull(hand[:, :2])
        if all(inside_hull(ff.refs[r], hull) for r in req):
            return sign, f"{sign}: hand covers {' + '.join(req)}"
        return "Unknown", f"{sign} shape, wrong position"

    def check_frame(self, hands, face, pose, W, H, t):
        """One frame: face tracker update, hand choice, shape, frame label (no history)."""
        F = None if face is None else np.asarray(face, np.float64).reshape(FACE_POINTS, 3)
        Pz = None if pose is None else np.asarray(pose, np.float64).reshape(POSE_POINTS, 4)
        ff = self.tracker.update(F, Pz, t)
        fc = FrameCheck(face_source=ff.source)
        fc.hand, fc.index = self.pick_hand(hands)
        if fc.hand is None:
            return fc
        fc.probs, fc.turned = self.shape(fc.hand, W, H)
        fc.pred = int(np.argmax(fc.probs))
        fc.msp = float(fc.probs[fc.pred])
        fc.label, fc.why = self.frame_label(fc.hand, fc.probs, ff)
        return fc

    def reset(self):
        self.hist = []                  # (t, label, why, prob of label's class or msp)
        self.gone = 0
        self.tracker.reset()

    def process(self, hands, face, pose, W, H, t):
        fc = self.check_frame(hands, face, pose, W, H, t)
        r = Result(kind=WAITING, frame=fc)
        if fc.hand is None:
            self.gone += 1
            if self.gone >= self.missing_frames:
                self.hist = []
                r.kind, r.reason = NO_HAND, "no hand detected"
                return r
        else:
            self.gone = 0
            self.hist.append((t, fc.label, fc.why, fc.msp))
        self.hist = [h for h in self.hist if t - h[0] <= self.window_s]
        if len(self.hist) < self.min_frames:
            return r
        labels = [h[1] for h in self.hist]
        counts = {}
        for lab in labels:                # first-seen order breaks ties (stable for the C# port)
            counts[lab] = counts.get(lab, 0) + 1
        best = max(counts, key=lambda lab: counts[lab])
        r.checked_frames, r.agreeing_frames = len(labels), counts[best]
        if counts[best] < self.majority * len(labels):
            r.kind, r.reason = UNKNOWN, "unstable"
            return r
        r.reason = [h[2] for h in self.hist if h[1] == best][-1]
        r.confidence = float(np.mean([h[3] for h in self.hist if h[1] == best]))
        if best == "Unknown":
            r.kind = UNKNOWN
        else:
            r.kind, r.sign = SIGN, best
        r.model_top = self.classes[fc.pred] if fc.hand is not None else ""
        return r

    def _selftest(self, rows):
        """Embedded hands with the shape results computed at build time; any mismatch -> refuse to run."""
        if len(rows) < 8:
            raise RuntimeError("health pipeline package has no self-test frames")
        for row in rows:
            W, H = float(row[0]), float(row[1])
            p, turned = self.shape(row[2:65].reshape(21, 3), W, H)
            k = int(np.argmax(p))
            if not (k == int(row[65]) and turned == bool(row[66]) and abs(float(p[k]) - float(row[67])) < 1e-4):
                raise RuntimeError("health pipeline self-test failed: package and code do not match")
