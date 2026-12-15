# LSL Numbers 0–10 pipeline: numbers_v2_handcount + Unknown Level 2 (package 1.0.0)

This package is the complete Numbers recognition pipeline. The classifier, the Unknown rejection and the
temporal smoothing form one unit. The webcam demo (`demo/numbers_v2_demo.py`) runs the Python reference
implementation in this folder. Unity uses the C# port, which is tested against the same test vectors.
Nothing was retrained. The weights are those of `runs/final/numbers_v2_handcount/model.pt` (MD5 in `MANIFEST.json`).

## Pipeline (identical in Python and C#)
| Step | What | Where |
|---|---|---|
| 1 Camera | MediaPipe input in **selfie (mirrored) orientation**, as the development webcam delivers it (640×480). The display shows the non-mirrored view (see Camera orientation) | app |
| 2 MediaPipe Hand Landmarker | `hand_landmarker.task`, VIDEO / live-stream mode, up to 2 hands, detection/presence/tracking confidence 0.3, no padding. Landmark x, y × frame size → **pixels of the (mirrored) MediaPipe input frame** | app (MediaPipe plugin) — NOT in this package |
| 3 Hand filter | Keep hands with palm length (wrist→middle knuckle) ≥ 3% of max(W, H); at most 2, in MediaPipe order | package |
| 4 Features (28) | Per hand: 11 finger-extension / thumb-folding measures. Hands ordered left→right on screen; second-hand flag; 5 relative values | package |
| 5 Classifier | MLP 28-128-128-11 + softmax (feature mean/std inside) | package |
| 6 Unknown Level 2 (per frame) | Pass only if: margin (top − second probability) ≥ 0.1633 **and** the upright hand-shape distance to the 5th nearest development photo of the predicted number (same hand count; one hand also mirrored) ≤ 1.392 **and** the finger check passes (a predicted one-hand 2 needs ring-finger extension 0.61–1.43, the range of the labelled 2s) | package |
| 7 Temporal smoothing | Hand count stable over the last 10 frames (≥ 70%); average the last 0.5 s of frames with that count. With fewer than 3 frames → `waiting`. Averaged confidence < 60% → `unknown`. At least half of those frames failing step 6 → `unknown`. Otherwise → number. 2 frames without a hand → `no_hand` (history cleared). Hand count changing → `hands_changing` | package |
| 8 Classes | `0`…`10` (index = number; unchanged) | package |

Outputs: `number` (0–10), `unknown`, `no_hand`. There are also two brief states: `waiting` (show “…”) and
`hands_changing` (show “Not sure – hold still”).

## Files
| File | Content |
|---|---|
| `numbers_pipeline.bytes` | Weights, feature mean/std, all settings and thresholds, finger bounds, the 9,059-photo shape reference set (float32) and 24 self-test frames. MD5-protected |
| `python/numbers_pipeline.py` | Reference implementation (numpy only) |
| `csharp/NumbersRecognizer.cs` | Unity runtime (C# 5, no packages) |
| `csharp_tests/ParityRunner.cs` | Desktop parity test of the C# port (not for Unity builds) |
| `test_vectors.txt` | 207 frames (number photos, letters, three-finger hands; 1 and 2 hands) and 9 sequences (219 steps) with the expected results |
| `MANIFEST.json` | Version, parameters, MD5 of every file and of the source model / rejection files |

## Why rejection cannot be bypassed silently
- The classifier is not public in C#. The only public call is `NumbersRecognizer.Process(...)`, which always
  runs steps 3–7. `Load()` throws if the package is damaged (MD5), has a different version, or fails the
  embedded self-test frames. Without the rejection data there is no recognizer.
- The Python demo has no switch and imports only this pipeline. It refuses a `--model` other than the
  packaged one.
- Do **not** use the older `unity_export/numbers_v2_handcount` + `SignRecognizerRouter.RecognizeNumbersTwoHand`
  for numbers. That path has no Unknown rejection (see `unity_export/numbers_v2_handcount/DEPRECATED.md`).
- ONNX: the classifier is a 3-layer MLP that runs directly in C#. No ONNX or Sentis is needed. If the
  classifier is ever exported to ONNX, steps 3, 4, 6 and 7 still have to run in this C# code. The shape
  reference search and the temporal logic are not part of the network.

## Unity use (when you integrate; the Unity project has NOT been changed)
1. Copy `csharp/NumbersRecognizer.cs` into `Assets/`. Copy `numbers_pipeline.bytes` into `Assets/`, so Unity
   imports it as a TextAsset (`.bytes`).
2. `var rec = Lsl.Numbers.NumbersRecognizer.Load(textAsset.bytes);` once (throws on a bad package).
3. Every camera frame: `var r = rec.Process(hands, frameW, frameH, Time.realtimeSinceStartupAsDouble);`
   `hands` is a list of `float[63]` (21 × x, y in pixels of the non-mirrored frame, z), in MediaPipe order.
   Pass an empty list when no hand was found (that is how `NoHand` is reached).
4. Show `r.Outcome`: `Number` → `r.Number`, `Unknown`, `NoHand`, `Waiting` → “…”, `HandsChanging` →
   “Not sure – hold still”. Call `rec.Reset()` when a new exercise starts.

## Camera orientation (demo and Unity)
- **Display:** show the person as another person sees them, not as a mirror. Their right hand appears on the
  LEFT, and text on paper reads normally.
- **Model input:** give MediaPipe the frame in **selfie (mirrored) orientation**. That is what the
  development webcam delivers, and it is what all live testing used. Display and model input are kept
  separate on purpose: mirroring the input changes ~1.2% of two-hand predictions (one-hand predictions are
  unaffected).
- In the demo, the webcam frame (mirrored) goes to MediaPipe unchanged. The picture is flipped once for
  display only, and the landmark x values are converted (W − 1 − x) only for drawing.
- **Hand labels:** MediaPipe's left/right labels assume a mirrored selfie frame, so on that input they name
  the person's hands correctly. They are used for display only.
- **Phones:** WebCamTexture frames may be rotated (`videoRotationAngle`) and, depending on the device and the
  front or back camera, mirrored or not. On each device:
  - Rotate the frame upright.
  - Make the MediaPipe input mirrored (selfie view).
  - Display the non-mirrored view.
  - Check: printed text reads normally on screen, and a raised right hand appears on the left of the screen.
- Landmark x, y passed to `Process()` are pixels of the MediaPipe input frame (the mirrored one).

## Validation status
| Check | Status |
|---|---|
| Python package vs the original implementation (torch model + rejection scripts), 207 frames | identical decisions, probabilities within 2e-7 |
| New demo logic vs previous demo logic, all development clips + three-finger letter sessions | identical outputs (`scripts/test_numbers_pipeline.py`) |
| C# port compiled with the .NET Framework C# 5 compiler, run on Windows desktop | 207/207 frames, 219/219 steps identical; damaged package refused |
| Held-out performance (photos, not live video) | Level 2 + finger check: ~1.8% of correct numbers rejected; letters accepted ~48% (three-finger hands ~10%). See `runs/rejection/numbers_v2_handcount/` |
| Unity Editor, IL2CPP, Android, iOS | **NOT validated**. Run `ParityRunner` logic in Unity on each target, and compare a few live frames of the Unity MediaPipe plugin with Python MediaPipe |
| Live webcam behaviour | to be tested by you with the demo |
