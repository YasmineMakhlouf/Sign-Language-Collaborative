// Desktop parity test for csharp/AlphabetRecognizer.cs (not for Unity builds).
// Build (Windows, .NET Framework compiler, C# 5), from the package folder:
//   csc /out:AlphabetParity.exe csharp\AlphabetRecognizer.cs csharp_tests\ParityRunner.cs
// Run:   AlphabetParity.exe alphabet_pipeline.bytes test_vectors.txt      (exit code 0 = PASS)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Lsl.Alphabet;

static class ParityRunner
{
    static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
    static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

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

    static string Kind(AlphabetOutcome o)
    {
        switch (o)
        {
            case AlphabetOutcome.NoHand: return "no_hand";
            case AlphabetOutcome.Unknown: return "unknown";
            case AlphabetOutcome.Letter: return "letter";
            default: return "waiting";
        }
    }

    static int Main(string[] args)
    {
        var bytes = File.ReadAllBytes(args[0]);
        var rec = AlphabetRecognizer.Load(bytes);
        int frames = 0, frameFail = 0, steps = 0, stepFail = 0;
        double maxP = 0;
        var lines = File.ReadAllLines(args[1]);
        string seq = null;
        AlphabetRecognizer seqRec = null;
        for (int i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Split('\t');
            if (t[0] == "F")
            {
                var fc = rec.CheckFrame(Hands(t, 4), F(t[2]), F(t[3]), null);
                var e = lines[++i].Split('\t');
                frames++;
                bool ok = fc.Pred == int.Parse(e[1]) && (fc.Accepted ? 1 : 0) == int.Parse(e[2]);
                if (fc.Probs != null) for (int q = 0; q < fc.Probs.Length; q++) maxP = Math.Max(maxP, Math.Abs(fc.Probs[q] - D(e[4 + q])));
                if (!ok) { frameFail++; Console.WriteLine("FRAME MISMATCH " + t[1]); }
            }
            else if (t[0] == "S") { seq = t[1]; seqRec = AlphabetRecognizer.Load(bytes); }
            else if (t[0] == "T")
            {
                var r = seqRec.Process(Hands(t, 4), F(t[2]), F(t[3]), D(t[1]));
                var e = lines[++i].Split('\t');
                steps++;
                string letter = r.Letter ?? "-";
                if (Kind(r.Outcome) != e[1] || letter != e[2])
                {
                    stepFail++;
                    Console.WriteLine("STEP MISMATCH " + seq + " t=" + t[1] + ": C# " + Kind(r.Outcome) + " " + letter + " expected " + e[1] + " " + e[2]);
                }
            }
        }
        bool damagedRefused = false;
        var bad = (byte[])bytes.Clone();
        bad[bad.Length / 2] ^= 0x5A;
        try { AlphabetRecognizer.Load(bad); } catch (InvalidDataException) { damagedRefused = true; }
        bool numbersRefused = false;
        try { var nb = (byte[])bytes.Clone(); nb[3] = (byte)'N'; AlphabetRecognizer.Load(nb); } catch (InvalidDataException) { numbersRefused = true; }
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "frames {0}/{1} identical | max probability diff {2:E2}",
            frames - frameFail, frames, maxP));
        Console.WriteLine(string.Format("sequence steps {0}/{1} identical", steps - stepFail, steps));
        Console.WriteLine("damaged package refused: " + damagedRefused + " | wrong package type refused: " + numbersRefused);
        bool pass = frameFail == 0 && stepFail == 0 && damagedRefused && numbersRefused && maxP < 1e-4;
        Console.WriteLine(pass ? "PASS" : "FAIL");
        return pass ? 0 : 1;
    }
}
