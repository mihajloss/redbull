using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Pokloni
{
    enum Item { None, Blue, Red, Green, Orange, Yellow, Can }

    class Gift
    {
        public Item Kind;
        public int X;
        public int Y { get { return Kind == Item.Can ? 554 : 567; } }
        public int Width;
    }

    class Board
    {
        public const int Width = 400, Height = 706;
        public readonly Item[] Lamps = new Item[9];
        public readonly List<Gift> Gifts = new List<Gift>();
        public bool Active, EdgeFlash, Dimmed;
        public int Score = -1;
        public bool Obscured(Gift gift)
        {
            // The halo can turn yellow into green and orange into yellow.
            // Cans have a separate shape and silver/blue detector.
            return EdgeFlash && gift.Kind != Item.Can && (gift.X < 75 || gift.X > 325);
        }
        public static Point Lamp(int i)
        {
            return new Point(40 + 32 * (i % 3) + (i / 3 == 2 ? 255 : 128 * (i / 3)), 266);
        }

        public static Point Map(Rectangle rect, int x, int y)
        {
            return new Point(rect.X + x * rect.Width / Width, rect.Y + y * rect.Height / Height);
        }
    }

    // One managed copy per capture, stored as 0x00RRGGBB or 0xFFRRGGBB.
    class Pixels
    {
        public readonly int Width, Height;
        public readonly int[] RGB;
        public Pixels(int w, int h) { Width = w; Height = h; RGB = new int[w * h]; }

        public void Load(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, Width, Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(data.Scan0, RGB, 0, RGB.Length); }
            finally { bmp.UnlockBits(data); }
        }

        public int At(int x, int y) { return RGB[y * Width + x]; }
        public static int R(int c) { return (c >> 16) & 255; }
        public static int G(int c) { return (c >> 8) & 255; }
        public static int B(int c) { return c & 255; }
        public static int Light(int c) { return (R(c) + 2 * G(c) + B(c)) / 4; }
        public static bool Pipe(int c)
        {
            int r = R(c);
            return r > 78 && r - G(c) > 48 && r - B(c) > 34;
        }
    }

    static class Locator
    {
        // On the reference board the three red pipe sections end at x = 101, 218, 335.
        // Infer scale from their spacing and refine it using the base of the light panels.
        public static Rectangle Find(Pixels p)
        {
            var ends = new List<int>();
            var best = Rectangle.Empty;
            int high = 0;
            for (int y = 215; y < p.Height - 75; y += 4)
            {
                ends.Clear();
                int run = 0;
                for (int x = 0; x < p.Width; x++)
                {
                    if (Pixels.Pipe(p.At(x, y))) { run++; continue; }
                    if (run >= 7 && run <= p.Height / 14) ends.Add(x - 1);
                    run = 0;
                }
                for (int a = 0; a < ends.Count; a++)
                for (int b = a + 1; b < ends.Count; b++)
                {
                    int gap = ends[b] - ends[a];
                    if (gap < 54) continue;
                    if (gap * 5.8 > p.Height || y < gap * 4.02) break;
                    for (int c = b + 1; c < ends.Count; c++)
                    {
                        int delta = ends[c] - ends[b] - gap;
                        if (delta > gap / 10) break;
                        if (delta < -gap / 10) continue;
                        int score;
                        var rect = Estimate(p, ends[a], ends[c], y, out score);
                        if (!rect.IsEmpty && score > high) { best = rect; high = score; }
                    }
                }
            }
            return best;
        }

        static Rectangle Estimate(Pixels p, int left, int right, int y, out int score)
        {
            score = 0;
            double scale = (right - left) / 234.0;
            var tops = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                int x = (int)Math.Round(left + (117 * i - 12) * scale);
                if (x <= 0 || x >= p.Width || !Pixels.Pipe(p.At(x, y))) continue;
                int t = y;
                while (t > 0 && Pixels.Pipe(p.At(x, t)) && y - t < 52 * scale) t--;
                if (t < 410 * scale || t + 10 * scale >= p.Height) continue;
                int white = p.At(x, t - (int)(9 * scale));
                if (Pixels.Light(white) > 85 && Math.Abs(Pixels.R(white) - Pixels.B(white)) < 50
                    && Pixels.Pipe(p.At(x, t + (int)(10 * scale)))) tops.Add(t + 1);
            }
            if (tops.Count < 2) return Rectangle.Empty;
            tops.Sort();
            int top = tops[tops.Count / 2];
            int center = (int)Math.Round((left + right) / 2.0 - 18 * scale);
            if (center < 185 * scale || center + 185 * scale >= p.Width) return Rectangle.Empty;
            int bestLine = 0;
            for (int row = (int)(top - 212 * scale); row <= top - 190 * scale; row++)
            {
                // Two parallel dark lines are visible below the lamps. When a
                // score popup covers part of one, also use the pipe spacing.
                int contrast = -(int)(95 * Math.Abs((top - row) / scale - 200));
                for (int i = -1; i <= 1; i++)
                for (int offset = -36; offset <= 36; offset += 6)
                {
                    int x = center + (int)((127 * i + offset) * scale);
                    contrast += Pixels.Light(p.At(x, row + (int)(11 * scale))) - Pixels.Light(p.At(x, row));
                }
                if (contrast > score) { score = contrast; bestLine = row; }
            }
            if (score < 1800) return Rectangle.Empty;
            scale = (top - bestLine) / 200.0;
            int width = (int)Math.Round(400 * scale);
            int height = (int)Math.Round(706 * scale);
            // Gifts can cover the ends of the pipes. Align the two outer and two
            // central panel edges before sampling narrow bulbs.
            int alignment = 0, bestCenter = center;
            int radius = (int)Math.Ceiling(13 * scale);
            for (int dx = -radius; dx <= radius; dx++)
            {
                int cx = center + dx;
                if (cx - 190 * scale < 0 || cx + 190 * scale >= p.Width) continue;
                int sum = 0;
                for (int sign = -1; sign <= 1; sign += 2)
                for (int j = -16; j <= 16; j += 4)
                {
                    int row = bestLine + (int)((j - 35) * scale);
                    sum += Pixels.Light(p.At(cx + (int)Math.Round(sign * 185 * scale), row))
                         - Pixels.Light(p.At(cx + (int)Math.Round(sign * 182 * scale), row))
                         + Pixels.Light(p.At(cx + (int)Math.Round(sign * 58 * scale), row))
                         - Pixels.Light(p.At(cx + (int)Math.Round(sign * 55 * scale), row));
                }
                if (sum > alignment) { alignment = sum; bestCenter = cx; }
            }
            score += alignment;
            var rect = new Rectangle(bestCenter - width / 2, top - (int)Math.Round(501 * scale), width, height);
            if (rect.Left < -4 || rect.Top < -4 || rect.Right > p.Width + 4 || rect.Bottom > p.Height + 4)
                return Rectangle.Empty;
            rect.X = Math.Max(0, Math.Min(rect.X, p.Width - width));
            rect.Y = Math.Max(0, Math.Min(rect.Y, p.Height - height));
            if (rect.Right > p.Width || rect.Bottom > p.Height) return Rectangle.Empty;
            var view = new Vision(rect);
            return view.HasBoard(p, true) ? rect : Rectangle.Empty;
        }
    }

    class Vision
    {
        readonly ScoreReader score;
        readonly int[] xs = new int[Board.Width], ys = new int[Board.Height];
        public Vision(Rectangle area)
        {
            score = new ScoreReader(area);
            for (int i = 0; i < xs.Length; i++) xs[i] = area.Left + (2 * i + 1) * area.Width / (2 * xs.Length);
            for (int j = 0; j < ys.Length; j++) ys[j] = area.Top + (2 * j + 1) * area.Height / (2 * ys.Length);
        }

        int ColorAt(Pixels p, int x, int y) { return p.At(xs[x], ys[y]); }

        // During countdown and game over a dark scrim covers the pipes and the brickwork.
        public bool HasBoard(Pixels p, bool allowDim)
        {
            int pipes = 0, holes = 0, pale = 0;
            for (int k = 0; k < 3; k++)
            {
                int x = 82 + k * 118;
                int white = ColorAt(p, x, 490);
                if (Pixels.Pipe(ColorAt(p, x + 5, 513)) && Pixels.Light(white) > (allowDim ? 84 : 158)
                    && Math.Abs(Pixels.R(white) - Pixels.B(white)) < 55) pipes++;
                for (int i = -1; i <= 1; i++)
                {
                    int mid = 76 + k * 123 + i * 12;
                    // Require dark centers for initial location. Once locked,
                    // simultaneous deliveries may obscure them, so the upper
                    // and lower parts of those same openings can confirm them.
                    if (Pixels.Light(ColorAt(p, mid, 405)) < 112 ||
                        (!allowDim && (Pixels.Light(ColorAt(p, mid, 382)) < 112 ||
                        Pixels.Light(ColorAt(p, mid, 430)) < 112))) holes++;
                    if (Pixels.Light(ColorAt(p, mid, 317)) > (allowDim ? 75 : 148)) pale++;
                }
            }
            return pipes >= 2 && holes >= 5 && pale >= 4;
        }

        public Board Read(Pixels p)
        {
            var board = new Board { Active = HasBoard(p, false) };
            board.Dimmed = !board.Active && HasBoard(p, true);
            if (board.Active || board.Dimmed) board.Score = score.Read(p);
            if (!board.Active) return board;
            board.EdgeFlash = IsTinted(p);
            for (int i = 0; i < 9; i++) board.Lamps[i] = ReadLamp(p, Board.Lamp(i));
            ReadBelt(p, board);
            return board;
        }

        bool IsTinted(Pixels p)
        {
            // The wall can look normal while the bottom of the halo still
            // covers a box. Measure the gray conveyor below the moving items.
            for (int side = 0; side < 2; side++)
            {
                int green = 0, red = 0;
                for (int y = 634; y <= 658; y += 3)
                for (int x = 5; x <= 13; x += 2)
                {
                    int c = ColorAt(p, side == 0 ? x : Board.Width - 1 - x, y);
                    int delta = Pixels.G(c) - Pixels.R(c);
                    if (delta >= 38) green++;
                    if (delta <= -25) red++;
                }
                if (green >= 23 || red >= 23) return true;
            }
            return false;
        }

        Item ReadLamp(Pixels p, Point center)
        {
            int[] votes = new int[6];
            for (int y = center.Y - 11; y <= center.Y + 11; y++)
            for (int x = center.X - 6; x <= center.X + 6; x++)
            {
                int c = ColorAt(p, x, y);
                int r = Pixels.R(c), g = Pixels.G(c), b = Pixels.B(c);
                if (b - r > 56 && b - g > 22) votes[(int)Item.Blue]++;
                else if (g - b > 50 && g - r > 23) votes[(int)Item.Green]++;
                else if (r - b > 55 && g - b > 44 && r - g < 49) votes[(int)Item.Yellow]++;
                else if (r - g > 68 && r - b > 55)
                    votes[(int)(g - b >= 19 ? Item.Orange : Item.Red)]++;
            }
            // The shadow at the bottom of an orange bulb can be pure red.
            if (votes[(int)Item.Orange] >= 52) return Item.Orange;
            int best = 0;
            for (int i = 1; i < votes.Length; i++) if (votes[i] > votes[best]) best = i;
            return votes[best] >= 83 ? (Item)best : Item.None;
        }

        // Sample the box below the lid. Ribbons and the illuminated pipes have different
        // colors from the wrapping, so count votes across the full width of each box.
        static Item Paper(int c)
        {
            int r = Pixels.R(c), g = Pixels.G(c), b = Pixels.B(c);
            if (r > 132 && r - g > 90 && r - b > 75) return Item.Red;
            if (b > 133 && b - g > 59 && b - r > 72 && g > r - 6) return Item.Blue;
            if (g > 140 && g - r > 34 && g - b > 38) return Item.Green;
            if (r > 156 && g > 106 && r - b > 70 && g - b > 45)
                return r - g > 40 ? Item.Orange : Item.Yellow;
            return Item.None;
        }

        static bool CanBlue(int c)
        {
            int r = Pixels.R(c), g = Pixels.G(c), b = Pixels.B(c);
            return b > 103 && b - r > 80 && g - r > 34 && b - g > 24;
        }

        void ReadBelt(Pixels p, Board board)
        {
            int[] votes = new int[6];
            int start = -1, end = -1;
            for (int x = 0; x < Board.Width; x++)
            {
                int colored = 0;
                for (int y = 570; y < 590; y += 2)
                {
                    Item kind = Paper(ColorAt(p, x, y));
                    if (kind != Item.None) { votes[(int)kind]++; colored++; }
                }
                if (colored >= 3)
                {
                    if (start < 0) start = x;
                    end = x;
                }
                if (start < 0 || (x - end <= 26 && x != Board.Width - 1)) continue;
                int w = end - start + 1;
                int best = 0;
                for (int i = 1; i < votes.Length; i++) if (votes[i] > votes[best]) best = i;
                if (w >= 38 && w <= 82 && votes[best] >= 132)
                {
                    board.Gifts.Add(new Gift { Kind = (Item)best, X = (start + end) / 2, Width = w });
                }
                Array.Clear(votes, 0, votes.Length);
                start = end = -1;
            }
            ReadCans(p, board);
        }

        void ReadCans(Pixels p, Board board)
        {
            for (int x = 13; x < Board.Width - 13; x++)
            {
                int lower = 0, upper = 0, silver = 0;
                for (int j = -4; j <= 4; j += 2)
                for (int k = 0; k <= 9; k += 3)
                {
                    if (CanBlue(ColorAt(p, x + 5 + j, 571 + k))) lower++;
                    if (CanBlue(ColorAt(p, x + j, 531 + k))) upper++;
                    int c = ColorAt(p, x - 6 + j, 570 + k);
                    if (Pixels.Light(c) > 173 && Pixels.B(c) > 170) silver++;
                }
                if (lower >= 11 && upper >= 8 && silver >= 10)
                {
                    board.Gifts.Add(new Gift { Kind = Item.Can, X = x + 2, Width = 23 });
                    x += 22;
                }
            }
        }
    }
}
