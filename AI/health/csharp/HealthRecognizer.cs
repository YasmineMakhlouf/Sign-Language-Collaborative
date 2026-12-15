// LSL Health (Cough, Fever, Oxygen, Pain) recognition pipeline - health_v1_handshape + the user-approved PREVIEW
// position rule (package 1.0.0). Line-by-line port of python/health_pipeline.py. C# 5, no packages (works in Unity
// and desktop .NET). Separate from the Numbers and Alphabet recognizers (own namespace, model, classes, thresholds
// and package file).
//
// The ONLY public way to get a sign is HealthRecognizer.Process(), which always applies the shape threshold, the
// Fever-only turned-hand retry, the face-position rule and the temporal majority. Load() refuses a damaged or
// mismatching package (MD5 + embedded self-test hands).
//
// Input per camera frame (pixels of the upright MediaPipe input frame, SELFIE / mirrored orientation, like the other
// packages):
//   hands  MediaPipe Hand Landmarker (VIDEO, up to 2 hands, confidence 0.3): each 63 floats = 21 x (x, y, z)
//   face   MediaPipe Face Landmarker (VIDEO, 1 face, confidence 0.3): 478 x (x px, y px, z*W) = 1434 floats, or null
//   pose   MediaPipe Pose Landmarker lite (VIDEO, 1 pose, confidence 0.3): 33 x (x px, y px, z*W, visibility)
//          = 132 floats, or null
//   frame width / height, time in seconds.
//
// Validated: desktop .NET (csharp_tests/ParityRunner.cs against test_vectors.txt). NOT yet validated in Unity, on
// Android or on iOS, and NOT on real full-frame recordings (the position rule is the uncalibrated preview).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Lsl.Health
{
    public enum HealthOutcome { NoHand, Unknown, Sign, Waiting }

    public struct HealthResult
    {
        public HealthOutcome Outcome;
        public string Sign;                   // class name when Outcome == Sign, else null
        public float Confidence;              // mean shape probability of the winning label's frames (reporting only)
        public string ModelTopForDiagnostics; // shape model's top class of this frame - for debug displays only
        public string Reason;
        public int CheckedFrames, AgreeingFrames;
        public int UsedHandIndex;             // index into the input list, -1 when none
        public string FaceSource;             // live | held | pose | none
        public bool Turned;                   // this frame was read as the turned-round hand (Fever only)
    }

    internal sealed class HealthFrame
    {
        public double[][] Hand;
        public int Index = -1;
        public double[] Probs;
        public int Pred = -1;
        public double Msp;
        public bool Turned;
        public string FaceSource = "none";
        public string Label = "";
        public string Why = "";
    }

    internal sealed class HealthFaceFrame
    {
        public double[] Origin, Ex, Ey;
        public double Unit;
        public Dictionary<string, double[]> Refs = new Dictionary<string, double[]>();
        public string Source = "none";

        public double[] ToFace(double[] p)
        {
            double dx = p[0] - Origin[0], dy = p[1] - Origin[1];
            return new[] { (dx * Ex[0] + dy * Ex[1]) / Unit, (dx * Ey[0] + dy * Ey[1]) / Unit };
        }
    }

    public sealed class HealthRecognizer
    {
        public const string PackageVersion = "1.0.0";
        public const int FacePoints = 478, PosePoints = 33;
        const string Magic = "LSLHLT01";
        static readonly int[][] Fingers = { new[] { 1, 2, 3, 4 }, new[] { 5, 6, 7, 8 }, new[] { 9, 10, 11, 12 },
                                            new[] { 13, 14, 15, 16 }, new[] { 17, 18, 19, 20 } };
        static readonly int[] Tips = { 4, 8, 12, 16, 20 };
        static readonly string[] RefNames = { "forehead", "nose", "mouth", "chin" };
        const int EyeA = 33, EyeB = 263, FaceTop = 10, Chin = 152;

        public string[] Classes { get; private set; }
        readonly List<double[,]> W = new List<double[,]>();
        readonly List<double[]> B = new List<double[]>();
        double[] mu, sd;
        double thr;
        double windowS; int minFrames; int missingFrames; double majority;
        double holdS, poseVis; int history;
        double k0; Dictionary<string, double[]> ref0;
        readonly Dictionary<string, string[]> regions = new Dictionary<string, string[]>();
        int turnClass;

        struct Entry { public double T; public string Label; public string Why; public double P; }
        readonly List<Entry> hist = new List<Entry>();
        int gone;

        // face tracker state
        HealthFaceFrame last; double lastT;
        double k; Dictionary<string, double[]> refFace;
        readonly List<double> ks = new List<double>();
        readonly List<Dictionary<string, double[]>> refsHist = new List<Dictionary<string, double[]>>();

        HealthRecognizer() { }

        public static HealthRecognizer Load(byte[] package)
        {
            var r = new HealthRecognizer();
            var b = ReadPackage(package);
            if ((string)b["version"] != PackageVersion) throw new InvalidDataException("health package version mismatch");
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
            r.thr = ((float[])b["unknown"])[0];
            var tmp = (float[])b["temporal"];
            r.windowS = tmp[0]; r.minFrames = (int)tmp[1]; r.missingFrames = (int)tmp[2]; r.majority = tmp[3];
            var fc = (float[])b["face"];
            r.holdS = fc[0]; r.poseVis = fc[1]; r.history = (int)fc[2];
            var pd = (float[])b["pose_defaults"];
            r.k0 = pd[0];
            r.ref0 = new Dictionary<string, double[]>();
            for (int i = 0; i < RefNames.Length; i++) r.ref0[RefNames[i]] = new double[] { pd[1 + 2 * i], pd[2 + 2 * i] };
            foreach (var line in ((string)b["regions"]).Split('\n'))
            {
                var parts = line.Split(':');
                var regs = new List<string>();
                foreach (var x in parts[1].Split(',')) if (x.Length > 0) regs.Add(x);
                r.regions[parts[0]] = regs.ToArray();
            }
            r.turnClass = Array.IndexOf(r.Classes, (string)b["turn_class"]);
            if (r.turnClass < 0) throw new InvalidDataException("health package: unknown turn class");
            r.SelfTest((float[])b["selftest"], ((int[])b["selftest_width"])[0]);
            r.Reset();
            return r;
        }

        static Dictionary<string, object> ReadPackage(byte[] raw)
        {
            if (raw == null || raw.Length < 28 || Encoding.ASCII.GetString(raw, 0, 8) != Magic)
                throw new InvalidDataException("not a health pipeline package");
            int n = BitConverter.ToInt32(raw, 8);
            if (28 + n > raw.Length) throw new InvalidDataException("health package truncated");
            byte[] hash;
            using (var md5 = System.Security.Cryptography.MD5.Create()) hash = md5.ComputeHash(raw, 28, n);
            for (int i = 0; i < 16; i++) if (hash[i] != raw[12 + i]) throw new InvalidDataException("health package damaged (checksum)");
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
            if (nRows < 8) throw new InvalidDataException("health package has no self-test frames");
            for (int r = 0; r < nRows; r++)
            {
                int o = r * width;
                var h = ToHand(rows, o + 2);
                bool turned;
                var p = Shape(h, rows[o], rows[o + 1], out turned);
                int kk = ArgMax(p);
                if (!(kk == (int)rows[o + 65] && turned == (rows[o + 66] > 0.5f) && Math.Abs(p[kk] - rows[o + 67]) < 1e-4))
                    throw new InvalidDataException("health pipeline self-test failed: package and code do not match");
            }
        }

        static double[][] ToHand(float[] v, int offset)
        {
            var h = new double[21][];
            for (int i = 0; i < 21; i++) h[i] = new double[] { v[offset + 3 * i], v[offset + 3 * i + 1], v[offset + 3 * i + 2] };
            return h;
        }

        // ------------------------------------------------------------------ hand features (unrot_zres, 87; as alphabet)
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

        static int ArgMax(double[] p) { int k = 0; for (int i = 1; i < p.Length; i++) if (p[i] > p[k]) k = i; return k; }

        static double[][] TurnRound(double[][] hand)
        {
            var h = new double[21][];
            for (int i = 0; i < 21; i++) h[i] = (double[])hand[i].Clone();
            double ox = h[0][0], oy = h[0][1];
            double len = Hyp(h[9][0] - ox, h[9][1] - oy) + 1e-9;
            double ux = (h[9][0] - ox) / len, uy = (h[9][1] - oy) / len;
            double vx = -uy, vy = ux;
            double z0 = h[0][2];
            for (int i = 0; i < 21; i++)
            {
                double rx = hand[i][0] - ox, ry = hand[i][1] - oy;
                double a = rx * ux + ry * uy, c = rx * vx + ry * vy;
                h[i][0] = ox + a * ux - c * vx;
                h[i][1] = oy + a * uy - c * vy;
                h[i][2] = z0 - (hand[i][2] - z0);
            }
            return h;
        }

        /// <summary>Shape probabilities; when unsure, the turned-round hand is accepted only as a confident Fever.</summary>
        double[] Shape(double[][] hand, double frameW, double frameH, out bool turned)
        {
            turned = false;
            var p = Classify(Features(hand, frameW, frameH));
            if (p[ArgMax(p)] < thr)
            {
                var pt = Classify(Features(TurnRound(hand), frameW, frameH));
                int kt = ArgMax(pt);
                if (kt == turnClass && pt[kt] >= thr) { turned = true; return pt; }
            }
            return p;
        }

        // ------------------------------------------------------------------ geometry
        static double Cross(double[] o, double[] a, double[] b) { return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]); }

        static List<double[]> ConvexHull(double[][] hand)
        {
            var pts = new List<double[]>();
            foreach (var p in hand)
            {
                bool dup = false;
                foreach (var q in pts) if (q[0] == p[0] && q[1] == p[1]) { dup = true; break; }
                if (!dup) pts.Add(new[] { p[0], p[1] });
            }
            pts.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1].CompareTo(b[1]));
            if (pts.Count <= 2) return pts;
            var lower = new List<double[]>();
            foreach (var q in pts)
            {
                while (lower.Count >= 2 && Cross(lower[lower.Count - 2], lower[lower.Count - 1], q) <= 0) lower.RemoveAt(lower.Count - 1);
                lower.Add(q);
            }
            var upper = new List<double[]>();
            for (int i = pts.Count - 1; i >= 0; i--)
            {
                var q = pts[i];
                while (upper.Count >= 2 && Cross(upper[upper.Count - 2], upper[upper.Count - 1], q) <= 0) upper.RemoveAt(upper.Count - 1);
                upper.Add(q);
            }
            var hull = new List<double[]>();
            for (int i = 0; i < lower.Count - 1; i++) hull.Add(lower[i]);
            for (int i = 0; i < upper.Count - 1; i++) hull.Add(upper[i]);
            return hull;
        }

        static bool InsideHull(double[] point, List<double[]> hull)
        {
            int n = hull.Count;
            if (n < 3) return false;
            for (int i = 0; i < n; i++)
            {
                var a = hull[i]; var b = hull[(i + 1) % n];
                if ((b[0] - a[0]) * (point[1] - a[1]) - (b[1] - a[1]) * (point[0] - a[0]) < 0) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ face frame (health_position.FaceTracker)
        static double[] Pt(float[] a, int i, int stride) { return new double[] { a[i * stride], a[i * stride + 1] }; }
        static double Norm(double x, double y) { return Math.Sqrt(x * x + y * y); }

        static HealthFaceFrame FromMesh(float[] F)
        {
            double[] a = Pt(F, EyeA, 3), b = Pt(F, EyeB, 3);
            var ff = new HealthFaceFrame { Source = "live" };
            ff.Origin = new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2 };
            double len = Norm(b[0] - a[0], b[1] - a[1]) + 1e-9;
            ff.Ex = new[] { (b[0] - a[0]) / len, (b[1] - a[1]) / len };
            ff.Ey = new[] { -ff.Ex[1], ff.Ex[0] };
            var chin = Pt(F, Chin, 3);
            if ((chin[0] - ff.Origin[0]) * ff.Ey[0] + (chin[1] - ff.Origin[1]) * ff.Ey[1] < 0) ff.Ey = new[] { -ff.Ey[0], -ff.Ey[1] };
            var top = Pt(F, FaceTop, 3);
            ff.Unit = Norm(top[0] - chin[0], top[1] - chin[1]) + 1e-9;
            double[] m13 = Pt(F, 13, 3), m14 = Pt(F, 14, 3);
            ff.Refs["forehead"] = Pt(F, 151, 3);
            ff.Refs["nose"] = Pt(F, 1, 3);
            ff.Refs["mouth"] = new[] { (m13[0] + m14[0]) / 2, (m13[1] + m14[1]) / 2 };
            ff.Refs["chin"] = chin;
            return ff;
        }

        static double PoseFaceScale(float[] F, float[] P)
        {
            double ex = (P[2 * 4] + P[5 * 4]) / 2, ey = (P[2 * 4 + 1] + P[5 * 4 + 1]) / 2;
            double mx = (P[9 * 4] + P[10 * 4]) / 2, my = (P[9 * 4 + 1] + P[10 * 4 + 1]) / 2;
            var top = Pt(F, FaceTop, 3); var chin = Pt(F, Chin, 3);
            return Norm(top[0] - chin[0], top[1] - chin[1]) / (Norm(mx - ex, my - ey) + 1e-9);
        }

        static HealthFaceFrame FromPose(float[] P, double kk, Dictionary<string, double[]> refFaceIn)
        {
            double[] a = Pt(P, 5, 4), b = Pt(P, 2, 4);
            var ff = new HealthFaceFrame { Source = "pose" };
            ff.Origin = new[] { (a[0] + b[0]) / 2, (a[1] + b[1]) / 2 };
            double len = Norm(b[0] - a[0], b[1] - a[1]) + 1e-9;
            ff.Ex = new[] { (b[0] - a[0]) / len, (b[1] - a[1]) / len };
            ff.Ey = new[] { -ff.Ex[1], ff.Ex[0] };
            double mx = (P[9 * 4] + P[10 * 4]) / 2, my = (P[9 * 4 + 1] + P[10 * 4 + 1]) / 2;
            if ((mx - ff.Origin[0]) * ff.Ey[0] + (my - ff.Origin[1]) * ff.Ey[1] < 0) ff.Ey = new[] { -ff.Ey[0], -ff.Ey[1] };
            ff.Unit = kk * Norm(mx - ff.Origin[0], my - ff.Origin[1]) + 1e-9;
            foreach (var kv in refFaceIn)
            {
                double x = kv.Value[0], y = kv.Value[1];
                ff.Refs[kv.Key] = new[] { ff.Origin[0] + ff.Unit * (x * ff.Ex[0] + y * ff.Ey[0]),
                                          ff.Origin[1] + ff.Unit * (x * ff.Ex[1] + y * ff.Ey[1]) };
            }
            return ff;
        }

        bool PoseOk(float[] P)
        {
            if (P == null) return false;
            double m = Math.Min(Math.Min(P[2 * 4 + 3], P[5 * 4 + 3]), Math.Min(P[9 * 4 + 3], P[10 * 4 + 3]));
            return m > poseVis;
        }

        static double Median(List<double> v)
        {
            var s = new List<double>(v);
            s.Sort();
            int n = s.Count;
            return n % 2 == 1 ? s[n / 2] : (s[n / 2 - 1] + s[n / 2]) / 2.0;
        }

        HealthFaceFrame UpdateFace(float[] F, float[] P, double t)
        {
            if (F != null)
            {
                var ff = FromMesh(F);
                last = ff; lastT = t;
                if (PoseOk(P))
                {
                    ks.Add(PoseFaceScale(F, P));
                    while (ks.Count > history) ks.RemoveAt(0);
                    k = Median(ks);
                    var pf = FromPose(P, k, new Dictionary<string, double[]>());
                    var entry = new Dictionary<string, double[]>();
                    foreach (var kv in ff.Refs) entry[kv.Key] = pf.ToFace(kv.Value);
                    refsHist.Add(entry);
                    while (refsHist.Count > history) refsHist.RemoveAt(0);
                    var nf = new Dictionary<string, double[]>();
                    foreach (var name in RefNames)
                    {
                        var xs = new List<double>(); var ys = new List<double>();
                        foreach (var r in refsHist) { xs.Add(r[name][0]); ys.Add(r[name][1]); }
                        nf[name] = new[] { Median(xs), Median(ys) };
                    }
                    refFace = nf;
                }
                return ff;
            }
            if (last != null && t - lastT <= holdS)
                return new HealthFaceFrame { Origin = last.Origin, Ex = last.Ex, Ey = last.Ey, Unit = last.Unit, Refs = last.Refs, Source = "held" };
            if (PoseOk(P) && k != 0 && refFace != null && refFace.Count > 0) return FromPose(P, k, refFace);
            return new HealthFaceFrame();
        }

        // ------------------------------------------------------------------ frame stage
        string[] FrameLabel(double[][] hand, double[] p, HealthFaceFrame ff)
        {
            int kk = ArgMax(p);
            string sign = Classes[kk];
            if (p[kk] < thr) return new[] { "Unknown", "unfamiliar hand shape" };
            var req = regions[sign];
            if (req.Length == 0) return new[] { sign, "no position check" };
            if (ff == null || ff.Source == "none") return new[] { "Unknown", sign + " shape, face not found" };
            var hull = ConvexHull(hand);
            foreach (var r in req) if (!InsideHull(ff.Refs[r], hull)) return new[] { "Unknown", sign + " shape, wrong position" };
            return new[] { sign, sign + ": hand covers " + string.Join(" + ", req) };
        }

        internal HealthFrame CheckFrame(IList<float[]> hands, float[] face, float[] pose, double frameW, double frameH, double t)
        {
            var ff = UpdateFace(face, pose, t);
            var fc = new HealthFrame { FaceSource = ff.Source };
            double best = -1;
            for (int i = 0; i < (hands == null ? 0 : hands.Count); i++)
            {
                double pl = Hyp(hands[i][27] - hands[i][0], hands[i][28] - hands[i][1]);
                if (pl > best) { best = pl; fc.Index = i; }
            }
            if (fc.Index < 0) return fc;
            fc.Hand = ToHand(hands[fc.Index], 0);
            bool turned;
            fc.Probs = Shape(fc.Hand, frameW, frameH, out turned);
            fc.Turned = turned;
            fc.Pred = ArgMax(fc.Probs);
            fc.Msp = fc.Probs[fc.Pred];
            var lab = FrameLabel(fc.Hand, fc.Probs, ff);
            fc.Label = lab[0]; fc.Why = lab[1];
            return fc;
        }

        /// <summary>The last frame's details (parity tests only).</summary>
        internal HealthFrame LastFrameForTests { get; private set; }

        public void Reset()
        {
            hist.Clear();
            gone = 0;
            last = null; lastT = 0;
            k = k0;
            refFace = new Dictionary<string, double[]>(ref0);
            ks.Clear(); refsHist.Clear();
        }

        /// <summary>One camera frame. face: 478x3 floats or null; pose: 33x4 floats or null.</summary>
        public HealthResult Process(IList<float[]> hands, float[] face, float[] pose, double frameW, double frameH, double t)
        {
            var fc = CheckFrame(hands, face, pose, frameW, frameH, t);
            LastFrameForTests = fc;
            var r = new HealthResult { Outcome = HealthOutcome.Waiting, UsedHandIndex = fc.Index, FaceSource = fc.FaceSource, Turned = fc.Turned };
            if (fc.Hand == null)
            {
                gone++;
                if (gone >= missingFrames)
                {
                    hist.Clear();
                    r.Outcome = HealthOutcome.NoHand; r.Reason = "no hand detected";
                    return r;
                }
            }
            else
            {
                gone = 0;
                hist.Add(new Entry { T = t, Label = fc.Label, Why = fc.Why, P = fc.Msp });
            }
            hist.RemoveAll(h => t - h.T > windowS);
            if (hist.Count < minFrames) return r;
            var order = new List<string>(); var counts = new Dictionary<string, int>();
            foreach (var h in hist)
            {
                if (!counts.ContainsKey(h.Label)) { counts[h.Label] = 0; order.Add(h.Label); }
                counts[h.Label]++;
            }
            string bestLabel = order[0];
            foreach (var lab in order) if (counts[lab] > counts[bestLabel]) bestLabel = lab;
            r.CheckedFrames = hist.Count; r.AgreeingFrames = counts[bestLabel];
            if (counts[bestLabel] < majority * hist.Count) { r.Outcome = HealthOutcome.Unknown; r.Reason = "unstable"; return r; }
            double sum = 0; int nb = 0;
            foreach (var h in hist) if (h.Label == bestLabel) { r.Reason = h.Why; sum += h.P; nb++; }
            r.Confidence = (float)(sum / nb);
            if (bestLabel == "Unknown") r.Outcome = HealthOutcome.Unknown;
            else { r.Outcome = HealthOutcome.Sign; r.Sign = bestLabel; }
            r.ModelTopForDiagnostics = fc.Hand != null ? Classes[fc.Pred] : null;
            return r;
        }
    }
}
