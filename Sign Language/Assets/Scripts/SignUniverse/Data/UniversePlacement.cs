using System;
using System.Security.Cryptography;
using System.Text;

namespace SawtakBeidak.SignUniverse
{
    public static class UniversePlacement
    {
        public const int Bands = 12;
        public const int Sectors = 24;
        public const int TileCount = Bands * Sectors;
        public const double DegreesPerTile = 15.0;
        public const double MaxLatitude = 70.0;

        public static void FromUserId(string userId, out double lat, out double lon, out int tile)
        {
            byte[] h;
            using (var md5 = MD5.Create()) h = md5.ComputeHash(Encoding.UTF8.GetBytes("sign-universe:" + (userId ?? "").ToLowerInvariant()));
            double u = ((uint)(h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3])) / 4294967296.0;
            double v = ((uint)(h[4] << 24 | h[5] << 16 | h[6] << 8 | h[7])) / 4294967296.0;
            lat = Math.Asin((1 - 2 * u) * Math.Sin(MaxLatitude * Math.PI / 180.0)) * 180.0 / Math.PI;
            lon = v * 360.0 - 180.0;
            tile = Tile(lat, lon);
        }

        public static int Tile(double lat, double lon)
        {
            int band = Math.Min(Bands - 1, Math.Max(0, (int)Math.Floor((lat + 90.0) / DegreesPerTile)));
            int sector = Math.Min(Sectors - 1, Math.Max(0, (int)Math.Floor((lon + 180.0) / DegreesPerTile)));
            return band * Sectors + sector;
        }

        public static void TileBounds(int tile, out double latMin, out double latMax, out double lonMin, out double lonMax)
        {
            int band = tile / Sectors, sector = tile % Sectors;
            latMin = band * DegreesPerTile - 90.0;
            latMax = latMin + DegreesPerTile;
            lonMin = sector * DegreesPerTile - 180.0;
            lonMax = lonMin + DegreesPerTile;
        }

        public static void TileCenter(int tile, out double lat, out double lon)
        {
            TileBounds(tile, out double a, out double b, out double c, out double d);
            lat = (a + b) * 0.5;
            lon = (c + d) * 0.5;
        }

        public static void ToUnit(double lat, double lon, out float x, out float y, out float z)
        {
            double la = lat * Math.PI / 180.0, lo = lon * Math.PI / 180.0;
            double c = Math.Cos(la);
            x = (float)(c * Math.Sin(lo));
            y = (float)Math.Sin(la);
            z = (float)(-c * Math.Cos(lo));
        }
    }
}
