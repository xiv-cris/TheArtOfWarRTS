// Map construction, pathfinding and supply distance fields.
using System;
using System.Collections.Generic;

namespace ArtOfWar
{
    public struct Pt
    {
        public double X, Y;
        public Pt(double x, double y) { X = x; Y = y; }
        public static double Dist(Pt a, Pt b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
    }

    public class Village { public double X, Y; public int Side; public string Name; }

    public class GameMap
    {
        public const int W = Data.W, H = Data.H;
        public byte[] Tiles = new byte[W * H];
        public Pt Capital = new Pt(54, 13), PlayerBase = new Pt(4, 12.5), Shrine = new Pt(45, 35), Bridge = new Pt(30.5, 12);
        public List<Village> Villages = new()
        {
            new Village { X = 50, Y = 31, Side = 1, Name = "Lowen village" },
            new Village { X = 56, Y = 26, Side = 1, Name = "Tarsk village" },
            new Village { X = 7, Y = 24, Side = 0, Name = "Hollin village" },
        };

        public static double Hash(int x, int y, int s = 0)
        {
            unchecked
            {
                uint n = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                n = (n ^ (n >> 13)) * 1274126177u;
                return (n ^ (n >> 16)) / 4294967295.0;
            }
        }

        public GameMap() { Build(); }

        void Set(int x, int y, Tile t) { if (x >= 0 && y >= 0 && x < W && y < H) Tiles[y * W + x] = (byte)t; }
        Tile Get(int x, int y) => (Tile)Tiles[y * W + x];

        void Blob(double cx, double cy, double rx, double ry, Tile v, double rough)
        {
            for (int y = (int)Math.Floor(cy - ry - 2); y <= cy + ry + 2; y++)
                for (int x = (int)Math.Floor(cx - rx - 2); x <= cx + rx + 2; x++)
                {
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    double dx = (x - cx) / rx, dy = (y - cy) / ry;
                    double d = dx * dx + dy * dy - (Hash(x, y) - 0.5) * rough;
                    if (d <= 1) Set(x, y, v);
                }
        }

        void Line(int[][] pts, Tile v, bool overRiver)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                int steps = Math.Max(Math.Abs(b[0] - a[0]), Math.Abs(b[1] - a[1]));
                for (int s = 0; s <= steps; s++)
                {
                    int x = (int)Math.Round(a[0] + (b[0] - a[0]) * (double)s / steps, MidpointRounding.AwayFromZero);
                    int y = (int)Math.Round(a[1] + (b[1] - a[1]) * (double)s / steps, MidpointRounding.AwayFromZero);
                    var cur = Get(x, y);
                    if (cur == Tile.River) { if (overRiver) Set(x, y, Tile.Bridge); }
                    else if (cur != Tile.Town && cur != Tile.Mountain && cur != Tile.Shrine && cur != Tile.Bridge) Set(x, y, v);
                }
            }
        }

        void Build()
        {
            Blob(35.5, 12, 3, 5, Tile.Hills, 0.5);
            Blob(22.5, 6, 3, 3, Tile.Hills, 0.5);
            Blob(10, 31, 3, 2.5, Tile.Hills, 0.5);
            Blob(52, 25, 2.5, 2, Tile.Hills, 0.4);
            Blob(13, 22, 4, 4, Tile.Forest, 0.6);
            Blob(42.5, 26, 4, 4, Tile.Forest, 0.6);
            Blob(47, 5, 5, 3, Tile.Forest, 0.6);
            Blob(20, 34, 4, 2.5, Tile.Forest, 0.6);
            Blob(25, 17, 2, 2.5, Tile.Forest, 0.5);
            Blob(30, 30, 9, 5, Tile.Marsh, 0.5);
            for (int y = 0; y <= 28; y++)
            {
                int cx = 30 + (int)Math.Round(1.6 * Math.Sin(y / 4.5), MidpointRounding.AwayFromZero);
                Set(cx, y, Tile.River); Set(cx + 1, y, Tile.River);
            }
            Blob(30, 30, 4, 2.6, Tile.River, 0.3);
            Blob(47.5, 16, 1.2, 3.5, Tile.Mountain, 0.4);
            Blob(41, 1, 4, 1.4, Tile.Mountain, 0.4);
            Blob(8, 2, 4, 1.4, Tile.Mountain, 0.4);
            for (int tx = 53; tx <= 55; tx++) for (int ty = 12; ty <= 14; ty++) Set(tx, ty, Tile.Town);
            Set(3, 12, Tile.Town); Set(4, 12, Tile.Town); Set(3, 13, Tile.Town); Set(4, 13, Tile.Town);
            Set(50, 31, Tile.Town); Set(56, 26, Tile.Town); Set(7, 24, Tile.Town);
            Set(45, 35, Tile.Shrine);
            Line(new[] { new[] { 4, 12 }, new[] { 14, 12 }, new[] { 22, 11 }, new[] { 29, 12 }, new[] { 33, 12 }, new[] { 40, 13 }, new[] { 46, 13 }, new[] { 53, 13 } }, Tile.Road, true);
            Line(new[] { new[] { 42, 13 }, new[] { 45, 19 }, new[] { 50, 21 } }, Tile.Road, false);
            Line(new[] { new[] { 4, 13 }, new[] { 5, 22 }, new[] { 7, 24 }, new[] { 8, 30 }, new[] { 12, 37 }, new[] { 30, 37 }, new[] { 40, 36 }, new[] { 45, 35 }, new[] { 50, 31 }, new[] { 56, 26 }, new[] { 55, 15 } }, Tile.Road, false);
        }

        public Tile TileAt(double x, double y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            if (xi < 0 || yi < 0 || xi >= W || yi >= H) return Tile.Mountain;
            return (Tile)Tiles[yi * W + xi];
        }
        public TerrainInfo TerrainAt(double x, double y) => Data.Terrain[(int)TileAt(x, y)];
        public bool Passable(double x, double y) => TerrainAt(x, y).Pass;

        static readonly int[,] Dirs = { { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 }, { 1, 1 }, { 1, -1 }, { -1, 1 }, { -1, -1 } };
        static double DirCost(int i) => i < 4 ? 1 : 1.414;

        double StepCost(int x, int y, int nx, int ny, int di, double slow)
        {
            var t = Data.Terrain[Tiles[ny * W + nx]];
            if (!t.Pass) return -1;
            if (di >= 4 && (!Data.Terrain[Tiles[y * W + nx]].Pass || !Data.Terrain[Tiles[ny * W + x]].Pass)) return -1;
            double m = t.Move;
            var tt = (Tile)Tiles[ny * W + nx];
            if (slow != 1 && (tt == Tile.Forest || tt == Tile.Marsh)) m *= slow;
            return DirCost(di) / m;
        }

        public Pt? NearestPassable(double x, double y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            for (int r = 0; r < 8; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        int nx = xi + dx, ny = yi + dy;
                        if (nx >= 0 && ny >= 0 && nx < W && ny < H && Data.Terrain[Tiles[ny * W + nx]].Pass) return new Pt(nx, ny);
                    }
            return null;
        }

        // A* from world point to world point. Returns waypoints (world coords) or null.
        public List<Pt> FindPath(double sx, double sy, double gx, double gy, double slow = 1)
        {
            int sxi = (int)Math.Floor(sx), syi = (int)Math.Floor(sy), gxi = (int)Math.Floor(gx), gyi = (int)Math.Floor(gy);
            if (!Passable(gx, gy)) { var n = NearestPassable(gx, gy); if (n == null) return null; gxi = (int)n.Value.X; gyi = (int)n.Value.Y; gx = gxi + 0.5; gy = gyi + 0.5; }
            if (!Passable(sx, sy)) { var n = NearestPassable(sx, sy); if (n == null) return null; sxi = (int)n.Value.X; syi = (int)n.Value.Y; }
            int start = syi * W + sxi, goal = gyi * W + gxi;
            if (start == goal) return new List<Pt> { new Pt(gx, gy) };
            var g = new double[W * H]; Array.Fill(g, 1e9);
            var came = new int[W * H]; Array.Fill(came, -1);
            var closed = new bool[W * H];
            var open = new PriorityQueue<int, double>();
            g[start] = 0; open.Enqueue(start, 0);
            bool found = false; int iter = 0;
            while (open.Count > 0 && iter++ < 6000)
            {
                int cur = open.Dequeue();
                if (closed[cur]) continue; closed[cur] = true;
                if (cur == goal) { found = true; break; }
                int x = cur % W, y = cur / W;
                for (int i = 0; i < 8; i++)
                {
                    int nx = x + Dirs[i, 0], ny = y + Dirs[i, 1];
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int nIdx = ny * W + nx; if (closed[nIdx]) continue;
                    double c = StepCost(x, y, nx, ny, i, slow); if (c < 0) continue;
                    double ng = g[cur] + c;
                    if (ng < g[nIdx])
                    {
                        g[nIdx] = ng; came[nIdx] = cur;
                        int hx = Math.Abs(nx - gxi), hy = Math.Abs(ny - gyi);
                        open.Enqueue(nIdx, ng + (Math.Max(hx, hy) + 0.414 * Math.Min(hx, hy)) / 1.35);
                    }
                }
            }
            if (!found) return null;
            var path = new List<Pt>();
            int c2 = goal;
            while (c2 != start && c2 >= 0) { path.Add(new Pt(c2 % W + 0.5, c2 / W + 0.5)); c2 = came[c2]; }
            path.Reverse();
            var outp = new List<Pt>();
            for (int k = 0; k < path.Count; k++)
            {
                if (k > 0 && k < path.Count - 1)
                {
                    var a = path[k - 1]; var b = path[k]; var c3 = path[k + 1];
                    if (b.X - a.X == c3.X - b.X && b.Y - a.Y == c3.Y - b.Y) continue;
                }
                outp.Add(path[k]);
            }
            outp[outp.Count - 1] = new Pt(gx, gy);
            return outp;
        }

        // Dijkstra travel-cost field from a point; supply lines follow it.
        public float[] DistanceField(double x, double y)
        {
            var dist = new float[W * H]; Array.Fill(dist, 1e9f);
            var closed = new bool[W * H];
            int s = (int)Math.Floor(y) * W + (int)Math.Floor(x);
            var open = new PriorityQueue<int, float>();
            dist[s] = 0; open.Enqueue(s, 0);
            while (open.Count > 0)
            {
                int cur = open.Dequeue(); if (closed[cur]) continue; closed[cur] = true;
                int cx = cur % W, cy = cur / W;
                for (int i = 0; i < 8; i++)
                {
                    int nx = cx + Dirs[i, 0], ny = cy + Dirs[i, 1];
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    int n = ny * W + nx; if (closed[n]) continue;
                    double c = StepCost(cx, cy, nx, ny, i, 0.8); if (c < 0) continue;
                    if (dist[cur] + c < dist[n]) { dist[n] = (float)(dist[cur] + c); open.Enqueue(n, dist[n]); }
                }
            }
            return dist;
        }

        // Walk down a distance field from (x,y) to its source.
        public List<Pt> TraceField(float[] field, double x, double y)
        {
            int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
            if (cx < 0 || cy < 0 || cx >= W || cy >= H || field[cy * W + cx] >= 1e9f) return null;
            var pts = new List<Pt> { new Pt(x, y) };
            int guard = 0;
            while (field[cy * W + cx] > 0 && guard++ < 400)
            {
                int best = -1; float bv = field[cy * W + cx];
                for (int i = 0; i < 8; i++)
                {
                    int nx = cx + Dirs[i, 0], ny = cy + Dirs[i, 1];
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                    float v = field[ny * W + nx]; if (v < bv) { bv = v; best = i; }
                }
                if (best < 0) break;
                cx += Dirs[best, 0]; cy += Dirs[best, 1];
                pts.Add(new Pt(cx + 0.5, cy + 0.5));
            }
            return pts;
        }
    }
}
