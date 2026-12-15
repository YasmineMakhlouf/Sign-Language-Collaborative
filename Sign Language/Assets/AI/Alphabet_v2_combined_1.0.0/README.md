# LSL Alphabet (31 letters) pipeline: alphabet_v2_combined + Unknown check (package 1.0.0)

This is the complete Alphabet recognition pipeline. It is **separate from the Numbers package**: its own
model, classes, features, thresholds and data file (`LSLABC01`). A Numbers package is refused.
The webcam demo (`demo/alphabet_demo.py`) runs the Python reference in this folder. Unity uses the C# port,
which is tested against the same test vectors. Nothing was retrained. The weights are those of
`runs/final/alphabet_v2_combined/model.pt` (MD5 in `MANIFEST.json`). The class order is unchanged.

## Pipeline (identical in Python and C#)
| Step | What |
|---|---|
| 1 Camera | MediaPipe input in **selfie (mirrored) orientation**, as the development webcam delivers it (640×480). The display shows the non-mirrored view |
| 2 MediaPipe Hand Landmarker | `hand_landmarker.task`, VIDEO / live-stream mode, up to 2 hands, confidence 0.3, no padding. x, y in pixels of that frame, z as returned. **Not in this package** (Unity plugin) |
| 3 Hand choice | Hands with palm length ≥ 3% of max(W, H). Use the one closest to the previous frame's hand (wrist), or the largest when there is no previous hand |
| 4 Features (87, `unrot_zres`) | Depth × W / (W + 2·round(0.5·max(W, H))). Then: 20 wrist-centred, palm-scaled points **with orientation**, 20 depths (×padded width / palm, clipped ±3), 15 joint-bend cosines, 5 tip–wrist, 4 thumb–tip and 3 neighbouring-tip distances |
| 5 Classifier | MLP 87-128-128-31 + softmax |
| 6 Unknown check (per frame) | Top probability ≥ **0.4003**. This is the 2% quantile of correct predictions of held-out signers, the same policy as numbers Level 2 |
| 7 Temporal | Uses the last 0.5 s. A new letter with probability ≥ 0.6 that agrees for 2 frames clears older frames. With fewer than 3 frames → `waiting`. Averaged top probability < 60% → `unknown`. At least half of the frames failing step 6 → `unknown`. Otherwise → letter. 2 frames without a hand → `no_hand` |

Classes, in index order: `ain al aleff bb dal dha dhad fa gaaf ghain ha haa jeem kaaf khaa la laam meem nun ra saad seen sheen ta taa thaa thal toot waw ya zay`.

## Measured performance (no retraining; `runs/rejection/alphabet_v2_combined/report.txt`)
Held out **by person** (7 Lebanese development signers, leave-one-person-out, 2 seeds); the alphabet's locked-test signers were not used:
| | Before (no check) | With the check (per frame) |
|---|---|---|
| Correct letters shown (Lebanese photos) | 92.0% | 89.0% |
| Correct letters turned into Unknown | 0% | **2.2%** (worst signer 7.5%; worst letters aleff 8.0, ghain 6.4, fa 5.5, seen 5.1) |
| Wrong letters turned into Unknown | 0% | 29% |
| Number signs accepted as a letter (unknown gestures) | 100% | **78%** (number 10: 99%, 8: 94%, 0: 92%; 9: 56%) |
| Saudi-only letters (al, la, toot, ya; ArASL hold-out) rejected | 0% | 4.2% |

**Limits.**
- This check is weak, and it is not a reliable detector of unfamiliar gestures.
- Many number handshapes are letter handshapes, and the hand-shape distance (which worked for numbers) did not
  help here.
- Only the top probability of the cross-validation models was saved, so the margin method used for numbers
  could not be tested without re-running the cross-validation.
- There is no data of random hand poses or of two-hand non-signs.
- Results are for single photos. The live demo also averages frames and turns a low averaged confidence into
  Unknown.

## Files
| File | Content |
|---|---|
| `alphabet_pipeline.bytes` | Weights, feature mean/std, settings, threshold, 18 self-test frames. MD5-protected |
| `python/alphabet_pipeline.py` | Reference implementation (numpy only) |
| `csharp/AlphabetRecognizer.cs` | Unity runtime (C# 5, no packages, namespace `Lsl.Alphabet`) |
| `csharp_tests/ParityRunner.cs` | Desktop parity test (not for Unity builds) |
| `test_vectors.txt` | 150 frames (letters, Saudi-only letters, number signs) and 9 sequences (191 steps) |
| `MANIFEST.json` | Version, parameters, MD5 of every file and of the sources |

## Unity use (the Unity project has NOT been changed)
1. Copy `csharp/AlphabetRecognizer.cs` and `alphabet_pipeline.bytes` (a TextAsset) into `Assets/`.
2. `var rec = Lsl.Alphabet.AlphabetRecognizer.Load(textAsset.bytes);` (throws on a bad package).
3. Every frame: `var r = rec.Process(hands, frameW, frameH, Time.realtimeSinceStartupAsDouble);`
   `hands` = all MediaPipe hands as `float[63]` (pixels of the selfie-orientation frame), or an empty list
   when there is none.
4. Show `r.Outcome`: `Letter` → `r.Letter`, `Unknown`, `NoHand`, `Waiting` → “…”. Call `rec.Reset()` when the
   exercise changes.
5. The classifier is not public, so rejection cannot be skipped. Do **not** use
   `unity_export/alphabet_v2_combined` with `SignRecognizerRouter` for letters: it has no Unknown check
   (see the `DEPRECATED.md` there).

## Camera orientation
- **MediaPipe input:** use the frame in selfie (mirrored) orientation, as the demo's webcam delivers it.
  Mirroring the input changes 2.6% of letter predictions, because the features keep hand orientation.
- **Display:** show the non-mirrored view, so the person's right hand appears on the left and text reads
  normally. In the demo the frame is flipped once for display, and the landmark x values are converted
  (W − 1 − x) only for drawing.
- **Hand labels:** MediaPipe's labels are correct on the selfie frame. They are display only.
- **Phones:**
  - Rotate the frame upright (`videoRotationAngle`).
  - Make sure MediaPipe receives the selfie orientation. Whether a phone camera delivers mirrored frames
    depends on the device and on the front or back camera.
  - Display the non-mirrored view.
  - Check on each device with printed text and a raised right hand.

## Validation status
| Check | Status |
|---|---|
| Python package vs original implementation (torch model), 150 frames | identical, probabilities within 2e-7 |
| New demo logic vs previous demo logic (+ the check) | `scripts/test_alphabet_pipeline.py` |
| C# port compiled with the C# 5 compiler, Windows desktop | 150/150 frames, 191/191 steps identical; damaged and wrong-type packages refused |
| Unity Editor, IL2CPP, Android, iOS | **NOT validated** |
| Live webcam | to be tested by you |
