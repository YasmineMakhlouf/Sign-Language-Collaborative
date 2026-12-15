using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Lsl.Alphabet;
using Lsl.Numbers;
using NUnit.Framework;
using UnityEngine;

namespace SawtakBeidak.Recognition.Tests
{
    public class PackageParityTests
    {
        private static string Assets => Application.dataPath;
        private static string NumbersDir => Path.Combine(Assets, "AI/Numbers_v2_handcount_1.0.0");
        private static string AlphabetDir => Path.Combine(Assets, "AI/Alphabet_v2_combined_1.0.0");
        private static string NumbersBytes => Path.Combine(Assets, "Resources/Recognition/numbers_pipeline.bytes");
        private static string AlphabetBytes => Path.Combine(Assets, "Resources/Recognition/alphabet_pipeline.bytes");
        private static string NumbersVectors => Path.Combine(Assets, "Tests/Recognition/TestData/numbers_test_vectors.txt");
        private static string AlphabetVectors => Path.Combine(Assets, "Tests/Recognition/TestData/alphabet_test_vectors.txt");

        private static string Md5(string path)
        {
            using (var md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        private static string ManifestMd5(string manifestPath, string file)
        {
            var m = Regex.Match(File.ReadAllText(manifestPath), "\"" + Regex.Escape(file) + "\"\\s*:\\s*\"([0-9a-f]{32})\"");
            Assert.IsTrue(m.Success, $"{file} not listed in {manifestPath}");
            return m.Groups[1].Value;
        }

        [Test]
        public void NumbersFilesMatchManifest()
        {
            string manifest = Path.Combine(NumbersDir, "MANIFEST.json");
            Assert.AreEqual(ManifestMd5(manifest, "csharp/NumbersRecognizer.cs"), Md5(Path.Combine(NumbersDir, "NumbersRecognizer.cs")));
            Assert.AreEqual(ManifestMd5(manifest, "numbers_pipeline.bytes"), Md5(NumbersBytes));
            Assert.AreEqual(ManifestMd5(manifest, "test_vectors.txt"), Md5(NumbersVectors));
        }

        [Test]
        public void AlphabetFilesMatchManifest()
        {
            string manifest = Path.Combine(AlphabetDir, "MANIFEST.json");
            Assert.AreEqual(ManifestMd5(manifest, "csharp/AlphabetRecognizer.cs"), Md5(Path.Combine(AlphabetDir, "AlphabetRecognizer.cs")));
            Assert.AreEqual(ManifestMd5(manifest, "alphabet_pipeline.bytes"), Md5(AlphabetBytes));
            Assert.AreEqual(ManifestMd5(manifest, "test_vectors.txt"), Md5(AlphabetVectors));
        }

        [Test]
        public void HandLandmarkerModelIsTheDemoModel()
        {
            // AI\models\mediapipe\hand_landmarker.task, used by both Python demos.
            Assert.AreEqual("15318430ea3851670fe9914116a9cfad", Md5(Path.Combine(Assets, "Resources/Recognition/hand_landmarker.bytes")));
        }

        [Test]
        public void NumbersPackageLoadsAndRefusesDamage()
        {
            var bytes = File.ReadAllBytes(NumbersBytes);
            var rec = NumbersRecognizer.Load(bytes);
            CollectionAssert.AreEqual(new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" }, rec.Classes);
            var bad = (byte[])bytes.Clone();
            bad[bad.Length / 2] ^= 0x5A;
            Assert.Throws<InvalidDataException>(() => NumbersRecognizer.Load(bad));
            Assert.Throws<InvalidDataException>(() => NumbersRecognizer.Load(File.ReadAllBytes(AlphabetBytes)));
        }

        [Test]
        public void AlphabetPackageLoadsAndRefusesDamage()
        {
            var bytes = File.ReadAllBytes(AlphabetBytes);
            var rec = AlphabetRecognizer.Load(bytes);
            Assert.AreEqual(31, rec.Classes.Length);
            var bad = (byte[])bytes.Clone();
            bad[bad.Length / 2] ^= 0x5A;
            Assert.Throws<InvalidDataException>(() => AlphabetRecognizer.Load(bad));
            Assert.Throws<InvalidDataException>(() => AlphabetRecognizer.Load(File.ReadAllBytes(NumbersBytes)));
        }

        private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        private static double D(string s) => s == "inf" ? double.PositiveInfinity : double.Parse(s, CultureInfo.InvariantCulture);

        private static List<float[]> Hands(string[] t, int start)
        {
            int n = int.Parse(t[start]);
            var hands = new List<float[]>();
            for (int j = 0; j < n; j++)
            {
                var h = new float[63];
                for (int q = 0; q < 63; q++) h[q] = F(t[start + 1 + 63 * j + q]);
                hands.Add(h);
            }
            return hands;
        }

        private static string Kind(NumbersOutcome o) => o switch
        {
            NumbersOutcome.NoHand => "no_hand",
            NumbersOutcome.Unknown => "unknown",
            NumbersOutcome.Number => "number",
            NumbersOutcome.Waiting => "waiting",
            _ => "hands_changing",
        };

        private static string Kind(AlphabetOutcome o) => o switch
        {
            AlphabetOutcome.NoHand => "no_hand",
            AlphabetOutcome.Unknown => "unknown",
            AlphabetOutcome.Letter => "letter",
            _ => "waiting",
        };

        [Test]
        public void NumbersParityWithTestVectors()
        {
            var bytes = File.ReadAllBytes(NumbersBytes);
            var rec = NumbersRecognizer.Load(bytes);
            var lines = File.ReadAllLines(NumbersVectors);
            int frames = 0, steps = 0;
            var failures = new List<string>();
            double maxP = 0;
            NumbersRecognizer seqRec = null;
            string seq = null;
            int unknownSteps = 0, noHandSteps = 0, numberSteps = 0, fingerRejected = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                var t = lines[i].Split('\t');
                if (t[0] == "F")
                {
                    var fc = rec.CheckFrame(Hands(t, 4), F(t[2]), F(t[3]));
                    var e = lines[++i].Split('\t');
                    frames++;
                    if (fc.Pred != int.Parse(e[1]) || (fc.Accepted ? 1 : 0) != int.Parse(e[2]) || (fc.FingerOk ? 1 : 0) != int.Parse(e[3]))
                        failures.Add("frame " + t[1]);
                    if (!fc.FingerOk) fingerRejected++;
                    for (int q = 0; q < 11; q++) maxP = Math.Max(maxP, Math.Abs(fc.Probs[q] - D(e[6 + q])));
                }
                else if (t[0] == "S") { seq = t[1]; seqRec = NumbersRecognizer.Load(bytes); }
                else if (t[0] == "T")
                {
                    var r = seqRec.Process(Hands(t, 4), F(t[2]), F(t[3]), D(t[1]));
                    var e = lines[++i].Split('\t');
                    steps++;
                    if (r.Outcome == NumbersOutcome.Unknown) unknownSteps++;
                    if (r.Outcome == NumbersOutcome.NoHand) noHandSteps++;
                    if (r.Outcome == NumbersOutcome.Number) numberSteps++;
                    if (Kind(r.Outcome) != e[1] || r.Number != int.Parse(e[2]))
                        failures.Add($"step {seq} t={t[1]}: {Kind(r.Outcome)} {r.Number}, expected {e[1]} {e[2]}");
                }
            }

            Debug.Log($"[Parity] Numbers: {frames} frames, {steps} sequence steps, max probability diff {maxP:E2}; " +
                      $"steps: {numberSteps} number, {unknownSteps} unknown, {noHandSteps} no hand; finger check rejected {fingerRejected} frames.");
            Assert.AreEqual(207, frames, "frame count");
            Assert.AreEqual(219, steps, "step count");
            Assert.IsEmpty(failures, string.Join("\n", failures));
            Assert.Less(maxP, 1e-4);
            Assert.Greater(unknownSteps, 0, "the vectors exercise Unknown");
            Assert.Greater(noHandSteps, 0, "the vectors exercise NoHand");
            Assert.Greater(fingerRejected, 0, "the vectors exercise the number-2 finger check");
        }

        [Test]
        public void AlphabetParityWithTestVectors()
        {
            var bytes = File.ReadAllBytes(AlphabetBytes);
            var rec = AlphabetRecognizer.Load(bytes);
            var lines = File.ReadAllLines(AlphabetVectors);
            int frames = 0, steps = 0, unknownSteps = 0, noHandSteps = 0, letterSteps = 0;
            var failures = new List<string>();
            double maxP = 0;
            AlphabetRecognizer seqRec = null;
            string seq = null;

            for (int i = 0; i < lines.Length; i++)
            {
                var t = lines[i].Split('\t');
                if (t[0] == "F")
                {
                    var fc = rec.CheckFrame(Hands(t, 4), F(t[2]), F(t[3]), null);
                    var e = lines[++i].Split('\t');
                    frames++;
                    if (fc.Pred != int.Parse(e[1]) || (fc.Accepted ? 1 : 0) != int.Parse(e[2])) failures.Add("frame " + t[1]);
                    if (fc.Probs != null) for (int q = 0; q < fc.Probs.Length; q++) maxP = Math.Max(maxP, Math.Abs(fc.Probs[q] - D(e[4 + q])));
                }
                else if (t[0] == "S") { seq = t[1]; seqRec = AlphabetRecognizer.Load(bytes); }
                else if (t[0] == "T")
                {
                    var r = seqRec.Process(Hands(t, 4), F(t[2]), F(t[3]), D(t[1]));
                    var e = lines[++i].Split('\t');
                    steps++;
                    if (r.Outcome == AlphabetOutcome.Unknown) unknownSteps++;
                    if (r.Outcome == AlphabetOutcome.NoHand) noHandSteps++;
                    if (r.Outcome == AlphabetOutcome.Letter) letterSteps++;
                    string letter = r.Letter ?? "-";
                    if (Kind(r.Outcome) != e[1] || letter != e[2])
                        failures.Add($"step {seq} t={t[1]}: {Kind(r.Outcome)} {letter}, expected {e[1]} {e[2]}");
                }
            }

            Debug.Log($"[Parity] Alphabet: {frames} frames, {steps} sequence steps, max probability diff {maxP:E2}; " +
                      $"steps: {letterSteps} letter, {unknownSteps} unknown, {noHandSteps} no hand.");
            Assert.AreEqual(150, frames, "frame count");
            Assert.AreEqual(191, steps, "step count");
            Assert.IsEmpty(failures, string.Join("\n", failures));
            Assert.Less(maxP, 1e-4);
            Assert.Greater(unknownSteps, 0, "the vectors exercise Unknown");
            Assert.Greater(noHandSteps, 0, "the vectors exercise NoHand");
        }
    }
}
