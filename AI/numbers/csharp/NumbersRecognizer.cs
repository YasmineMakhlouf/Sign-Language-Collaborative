// LSL Numbers 0-10 recognition pipeline - numbers_v2_handcount + Unknown Level 2 (package 1.0.0).
// Line-by-line port of python/numbers_pipeline.py. C# 5, no packages (works in Unity and desktop .NET).
//
// The ONLY public way to get a number is NumbersRecognizer.Process(), which always applies the Unknown Level 2
// rejection, the finger consistency check and the temporal smoothing. Load() refuses a damaged or mismatching
// package (MD5 check + embedded self-test frames), so the recognizer cannot run without its rejection data.
//
// Input per camera frame: hands found by MediaPipe Hand Landmarker (VIDEO/LIVE_STREAM, up to 2 hands,
// confidence 0.3, hand_landmarker.task), each 63 floats = 21 x (x, y in PIXELS of the MediaPipe input frame in
// SELFIE (mirrored) orientation, z), in MediaPipe's order; frame width/height; time in seconds.
//
// Validated: desktop .NET (csharp_tests/ParityRunner.cs against test_vectors.txt). NOT yet validated in Unity,
// on Android or on iOS.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Lsl.Numbers
{
    public enum NumbersOutcome { NoHand, Unknown, Number, Waiting, HandsChanging }

    public struct NumbersResult
    {
        public NumbersOutcome Outcome;
        public int Number;                  // 0-10 when Outcome == Number, else -1
        public float Confidence;            // averaged probability of the model's top number
        public int ModelTopForDiagnostics;  // model's top number (also when Unknown) - for debug displays only
        public string Reason;
        public int FailedFrames, CheckedFrames;
        public int KeptHands;               // hands used this frame (after the palm-size filter)
        public int[] KeptHandIndices;       // indices into the input list
    }

    internal sealed class FrameCheck
    {
        public int NHands;
        public List<double[][]> Hands = new List<double[][]>();
        public List<int> KeptIndex = new List<int>();
        public double[] Probs;
        public int Pred = -1;
        public double Margin;
        public double ShapeDist = double.PositiveInfinity;
        public bool FingerOk = true;
        public bool Accepted;
        public float[] Features;
    }

    public sealed class NumbersRecognizer
    {
        public const string PackageVersion = "1.0.0";
        const string Magic = "LSLNUM01";

        public string[] Classes { get; private set; }
        readonly List<double[,]> W = new List<double[,]>();
        readonly List<double[]> B = new List<double[]>();
        double[] mu, sd;
        int maxHands; double minPalmFrac;
        double windowS; int minFrames; double minConf; int missingFrames, hcFrames; double hcAgree;
        double marginThr, maxDist; int k; double failShare;
        readonly Dictionary<int, List<double[]>> fingerBounds = new Dictionary<int, List<double[]>>();
        readonly Dictionary<long, double[][]> refs = new Dictionary<long, double[][]>();

        // temporal state
        struct Entry { public double T; public double[] P; public int N; public bool Acc; }
        readonly List<Entry> hist = new List<Entry>();
        readonly Queue<int> counts = new Queue<int>();
        int gone;

        NumbersRecognizer() { }

        // ------------------------------------------------------------------ loading
        public static NumbersRecognizer Load(byte[] package)
        {
            var r = new NumbersRecognizer();
            var blocks = ReadPackage(package);
            if ((string)blocks["version"] != PackageVersion) throw new InvalidDataException("numbers package version mismatch");
            r.Classes = ((string)blocks["classes"]).Split('\n');
            var dims = (int[])blocks["layer_dims"];
            r.mu = ToD((float[])blocks["feature_mean"]);
            r.sd = ToD((float[])blocks["feature_std"]);
            for (int i = 0; i < dims.Length - 1; i++)
            {
                var w = (float[])blocks["w" + i];
                var m = new double[dims[i + 1], dims[i]];
                for (int o = 0; o < dims[i + 1]; o++) for (int c = 0; c < dims[i]; c++) m[o, c] = w[o * dims[i] + c];
                r.W.Add(m);
                r.B.Add(ToD((float[])blocks["b" + i]));
            }
            var det = (float[])blocks["detection"]; var tmp = (float[])blocks["temporal"]; var unk = (float[])blocks["unknown_l2"];
            r.maxHands = (int)det[0]; r.minPalmFrac = det[4];
            r.windowS = tmp[0]; r.minFrames = (int)tmp[1]; r.minConf = tmp[2]; r.missingFrames = (int)tmp[3];
            r.hcFrames = (int)tmp[4]; r.hcAgree = tmp[5];
            r.marginThr = unk[0]; r.maxDist = unk[1]; r.k = (int)unk[2]; r.failShare = unk[3];
            var fc = (float[])blocks["finger_check"];
            for (int i = 0; i < fc.Length; i += 4)
            {
                int c = (int)fc[i];
                if (!r.fingerBounds.ContainsKey(c)) r.fingerBounds[c] = new List<double[]>();
                r.fingerBounds[c].Add(new double[] { fc[i + 1], fc[i + 2], fc[i + 3] });
            }
            int dim = ((int[])blocks["ref_dim"])[0];
            var rv = (float[])blocks["refs"]; var idx = (int[])blocks["refs_index"];
            for (int i = 0; i < idx.Length; i += 4)
            {
                int c = idx[i], h = idx[i + 1], off = idx[i + 2], n = idx[i + 3];
                var set = new double[n][];
                for (int j = 0; j < n; j++)
                {
                    set[j] = new double[dim];
                    for (int q = 0; q < dim; q++) set[j][q] = rv[(off + j) * dim + q];
                }
                r.refs[Key(c, h)] = set;
            }
            r.SelfTest((float[])blocks["selftest"], ((int[])blocks["selftest_width"])[0]);
            r.Reset();
            return r;
        }

        static Dictionary<string, object> ReadPackage(byte[] raw)
        {
            if (raw == null || raw.Length < 28 || Encoding.ASCII.GetString(raw, 0, 8) != Magic)
                throw new InvalidDataException("not a numbers pipeline package");
            int n = BitConverter.ToInt32(raw, 8);
            if (28 + n > raw.Length) throw new InvalidDataException("numbers package truncated");
            byte[] hash;
            using (var md5 = System.Security.Cryptography.MD5.Create()) hash = md5.ComputeHash(raw, 28, n);
            for (int i = 0; i < 16; i++) if (hash[i] != raw[12 + i]) throw new InvalidDataException("numbers package damaged (checksum)");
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
        static long Key(int c, int h) { return c * 10L + h; }

        void SelfTest(float[] rows, int width)
        {
            int nRows = rows.Length / width;
            if (nRows < 8) throw new InvalidDataException("numbers package has no self-test frames");
            for (int r = 0; r < nRows; r++)
            {
                int o = r * width, n = (int)rows[o];
                var hands = new List<float[]>();
                for (int j = 0; j < n; j++) { var h = new float[63]; Array.Copy(rows, o + 3 + 63 * j, h, 0, 63); hands.Add(h); }
                var fc = CheckFrame(hands, rows[o + 1], rows[o + 2]);
                double dist = rows[o + 132];
                bool ok = fc.Pred == (int)rows[o + 129] && fc.Accepted == (rows[o + 130] > 0.5f) &&
                          Math.Abs(fc.Margin - rows[o + 131]) < 1e-4 &&
                          (Math.Abs(fc.ShapeDist - dist) < 1e-3 || (double.IsInfinity(fc.ShapeDist) && dist > 1e8));
                if (!ok) throw new InvalidDataException("numbers pipeline self-test failed: package and code do not match");
            }
        }

        // ------------------------------------------------------------------ features
        static double Hyp(double x, double y) { return Math.Sqrt(x * x + y * y); }
        static double Dd(double[] a, double[] b) { return Hyp(a[0] - b[0], a[1] - b[1]); }
        static double PalmLength(double[][] h) { return Dd(h[9], h[0]); }

        static double[] Extension(double[][] h)
        {
            double palm = Dd(h[9], h[0]) + 1e-6;
            var c = new double[2];
            foreach (int i in new[] { 0, 5, 9, 13, 17 }) { c[0] += h[i][0]; c[1] += h[i][1]; }
            c[0] /= 5; c[1] /= 5;
            var th = h[4];
            var f = new double[11];
            f[0] = Dd(th, c) / palm;
            f[1] = (Dd(th, c) - Dd(h[5], c)) / palm;
            f[2] = Dd(th, h[5]) / palm;
            f[3] = Dd(th, h[17]) / palm;
            f[4] = Dd(th, h[0]) / palm;
            int[,] chains = { { 5, 8 }, { 9, 12 }, { 13, 16 }, { 17, 20 } };
            double tips = 0;
            for (int q = 0; q < 4; q++)
            {
                f[5 + q] = Dd(h[chains[q, 1]], h[0]) / (Dd(h[chains[q, 0]], h[0]) + 1e-6);
                tips += Dd(h[chains[q, 1]], c) / palm;
            }
            f[9] = tips / 4;
            f[10] = Dd(h[8], h[20]) / palm;
            return f;
        }

        static List<double[][]> Order(List<double[][]> hands)
        {
            var o = new List<double[][]>(hands);
            if (o.Count == 2 && o[1][0][0] < o[0][0][0]) { var t = o[0]; o[0] = o[1]; o[1] = t; }
            return o;
        }

        static float[] ModelFeatures(List<double[][]> hands)
        {
            var h = Order(hands);
            var f = new float[28];
            var f1 = Extension(h[0]);
            for (int i = 0; i < 11; i++) f[i] = (float)f1[i];
            if (h.Count > 1)
            {
                var f2 = Extension(h[1]);
                for (int i = 0; i < 11; i++) f[11 + i] = (float)f2[i];
                f[22] = 1f;
                double pa = PalmLength(h[0]), pb = PalmLength(h[1]), m = (pa + pb) / 2;
                double angA = Math.Atan2(h[0][9][0] - h[0][0][0], -(h[0][9][1] - h[0][0][1]));
                double angB = Math.Atan2(h[1][9][0] - h[1][0][0], -(h[1][9][1] - h[1][0][1]));
                double ang = angB - angA;
                f[23] = (float)((h[1][0][0] - h[0][0][0]) / m);
                f[24] = (float)((h[1][0][1] - h[0][0][1]) / m);
                f[25] = (float)Math.Log(pb / pa);
                f[26] = (float)Math.Cos(ang);
                f[27] = (float)Math.Sin(ang);
            }
            return f;
        }

        static double[] Upright(double[][] h)
        {
            var xy = new double[21, 2];
            for (int i = 0; i < 21; i++) { xy[i, 0] = h[i][0] - h[0][0]; xy[i, 1] = h[i][1] - h[0][1]; }
            double s0 = Hyp(xy[9, 0], xy[9, 1]) + 1e-6;
            for (int i = 0; i < 21; i++) { xy[i, 0] /= s0; xy[i, 1] /= s0; }
            double a = Math.Atan2(xy[9, 0], -xy[9, 1]), c = Math.Cos(-a), s = Math.Sin(-a);
            var v = new double[42];
            for (int i = 0; i < 21; i++)
            {
                v[2 * i] = c * xy[i, 0] - s * xy[i, 1];
                v[2 * i + 1] = s * xy[i, 0] + c * xy[i, 1];
            }
            return v;
        }

        static List<double[]> ShapeVectors(List<double[][]> hands)
        {
            var h = Order(hands);
            var a = Upright(h[0]);
            var b = h.Count > 1 ? Upright(h[1]) : new double[42];
            var res = new List<double[]>();
            var v = new double[84];
            Array.Copy(a, 0, v, 0, 42); Array.Copy(b, 0, v, 42, 42);
            res.Add(v);
            if (h.Count == 1)
            {
                var mv = (double[])v.Clone();
                for (int i = 0; i < 21; i++) mv[2 * i] = -mv[2 * i];
                res.Add(mv);
            }
            return res;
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
        internal FrameCheck CheckFrame(IList<float[]> hands, double frameW, double frameH)
        {
            var fc = new FrameCheck();
            for (int i = 0; i < (hands == null ? 0 : hands.Count); i++)
            {
                var h = new double[21][];
                for (int j = 0; j < 21; j++) h[j] = new double[] { hands[i][3 * j], hands[i][3 * j + 1], hands[i][3 * j + 2] };
                if (PalmLength(h) / Math.Max(frameW, frameH) >= minPalmFrac && fc.Hands.Count < maxHands)
                {
                    fc.Hands.Add(h); fc.KeptIndex.Add(i);
                }
            }
            fc.NHands = fc.Hands.Count;
            if (fc.NHands == 0) return fc;
            fc.Features = ModelFeatures(fc.Hands);
            fc.Probs = Classify(fc.Features);
            int best = 0;
            for (int i = 1; i < fc.Probs.Length; i++) if (fc.Probs[i] > fc.Probs[best]) best = i;
            double second = double.MinValue;
            for (int i = 0; i < fc.Probs.Length; i++) if (i != best && fc.Probs[i] > second) second = fc.Probs[i];
            fc.Pred = best; fc.Margin = fc.Probs[best] - second;
            double[][] set;
            if (refs.TryGetValue(Key(fc.Pred, fc.NHands), out set))
            {
                foreach (var q in ShapeVectors(fc.Hands))
                {
                    var d = new double[set.Length];
                    for (int j = 0; j < set.Length; j++)
                    {
                        double s = 0;
                        for (int t = 0; t < q.Length; t++) { double e = set[j][t] - q[t]; s += e * e; }
                        d[j] = Math.Sqrt(s);
                    }
                    Array.Sort(d);
                    fc.ShapeDist = Math.Min(fc.ShapeDist, d[k - 1]);
                }
            }
            List<double[]> bounds;
            if (fc.NHands == 1 && fingerBounds.TryGetValue(fc.Pred, out bounds))
                foreach (var b in bounds)
                {
                    double v = fc.Features[(int)b[0]];
                    if (!(v >= b[1] && v <= b[2])) fc.FingerOk = false;
                }
            fc.Accepted = fc.Margin >= marginThr && fc.ShapeDist <= maxDist && fc.FingerOk;
            return fc;
        }

        // ------------------------------------------------------------------ temporal stage
        public void Reset() { hist.Clear(); counts.Clear(); gone = 0; }

        int? StableCount(out double share)
        {
            share = 0;
            if (counts.Count == 0) return null;
            var tally = new SortedDictionary<int, int>();
            foreach (var c in counts) { int v; tally.TryGetValue(c, out v); tally[c] = v + 1; }
            int bestKey = 0, bestN = -1;
            foreach (var kv in tally) if (kv.Value > bestN) { bestKey = kv.Key; bestN = kv.Value; }  // smallest key on ties
            share = (double)bestN / counts.Count;
            return share >= hcAgree ? bestKey : (int?)null;
        }

        public NumbersResult Process(IList<float[]> hands, float frameW, float frameH, double timeSeconds)
        {
            var fc = CheckFrame(hands, frameW, frameH);
            counts.Enqueue(fc.NHands);
            while (counts.Count > hcFrames) counts.Dequeue();
            if (fc.NHands > 0)
            {
                gone = 0;
                hist.Add(new Entry { T = timeSeconds, P = fc.Probs, N = fc.NHands, Acc = fc.Accepted });
            }
            else
            {
                gone++;
                if (gone >= missingFrames) hist.Clear();
            }
            while (hist.Count > 0 && timeSeconds - hist[0].T > windowS) hist.RemoveAt(0);
            double share;
            int? n = StableCount(out share);
            var r = new NumbersResult { Outcome = NumbersOutcome.Waiting, Number = -1, ModelTopForDiagnostics = -1,
                                        Reason = "", KeptHands = fc.NHands, KeptHandIndices = fc.KeptIndex.ToArray() };
            if (fc.NHands == 0 && gone >= missingFrames) { r.Outcome = NumbersOutcome.NoHand; r.Reason = "no hand detected"; return r; }
            if (n == null) { r.Outcome = NumbersOutcome.HandsChanging; r.Reason = "number of hands is changing"; return r; }
            var use = new List<Entry>();
            foreach (var e in hist) if (e.N == n.Value) use.Add(e);
            if (use.Count < minFrames) return r;
            var avg = new double[Classes.Length];
            foreach (var e in use) for (int i = 0; i < avg.Length; i++) avg[i] += e.P[i] / use.Count;
            int top = 0;
            for (int i = 1; i < avg.Length; i++) if (avg[i] > avg[top]) top = i;
            int failed = 0;
            foreach (var e in use) if (!e.Acc) failed++;
            r.ModelTopForDiagnostics = top; r.Confidence = (float)avg[top];
            r.CheckedFrames = use.Count; r.FailedFrames = failed;
            if (avg[top] < minConf) { r.Outcome = NumbersOutcome.Unknown; r.Reason = "model unsure"; }
            else if (failed >= failShare * use.Count) { r.Outcome = NumbersOutcome.Unknown; r.Reason = "not a known number"; }
            else { r.Outcome = NumbersOutcome.Number; r.Number = top; }
            return r;
        }
    }
}
