using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.HandTracking
{
    public enum CameraPlatform
    {
        Android,
        IOS,
        Desktop,
    }

    public readonly struct CameraDeviceInfo
    {
        public readonly string Name;
        public readonly bool ReportedFrontFacing;

        public CameraDeviceInfo(string name, bool reportedFrontFacing)
        {
            Name = name ?? string.Empty;
            ReportedFrontFacing = reportedFrontFacing;
        }
    }

    public readonly struct PreviewPlacement
    {
        public readonly float ZRotation;
        public readonly Vector2 Scale;
        public readonly bool FlipUvVertically;

        public PreviewPlacement(float zRotation, Vector2 scale, bool flipUvVertically)
        {
            ZRotation = zRotation;
            Scale = scale;
            FlipUvVertically = flipUvVertically;
        }
    }

    public static class CameraOrientation
    {
        private static readonly string[] RearWords = { "rear", "back", "world" };
        private static readonly string[] InfraredWords = { "infrared", " ir ", "ir camera", "ir-camera", "(ir)", "depth" };

        public static CameraPlatform CurrentPlatform
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return CameraPlatform.Android;
#elif UNITY_IOS && !UNITY_EDITOR
                return CameraPlatform.IOS;
#else
                return CameraPlatform.Desktop;
#endif
            }
        }

        public static bool FacesUser(CameraPlatform platform, CameraDeviceInfo device)
        {
            if (platform != CameraPlatform.Desktop) return device.ReportedFrontFacing;
            return device.ReportedFrontFacing || !Mentions(device.Name, RearWords);
        }

        public static bool IsInfrared(string deviceName) => Mentions(" " + (deviceName ?? "") + " ", InfraredWords);

        public static bool SourceIsMirrored(CameraPlatform platform, string deviceName, bool? calibrated, IReadOnlyList<string> knownMirroredWebcams)
        {
            if (platform != CameraPlatform.Desktop) return false;
            if (calibrated.HasValue) return calibrated.Value;
            return knownMirroredWebcams != null && Mentions(deviceName, knownMirroredWebcams);
        }

        public static CameraFrameInfo Describe(CameraPlatform platform, CameraDeviceInfo device, int rotationDegrees, bool verticallyFlipped,
                                               bool? calibratedMirror, IReadOnlyList<string> knownMirroredWebcams)
        {
            bool source = SourceIsMirrored(platform, device.Name, calibratedMirror, knownMirroredWebcams);
            return new CameraFrameInfo(rotationDegrees, verticallyFlipped, source, FacesUser(platform, device));
        }

        public static PreviewPlacement Preview(in CameraFrameInfo info)
        {
            var scale = !info.FlipForDisplay ? Vector2.one : info.Sideways ? new Vector2(1f, -1f) : new Vector2(-1f, 1f);
            return new PreviewPlacement(-info.RotationDegrees, scale, info.VerticallyFlipped);
        }

        public static int ChooseDevice(CameraPlatform platform, IReadOnlyList<CameraDeviceInfo> devices, bool preferUserFacing, string remembered)
        {
            if (devices == null || devices.Count == 0) return -1;
            if (!string.IsNullOrEmpty(remembered))
                for (int i = 0; i < devices.Count; i++)
                    if (string.Equals(devices[i].Name, remembered, StringComparison.Ordinal)) return i;

            int fallback = -1;
            for (int i = 0; i < devices.Count; i++)
            {
                if (IsInfrared(devices[i].Name)) continue;
                if (fallback < 0) fallback = i;
                if (FacesUser(platform, devices[i]) == preferUserFacing) return i;
            }
            return fallback >= 0 ? fallback : 0;
        }

        public static int NextDevice(IReadOnlyList<CameraDeviceInfo> devices, int current)
        {
            if (devices == null || devices.Count == 0) return -1;
            for (int step = 1; step <= devices.Count; step++)
            {
                int i = ((current < 0 ? 0 : current) + step) % devices.Count;
                if (!IsInfrared(devices[i].Name)) return i;
            }
            return current;
        }

        public static int UsableCount(IReadOnlyList<CameraDeviceInfo> devices)
        {
            int count = 0;
            if (devices != null)
                for (int i = 0; i < devices.Count; i++)
                    if (!IsInfrared(devices[i].Name)) count++;
            return count;
        }

        private static bool Mentions(string text, IReadOnlyList<string> words)
        {
            if (string.IsNullOrEmpty(text) || words == null) return false;
            for (int i = 0; i < words.Count; i++)
                if (!string.IsNullOrEmpty(words[i]) && text.IndexOf(words[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
