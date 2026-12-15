# Finalized sign recognition packages (do not edit)

Copied unchanged from `D:\Senior Project\AI\deploy\` (read-only source). Each folder keeps the package's
`MANIFEST.json` and `README.md`; the `.cs` file must keep the MD5 listed there.

| Folder | Package | Model data (loaded at runtime) |
|---|---|---|
| `Numbers_v2_handcount_1.0.0` | `numbers_v2_handcount_unknown_l2` 1.0.0 | `Assets/Resources/Recognition/numbers_pipeline.bytes` |
| `Alphabet_v2_combined_1.0.0` | `alphabet_v2_combined_unknown_l2` 1.0.0 | `Assets/Resources/Recognition/alphabet_pipeline.bytes` |
| `Health_v1_handshape_1.0.0` | `health_v1_handshape_position_preview` 1.0.0 (model `runs/final/health_v1_handshape/model.pt`) | `Assets/Resources/Recognition/health_pipeline.bytes` |

`Assets/Resources/Recognition/hand_landmarker.bytes` is `AI\models\mediapipe\hand_landmarker.task`, renamed
so Unity imports it as a TextAsset (MD5 15318430ea3851670fe9914116a9cfad).

The Health package also needs the face and pose of each frame (where the hand is on the face):
`Resources/Recognition/face_landmarker.bytes` = `AI\models\mediapipe\face_landmarker.task` (MD5 b0e7274907a1644404fef66b28dd6d85) and
`Resources/Recognition/pose_landmarker_lite.bytes` = `pose_landmarker_lite.task` (MD5 04a75ddf7c811ac7a1a4523266dd7d88),
the models of the Health recorder (`demo/health_recorder.py`). They run only while a Health exercise is open; Numbers and
Alphabet run on hands only, as before.

To update a package: replace the files from a new deployment version, then run the editor tests
(Window > General > Test Runner > EditMode). They check the MD5s and the parity test vectors.
