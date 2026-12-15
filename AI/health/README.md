# health_v1_handshape_position_preview 1.0.0

Deployment package of the final Health model **`runs/final/health_v1_handshape/model.pt`** (MD5
`a8f53fe2e471f4e33377ae6dbfdb3396`, weights unchanged, no retraining) together with the **user-approved PREVIEW
position rule** of `demo/health_recorder.py` (`ShapeModel` + `PreviewRecognizer` + `health_position.FaceTracker`).
Built by `scripts/build_health_deploy.py`. Database key: `health_v1_handshape`, version `1.0.0`.

## What it recognises

| Class (index) | Hand shape (model) | Position (preview rule) |
|---|---|---|
| Cough (0) | closed fist | the mouth point inside the hand outline |
| Fever (1) | flat hand, fingers together; palm **or** back of the hand | the forehead point inside the hand outline |
| Oxygen (2) | curved, claw-like fingers | the mouth **and** nose points inside the hand outline |
| Pain (3) | Pain hand shape | any position (no check, by definition) |

Everything else is **Unknown**: unfamiliar shape (top probability < 0.759145, the 2% policy threshold of
`runs/health/shape_unknown_threshold.json`), a sign at the wrong place, a sign needing a position while no face
frame is available, or no label holding at least half of the last 0.5 s of frames.

## Pipeline (per frame)

1. MediaPipe Hand (VIDEO, 2 hands, 0.3), Face (VIDEO, 1 face, 0.3, 478 points) and Pose lite (VIDEO, 1 pose, 0.3)
   landmarkers on the same upright frame (selfie / mirrored orientation, like the numbers and alphabet packages).
2. Hand = the one with the longest palm (no size filter, as the recorder preview).
3. Face frame: live mesh → last mesh held 1.0 s → Pose estimate (scale and offsets learned online from frames with
   both face and pose; start values `runs/health_position/pose_fallback_defaults.json`) → none.
4. Shape: MLP 87-128-128-4 on the 87 `unrot_zres` features (identical to the alphabet package). When unsure, the hand
   turned round (palm ↔ back) is classified too and accepted **only as a confident Fever**; it is never used for
   Pain or Oxygen (turning swaps them).
5. Frame label from shape + position; 0.5 s majority (≥ half, ≥ 3 frames); 2 frames without a hand → no hand.
   Ties: the first-seen label (the original uses Python `set()` order, which is arbitrary).
6. `confidence` = mean shape probability of the winning label's frames (reporting only, never part of a decision;
   always ≥ 0.759 for a recognised sign).

## Validation (2026-11-16)

- Shape model, numpy package vs the original torch model: 6,024 hands (all 3,012 Health frames with a hand + their
  turned-round versions): 0 argmax mismatches, max probability difference 2.5e-7.
- Full pipeline vs the ORIGINAL recorder classes: 59 sequences / 789 frames (real Health hands on synthetic faces;
  correct and wrong positions, turned Fever, unfamiliar shapes, face lost → held → pose → none, hand gaps, two hands,
  sign changes, portrait frames, tilted / small faces): identical results on every frame except 2 tie frames.
- C# (`csharp/HealthRecognizer.cs`) vs `test_vectors.txt` on desktop .NET 6: 789 / 789 steps, max diff 1.8e-7.

**Not validated:** Unity, Android, iOS; real full-frame recordings (none exist yet); the position rule is the
uncalibrated preview, not the calibrated recogniser planned for Step 2.

## Known limitations

- Hand shape is from 224×224 close-ups of 4–5 recording groups; live frames show a smaller hand.
- 25% of unfamiliar hand shapes still pass the shape threshold (they still need the right face position, except Pain).
- An Oxygen claw shown with the **back** of the hand to the camera is classified as Pain by the model itself
  (Pain has no position check). The package does not transform Pain / Oxygen hands.
- Pain is accepted anywhere by definition, so any confident Pain shape near the face is Pain.
