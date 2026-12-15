// Desktop parity test for csharp/NumbersRecognizer.cs (not for Unity builds).
// Build (Windows, .NET Framework compiler, C# 5):
//   csc /out:ParityRunner.exe csharp\NumbersRecognizer.cs csharp_tests\ParityRunner.cs
// Run from the package folder:   ParityRunner.exe numbers_pipeline.bytes test_vectors.txt
// Checks every frame (prediction, accepted, finger check, margin, shape distance, probabilities) and every
// sequence step (outcome, number), plus that a damaged package is refused. Exit code 0 = PASS.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Lsl.Numbers;

static class ParityRunner
{
    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
    static double D(string s) { return s == "inf" ? double.PositiveInfinity : double.Parse(s, CultureInfo.InvariantCulture); }

    static List<float[]> Hands(string[] t, int start)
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

    static string Kind(NumbersOutcome o)
    {
        switch (o)
        {
            case NumbersOutcome.NoHand: return "no_hand";
            case NumbersOutcome.Unknown: return "unknown";
            case NumbersOutcome.Number: return "number";
            case NumbersOutcome.Waiting: return "waiting";
            default: return "hands_changing";
        }
    }

    static int Main(string[] args)
    {
        var bytes = File.ReadAllBytes(args[0]);
        var rec = NumbersRecognizer.Load(bytes);
        int frames = 0, frameFail = 0, steps = 0, stepFail = 0;
        double maxP = 0, maxMargin = 0, maxDist = 0;
        var lines = File.ReadAllLines(args[1]);
        string seq = null;
        NumbersRecognizer seqRec = null;
        for (int i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Split('\t');
            if (t[0] == "F")
            {
                var fc = rec.CheckFrame(Hands(t, 4), F(t[2]), F(t[3]));
                var e = lines[++i].Split('\t');
                frames++;
                bool ok = fc.Pred == int.Parse(e[1]) && (fc.Accepted ? 1 : 0) == int.Parse(e[2]) && (fc.FingerOk ? 1 : 0) == int.Parse(e[3]);
                maxMargin = Math.Max(maxMargin, Math.Abs(fc.Margin - D(e[4])));
                double ed = D(e[5]);
                if (!(double.IsInfinity(ed) && double.IsInfinity(fc.ShapeDist))) maxDist = Math.Max(maxDist, Math.Abs(fc.ShapeDist - ed));
                for (int q = 0; q < 11; q++) maxP = Math.Max(maxP, Math.Abs(fc.Probs[q] - D(e[6 + q])));
                if (!ok) { frameFail++; Console.WriteLine("FRAME MISMATCH " + t[1]); }
            }
            else if (t[0] == "S") { seq = t[1]; seqRec = NumbersRecognizer.Load(bytes); }
            else if (t[0] == "T")
            {
                var r = seqRec.Process(Hands(t, 4), F(t[2]), F(t[3]), D(t[1]));
                var e = lines[++i].Split('\t');
                steps++;
                if (Kind(r.Outcome) != e[1] || r.Number != int.Parse(e[2]))
                {
                    stepFail++;
                    Console.WriteLine("STEP MISMATCH " + seq + " t=" + t[1] + ": C# " + Kind(r.Outcome) + " " + r.Number + " expected " + e[1] + " " + e[2]);
                }
            }
        }
        bool damagedRefused = false;
        var bad = (byte[])bytes.Clone();
        bad[bad.Length / 2] ^= 0x5A;
        try { NumbersRecognizer.Load(bad); } catch (InvalidDataException) { damagedRefused = true; }
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "frames {0}/{1} identical | max diff: probability {2:E2}, margin {3:E2}, shape distance {4:E2}",
            frames - frameFail, frames, maxP, maxMargin, maxDist));
        Console.WriteLine(string.Format("sequence steps {0}/{1} identical", steps - stepFail, steps));
        Console.WriteLine("damaged package refused: " + damagedRefused);
        bool pass = frameFail == 0 && stepFail == 0 && damagedRefused && maxP < 1e-4;
        Console.WriteLine(pass ? "PASS" : "FAIL");
        return pass ? 0 : 1;
    }
}
