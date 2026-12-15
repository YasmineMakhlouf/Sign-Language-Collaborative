using System.Globalization;
using System.Text;

namespace SawtakBeidak.Games
{
    public sealed class SignGameAnswers
    {
        private readonly StringBuilder json = new StringBuilder("[");
        public int Count { get; private set; }

        private StringBuilder Next() { if (Count++ > 0) json.Append(','); return json; }

        public void Choice(int q, string choice) =>
            Next().Append("{\"q\":").Append(q).Append(",\"choice\":\"").Append(Escape(choice)).Append("\"}");

        public void Pairing(string target, string choice) =>
            Next().Append("{\"target\":\"").Append(Escape(target)).Append("\",\"choice\":\"").Append(Escape(choice)).Append("\"}");

        public void Move(int a, int b) => Next().Append("{\"a\":").Append(a).Append(",\"b\":").Append(b).Append('}');

        public void Recognized(int q, string modelKey, string modelVersion, string label, float confidence) =>
            Next().Append("{\"q\":").Append(q).Append(",\"result\":\"recognized\",\"model_key\":\"").Append(Escape(modelKey))
                .Append("\",\"model_version\":\"").Append(Escape(modelVersion)).Append("\",\"label\":\"").Append(Escape(label))
                .Append("\",\"confidence\":").Append(confidence.ToString("0.####", CultureInfo.InvariantCulture)).Append('}');

        public void Skipped(int q) => Next().Append("{\"q\":").Append(q).Append(",\"result\":\"skipped\"}");

        public void Timeout(int q) => Next().Append("{\"q\":").Append(q).Append(",\"result\":\"timeout\"}");

        public string ToJson() => json.ToString() + "]";

        private static string Escape(string s) => (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
