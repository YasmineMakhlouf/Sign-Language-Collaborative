using NUnit.Framework;
using SawtakBeidak.HandTracking;
using Unity.Collections;
using UnityEngine;

namespace SawtakBeidak.Recognition.Tests
{
    /// <summary>
    /// The model input must be the upright SELFIE (mirrored) picture; the preview the upright NON-mirrored one; and
    /// landmarks must be drawn where the hand is in the preview. Pure maths, no camera needed.
    /// </summary>
    public class OrientationTests
    {
        [Test]
        public void MirroredWebcamIsPassedUnchangedToTheModel()
        {
            var info = new CameraFrameInfo(0, false, sourceIsMirrored: true);
            Assert.IsFalse(info.FlipForModel);
            Assert.IsTrue(info.FlipForDisplay);
            FrameTransform.MapToModel(0, 0, 640, 480, info, out int c, out int r);
            Assert.AreEqual((0, 479), (c, r));
        }

        [Test]
        public void TrueViewCameraIsMirroredForTheModelOnly()
        {
            var info = new CameraFrameInfo(0, false, sourceIsMirrored: false);
            Assert.IsTrue(info.FlipForModel);
            Assert.IsFalse(info.FlipForDisplay);
            FrameTransform.MapToModel(0, 0, 640, 480, info, out int c, out int r);
            Assert.AreEqual((639, 479), (c, r)); // left edge of the real view = right edge of the selfie picture
        }

        [TestCase(90)]
        [TestCase(270)]
        [TestCase(180)]
        [TestCase(0)]
        public void RotationMatchesThePreview(int rotation)
        {
            // The preview rotates the texture clockwise by `rotation`. Check where each readback corner lands in the
            // upright picture, before the selfie mirror (sourceIsMirrored: true => no flip).
            var info = new CameraFrameInfo(rotation, false, sourceIsMirrored: true);
            int w = 4, h = 2;
            var size = info.UprightSize(w, h);
            FrameTransform.MapToModel(0, 0, w, h, info, out int c, out int r);
            var expected = rotation switch
            {
                90 => (0, 0),
                180 => (size.x - 1, 0),
                270 => (size.x - 1, size.y - 1),
                _ => (0, size.y - 1),
            };
            Assert.AreEqual(expected, (c, r));
        }

        [Test]
        public void VerticallyMirroredTexturesAreFixedFirst()
        {
            var info = new CameraFrameInfo(0, true, sourceIsMirrored: true);
            FrameTransform.MapToModel(0, 0, 640, 480, info, out int c, out int r);
            Assert.AreEqual((0, 0), (c, r));
        }

        [Test]
        public void EveryPixelIsWrittenExactlyOnce()
        {
            foreach (int rotation in new[] { 0, 90, 180, 270 })
                foreach (bool vflip in new[] { false, true })
                    foreach (bool mirrored in new[] { false, true })
                    {
                        var info = new CameraFrameInfo(rotation, vflip, mirrored);
                        int w = 5, h = 3;
                        var size = info.UprightSize(w, h);
                        var seen = new bool[size.x * size.y];
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                            {
                                FrameTransform.MapToModel(x, y, w, h, info, out int c, out int r);
                                Assert.IsTrue(c >= 0 && c < size.x && r >= 0 && r < size.y, info.ToString());
                                Assert.IsFalse(seen[r * size.x + c], info.ToString());
                                seen[r * size.x + c] = true;
                            }
                    }
        }

        [Test]
        public void RgbBufferConversionKeepsColours()
        {
            var info = new CameraFrameInfo(90, false, sourceIsMirrored: false);
            int w = 2, h = 1;
            using (var rgba = new NativeArray<byte>(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, Allocator.Temp))
            using (var rgb = new NativeArray<byte>(w * h * 3, Allocator.Temp))
            {
                FrameTransform.ToModelInputRgb(rgba, w, h, info, rgb);
                CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 40, 50, 60 }, rgb.ToArray());
            }
        }

        [Test]
        public void RaisedRightHandIsDrawnOnTheLeftOfThePreview()
        {
            // In the selfie (mirror) picture the person's right hand is on the RIGHT side.
            var shown = FrameGeometry.ToDisplay(600f, 200f, 640, 480);
            Assert.Less(shown.x, 0.5f, "right hand must appear on the LEFT of the non-mirrored preview");
            Assert.Greater(shown.y, 0.5f, "y=200 of 480 (from the top) is in the upper half");
        }

        [Test]
        public void DisplayMappingIsTheExactMirror()
        {
            Assert.AreEqual(1f, FrameGeometry.ToDisplay(0f, 0f, 640, 480).x, 1e-6f);
            Assert.AreEqual(0f, FrameGeometry.ToDisplay(639f, 0f, 640, 480).x, 1e-6f);
            Assert.AreEqual(1f, FrameGeometry.ToDisplay(0f, 0f, 640, 480).y, 1e-6f);
            Assert.AreEqual(0f, FrameGeometry.ToDisplay(0f, 479f, 640, 480).y, 1e-6f);
        }

        [Test]
        public void RotationIsNormalized()
        {
            Assert.AreEqual(270, new CameraFrameInfo(-90, false, false).RotationDegrees);
            Assert.AreEqual(0, new CameraFrameInfo(360, false, false).RotationDegrees);
            Assert.AreEqual(Vector2Int.zero + new Vector2Int(480, 640), new CameraFrameInfo(90, false, false).UprightSize(640, 480));
        }

        [Test]
        public void PhoneFrontCamera_PreviewIsSelfieMirror_ModelFlippedOnce()
        {
            var info = new CameraFrameInfo(270, false, sourceIsMirrored: false, previewMirrored: true);
            Assert.IsTrue(info.FlipForModel);
            Assert.IsTrue(info.FlipForDisplay);
        }

        [Test]
        public void MirroredWebcam_NothingFlippedTwice()
        {
            var info = new CameraFrameInfo(0, false, sourceIsMirrored: true, previewMirrored: true);
            Assert.IsFalse(info.FlipForModel);
            Assert.IsFalse(info.FlipForDisplay);
        }

        [Test]
        public void BackCamera_PreviewIsTrueView_ModelStillSelfie()
        {
            var info = new CameraFrameInfo(90, false, sourceIsMirrored: false, previewMirrored: false);
            Assert.IsTrue(info.FlipForModel);
            Assert.IsFalse(info.FlipForDisplay);
        }

        [Test]
        public void ModelFlip_DoesNotDependOnPreview()
        {
            foreach (bool source in new[] { false, true })
                Assert.AreEqual(new CameraFrameInfo(90, true, source, false).FlipForModel, new CameraFrameInfo(90, true, source, true).FlipForModel);
        }

        [Test]
        public void Overlay_OnMirroredPreview_KeepsModelX()
        {
            Assert.AreEqual(0f, FrameGeometry.ToDisplay(0f, 0f, 640, 480, true).x, 1e-6f);
            Assert.AreEqual(1f, FrameGeometry.ToDisplay(639f, 0f, 640, 480, true).x, 1e-6f);
        }

        private static CameraFrameInfo Describe(CameraPlatform platform, string name, bool front, int rotation = 0, bool? calibrated = null, string[] known = null) =>
            CameraOrientation.Describe(platform, new CameraDeviceInfo(name, front), rotation, false, calibrated, known);

        [Test]
        public void AndroidFrontCamera_SelfiePreview_ModelFlippedOnce()
        {
            var info = Describe(CameraPlatform.Android, "Camera 1", true, 270);
            Assert.IsTrue(info.PreviewMirrored);
            Assert.IsFalse(info.SourceIsMirrored);
            Assert.IsTrue(info.FlipForDisplay);
            Assert.IsTrue(info.FlipForModel);
            Assert.AreEqual(new Vector2(1f, -1f), CameraOrientation.Preview(info).Scale);
        }

        [Test]
        public void AndroidRearCamera_TrueViewPreview_ModelStillSelfie()
        {
            var info = Describe(CameraPlatform.Android, "Camera 0", false, 90);
            Assert.IsFalse(info.PreviewMirrored);
            Assert.IsFalse(info.FlipForDisplay);
            Assert.IsTrue(info.FlipForModel);
            Assert.AreEqual(Vector2.one, CameraOrientation.Preview(info).Scale);
        }

        [Test]
        public void WindowsLaptopWebcam_DefaultsToTrueViewSource_SelfiePreview()
        {
            var info = Describe(CameraPlatform.Desktop, "Integrated Camera", false);
            Assert.IsTrue(info.PreviewMirrored);
            Assert.IsFalse(info.SourceIsMirrored);
            Assert.IsTrue(info.FlipForDisplay);
            Assert.IsTrue(info.FlipForModel);
            Assert.AreEqual(new Vector2(-1f, 1f), CameraOrientation.Preview(info).Scale);
        }

        [Test]
        public void WindowsUsbWebcam_KnownMirrored_NothingFlippedTwice()
        {
            var info = Describe(CameraPlatform.Desktop, "USB2.0 HD UVC WebCam", false, known: new[] { "UVC WebCam" });
            Assert.IsTrue(info.SourceIsMirrored);
            Assert.IsFalse(info.FlipForDisplay);
            Assert.IsFalse(info.FlipForModel);
        }

        [Test]
        public void WindowsCalibration_OverridesTheNameList()
        {
            Assert.IsFalse(Describe(CameraPlatform.Desktop, "USB Cam", false, calibrated: false, known: new[] { "USB" }).SourceIsMirrored);
            Assert.IsTrue(Describe(CameraPlatform.Desktop, "Integrated Camera", false, calibrated: true).SourceIsMirrored);
        }

        [Test]
        public void PhonesIgnoreDesktopCalibration()
        {
            Assert.IsFalse(Describe(CameraPlatform.Android, "Integrated Camera", true, calibrated: true, known: new[] { "Integrated" }).SourceIsMirrored);
        }

        [Test]
        public void SurfaceRearCamera_IsNotMirroredInThePreview()
        {
            Assert.IsFalse(Describe(CameraPlatform.Desktop, "Microsoft Camera Rear", false).PreviewMirrored);
            Assert.IsTrue(Describe(CameraPlatform.Desktop, "Microsoft Camera Front", true).PreviewMirrored);
        }

        [Test]
        public void ModelInputMatchesAcrossPlatforms_ForTheSameScene()
        {
            var android = Describe(CameraPlatform.Android, "Camera 1", true);
            var windows = Describe(CameraPlatform.Desktop, "Integrated Camera", false);
            FrameTransform.MapToModel(10, 20, 640, 480, android, out int ac, out int ar);
            FrameTransform.MapToModel(10, 20, 640, 480, windows, out int wc, out int wr);
            Assert.AreEqual((ac, ar), (wc, wr));
        }

        [Test]
        public void OverlayLandsOnTheHandInEveryPreview()
        {
            foreach (var info in new[]
                     {
                         Describe(CameraPlatform.Android, "Camera 1", true, 270), Describe(CameraPlatform.Android, "Camera 0", false, 90),
                         Describe(CameraPlatform.Desktop, "Integrated Camera", false), Describe(CameraPlatform.Desktop, "USB", false, calibrated: true),
                     })
            {
                const int w = 640, h = 480;
                var size = info.UprightSize(w, h);
                int srcX = 100, srcY = 300;
                FrameTransform.MapToModel(srcX, srcY, w, h, info, out int column, out int row);
                var overlay = FrameGeometry.ToDisplay(column, row, size.x, size.y, info.PreviewMirrored);
                var preview = PreviewPosition(srcX, srcY, w, h, info);
                Assert.AreEqual(preview.x, overlay.x, 1e-4f, info.ToString());
                Assert.AreEqual(preview.y, overlay.y, 1e-4f, info.ToString());
            }
        }

        private static Vector2 PreviewPosition(int x, int y, int w, int h, CameraFrameInfo info)
        {
            var p = CameraOrientation.Preview(info);
            float u = x / (float)(w - 1), v = y / (float)(h - 1);
            if (p.FlipUvVertically) v = 1f - v;
            var local = new Vector2((u - 0.5f) * p.Scale.x, (v - 0.5f) * p.Scale.y);
            float a = p.ZRotation * Mathf.Deg2Rad;
            var screen = new Vector2(local.x * Mathf.Cos(a) - local.y * Mathf.Sin(a), local.x * Mathf.Sin(a) + local.y * Mathf.Cos(a));
            return screen + new Vector2(0.5f, 0.5f);
        }

        [Test]
        public void DeviceChoice_SkipsInfraredAndRemembersTheLastCamera()
        {
            var desk = new[] { new CameraDeviceInfo("Integrated IR Camera", false), new CameraDeviceInfo("Integrated Camera", false), new CameraDeviceInfo("Logitech BRIO", false) };
            Assert.AreEqual(1, CameraOrientation.ChooseDevice(CameraPlatform.Desktop, desk, true, null));
            Assert.AreEqual(2, CameraOrientation.ChooseDevice(CameraPlatform.Desktop, desk, true, "Logitech BRIO"));
            Assert.AreEqual(1, CameraOrientation.ChooseDevice(CameraPlatform.Desktop, desk, true, "Unplugged Cam"));
            Assert.AreEqual(2, CameraOrientation.UsableCount(desk));
            Assert.AreEqual(2, CameraOrientation.NextDevice(desk, 1));
            Assert.AreEqual(1, CameraOrientation.NextDevice(desk, 2));

            var phone = new[] { new CameraDeviceInfo("Camera 0", false), new CameraDeviceInfo("Camera 1", true) };
            Assert.AreEqual(1, CameraOrientation.ChooseDevice(CameraPlatform.Android, phone, true, null));
            Assert.AreEqual(0, CameraOrientation.ChooseDevice(CameraPlatform.Android, phone, false, null));
        }
    }

}
