using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    [RequireComponent(typeof(ParticleSystem))]
    public class UniversePointCloud : MonoBehaviour
    {
        [SerializeField, Tooltip("Most points drawn at once (loaded names + region points).")] private int pointBudget = 6000;
        [SerializeField] private float radius = 2f;
        [SerializeField] private float pointSize = 0.05f;
        [SerializeField] private float mySize = 0.12f;
        [SerializeField] private Color[] palette =
        {
            new Color(0.42f, 0.95f, 1f, 1f), new Color(0.72f, 0.5f, 1f, 1f), new Color(1f, 0.55f, 0.95f, 1f), new Color(0.9f, 0.92f, 1f, 1f),
        };
        [SerializeField] private Color myColor = new Color(1f, 0.9f, 0.45f, 1f);
        [SerializeField, Range(0f, 1f)] private float regionAlpha = 0.55f;

        private ParticleSystem system;
        private ParticleSystem.Particle[] buffer;
        private int builtVersion = -1;
        private float nextBuild;

        public int PointCount { get; private set; }
        public int RegionPointCount { get; private set; }

        private void Awake()
        {
            system = GetComponent<ParticleSystem>();
            buffer = new ParticleSystem.Particle[Mathf.Max(16, pointBudget)];
            var main = system.main;
            main.maxParticles = buffer.Length;
        }

        public void Refresh(UniverseStore store, bool force = false)
        {
            if (store == null || system == null) return;
            if (!force && (store.Version == builtVersion || Time.unscaledTime < nextBuild)) return;
            builtVersion = store.Version;
            nextBuild = Time.unscaledTime + 0.5f;

            int n = 0;
            for (int i = 0; i < store.SlotEnd && n < buffer.Length; i++)
            {
                if (!store.IsAlive(i)) continue;
                bool me = store.IsMine(i);
                var color = me ? myColor : palette[Hash(store.Seq(i)) % palette.Length];
                Set(ref buffer[n++], new Vector3(store.X(i), store.Y(i), store.Z(i)) * radius, me ? mySize : pointSize * (0.8f + 0.4f * Frac(store.Seq(i))), color);
            }
            int loadedPoints = n;

            int missingTotal = 0;
            for (int t = 0; t < UniversePlacement.TileCount; t++) missingTotal += Mathf.Max(0, store.TileTotal(t) - store.TileLoaded(t));
            int room = buffer.Length - n;
            if (missingTotal > 0 && room > 0)
            {
                float share = Mathf.Min(1f, room / (float)missingTotal);
                for (int t = 0; t < UniversePlacement.TileCount && n < buffer.Length; t++)
                {
                    int missing = Mathf.Max(0, store.TileTotal(t) - store.TileLoaded(t));
                    int count = Mathf.Min(buffer.Length - n, Mathf.CeilToInt(missing * share));
                    if (count <= 0) continue;
                    UniversePlacement.TileBounds(t, out double latMin, out double latMax, out double lonMin, out double lonMax);
                    double sMin = System.Math.Sin(latMin * System.Math.PI / 180), sMax = System.Math.Sin(latMax * System.Math.PI / 180);
                    for (int k = 0; k < count; k++)
                    {
                        uint h = (uint)(t * 73856093) ^ (uint)(k * 19349663);
                        double r1 = Rand(ref h), r2 = Rand(ref h);
                        double lat = System.Math.Asin(sMin + (sMax - sMin) * r1) * 180 / System.Math.PI;
                        double lon = lonMin + (lonMax - lonMin) * r2;
                        UniversePlacement.ToUnit(lat, lon, out float x, out float y, out float z);
                        var c = palette[(int)(h % (uint)palette.Length)];
                        c.a *= regionAlpha;
                        Set(ref buffer[n++], new Vector3(x, y, z) * radius, pointSize * 0.8f, c);
                    }
                }
            }
            PointCount = n;
            RegionPointCount = n - loadedPoints;
            if (!system.isPlaying) system.Play();
            system.SetParticles(buffer, n);
        }

        private static void Set(ref ParticleSystem.Particle p, Vector3 position, float size, Color color)
        {
            p.position = position;
            p.velocity = Vector3.zero;
            p.startSize = size;
            p.startColor = color;
            p.startLifetime = 1e6f;
            p.remainingLifetime = 1e6f;
            p.rotation = 0f;
        }

        private static int Hash(long v) => (int)((ulong)(v * 2654435761L) % 1000003UL);
        private static float Frac(long v) => (Hash(v) % 1000) / 1000f;

        private static double Rand(ref uint state)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            return (state & 0xFFFFFF) / 16777216.0;
        }
    }
}
