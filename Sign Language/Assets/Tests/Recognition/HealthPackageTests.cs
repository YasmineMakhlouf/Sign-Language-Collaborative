using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Lsl.Health;
using NUnit.Framework;
using UnityEngine;

namespace SawtakBeidak.Recognition.Tests
{
    public class HealthPackageTests
    {
        private static string Assets => Application.dataPath;
        private static string HealthDir => Path.Combine(Assets, "AI/Health_v1_handshape_1.0.0");
        private static string HealthBytes => Path.Combine(Assets, "Resources/Recognition/health_pipeline.bytes");
        private static string HealthVectors => Path.Combine(Assets, "Tests/Recognition/TestData/health_test_vectors.txt");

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
        public void HealthFilesMatchManifest()
        {
            string manifest = Path.Combine(HealthDir, "MANIFEST.json");
            Assert.AreEqual(ManifestMd5(manifest, "csharp/HealthRecognizer.cs"), Md5(Path.Combine(HealthDir, "HealthRecognizer.cs")));
            Assert.AreEqual(ManifestMd5(manifest, "health_pipeline.bytes"), Md5(HealthBytes));
            Assert.AreEqual(ManifestMd5(manifest, "test_vectors.txt"), Md5(HealthVectors));
            StringAssert.Contains("\"runs/final/health_v1_handshape/model.pt\": \"a8f53fe2e471f4e33377ae6dbfdb3396\"", File.ReadAllText(manifest));
        }

        [Test]
        public void FaceAndPoseModelsAreTheRecorderModels()
        {
            // AI\models\mediapipe\face_landmarker.task and pose_landmarker_lite.task (demo/health_recorder.py).
            Assert.AreEqual("b0e7274907a1644404fef66b28dd6d85", Md5(Path.Combine(Assets, "Resources/Recognition/face_landmarker.bytes")));
            Assert.AreEqual("04a75ddf7c811ac7a1a4523266dd7d88", Md5(Path.Combine(Assets, "Resources/Recognition/pose_landmarker_lite.bytes")));
        }

        [Test]
        public void HealthPackageLoadsAndRefusesDamage()
        {
            var bytes = File.ReadAllBytes(HealthBytes);
            var rec = HealthRecognizer.Load(bytes);
            CollectionAssert.AreEqual(new[] { "Cough", "Fever", "Oxygen", "Pain" }, rec.Classes);
            var bad = (byte[])bytes.Clone();
            bad[bad.Length / 2] ^= 0x5A;
            Assert.Throws<InvalidDataException>(() => HealthRecognizer.Load(bad));
            Assert.Throws<InvalidDataException>(() => HealthRecognizer.Load(File.ReadAllBytes(Path.Combine(Assets, "Resources/Recognition/alphabet_pipeline.bytes"))));
        }

        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        private static float[] Sparse(string[] f, int points, int stride)
        {
            int n = int.Parse(f[1]);
            if (n == 0) return null;
            var a = new float[points * stride];
            for (int k = 0; k < n; k++)
            {
                int o = 2 + k * (stride + 1);
                int idx = int.Parse(f[o]);
                for (int j = 0; j < stride; j++) a[idx * stride + j] = (float)D(f[o + 1 + j]);
            }
            return a;
        }

        [Test]
        public void HealthParityWithTestVectors()
        {
            var rec = HealthRecognizer.Load(File.ReadAllBytes(HealthBytes));
            var lines = File.ReadAllLines(HealthVectors);
            var failures = new List<string>();
            int steps = 0, seqs = 0, signs = 0, unknown = 0, noHand = 0, turned = 0;
            var sources = new HashSet<string>();
            double maxP = 0;
            string seq = "";
            for (int i = 0; i < lines.Length; i++)
            {
                var t = lines[i].Split('\t');
                if (t[0] == "S") { seq = t[1]; rec.Reset(); seqs++; continue; }
                if (t[0] != "T") continue;
                var hf = lines[i + 1].Split('\t');
                var hands = new List<float[]>();
                for (int k = 0; k < int.Parse(hf[1]); k++)
                {
                    var h = new float[63];
                    for (int j = 0; j < 63; j++) h[j] = (float)D(hf[2 + 63 * k + j]);
                    hands.Add(h);
                }
                var face = Sparse(lines[i + 2].Split('\t'), HealthRecognizer.FacePoints, 3);
                var pose = Sparse(lines[i + 3].Split('\t'), HealthRecognizer.PosePoints, 4);
                var e = lines[i + 4].Split('\t');
                var p = lines[i + 5].Split('\t');
                i += 5;
                var r = rec.Process(hands, face, pose, D(t[2]), D(t[3]), D(t[1]));
                string kind = r.Outcome == HealthOutcome.NoHand ? "no_hand" : r.Outcome == HealthOutcome.Unknown ? "unknown"
                            : r.Outcome == HealthOutcome.Sign ? "sign" : "waiting";
                steps++;
                if (r.Outcome == HealthOutcome.Sign) signs++;
                if (r.Outcome == HealthOutcome.Unknown) unknown++;
                if (r.Outcome == HealthOutcome.NoHand) noHand++;
                if (r.Turned) turned++;
                sources.Add(r.FaceSource);
                if (kind != e[1] || (r.Sign ?? "-") != e[2] || Math.Abs(r.Confidence - D(e[3])) > 1e-4 || r.FaceSource != e[4]
                    || (r.Turned ? "1" : "0") != e[5])
                    failures.Add($"{seq} t={t[1]}: {kind} {r.Sign} {r.FaceSource}, expected {e[1]} {e[2]} {e[4]}");
                if (p[1] != "-")
                {
                    var fc = rec.LastFrameForTests;
                    if (fc.Pred.ToString() != e[6]) failures.Add($"{seq} t={t[1]}: shape {fc.Pred}, expected {e[6]}");
                    for (int k = 0; k < 4; k++) maxP = Math.Max(maxP, Math.Abs(fc.Probs[k] - D(p[1 + k])));
                }
            }
            Debug.Log($"[Parity] Health: {seqs} sequences, {steps} steps, max probability diff {maxP:E2}; {signs} sign, " +
                      $"{unknown} unknown, {noHand} no hand, {turned} turned-hand frames; face sources: {string.Join(", ", sources)}.");
            Assert.AreEqual(59, seqs, "sequence count");
            Assert.AreEqual(789, steps, "step count");
            Assert.IsEmpty(failures, string.Join("\n", failures));
            Assert.Less(maxP, 1e-4);
            Assert.Greater(turned, 0, "the vectors exercise the Fever turned-hand retry");
            CollectionAssert.IsSupersetOf(sources, new[] { "live", "held", "pose", "none" }, "every face source is exercised");
        }
    }
}
