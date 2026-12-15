using System;
using System.Collections.Generic;
using System.IO;
using Lsl.Alphabet;
using Lsl.Health;
using Lsl.Numbers;
using SawtakBeidak.HandTracking;
using UnityEngine;

namespace SawtakBeidak.Learning.Recognition
{
    public static class RecognitionModelKeys
    {
        public const string Numbers = "numbers_v2_handcount";
        public const string Alphabet = "alphabet_v2_combined";
        public const string Health = "health_v1_handshape";

        public static bool IsKnown(string key) => key == Numbers || key == Alphabet || key == Health;
    }

    public enum SignRecognitionStatus
    {
        Collecting,
        Recognized,
        Unknown,
        NoHand,
        Uncertain,
    }

    public struct SignRecognitionResult
    {
        public SignRecognitionStatus Status;
        public string Label;
        public float Confidence;
        public string ModelTopForDiagnostics;
        public string Reason;
        public int CheckedFrames;
        public int FailedFrames;
        public int[] UsedHands;

        public static SignRecognitionResult Collecting => new SignRecognitionResult { Status = SignRecognitionStatus.Collecting, UsedHands = Array.Empty<int>() };
    }

    public interface ISignModel
    {
        string Key { get; }
        string Version { get; }
        IReadOnlyList<string> Classes { get; }
        bool UsesFaceAndPose { get; }
        SignRecognitionResult Process(HandLandmarkFrame frame);
        void Reset();
    }

    internal sealed class NumbersSignModel : ISignModel
    {
        private readonly NumbersRecognizer recognizer;

        public NumbersSignModel(byte[] package) => recognizer = NumbersRecognizer.Load(package);

        public string Key => RecognitionModelKeys.Numbers;
        public string Version => NumbersRecognizer.PackageVersion;
        public IReadOnlyList<string> Classes => recognizer.Classes;
        public bool UsesFaceAndPose => false;
        public void Reset() => recognizer.Reset();

        public SignRecognitionResult Process(HandLandmarkFrame frame)
        {
            var r = recognizer.Process(frame.Hands, frame.Width, frame.Height, frame.TimeSeconds);
            return new SignRecognitionResult
            {
                Status = r.Outcome switch
                {
                    NumbersOutcome.Number => SignRecognitionStatus.Recognized,
                    NumbersOutcome.Unknown => SignRecognitionStatus.Unknown,
                    NumbersOutcome.NoHand => SignRecognitionStatus.NoHand,
                    NumbersOutcome.HandsChanging => SignRecognitionStatus.Uncertain,
                    _ => SignRecognitionStatus.Collecting,
                },
                Label = r.Outcome == NumbersOutcome.Number ? r.Number.ToString() : null,
                Confidence = r.Confidence,
                ModelTopForDiagnostics = r.ModelTopForDiagnostics >= 0 ? r.ModelTopForDiagnostics.ToString() : null,
                Reason = r.Reason,
                CheckedFrames = r.CheckedFrames,
                FailedFrames = r.FailedFrames,
                UsedHands = r.KeptHandIndices ?? Array.Empty<int>(),
            };
        }
    }

    internal sealed class AlphabetSignModel : ISignModel
    {
        private readonly AlphabetRecognizer recognizer;

        public AlphabetSignModel(byte[] package) => recognizer = AlphabetRecognizer.Load(package);

        public string Key => RecognitionModelKeys.Alphabet;
        public string Version => AlphabetRecognizer.PackageVersion;
        public IReadOnlyList<string> Classes => recognizer.Classes;
        public bool UsesFaceAndPose => false;
        public void Reset() => recognizer.Reset();

        public SignRecognitionResult Process(HandLandmarkFrame frame)
        {
            var r = recognizer.Process(frame.Hands, frame.Width, frame.Height, frame.TimeSeconds);
            return new SignRecognitionResult
            {
                Status = r.Outcome switch
                {
                    AlphabetOutcome.Letter => SignRecognitionStatus.Recognized,
                    AlphabetOutcome.Unknown => SignRecognitionStatus.Unknown,
                    AlphabetOutcome.NoHand => SignRecognitionStatus.NoHand,
                    _ => SignRecognitionStatus.Collecting,
                },
                Label = r.Outcome == AlphabetOutcome.Letter ? r.Letter : null,
                Confidence = r.Confidence,
                ModelTopForDiagnostics = r.ModelTopForDiagnostics,
                Reason = r.Reason,
                CheckedFrames = r.CheckedFrames,
                FailedFrames = r.FailedFrames,
                UsedHands = r.UsedHandIndex >= 0 ? new[] { r.UsedHandIndex } : Array.Empty<int>(),
            };
        }
    }

    internal sealed class HealthSignModel : ISignModel
    {
        private readonly HealthRecognizer recognizer;

        public HealthSignModel(byte[] package) => recognizer = HealthRecognizer.Load(package);

        public string Key => RecognitionModelKeys.Health;
        public string Version => HealthRecognizer.PackageVersion;
        public IReadOnlyList<string> Classes => recognizer.Classes;
        public bool UsesFaceAndPose => true;
        public void Reset() => recognizer.Reset();

        public SignRecognitionResult Process(HandLandmarkFrame frame)
        {
            var r = recognizer.Process(frame.Hands, frame.HasFace ? frame.Face : null, frame.HasPose ? frame.Pose : null,
                                       frame.Width, frame.Height, frame.TimeSeconds);
            return new SignRecognitionResult
            {
                Status = r.Outcome switch
                {
                    HealthOutcome.Sign => SignRecognitionStatus.Recognized,
                    HealthOutcome.Unknown => SignRecognitionStatus.Unknown,
                    HealthOutcome.NoHand => SignRecognitionStatus.NoHand,
                    _ => SignRecognitionStatus.Collecting,
                },
                Label = r.Outcome == HealthOutcome.Sign ? r.Sign : null,
                Confidence = r.Confidence,
                ModelTopForDiagnostics = r.ModelTopForDiagnostics,
                Reason = r.Reason + (r.FaceSource != null ? $" (face: {r.FaceSource}{(r.Turned ? ", turned hand" : "")})" : ""),
                CheckedFrames = r.CheckedFrames,
                FailedFrames = r.CheckedFrames - r.AgreeingFrames,
                UsedHands = r.UsedHandIndex >= 0 ? new[] { r.UsedHandIndex } : Array.Empty<int>(),
            };
        }
    }

    public static class SignModelLoader
    {
        public const string NumbersResource = "Recognition/numbers_pipeline";
        public const string AlphabetResource = "Recognition/alphabet_pipeline";
        public const string HealthResource = "Recognition/health_pipeline";

        public static ISignModel Load(string key, out string problem)
        {
            problem = null;
            string resource = key == RecognitionModelKeys.Numbers ? NumbersResource
                : key == RecognitionModelKeys.Alphabet ? AlphabetResource
                : key == RecognitionModelKeys.Health ? HealthResource : null;
            if (resource == null)
            {
                problem = $"Unknown recognition model '{key}'.";
                return null;
            }

            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null)
            {
                problem = $"The {key} model file is missing from this build.";
                Debug.LogError($"[Recognition] Resources/{resource}.bytes not found.");
                return null;
            }

            try
            {
                var started = Time.realtimeSinceStartupAsDouble;
                ISignModel model = key == RecognitionModelKeys.Numbers ? new NumbersSignModel(asset.bytes)
                    : key == RecognitionModelKeys.Alphabet ? new AlphabetSignModel(asset.bytes)
                    : (ISignModel)new HealthSignModel(asset.bytes);
                Debug.Log($"[Recognition] Loaded {key} {model.Version} ({model.Classes.Count} classes, package verified) in " +
                          $"{(Time.realtimeSinceStartupAsDouble - started) * 1000.0:0} ms.");
                return model;
            }
            catch (InvalidDataException e)
            {
                problem = $"The {key} model package failed its integrity check, so recognition is off.";
                Debug.LogError($"[Recognition] {key}: {e.Message}");
                return null;
            }
            finally
            {
                Resources.UnloadAsset(asset);
            }
        }
    }
}
