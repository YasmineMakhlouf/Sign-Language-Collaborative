// LSL Alphabet (31 letters) recognition pipeline - alphabet_v2_combined + Unknown check (package 1.0.0).
// Line-by-line port of python/alphabet_pipeline.py. C# 5, no packages (works in Unity and desktop .NET).
// Separate from the Numbers recognizer (own namespace, model, classes, thresholds and package file).
//
// The ONLY public way to get a letter is AlphabetRecognizer.Process(), which always applies the Unknown check
// and the temporal smoothing. Load() refuses a damaged or mismatching package (MD5 + embedded self-test frames).
//
// Input per camera frame: hands found by MediaPipe Hand Landmarker (VIDEO/LIVE_STREAM, up to 2 hands,
// confidence 0.3, hand_landmarker.task), each 63 floats = 21 x (x, y in PIXELS of the MediaPipe input frame in
// SELFIE (mirrored) orientation, z as returned), in MediaPipe's order; frame width/height; time in seconds.
//
// Validated: desktop .NET (csharp_tests/ParityRunner.cs against test_vectors.txt). NOT yet validated in Unity,
// on Android or on iOS.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Lsl.Alphabet
{
    public enum AlphabetOutcome { NoHand, Unknown, Letter, Waiting }

    public struct AlphabetResult
    {
        public AlphabetOutcome Outcome;
        public string Letter;                 // class name when Outcome == Letter, else null
        public float Confidence;              // averaged probability of the model's top letter
        public string ModelTopForDiagnostics; // model's top letter (also when Unknown) - for debug displays only
        public string Reason;
        public int FailedFrames, CheckedFrames;
        public int UsedHandIndex;             // index into the input list, -1 when none
    }

    internal sealed class AlphabetFrame
    {
        public double[][] Hand;
        public int Index = -1;
        public double[] Probs;
        public int Pred = -1;
        public double Msp;
        public bool Accepted;
    }

    public sealed class AlphabetRecognizer
    {
        public const string PackageVersion = "1.0.0";
        const string Magic = "LSLABC01";
        static readonly int[][] Fingers = { new[] { 1, 2, 3, 4 }, new[] { 5, 6, 7, 8 }, new[] { 9, 10, 11, 12 },
                                            new[] { 13, 14, 15, 16 }, new[] { 17, 18, 19, 20 } };
        static readonly int[] Tips = { 4, 8, 12, 16, 20 };

        public string[] Classes { get; private set; }
        readonly List<double[,]> W = new List<double[,]>();
        readonly List<double[]> B = new List<double[]>();
        double[] mu, sd;
        int maxHands; double minPalmFrac;
        double windowS; int minFrames; double minConf; int missingFrames; double resetConf; int resetAgree;
        double mspThr, failShare;

        struct Entry { public double T; public double[] P; public bool Acc; }
        readonly List<Entry> hist = new List<Entry>();
        int gone;
        double[] prevWrist;

        AlphabetRecognizer() { }

        public static AlphabetRecognizer Load(byte[] package)
        {
            var r = new AlphabetRecognizer();
            var b = ReadPackage(package);
            if ((string)b["version"] != PackageVersion) throw new InvalidDataException("alphabet package version mismatch");
            r.Classes = ((string)b["classes"]).Split('\n');
            var dims = (int[])b["layer_dims"];
            r.mu = ToD((float[])b["feature_mean"]);
            r.sd = ToD((float[])b["feature_std"]);
            for (int i = 0; i < dims.Length - 1; i++)
            {
                var w = (float[])b["w" + i];
                var m = new double[dims[i + 1], dims[i]];
                for (int o = 0; o < dims[i + 1]; o++) for (int c = 0; c < dims[i]; c++) m[o, c] = w[o * dims[i] + c];
                r.W.Add(m);
                r.B.Add(ToD((float[])b["b" + i]));
            }
            var det = (float[])b["detection"]; var tmp = (float[])b["temporal"]; var unk = (float[])b["unknown"];
            r.maxHands = (int)det[0]; r.minPalmFrac = det[4];
            r.windowS = tmp[0]; r.minFrames = (int)tmp[1]; r.minConf = tmp[2]; r.missingFrames = (int)tmp[3];
            r.resetConf = tmp[4]; r.resetAgree = (int)tmp[5];
            r.mspThr = unk[0]; r.failShare = unk[1];
            r.SelfTest((float[])b["selftest"], ((int[])b["selftest_width"])[0]);
            r.Reset();
            return r;
        }

        static Dictionary<string, object> ReadPackage(byte[] raw)
        {
            if (raw == null || raw.Length < 28 || Encoding.ASCII.GetString(raw, 0, 8) != Magic)
                throw new InvalidDataException("not an alphabet pipeline package");
            int n = BitConverter.ToInt32(raw, 8);
            if (28 + n > raw.Length) throw new InvalidDataException("alphabet package truncated");
            byte[] hash;
            using (var md5 = System.Security.Cryptography.MD5.Create()) hash = md5.ComputeHash(raw, 28, n);
            for (int i = 0; i < 16; i++) if (hash[i] != raw[12 + i]) throw new InvalidDataException("alphabet package damaged (checksum)");
            var blocks = new Dictionary<string, object>();
            int p = 28, end = 28 + n;
            while (p < end)
            {
                int ln = BitConverter.ToInt32(raw, p); p += 4;
                string name = Encoding.UTF8.GetString(raw, p, ln); p += ln;
                int kind = BitConverter.ToInt32(raw, p), count = BitConverter.ToInt32(raw, p + 4); p += 8;
                if (kind == 2) { blocks[name] = Encoding.UTF8.GetString(raw, p, count); p += count; }
                else if (kind == 1) { var a = new int[count]; for (int i = 0; i < count; i++) a[i] = BitConverter.ToInt32(raw, p + 4 * i); blocks[name] = a; p += 4 * count; }
                else { var a = new float[count]; for (int i = 0; i < count; i++) a[i] = BitConverter.ToSingle(raw, p + 4 * i); blocks[name] = a; p += 4 * count; }
            }
            return blocks;
        }

        static double[] ToD(float[] a) { var o = new double[a.Length]; for (int i = 0; i < a.Length; i++) o[i] = a[i]; return o; }

        void SelfTest(float[] rows, int width)
        {
            int nRows = rows.Length / width;
            if (nRows < 8) throw new InvalidDataException("alphabet package has no self-test frames");
            for (int r = 0; r < nRows; r++)
            {
                int o = r * width;
                var h = new float[63];
                Array.Copy(rows, o + 2, h, 0, 63);
                var fc = CheckFrame(new List<float[]> { h }, rows[o], rows[o + 1], null);
                if (!(fc.Pred == (int)rows[o + 65] && fc.Accepted == (rows[o + 66] > 0.5f) && Math.Abs(fc.Msp - rows[o + 67]) < 1e-4))
                    throw new InvalidDataException("alphabet pipeline self-test failed: package and code do not match");
            }
        }

        // ------------------------------------------------------------------ features (unrot_zres, 87)
        static double Hyp(double x, double y) { return Math.Sqrt(x * x + y * y); }

        static float[] Features(double[][] h, double frameW, double frameH)
        {
            double big = Math.Max(frameW, frameH);
            double padded = frameW + 2 * Math.Round(0.5 * big);   // banker's rounding = numpy round
            var z = new double[21];
            for (int i = 0; i < 21; i++) z[i] = h[i][2] * (frameW / padded);
            var n = new double[21][];
            double s = Hyp(h[9][0] - h[0][0], h[9][1] - h[0][1]);
            for (int i = 0; i < 21; i++) n[i] = new[] { (h[i][0] - h[0][0]) / s, (h[i][1] - h[0][1]) / s };
            var f = new List<double>(87);
            for (int i = 1; i < 21; i++) { f.Add(n[i][0]); f.Add(n[i][1]); }
            for (int i = 1; i < 21; i++) f.Add(Math.Max(-3.0, Math.Min(3.0, (z[i] - z[0]) * padded / Math.Max(s, 1e-6))));
            foreach (var fin in Fingers)
            {
                var chain = new[] { 0, fin[0], fin[1], fin[2], fin[3] };
                for (int q = 0; q < 3; q++)
                {
                    int a = chain[q], bb = chain[q + 1], c = chain[q + 2];
                    double ux = n[a][0] - n[bb][0], uy = n[a][1] - n[bb][1], wx = n[c][0] - n[bb][0], wy = n[c][1] - n[bb][1];
                    f.Add((ux * wx + uy * wy) / (Hyp(ux, uy) * Hyp(wx, wy) + 1e-6));
                }
            }
            foreach (int t in Tips) f.Add(Hyp(n[t][0], n[t][1]));
            for (int q = 1; q < 5; q++) f.Add(Hyp(n[4][0] - n[Tips[q]][0], n[4][1] - n[Tips[q]][1]));
            for (int q = 1; q < 4; q++) f.Add(Hyp(n[Tips[q]][0] - n[Tips[q + 1]][0], n[Tips[q]][1] - n[Tips[q + 1]][1]));
            var o = new float[f.Count];
            for (int i = 0; i < o.Length; i++) o[i] = (float)f[i];
            return o;
        }

        double[] Classify(float[] f)
        {
            var x = new double[f.Length];
            for (int i = 0; i < f.Length; i++) x[i] = (f[i] - mu[i]) / sd[i];
            for (int l = 0; l < W.Count; l++)
            {
                var w = W[l];
                var y = new double[w.GetLength(0)];
                for (int o = 0; o < y.Length; o++)
                {
                    double s = B[l][o];
                    for (int i = 0; i < x.Length; i++) s += w[o, i] * x[i];
                    y[o] = l < W.Count - 1 ? Math.Max(0.0, s) : s;
                }
                x = y;
            }
            double mx = double.MinValue, sum = 0;
            foreach (var v in x) mx = Math.Max(mx, v);
            var p = new double[x.Length];
            for (int i = 0; i < x.Length; i++) { p[i] = Math.Exp(x[i] - mx); sum += p[i]; }
            for (int i = 0; i < p.Length; i++) p[i] /= sum;
            return p;
        }

        // ------------------------------------------------------------------ frame stage
        internal AlphabetFrame CheckFrame(IList<float[]> hands, double frameW, double frameH, double[] prev)
        {
            var fc = new AlphabetFrame();
            double bestPalm = -1, bestDist = double.MaxValue;
            int nCand = 0;
            var cands = new List<KeyValuePair<int, double>>();
            for (int i = 0; i < (hands == null ? 0 : Math.Min(hands.Count, maxHands)); i++)
            {
                double pm = Hyp(hands[i][27] - hands[i][0], hands[i][28] - hands[i][1]) / Math.Max(frameW, frameH);
                if (pm >= minPalmFrac) cands.Add(new KeyValuePair<int, double>(i, pm));
            }
            nCand = cands.Count;
            if (nCand == 0) return fc;
            int pick = -1;
            foreach (var c in cands)
            {
                if (nCand == 1 || prev == null) { if (c.Value > bestPalm) { bestPalm = c.Value; pick = c.Key; } }
                else
                {
                    double d = Hyp(hands[c.Key][0] - prev[0], hands[c.Key][1] - prev[1]);
                    if (d < bestDist) { bestDist = d; pick = c.Key; }
                }
            }
            fc.Index = pick;
            fc.Hand = new double[21][];
            for (int j = 0; j < 21; j++) fc.Hand[j] = new double[] { hands[pick][3 * j], hands[pick][3 * j + 1], hands[pick][3 * j + 2] };
            fc.Probs = Classify(Features(fc.Hand, frameW, frameH));
            int best = 0;
            for (int i = 1; i < fc.Probs.Length; i++) if (fc.Probs[i] > fc.Probs[best]) best = i;
            fc.Pred = best; fc.Msp = fc.Probs[best];
            fc.Accepted = fc.Msp >= mspThr;
            return fc;
        }

        // ------------------------------------------------------------------ temporal stage
        public void Reset() { hist.Clear(); gone = 0; prevWrist = null; }

        static int ArgMax(double[] p) { int k = 0; for (int i = 1; i < p.Length; i++) if (p[i] > p[k]) k = i; return k; }

        double[] Mean()
        {
            var avg = new double[Classes.Length];
            foreach (var e in hist) for (int i = 0; i < avg.Length; i++) avg[i] += e.P[i];
            for (int i = 0; i < avg.Length; i++) avg[i] /= hist.Count;
            return avg;
        }

        public AlphabetResult Process(IList<float[]> hands, float frameW, float frameH, double timeSeconds)
        {
            var fc = CheckFrame(hands, frameW, frameH, prevWrist);
            if (fc.Hand != null)
            {
                gone = 0;
                prevWrist = new[] { fc.Hand[0][0], fc.Hand[0][1] };
                int k = ArgMax(fc.Probs);
                if (hist.Count > 0 && ArgMax(Mean()) != k && fc.Probs[k] >= resetConf && hist.Count >= minFrames)
                {
                    bool agree = true;
                    for (int i = Math.Max(0, hist.Count - resetAgree); i < hist.Count; i++) if (ArgMax(hist[i].P) != k) agree = false;
                    if (agree) hist.Clear();   // the sign changed: start fresh
                }
                hist.Add(new Entry { T = timeSeconds, P = fc.Probs, Acc = fc.Accepted });
                while (hist.Count > 0 && timeSeconds - hist[0].T > windowS) hist.RemoveAt(0);
            }
            else
            {
                prevWrist = null;
                gone++;
                if (gone >= missingFrames) hist.Clear();
            }
            var r = new AlphabetResult { Outcome = AlphabetOutcome.Waiting, Reason = "", UsedHandIndex = fc.Index };
            if (fc.Hand == null && gone >= missingFrames) { r.Outcome = AlphabetOutcome.NoHand; r.Reason = "no hand detected"; return r; }
            if (hist.Count < minFrames) return r;
            var avg = Mean();
            int top = ArgMax(avg);
            int failed = 0;
            foreach (var e in hist) if (!e.Acc) failed++;
            r.ModelTopForDiagnostics = Classes[top]; r.Confidence = (float)avg[top];
            r.CheckedFrames = hist.Count; r.FailedFrames = failed;
            if (avg[top] < minConf) { r.Outcome = AlphabetOutcome.Unknown; r.Reason = "model unsure"; }
            else if (failed >= failShare * hist.Count) { r.Outcome = AlphabetOutcome.Unknown; r.Reason = "not a known letter"; }
            else { r.Outcome = AlphabetOutcome.Letter; r.Letter = Classes[top]; }
            return r;
        }
    }
}
