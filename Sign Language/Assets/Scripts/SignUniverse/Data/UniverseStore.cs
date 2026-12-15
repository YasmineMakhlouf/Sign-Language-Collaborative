using System;
using System.Collections.Generic;

namespace SawtakBeidak.SignUniverse
{
    public sealed class UniverseStore
    {
        public int Capacity => userIds.Length;
        public int Count { get; private set; }
        public int SlotEnd { get; private set; }
        public int Version { get; private set; }
        public int TotalVisible { get; private set; }
        public int RegionCount { get; private set; }

        private string[] userIds = new string[0];
        private string[] names = new string[0];
        private string[] shaped = new string[0];
        private float[] xs = new float[0], ys = new float[0], zs = new float[0];
        private short[] tiles = new short[0];
        private long[] seqs = new long[0];
        private bool[] alive = new bool[0], mine = new bool[0], region = new bool[0], curated = new bool[0], guest = new bool[0];
        private int[] generations = new int[0];
        private long[] regionStamp = new long[0];
        private long stampCounter;
        private readonly Stack<int> free = new Stack<int>();
        private readonly Dictionary<string, int> slotOf = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly int[] tileTotals = new int[UniversePlacement.TileCount];
        private readonly int[] tileLoaded = new int[UniversePlacement.TileCount];
        private readonly Func<string, string> shape;

        public UniverseStore(int initialCapacity = 512, Func<string, string> shapeForDisplay = null)
        {
            shape = shapeForDisplay ?? (s => s);
            Grow(Math.Max(16, initialCapacity));
        }

        public bool IsAlive(int slot) => slot >= 0 && slot < SlotEnd && alive[slot];
        public int Generation(int slot) => generations[slot];
        public string UserId(int slot) => userIds[slot];
        public string Name(int slot) => names[slot];
        public string ShapedName(int slot) => shaped[slot];
        public float X(int slot) => xs[slot];
        public float Y(int slot) => ys[slot];
        public float Z(int slot) => zs[slot];
        public int Tile(int slot) => tiles[slot];
        public long Seq(int slot) => seqs[slot];
        public bool IsMine(int slot) => mine[slot];
        public bool IsCurated(int slot) => curated[slot];
        public bool IsGuest(int slot) => guest[slot];
        public bool IsRegion(int slot) => region[slot];
        public int TileTotal(int tile) => tileTotals[tile];
        public int TileLoaded(int tile) => tileLoaded[tile];
        public bool HasUnloaded => TotalVisible > Count;

        public int SlotOf(string userId) => userId != null && slotOf.TryGetValue(userId, out int s) ? s : -1;

        public int Upsert(string userId, string name, double lat, double lon, int tile, long seq, bool isMine, bool asRegion = false,
                          bool isCurated = false, bool isGuest = false)
        {
            if (string.IsNullOrEmpty(userId)) return -1;
            UniversePlacement.ToUnit(lat, lon, out float x, out float y, out float z);
            if (slotOf.TryGetValue(userId, out int slot))
            {
                if (tiles[slot] != tile) { tileLoaded[tiles[slot]]--; tileLoaded[tile]++; }
                if (!string.Equals(names[slot], name, StringComparison.Ordinal)) { names[slot] = name ?? ""; shaped[slot] = shape(names[slot]); }
                xs[slot] = x; ys[slot] = y; zs[slot] = z; tiles[slot] = (short)tile; seqs[slot] = seq; mine[slot] = isMine && !isCurated;
                curated[slot] = isCurated; guest[slot] = isCurated && isGuest;
                if (region[slot] && !asRegion) { region[slot] = false; RegionCount--; }
                else if (region[slot]) regionStamp[slot] = ++stampCounter;
                Version++;
                return slot;
            }
            slot = free.Count > 0 ? free.Pop() : SlotEnd;
            if (slot >= userIds.Length) Grow(userIds.Length * 2);
            if (slot == SlotEnd) SlotEnd++;
            userIds[slot] = userId; names[slot] = name ?? ""; shaped[slot] = shape(names[slot]);
            xs[slot] = x; ys[slot] = y; zs[slot] = z; tiles[slot] = (short)tile; seqs[slot] = seq; mine[slot] = isMine && !isCurated;
            curated[slot] = isCurated; guest[slot] = isCurated && isGuest;
            alive[slot] = true; region[slot] = asRegion; regionStamp[slot] = asRegion ? ++stampCounter : 0;
            if (asRegion) RegionCount++;
            slotOf[userId] = slot;
            tileLoaded[tile]++;
            Count++;
            Version++;
            return slot;
        }

        public bool Remove(string userId)
        {
            int slot = SlotOf(userId);
            if (slot < 0) return false;
            RemoveSlot(slot);
            return true;
        }

        private void RemoveSlot(int slot)
        {
            slotOf.Remove(userIds[slot]);
            tileLoaded[tiles[slot]]--;
            if (region[slot]) RegionCount--;
            alive[slot] = false; region[slot] = false; mine[slot] = false; curated[slot] = false; guest[slot] = false;
            userIds[slot] = null; names[slot] = null; shaped[slot] = null;
            generations[slot]++;
            free.Push(slot);
            Count--;
            Version++;
        }

        public int EvictRegion(int maxRegion, ICollection<int> keepTiles)
        {
            int evicted = 0;
            while (RegionCount > maxRegion)
            {
                int oldest = -1;
                long stamp = long.MaxValue;
                for (int i = 0; i < SlotEnd; i++)
                    if (alive[i] && region[i] && regionStamp[i] < stamp && (keepTiles == null || !keepTiles.Contains(tiles[i])))
                    { stamp = regionStamp[i]; oldest = i; }
                if (oldest < 0) break;
                RemoveSlot(oldest);
                evicted++;
            }
            return evicted;
        }

        public void SetTileTotals(IEnumerable<KeyValuePair<int, int>> totals, int totalVisible)
        {
            Array.Clear(tileTotals, 0, tileTotals.Length);
            foreach (var pair in totals)
                if (pair.Key >= 0 && pair.Key < tileTotals.Length) tileTotals[pair.Key] = Math.Max(0, pair.Value);
            TotalVisible = Math.Max(0, totalVisible);
            Version++;
        }

        public void Clear()
        {
            for (int i = 0; i < SlotEnd; i++) if (alive[i]) generations[i]++;
            Array.Clear(alive, 0, alive.Length);
            Array.Clear(region, 0, region.Length);
            Array.Clear(tileLoaded, 0, tileLoaded.Length);
            slotOf.Clear();
            free.Clear();
            Count = 0; SlotEnd = 0; RegionCount = 0;
            Version++;
        }

        private void Grow(int size)
        {
            Array.Resize(ref userIds, size); Array.Resize(ref names, size); Array.Resize(ref shaped, size);
            Array.Resize(ref xs, size); Array.Resize(ref ys, size); Array.Resize(ref zs, size);
            Array.Resize(ref tiles, size); Array.Resize(ref seqs, size);
            Array.Resize(ref alive, size); Array.Resize(ref mine, size); Array.Resize(ref region, size); Array.Resize(ref curated, size); Array.Resize(ref guest, size);
            Array.Resize(ref generations, size); Array.Resize(ref regionStamp, size);
        }
    }
}
