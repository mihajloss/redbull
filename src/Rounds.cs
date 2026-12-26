using System;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Pokloni
{
    enum MenuAction { None, Next, Again, Goal, Tutorial, StartGame }
    enum Phase { Playing, EndCard, Results, Loading, Switching, Arriving }
    enum TabStep { Wait, Select, Retry, Click, Confirmed, Failed }

    struct Menu
    {
        public MenuAction Action;
        public Point Button;
        public Rectangle Area;
        public int Digits, ScoreY, Points;
    }

    // Chrome may replace text nodes between UI Automation snapshots. Both
    // COMException and ElementNotAvailableException carry this HRESULT.
    static class ScoreAccess
    {
        const int ElementNotAvailable = unchecked((int)0x80040201);

        public static bool TryRead<T>(Func<T> read, out T value)
        {
            try
            {
                value = read();
                return true;
            }
            catch (SystemException error)
            {
                if (error.HResult != ElementNotAvailable) throw;
                value = default(T);
                return false;
            }
        }
    }

    // Only the result left open in the other tab is the score to beat.
    sealed class Duel
    {
        public const int DefaultGoal = 100000, MaxGoal = 999999999;
        public int Active { get; private set; }
        public int Other { get { return 1 - Active; } }
        public int Goal { get; private set; }
        int pendingScore, requests;
        long lastRequest, selectedSince;

        public Duel(int initialGoal = DefaultGoal, int active = 0)
        {
            if (initialGoal < 1 || initialGoal > MaxGoal) throw new ArgumentOutOfRangeException("initialGoal");
            if (active != 0 && active != 1) throw new ArgumentOutOfRangeException("active");
            Goal = initialGoal;
            Active = active;
        }

        public bool Wins(int points) { return points >= Goal; }

        public void BeginSwitch(int points)
        {
            if (pendingScore != 0 || !Wins(points)) throw new InvalidOperationException("Nevažeća promena taba.");
            pendingScore = points;
            requests = 0;
            selectedSince = -1;
        }

        // A successful UI Automation request does not guarantee Chrome switched.
        // Only retry from the original tab. An ambiguous selection (-1) is never a click target.
        public TabStep CheckSwitch(int selected, long elapsed)
        {
            if (pendingScore == 0 || elapsed >= 6000) return TabStep.Failed;
            if (requests > 0 && selected == Other)
            {
                if (selectedSince < 0) selectedSince = elapsed;
                if (elapsed - selectedSince < 200) return TabStep.Wait;
                Active = Other;
                Goal = pendingScore + 1;
                pendingScore = 0;
                return TabStep.Confirmed;
            }
            selectedSince = -1;
            if (selected != Active) return requests == 0 ? TabStep.Failed : TabStep.Wait;
            if (requests >= 3 || (requests > 0 && elapsed - lastRequest < 1200)) return TabStep.Wait;
            lastRequest = elapsed;
            requests++;
            return requests == 1 ? TabStep.Select : requests == 2 ? TabStep.Retry : TabStep.Click;
        }

        public static int ParseGoal(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return -1;
            int value = ParseScore(text, Regex.Matches(text, "[0-9]").Count);
            return value > 0 && value <= MaxGoal ? value : -1;
        }

        public static int ParseScore(string text, int digits)
        {
            if (string.IsNullOrWhiteSpace(text) || digits < 1 || digits > 9) return -1;
            text = text.Trim().Replace('\u00a0', ' ').Replace('\u202f', ' ');
            if (!Regex.IsMatch(text, @"^(?:[0-9]+|[0-9]{1,3}([,. ])[0-9]{3}(?:\1[0-9]{3})*)$")) return -1;
            text = text.Replace(",", "").Replace(".", "").Replace(" ", "");
            int value;
            return text.Length == digits && (digits == 1 || text[0] != '0') &&
                int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) ? value : -1;
        }

        // Only a stable reading from the end of this round can stand in for
        // missing accessible text. Never use the history file or a different tab.
        public static int ResultScore(int finalPoints, int digits, int rowPoints, bool player)
        {
            if (player && rowPoints >= 0) return rowPoints;
            if (finalPoints < 0 || (rowPoints >= 0 && finalPoints != rowPoints)) return -1;
            return ParseScore(finalPoints.ToString(CultureInfo.InvariantCulture), digits);
        }
    }

    sealed class RoundLoop
    {
        public Phase State { get; private set; }
        public int Round { get; private set; }
        public long Since { get; private set; }
        Menu previous;
        long firstSeen;
        int readings;

        public RoundLoop(bool fromResults)
        {
            State = fromResults ? Phase.Results : Phase.Playing;
            Round = fromResults ? 0 : 1;
        }

        public void Change(Phase phase, long now)
        {
            State = phase;
            Since = now;
            readings = 0;
            if (phase == Phase.Playing) Round++;
        }

        public Menu Read(Pixels p, long now, Func<Menu, int> readScore = null)
        {
            Menu current = new Menu();
            if (State == Phase.EndCard) current = Menus.Next(p);
            if (State == Phase.Results || (State == Phase.EndCard && current.Action == MenuAction.None))
                current = Menus.Results(p);
            if (readScore != null && current.Digits > 0)
            {
                current.Points = readScore(current);
                if (current.Points < 0) current = new Menu();
            }
            if (current.Action == MenuAction.None)
            {
                readings = 0;
                return current;
            }
            if (readings == 0 || previous.Action != current.Action || previous.Digits != current.Digits ||
                previous.Points != current.Points ||
                Math.Abs(previous.Button.X - current.Button.X) > 2 || Math.Abs(previous.Button.Y - current.Button.Y) > 2)
            {
                firstSeen = now;
                previous = current;
                readings = 0;
            }
            readings++;
            return readings >= 3 && now - firstSeen >= 280 ? current : new Menu();
        }
    }

    // Coordinates here are relative to the captured image. The ranking dialog
    // can be wider than the game, so find its controls independently of the belt.
    static class Menus
    {
        static bool Red(int c)
        {
            int r = Pixels.R(c), g = Pixels.G(c), b = Pixels.B(c);
            return r > 128 && g < 88 && r - g > 90 && b >= 20 && b < 150 && r - b > 62;
        }

        static bool Blue(int c)
        {
            int r = Pixels.R(c), g = Pixels.G(c), b = Pixels.B(c);
            return r > 180 && b >= 233 && b - r >= 12 && g - r >= 6 && b - g <= 24;
        }

        static int Sample(Pixels p, int cx, int cy, double s, int x, int y)
        {
            return p.At(cx + (int)Math.Round(x * s), cy + (int)Math.Round(y * s));
        }

        // Only the small red button on the end illustration. Check its size,
        // white lettering, and the white space on both sides of the button.
        public static Menu Next(Pixels p)
        {
            int cx = p.Width / 2, cy = (int)Math.Round(p.Height * 607.0 / Board.Height);
            double s = p.Width / 400.0;
            int red = 0, text = 0, white = 0;
            for (int y = -13; y <= 13; y += 2)
            for (int x = -32; x <= 32; x += 2)
            {
                int c = Sample(p, cx, cy, s, x, y);
                if (Red(c)) red++;
                if (Math.Abs(x) < 19 && Math.Abs(y) < 8 && Pixels.Light(c) > 181) text++;
            }
            for (int side = -1; side <= 1; side += 2)
            for (int y = -15; y <= 15; y += 3)
            for (int x = 52; x <= 97; x += 5)
                if (Pixels.Light(Sample(p, cx, cy, s, side * x, y)) > 231) white++;
            if (red < 310 || text < 8 || white < 192) return new Menu();
            return new Menu { Action = MenuAction.Next, Button = new Point(cx, cy) };
        }

        // Use the red "Prijavi rezultat" pill as a ruler only. Its position is
        // never returned as a click target. "Igraj opet" is below it.
        public static Menu Results(Pixels p)
        {
            for (int y = 180; y < p.Height - 32; y += 3)
            {
                int run = 0;
                for (int x = 0; x < p.Width; x++)
                {
                    if (Red(p.At(x, y))) { run++; continue; }
                    if (run >= 68 && run <= p.Height / 3)
                    {
                        Menu menu = CheckResults(p, x - (run + 1) / 2, y, run);
                        if (menu.Action != MenuAction.None) return menu;
                    }
                    run = 0;
                }
            }
            return new Menu();
        }

        static bool RedRow(Pixels p, int x, int y, int run)
        {
            int n = 0;
            for (int i = -8; i <= 8; i++)
                if (Red(p.At(x + i * run / 18, y))) n++;
            return n >= 5;
        }

        static Menu CheckResults(Pixels p, int x, int y, int run)
        {
            var none = new Menu();
            if (x < run || x + run >= p.Width) return none;
            int top = y, bottom = y;
            while (top > 0 && y - top < run / 2 && RedRow(p, x, top - 1, run)) top--;
            while (bottom < p.Height - 1 && bottom - y < run / 2 && RedRow(p, x, bottom + 1, run)) bottom++;
            int height = bottom - top + 1;
            if (height < run * 0.22 || height > run * 0.41) return none;
            int cy = (top + bottom) / 2, left = x, right = x;
            for (int i = x - run * 3 / 4; i <= x + run * 3 / 4; i++)
            for (int j = cy - height / 6; j <= cy + height / 6; j++)
                if (Red(p.At(i, j))) { left = Math.Min(left, i); right = Math.Max(right, i); }
            int width = right - left + 1;
            if (width < 3.35 * height || width > 3.98 * height) return none;
            double s = (width + 2) / 174.0;
            int cx = (left + right + 1) / 2;
            if (cx < 140 * s || cx + 140 * s >= p.Width || cy < 310 * s || cy + 70 * s >= p.Height)
                return none;

            int inkLeft = 0, inkRight = 0, blank = 0;
            for (int j = 38; j <= 56; j++)
            for (int i = -50; i <= 50; i++)
            {
                int light = Pixels.Light(Sample(p, cx, cy, s, i, j));
                if (light > 225) blank++;
                if (light >= 132) continue;
                if (i < -6) inkLeft++;
                if (i > 6) inkRight++;
            }
            if (inkLeft < 55 || inkRight < 55 || blank < 1100) return none;

            // The player's row is light blue. Find the band, irrespective of rank.
            int start = -1, band = 0, row = -1;
            for (int j = -304; j <= -43; j++)
            {
                int blue = 0;
                for (int i = -45; i <= 45; i += 5)
                    if (Blue(Sample(p, cx, cy, s, i, j))) blue++;
                if (blue >= 15 && j < -43)
                {
                    if (band++ == 0) start = j;
                    continue;
                }
                if (band >= 33 && band <= 52)
                {
                    if (row != -1) return none;
                    row = cy + (int)Math.Round((start + j - 1) * 0.5 * s);
                }
                band = 0;
            }
            if (row == -1) return none;
            int digits = ScoreDigits(p, cx, row, s);
            if (digits == 0) return none;

            int againY = cy + (int)Math.Round(47 * s);
            if (againY <= bottom + 12 * s) return none;
            return new Menu {
                Action = digits >= 6 ? MenuAction.Goal : MenuAction.Again,
                Button = new Point(cx + (int)Math.Round(9 * s), againY),
                Area = new Rectangle(cx - (int)Math.Round(200 * s), cy - (int)Math.Round(534 * s),
                    (int)Math.Round(400 * s), (int)Math.Round(706 * s)),
                Digits = digits, ScoreY = row
            };
        }

        // This table uses fixed-width digits with a narrower thousands separator.
        // Count digit cells in the right half of the selected row, never its rank.
        // Validate each occupied cell and return zero if the reading is ambiguous.
        static int ScoreDigits(Pixels p, int cx, int row, double s)
        {
            int first = 120, last = 0, label = 0;
            for (int i = -113; i <= 115; i++)
            for (int j = -7; j <= 7; j++)
            {
                if (Pixels.Light(Sample(p, cx, row, s, i, j)) >= 145) continue;
                if (i < -30) label++;
                if (i < 1) continue;
                first = Math.Min(first, i);
                last = Math.Max(last, i);
            }
            if (label < 32 || last < 100 || last > 111) return 0;
            int span = last - first + 1;
            for (int n = 1; n <= 9; n++)
            {
                double expected = n * 9.5 + ((n - 1) / 3) * 4.0 - 2;
                if (Math.Abs(span - expected) > 3.6) continue;
                for (int k = 0; k < n; k++)
                {
                    int center = last - 3 - (int)Math.Round(k * 9.5 + (k / 3) * 4.0);
                    int rows = 0;
                    for (int j = -7; j <= 7; j++)
                    for (int i = center - 4; i <= center + 4; i++)
                        if (Pixels.Light(Sample(p, cx, row, s, i, j)) < 162) { rows++; break; }
                    if (rows < 8) return 0;
                }
                return n;
            }
            return 0;
        }
    }
}
