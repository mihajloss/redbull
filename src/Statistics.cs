using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace Pokloni
{
    // Small HUD digits from the recorded game, normalized to 6 x 10 ink densities.
    // Reading the score is independent of the ranking screen's goal check.
    sealed class ScoreReader
    {
        static readonly string[] Digits = {
            "058830386672671285761176860177860177760176671384386772058830",
            "899965678965238865238965238965238965238965238965238965238965",
            "289981786687881188330187000594002870016830059500289765799997",
            "179940586783341384000484016871016882000487430487786794289951",
            "003883017983038893175793371693752794899998444796000693000693",
            "178886287664284000387520588873001787000387000587566884899830",
            "016840038610167300287651499985684277782178583177387684049961",
            "699999466897000793003971007940029810069500288200596000893000",
            "159840387783583484583483278861388882772287872277687785169951",
            "159961597685782188881178882288589896056784001771004840038710"
        };
        readonly Rectangle region;
        readonly double scale;
        readonly double[] columns, sample = new double[60];
        readonly int[] dark;
        readonly double[,] ink;

        public ScoreReader(Rectangle area)
        {
            var a = Board.Map(area, 259, 27);
            var b = Board.Map(area, 351, 54);
            region = Rectangle.FromLTRB(a.X, a.Y, b.X, b.Y);
            scale = area.Width / 400.0;
            columns = new double[region.Width];
            dark = new int[region.Height];
            ink = new double[region.Width, region.Height];
        }

        int Digit(int left, int right, int top, int height)
        {
            int width = right - left + 1;
            if (width < 2 || width < height * 0.16 || width > height * 0.77) return -1;
            // At smaller scales a "1" can collapse into two solid columns.
            if (width <= height * 0.26 && columns[right] > 0.58 && columns[left] > 0.58) return 1;
            Array.Clear(sample, 0, sample.Length);
            for (int j = 0; j < height * 10; j++)
            for (int i = 0; i < width * 6; i++)
                sample[(j / height) * 6 + i / width] += ink[left + i / 6, top + j / 10];
            int best = -1;
            double min = double.MaxValue, second = double.MaxValue;
            for (int d = 0; d < 10; d++)
            {
                double error = 0;
                for (int i = 0; i < sample.Length; i++)
                {
                    double delta = sample[i] * 9 / (width * height) - (Digits[d][i] - '0');
                    error += delta * delta / sample.Length;
                }
                if (error < min) { second = min; min = error; best = d; }
                else if (error < second) second = error;
            }
            return min < 6 && second - min > 0.22 ? best : -1;
        }

        public int Read(Pixels p)
        {
            int w = region.Width, h = region.Height;
            if (h < 12 || w < 40) return -1;
            int top = h, bottom = 0;
            Array.Clear(columns, 0, w);
            Array.Clear(dark, 0, h);
            // Compare with the background directly above and below each column,
            // since the red/green effects and end-of-round shade alter brightness.
            for (int x = 0; x < w; x++)
            {
                int px = region.Left + x;
                int bg = Math.Max(75, Math.Max(Pixels.Light(p.At(px, region.Top)),
                    Pixels.Light(p.At(px, region.Bottom - 1))));
                for (int y = 0; y < h; y++)
                {
                    int light = Pixels.Light(p.At(px, region.Top + y));
                    double v = Math.Max(0, Math.Min(1, 1.07 - 1.25 * light / bg));
                    ink[x, y] = v;
                    if (v > 0.45 && x > 70 * scale) dark[y]++;
                }
            }
            for (int y = 0; y < h; y++)
                if (dark[y] >= 3 * scale) { top = Math.Min(top, y); bottom = y; }
            int height = bottom - top + 1;
            if (height < 10 * scale || height > 16 * scale) return -1;
            for (int x = 0; x < w; x++)
                for (int y = top; y <= bottom; y++) columns[x] += ink[x, y] / height;
            int result = 0, place = 1;
            // Work backwards from the gap before the fixed "PT" suffix.
            int right = (int)Math.Round(67 * scale);
            while (right > 0)
            {
                while (right > 0 && columns[right] < 0.12) right--;
                if (right <= 0) break;
                int left = right;
                while (left > 0 && columns[left - 1] >= 0.12) left--;
                if (right - left + 1 > 9 * scale)
                {
                    int gap = right - (int)Math.Round(7 * scale);
                    for (int x = right - (int)Math.Round(9 * scale); x <= right - 5.5 * scale; x++)
                        if (x >= 0 && columns[x] < columns[gap]) gap = x;
                    left = gap + 1;
                }
                int digit = Digit(left, right, top, height);
                if (digit < 0 || place >= 10000000) return -1;
                result += digit * place;
                place *= 10;
                right = left - 2;
            }
            return place > 1 ? result : -1;
        }
    }

    sealed class RoundStats
    {
        struct Attempt { public int Id; public long Time; }
        readonly List<Attempt> pending = new List<Attempt>();
        int candidate = -1, readings;
        long lastRead = -1;
        public int Points { get; private set; }
        public int Throws { get; private set; }
        public int Cans { get; private set; }
        public int Hits { get; private set; }
        public int Wrong { get; private set; }
        public int Failed { get; private set; }
        public int Unknown { get { return Throws - Hits - Wrong - Failed; } }

        public RoundStats(Strategy strategy)
        {
            Points = -1;
            strategy.MissedPickup += Missed;
            strategy.CollectedCan += delegate { Cans++; };
        }

        public void Sent(Move move, long now)
        {
            if (move.Kind == Item.Can) return;
            Throws++;
            pending.Add(new Attempt { Id = move.TrackId, Time = now });
        }

        void Missed(int id)
        {
            int i = pending.FindIndex(a => a.Id == id);
            if (i < 0) return;
            pending.RemoveAt(i);
            Failed++;
        }

        public void Observe(int score, long now)
        {
            if (score < 0 || score != candidate) readings = 0;
            candidate = score;
            if (score < 0 || ++readings < 2) return;
            int previous = Points;
            Points = score;
            lastRead = now;
            if (previous < 0 || score == previous) return;
            int delta = score - previous;
            // Each throw produces at most one change about one second later.
            // A single score change can confirm only one pending throw.
            if (delta < 0 && delta != -200 && !(previous < 200 && score == 0)) return;
            int index = -1;
            long best = long.MaxValue;
            for (int i = 0; i < pending.Count; i++)
            {
                long age = now - pending[i].Time;
                if (age < 700 || age > 1430) continue;
                long difference = Math.Abs(age - 1030);
                if (difference < best) { best = difference; index = i; }
            }
            if (index < 0) return;
            pending.RemoveAt(index);
            if (delta > 0) Hits++;
            else Wrong++;
        }

        public int FinalPoints(long lastActive)
        {
            return lastRead >= 0 && lastRead >= lastActive - 160 ? Points : -1;
        }
    }

    sealed class History
    {
        readonly string path;
        long total;
        public bool Error { get; private set; }
        public int Count { get; private set; }
        public int Best { get; private set; }
        public int Last { get; private set; }
        public double Average { get { return Count == 0 ? 0 : (double)total / Count; } }
        const string Header = "Datum;Poeni;Bacanja;Pogoci;Pogrešna;Nepotvrđena;Neuspešna hvatanja;Limenke;Rekord;Prosek";

        public History(string path)
        {
            this.path = path;
            Last = -1;
            if (!File.Exists(path)) return;
            try
            {
                foreach (string line in File.ReadLines(path))
                {
                    string[] cells = line.Split(';');
                    if (cells.Length != 10 || cells[0] == "Datum") continue;
                    int score;
                    Add(int.TryParse(cells[1], out score) ? score : -1);
                }
            }
            catch (IOException) { Error = true; }
            catch (UnauthorizedAccessException) { Error = true; }
        }

        void Add(int points)
        {
            Last = points;
            if (points < 0) return;
            Best = Math.Max(Best, points);
            total += points;
            Count++;
        }

        public void Save(RoundStats stats, long lastActive)
        {
            Add(stats.FinalPoints(lastActive));
            string record = string.Join(";", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Last < 0 ? "" : Last.ToString(), stats.Throws, stats.Hits, stats.Wrong, stats.Unknown, stats.Failed,
                stats.Cans, Count == 0 ? "" : Best.ToString(), Count == 0 ? "" : Average.ToString("F1", CultureInfo.InvariantCulture));
            try
            {
                using (var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
                using (var output = new StreamWriter(file, new UTF8Encoding(true)))
                {
                    if (file.Length == 0) output.WriteLine(Header);
                    output.WriteLine(record);
                }
            }
            catch (IOException) { Error = true; }
            catch (UnauthorizedAccessException) { Error = true; }
        }
    }
}
