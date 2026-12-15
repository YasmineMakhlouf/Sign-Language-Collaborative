// Desktop .NET parity check of csharp/HealthRecognizer.cs against test_vectors.txt (expected values from the Python
// reference, which equals the original recorder preview). Build together with HealthRecognizer.cs:
//   csc -out:HealthParity.exe csharp/HealthRecognizer.cs csharp_tests/ParityRunner.cs   (then: HealthParity <package dir>)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Lsl.Health;

public static class HealthParityRunner
{
    public static int Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : ".";
        var rec = HealthRecognizer.Load(File.ReadAllBytes(Path.Combine(dir, "health_pipeline.bytes")));
        var lines = File.ReadAllLines(Path.Combine(dir, "test_vectors.txt"));
        int steps = 0, fails = 0, seqs = 0;
        double worst = 0;
        string seq = "";
        for (int i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            if (l.StartsWith("#") || l.Length == 0) continue;
            var f = l.Split('\t');
            if (f[0] == "S") { seq = f[1]; rec.Reset(); seqs++; continue; }
            if (f[0] != "T") continue;
            double t = D(f[1]), w = D(f[2]), h = D(f[3]);
            var hands = ParseHands(lines[i + 1].Split('\t'));
            var face = ParseSparse(lines[i + 2].Split('\t'), HealthRecognizer.FacePoints, 3);
            var pose = ParseSparse(lines[i + 3].Split('\t'), HealthRecognizer.PosePoints, 4);
            var e = lines[i + 4].Split('\t');
            var p = lines[i + 5].Split('\t');
            i += 5;
            var r = rec.Process(hands, face, pose, w, h, t);
            string kind = r.Outcome == HealthOutcome.NoHand ? "no_hand" : r.Outcome == HealthOutcome.Unknown ? "unknown"
                        : r.Outcome == HealthOutcome.Sign ? "sign" : "waiting";
            bool ok = kind == e[1] && (r.Sign ?? "-") == e[2] && Math.Abs(r.Confidence - D(e[3])) < 1e-4
                      && r.FaceSource == e[4] && (r.Turned ? "1" : "0") == e[5];
            if (p[1] != "-")
            {
                var fc = rec.LastFrameForTests;
                ok &= fc.Pred.ToString() == e[6] && Math.Abs(fc.Msp - D(e[7])) < 1e-4;
                for (int k = 0; k < 4; k++) worst = Math.Max(worst, Math.Abs(fc.Probs[k] - D(p[1 + k])));
            }
            if (!ok)
            {
                fails++;
                if (fails <= 10) Console.WriteLine($"FAIL {seq} t={f[1]}: got {kind} {r.Sign} {r.Confidence:0.0000000} {r.FaceSource} turned={r.Turned}; expected {string.Join(" ", e)}");
            }
            steps++;
        }
        Console.WriteLine($"health parity: {seqs} sequences, {steps} steps, {fails} failures, max probability diff {worst:E2}");
        Console.WriteLine(fails == 0 && steps > 0 ? "PASS" : "FAIL");
        return fails == 0 && steps > 0 ? 0 : 1;
    }

    static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

    static List<float[]> ParseHands(string[] f)
    {
        int n = int.Parse(f[1]);
        var hands = new List<float[]>();
        for (int k = 0; k < n; k++)
        {
            var h = new float[63];
            for (int j = 0; j < 63; j++) h[j] = (float)D(f[2 + 63 * k + j]);
            hands.Add(h);
        }
        return hands;
    }

    static float[] ParseSparse(string[] f, int points, int stride)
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
}
