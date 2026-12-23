using System;
using System.Collections.Generic;
using System.Linq;

namespace Spire.Engine
{
    /// <summary>
    /// The act map. It starts from a grid four rooms wide and ten deep whose paths fork and merge without crossing, then adds in-between
    /// rooms on some links: going around an elite costs more rooms and more risk. The shortest way to the boss is always ten rooms.
    /// </summary>
    public static class MapGenerator
    {
        public const int Rows = 10, Width = 4, ChestRow = 5, MinFights = 4;
        public static readonly double[] Columns = { 0.2, 0.4, 0.6, 0.8 };
        public const double BottomY = 0.86, RowStep = 0.078, BossX = 0.5, BossY = 0.08;

        private sealed class Cell { public string Type = "fight"; public List<int> To = new List<int>(); }

        public static bool IsFight(string t) => t == "fight" || t == "elite";

        /// <summary>links[row][column] lists the columns of the next row each room leads to.</summary>
        private static List<List<int>[]> MakeLinks(SpireRng rng)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                var rows = new List<List<int>[]>();
                for (int r = 0; r < Rows - 1; r++)
                {
                    var to = Enumerable.Range(0, Width).Select(_ => new List<int>()).ToArray();
                    for (int i = 0; i < Width; i++)
                    {
                        var opts = rng.Shuffle(new[] { i - 1, i, i + 1 }.Where(j => j >= 0 && j < Width));
                        int want = rng.NextDouble() < 0.5 ? 2 : 1;
                        foreach (int j in opts)
                        {
                            if (to[i].Count >= want) break;
                            if (j == i + 1 && to[i + 1].Contains(i)) continue; // would cross another link
                            if (j == i - 1 && to[i - 1].Contains(i)) continue;
                            to[i].Add(j);
                        }
                    }
                    for (int j = 0; j < Width; j++) if (!to.Any(t => t.Contains(j))) to[j].Add(j); // every room can be reached
                    foreach (var t in to) t.Sort();
                    rows.Add(to);
                }
                // a real choice on every floor: at least one fork and one merge between each pair of rows
                if (rows.All(to => to.Any(t => t.Count > 1) && Enumerable.Range(0, Width).Any(j => to.Count(t => t.Contains(j)) > 1))) return rows;
            }
            return null;
        }

        private static string PickWeighted(SpireRng rng, List<(string type, int weight)> pool)
        {
            double x = rng.NextDouble() * pool.Sum(p => p.weight);
            foreach (var (type, weight) in pool) if ((x -= weight) < 0) return type;
            return pool[pool.Count - 1].type;
        }

        private static Cell[][] MakeGrid(SpireRng rng)
        {
            while (true)
            {
                var links = MakeLinks(rng);
                if (links == null) continue;
                var rows = Enumerable.Range(0, Rows).Select(r => Enumerable.Range(0, Width).Select(i => new Cell { To = r < Rows - 1 ? links[r][i] : new List<int>() }).ToArray()).ToArray();
                int shops = 0;
                for (int r = 0; r < Rows; r++)
                    for (int i = 0; i < Width; i++)
                    {
                        var cell = rows[r][i];
                        if (r == 0) continue; // the first row is all fights
                        if (r == ChestRow) { cell.Type = "chest"; continue; }
                        if (r == Rows - 1) { cell.Type = "rest"; continue; }
                        // the same special room never comes twice in a row
                        var prev = rows[r - 1].Where(p => p.To.Contains(i)).Select(p => p.Type).ToList();
                        var bag = new List<(string type, int weight)> { ("fight", 44), ("event", 22) };
                        if (r >= 3) bag.Add(("elite", 13));
                        if (r >= 3 && r != Rows - 2 && r != ChestRow + 1) bag.Add(("rest", 11));
                        if (r >= 2 && shops < 3) bag.Add(("shop", 9));
                        cell.Type = PickWeighted(rng, bag.FindAll(b => b.type == "fight" || !prev.Contains(b.type)));
                        if (cell.Type == "shop") shops++;
                    }
                // no path may dodge the fighting: the fewest fight and elite rooms on any route
                var best = rows[0].Select(x => IsFight(x.Type) ? 1 : 0).ToArray();
                for (int r = 1; r < Rows; r++)
                {
                    var above = rows[r - 1]; var before = best;
                    best = rows[r].Select((x, j) => Enumerable.Range(0, Width).Where(i => above[i].To.Contains(j)).Min(i => before[i]) + (IsFight(x.Type) ? 1 : 0)).ToArray();
                }
                if (best.Min() >= MinFights) return rows;
            }
        }

        /// <summary>Fewest rooms, most rooms and fewest fights on any path from a first room to the boss.</summary>
        public static (int min, int max, int fights) Stats(SpireMap m)
        {
            int n = m.Nodes.Count;
            var lo = Enumerable.Repeat(int.MaxValue, n).ToArray(); var hi = new int[n]; var f = Enumerable.Repeat(int.MaxValue, n).ToArray();
            foreach (int id in m.Start) { lo[id] = hi[id] = 1; f[id] = IsFight(m.Nodes[id].Type) ? 1 : 0; }
            foreach (var node in m.Nodes.OrderBy(x => x.Depth))
            {
                if (lo[node.Id] == int.MaxValue) continue;
                foreach (int j in node.To)
                {
                    lo[j] = Math.Min(lo[j], lo[node.Id] + 1);
                    hi[j] = Math.Max(hi[j], hi[node.Id] + 1);
                    f[j] = Math.Min(f[j], f[node.Id] + (IsFight(m.Nodes[j].Type) ? 1 : 0));
                }
            }
            var tops = m.Nodes.Where(x => x.To.Count == 0 && lo[x.Id] != int.MaxValue).Select(x => x.Id).ToList();
            return (tops.Min(i => lo[i]), tops.Max(i => hi[i]), tops.Min(i => f[i]));
        }

        public static SpireMap NewMap(SpireRng rng)
        {
            double Jitter(double k) => (rng.NextDouble() - 0.5) * k;
            for (int tries = 0; tries < 60; tries++)
            {
                var grid = MakeGrid(rng); var nodes = new List<MapNode>();
                for (int r = 0; r < Rows; r++)
                    for (int i = 0; i < Width; i++)
                        nodes.Add(new MapNode
                        {
                            Id = r * Width + i, Type = grid[r][i].Type, Depth = r,
                            X = JsMath.Fixed3(Columns[i] + Jitter(0.07)), Y = JsMath.Fixed3(BottomY - r * RowStep + Jitter(0.022)),
                            To = grid[r][i].To.Select(j => (r + 1) * Width + j).ToList()
                        });
                var roomsInGrid = nodes.ToArray();

                void Split(MapNode a, MapNode b) // puts an extra room on the link a -> b
                {
                    if (!a.To.Contains(b.Id) || a.Between || b.Between) return;
                    var bag = new List<(string type, int weight)> { ("fight", 55), ("event", 25) };
                    if (b.Depth >= 3) bag.Add(("elite", 20));
                    var type = PickWeighted(rng, bag.FindAll(t => t.type == "fight" || (t.type != a.Type && t.type != b.Type)));
                    var mid = new MapNode { Id = nodes.Count, Type = type, Depth = a.Depth + 0.5, Between = true, X = JsMath.Fixed3((a.X + b.X) / 2 + Jitter(0.02)), Y = JsMath.Fixed3((a.Y + b.Y) / 2), To = { b.Id } };
                    nodes.Add(mid);
                    a.To = a.To.Select(j => j == b.Id ? mid.Id : j).ToList();
                }

                foreach (var elite in roomsInGrid)
                {
                    if (elite.Type != "elite" || elite.Depth < 2) continue;
                    foreach (var side in roomsInGrid) // the rooms right beside the elite
                    {
                        if (side.Depth != elite.Depth || Math.Abs(side.Id - elite.Id) != 1 || side.Type == "elite") continue;
                        foreach (var a in roomsInGrid.Where(x => x.Depth == elite.Depth - 1 && x.To.Contains(side.Id)).ToList()) if (rng.NextDouble() < 0.85) Split(a, side);
                        if (rng.NextDouble() < 0.45) { var x = Array.Find(roomsInGrid, b => side.To.Contains(b.Id) && b.Type != "elite"); if (x != null) Split(side, x); }
                    }
                }
                for (int k = 0; k < 3; k++) // a few more for variety
                {
                    var a = roomsInGrid[Width + rng.Range(roomsInGrid.Length - 3 * Width)]; int j = a.To[rng.Range(a.To.Count)];
                    if (rng.NextDouble() < 0.6) Split(a, nodes[j]);
                }
                // in-between rooms slide along their link until they are clear of every other room (sizes in map pixels, 560 x 2240)
                double Gap(double x, double y, MapNode b) => Hypot((x - b.X) * 560, (y - b.Y) * 2240);
                bool crowded = false;
                foreach (var m in nodes.Where(x => x.Between).ToList())
                {
                    var a = nodes.Find(x => x.To.Contains(m.Id)); var b = nodes[m.To[0]]; double dx = m.X - (a.X + b.X) / 2; bool placed = false;
                    foreach (double f in new[] { 0.5, 0.42, 0.58, 0.36, 0.64 })
                    {
                        double x = JsMath.Fixed3(a.X + (b.X - a.X) * f + dx), y = JsMath.Fixed3(a.Y + (b.Y - a.Y) * f);
                        if (!nodes.All(o => o == m || Gap(x, y, o) >= 62)) continue;
                        m.X = x; m.Y = y; placed = true; break;
                    }
                    if (!placed) crowded = true;
                }
                foreach (var node in nodes) if (node.Type == "event") node.Roll = JsMath.Fixed3(rng.NextDouble()); // Pathfinder's Compass shows it
                var map = new SpireMap { Nodes = nodes, Start = Enumerable.Range(0, Width).ToList() };
                var s = Stats(map);
                if (!crowded && s.min == Rows && s.max > Rows && s.fights >= MinFights) return map;
            }
            return PlainMap(MakeGrid(rng));
        }

        /// <summary>The bare grid, should no decorated map come out clean in 60 tries.</summary>
        private static SpireMap PlainMap(Cell[][] grid)
        {
            double dy = 0.78 / Rows; var map = new SpireMap { Start = Enumerable.Range(0, Width).ToList() };
            for (int r = 0; r < Rows; r++)
                for (int i = 0; i < Width; i++)
                    map.Nodes.Add(new MapNode { Id = r * Width + i, Type = grid[r][i].Type, Depth = r, X = Columns[i], Y = JsMath.Fixed3(BottomY - r * dy), To = grid[r][i].To.Select(j => (r + 1) * Width + j).ToList() });
            return map;
        }

        /// <summary>Math.hypot as V8 computes it (scaled, with compensated summation), so near-ties fall the same way.</summary>
        private static double Hypot(double a, double b)
        {
            a = Math.Abs(a); b = Math.Abs(b);
            double max = Math.Max(a, b);
            if (max == 0) return 0;
            double sum = 0, comp = 0;
            foreach (double v in new[] { a, b }) { double n = v / max, y = n * n - comp, t = sum + y; comp = t - sum - y; sum = t; }
            return Math.Sqrt(sum) * max;
        }
    }
}
