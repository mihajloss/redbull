using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Pokloni
{
    // This test program is built separately. It has no screen or input driver.
    static class Replay
    {
        // Reference frames from 20261226-1426-41.6858259.mp4 at 15 samples/s.
        // Nine bulbs followed by the belt items in left-to-right order.
        static readonly Dictionary<int, string> Expected = new Dictionary<int, string>
        {
            { 227, "B..O..B.. BGG" }, { 243, "B..O..B.. OG" },
            { 259, "BG.O..B.. Y" }, { 290, "BG.O..B.. CRY" },
            { 315, "BG.O..B.. YRY" }, { 419, "BG.O..B.. BRY" },
            { 450, "BG.O..B.. BG" }, { 465, "BG.O..B.. OB" },
            { 501, "RGYO..B.. OYR" }, { 559, "RGYO..B.. GB" },
            { 577, ".GYO..B.. ORG" }, { 606, ".GYO..YB. CBY" },
            { 635, ".GYO..Y.. RRG" }, { 652, ".GYO..Y.. YRR" },
            { 687, "..YO..BRG BRRR" }, { 708, "..YO..B.G BGR" },
            { 726, "..YO..B.G OG" }, { 743, "..YO....G BYO" },
            { 773, "..YO....G BO" }, { 787, "YBGO....G RGB" },
            { 795, "YBGO....G GRG" }, { 839, "YB.O....G BRY" }
        };

        // Recording 2026-12-26 155624.mp4 at 30 fps, including the three
        // misses, simultaneous deliveries, the four cans and the final orange.
        static readonly Dictionary<int, string> BotFrames = new Dictionary<int, string>
        {
            { 201, "Y..G..O.. GOR" }, { 225, "Y..G..O.. YGR" },
            { 247, "Y..G..O.." }, { 311, "RO.G..OB. R" },
            { 328, "RO.G..O.. C" }, { 400, ".O.G..O.. YY" },
            { 504, ".O.G..O.. OYY" }, { 768, ".O.G...OR YG" },
            { 775, ".O.G...O. Y" }, { 817, ".O.G...O. RGY" },
            { 853, ".O.G...O. BR" }, { 980, ".O.G....O CY" },
            { 1157, ".O.G..OBG ORY" }, { 1240, "GBYG..OBG Y" },
            { 1327, "GB.G..GBO BY" }, { 1444, "OBGG..BGO OY" },
            { 1500, "OB.G..BG. CRY" }, { 1518, "OB.G..BG. ORB" },
            { 1719, "G..G...GR CYO" }, { 1802, "G..G...G. GBY" },
            { 1910, "G..G..GO. ORB" }, { 1950, "G..G..GO. RB" }
        };

        static string Describe(Board board)
        {
            const string symbols = ".BRGOYC";
            var line = new StringBuilder();
            foreach (var lamp in board.Lamps) line.Append(symbols[(int)lamp]);
            line.Append(' ');
            board.Gifts.Sort((a, b) => a.X.CompareTo(b.X));
            foreach (var gift in board.Gifts) line.Append(symbols[(int)gift.Kind]);
            return line.ToString().TrimEnd();
        }

        static bool ValidMove(Board board, Move move)
        {
            if (move == null) return true;
            if (!board.Active) return false;
            if (move.Kind == Item.Can) return move.Start == move.End && move.Lamp == -1;
            if (move.Column == 1)
            {
                if (move.Start.X < 20 || move.Start.X > 250 || move.End.Y != 394) return false;
                if (move.Start.X < 150)
                {
                    if (move.End.X <= move.Start.X || move.End.X > 200) return false;
                }
                else if (move.Start.X != move.End.X) return false;
            }
            if (move.Column == 0 && move.End.X >= move.Start.X) return false;
            if (move.Column == 2 && move.End.X <= move.Start.X) return false;
            return move.Lamp >= 0 && board.Lamps[move.Lamp] == move.Kind &&
                move.End.Y < move.Start.Y && move.End.X > 0 && move.End.X < Board.Width;
        }

        // With a clear gift and stable lamp, use the first eligible frame.
        static bool CheckCenter(int x, int speed)
        {
            var brain = new Strategy();
            var board = new Board { Active = true };
            board.Lamps[3] = Item.Green;
            var box = new Gift { Kind = Item.Green, Width = 60 };
            board.Gifts.Add(box);
            for (int ms = 0; ms <= 6500; ms += 25)
            {
                box.X = x + speed * ms / 1000;
                var move = brain.Choose(board, ms);
                if (move == null) continue;
                return ms == 50 && x < 250 && move.Column == 1 && ValidMove(board, move)
                    && (x >= 100 || (move.Start.X < 100 && move.End.X > move.Start.X))
                    && move.Duration == 75 && move.Progress(60) == 1;
            }
            return x > 250;
        }

        static bool CheckFlash()
        {
            var brain = new Strategy();
            var board = new Board { Active = true, EdgeFlash = true };
            var gift = new Gift { Kind = Item.Green, X = 22, Width = 44 };
            board.Lamps[0] = Item.Green;
            board.Lamps[6] = Item.Yellow;
            board.Gifts.Add(gift);
            for (int ms = 0; ms < 200; ms += 20)
            {
                gift.X += 3;
                if (brain.Choose(board, ms) != null) return false;
            }
            board.EdgeFlash = false;
            if (brain.Choose(board, 200) != null) return false;
            gift.Kind = Item.Yellow;
            gift.X += 4;
            if (brain.Choose(board, 220) != null) return false;
            gift.X += 6;
            Move move = brain.Choose(board, 260);
            return move != null && move.Column == 2 && move.Kind == Item.Yellow;
        }

        static bool CheckLastLamp()
        {
            // Every chimney wants red. Only one has no other lit lamp.
            for (int last = 0; last < 3; last++)
            {
                var strategy = new Strategy();
                var board = new Board { Active = true };
                for (int col = 0; col < 3; col++)
                {
                    board.Lamps[col * 3 + 2] = Item.Red;
                    if (col != last) board.Lamps[col * 3] = Item.Blue;
                }
                var red = new Gift { Kind = Item.Red, Width = 50, X = 75 };
                board.Gifts.Add(red);
                strategy.Choose(board, 0);
                red.X += 5;
                var move = strategy.Choose(board, 50);
                if (move == null || move.Column != last || !ValidMove(board, move)) return false;
                if (last == 1 && (move.Start.X >= 100 || move.End.X <= move.Start.X)) return false;
            }

            // Red can finish the center immediately, even with another usable
            // color on the belt. A gift past the center can still go left.
            foreach (int x in new[] { 70, 280 })
            {
                var strategy = new Strategy();
                var board = new Board { Active = true };
                board.Lamps[0] = board.Lamps[4] = Item.Red;
                board.Lamps[1] = Item.Blue;
                board.Gifts.Add(new Gift { Kind = Item.Red, Width = 50, X = x });
                if (x < 150) board.Gifts.Add(new Gift { Kind = Item.Blue, Width = 50, X = 220 });
                strategy.Choose(board, 0);
                foreach (var gift in board.Gifts) gift.X += 5;
                var move = strategy.Choose(board, 50);
                if (move == null || move.Lamp != (x < 150 ? 4 : 0) || !ValidMove(board, move)) return false;
            }

            // A green gift in flight must not make the left chimney tie
            // with the right chimney, which visibly has only red left.
            var s = new Strategy();
            var b = new Board { Active = true };
            b.Lamps[0] = b.Lamps[8] = Item.Red;
            b.Lamps[1] = Item.Green;
            var green = new Gift { Kind = Item.Green, Width = 50, X = 100 };
            b.Gifts.Add(green);
            s.Choose(b, 0);
            green.X += 5;
            var first = s.Choose(b, 50);
            if (first == null || first.Lamp != 1) return false;
            s.Sent(first, 125);
            b.Gifts.Clear();
            var box = new Gift { Kind = Item.Red, Width = 50, X = 180 };
            b.Gifts.Add(box);
            s.Choose(b, 140);
            box.X += 5;
            var second = s.Choose(b, 190);
            if (second == null || second.Lamp != 8) return false;
            s.Sent(second, 265);
            b.Gifts.Clear();
            b.Gifts.Add(new Gift { Kind = Item.Red, Width = 50, X = 270 });
            s.Choose(b, 280);
            b.Gifts[0].X += 5;
            var third = s.Choose(b, 330);
            return third != null && third.Lamp == 0;
        }

        static bool CheckStrategy()
        {
            if (!CheckLastLamp()) { Console.Error.WriteLine("Greška u prednosti poslednje lampice."); return false; }
            if (!CheckCenter(20, 88) || !CheckCenter(146, 142) || !CheckCenter(300, 157)
                || !CheckCenter(30, 25) || !CheckCenter(156, 270) || !CheckFlash()) return false;
            var brain = new Strategy();
            var board = new Board { Active = true };
            var blue = new Gift { Kind = Item.Blue, X = 100, Width = 62 };
            board.Gifts.Add(blue);
            board.Lamps[0] = Item.Orange;
            if (brain.Choose(board, 0) != null) return false;
            blue.X += 15;
            if (brain.Choose(board, 140) != null) return false;
            board.Lamps[0] = board.Lamps[6] = Item.Blue;
            if (brain.Choose(board, 160) != null) return false;
            blue.X += 16;
            var first = brain.Choose(board, 300);
            if (first == null || first.Kind != Item.Blue) return false;
            brain.Sent(first, 430);
            blue.X += 32;
            if (brain.Choose(board, 475) != null) return false;
            blue.X += 10;
            if (brain.Choose(board, 580) != null) return false;
            board.Gifts.Remove(blue);
            var other = new Gift { Kind = Item.Blue, X = 280, Width = 62 };
            board.Gifts.Add(other);
            if (brain.Choose(board, 610) != null) return false;
            other.X += 12;
            var second = brain.Choose(board, 740);
            if (second == null || second.Lamp == first.Lamp) return false;
            var can = new Gift { Kind = Item.Can, X = 70, Width = 23 };
            board.Gifts.Add(can);
            brain.Choose(board, 760);
            can.X += 9;
            var third = brain.Choose(board, 860);
            if (third == null || third.Kind != Item.Can) return false;
            board.Active = false;
            return brain.Choose(board, 900) == null;
        }

        static bool CheckPlan()
        {
            var strategy = new Strategy();
            var board = new Board { Active = true };
            board.Lamps[0] = Item.Blue;
            board.Lamps[3] = board.Lamps[6] = Item.Red;
            board.Lamps[4] = board.Lamps[7] = Item.Green;
            board.Lamps[8] = Item.Orange;
            var blue = new Gift { Kind = Item.Blue, X = 20, Width = 40 };
            var red = new Gift { Kind = Item.Red, X = 207, Width = 60 };
            var green = new Gift { Kind = Item.Green, X = 102, Width = 60 };
            board.Gifts.AddRange(new [] { red, green, blue });
            strategy.Choose(board, 0);
            foreach (var g in board.Gifts) g.X += 6;
            var first = strategy.Choose(board, 60);
            if (first == null || first.Column != 0 || strategy.PlanLength != 3 || !ValidMove(board, first)) return false;
            strategy.Sent(first, 135);
            board.Gifts.Remove(blue);
            if (strategy.Choose(board, 184) != null) return false;
            var second = strategy.Choose(board, 185);
            if (second == null || second.Column != 1 || second.Kind != Item.Red) return false;
            // The green box is already moving when a new request replaces a reserved one.
            board.Lamps[0] = Item.Green;
            board.Lamps[4] = board.Lamps[7] = Item.None;
            board.Gifts.Remove(red);
            if (strategy.Choose(board, 200) != null || strategy.Choose(board, 249) != null) return false;
            var changed = strategy.Choose(board, 250);
            if (changed == null || changed.Lamp != 0 || changed.Kind != Item.Green) return false;

            var can = new Gift { Kind = Item.Can, X = 30, Width = 24 };
            board.Gifts.Add(can);
            strategy.Choose(board, 270);
            can.X += 4;
            var click = strategy.Choose(board, 300);
            if (click == null || click.Kind != Item.Can || strategy.PlanLength != 2) return false;
            strategy.Sent(click, 335);
            board.Gifts.Remove(can);
            return strategy.Choose(board, 434) == null && strategy.Choose(board, 435) != null;
        }

        static bool CheckOrdering()
        {
            // Red fits either chimney. Choosing the right one first lets the
            // yellow box complete that chimney before it leaves the belt.
            var s = new Strategy();
            var board = new Board { Active = true };
            board.Lamps[0] = board.Lamps[6] = Item.Red;
            board.Lamps[1] = Item.Blue;
            board.Lamps[7] = Item.Yellow;
            var red = new Gift { Kind = Item.Red, Width = 50, X = 300 };
            var yellow = new Gift { Kind = Item.Yellow, Width = 50, X = 65 };
            board.Gifts.AddRange(new [] { red, yellow });
            s.Choose(board, 0);
            red.X += 5;
            yellow.X += 5;
            var first = s.Choose(board, 50);
            if (first == null || first.Lamp != 6 || s.PlanLength != 2) return false;
            s.Sent(first, 125);
            board.Gifts.Remove(red);
            yellow.X += 13;
            var second = s.Choose(board, 180);
            if (second == null || second.Lamp != 7 || s.PlanLength != 1) return false;
            board.Lamps[7] = Item.Blue;
            return s.Choose(board, 195) == null && s.PlanLength == 0;
        }

        static bool CheckRetry()
        {
            var s = new Strategy();
            var stats = new RoundStats(s);
            var board = new Board { Active = true };
            board.Lamps[0] = Item.Blue;
            var gift = new Gift { Kind = Item.Blue, Width = 55, X = 40 };
            board.Gifts.Add(gift);
            s.Choose(board, 0);
            gift.X += 5;
            var move = s.Choose(board, 50);
            if (move == null) return false;
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                long now = attempt == 1 ? 125 : 380;
                s.Sent(move, now);
                stats.Sent(move, now);
                gift.X += 10;
                if (s.Choose(board, now + 50) != null) return false;
                gift.X += 6;
                if (s.Choose(board, now + 110) != null) return false;
                gift.X += 7;
                move = s.Choose(board, now + 180);
                if (attempt == 1 && move == null) return false;
            }
            return move == null && stats.Throws == 2 && stats.Failed == 2 && stats.Unknown == 0;
        }

        static bool CheckLog()
        {
            string path = Path.GetTempFileName();
            try
            {
                var log = new RunLog(path);
                if (!log.Write("F10 tab=2 cilj=140525")) return false;
                try { throw new InvalidOperationException(""); }
                catch (Exception ex)
                {
                    if (!log.Write("GREŠKA faza=Results", ex)) return false;
                }
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    if (log.Write("Zaključano")) return false;
                if (!log.Write("STOP Esc")) return false;
                string records = File.ReadAllText(path);
                return records.Contains("F10 tab=2 cilj=140525") && records.Contains("GREŠKA faza=Results") &&
                    records.Contains("InvalidOperationException (0x") && records.Contains("bez poruke") &&
                    records.Contains("CheckLog") && records.Contains("STOP Esc") && !records.Contains("Zaključano");
            }
            finally { File.Delete(path); }
        }

        static bool CheckHistory()
        {
            string path = Path.GetTempFileName();
            try
            {
                var history = new History(path);
                var a = new RoundStats(new Strategy());
                a.Observe(11234, 0);
                a.Observe(11234, 50);
                history.Save(a, 75);
                var b = new RoundStats(new Strategy());
                b.Observe(1234, 0);
                b.Observe(1234, 50);
                history.Save(b, 75);
                history.Save(b, 900);
                var loaded = new History(path);
                return !loaded.Error && !history.Error && loaded.Count == 2 && loaded.Best == 11234 &&
                    loaded.Average == 6234 && loaded.Last < 0 && File.ReadAllLines(path).Length == 4;
            }
            finally { File.Delete(path); }
        }

        // Hand-marked releases in the older bot video. Test scoring against the
        // recorded throws, separately from the new strategy's proposed moves.
        static readonly HashSet<int> RecordedThrows = new HashSet<int> {
            216,226,240,276,310,509,562,624,650,702,730,769,817,871,916,930,950,1166,1205,1224,
            1242,1278,1296,1331,1349,1367,1385,1430,1446,1477,1518,1526,1572,1580,1588,1624,
            1705,1802,1845,1922
        };

        static Pixels Crop(Pixels frame, Rectangle box)
        {
            var crop = new Pixels(box.Width, box.Height);
            for (int y = 0; y < box.Height; y++)
                Array.Copy(frame.RGB, (box.Top + y) * frame.Width + box.Left, crop.RGB, y * box.Width, box.Width);
            return crop;
        }

        // Boundary fixtures use digit samples from the supplied ranking screen.
        // Only in-memory test pixels change. The same menu reader handles both.
        static bool CheckTarget(Pixels p, string number, MenuAction expected)
        {
            var copy = new Pixels(p.Width, p.Height);
            Array.Copy(p.RGB, copy.RGB, p.RGB.Length);
            int cx = 773, cy = 168;
            for (int y = 341; y <= 360; y++)
            for (int x = 200; x <= 281; x++)
                copy.RGB[(y + cy) * p.Width + cx + x] = p.At(cx + 205, cy + 342);

            // Glyph origins for 0..9 in the four rows of this frame.
            int[] sourceX = { 260, 251, 239, 268, 260, 251, 230, 230, 92, 268 };
            int[] sourceY = { 266, 345, 266, 266, 345, 306, 345, 266, 266, 345 };
            for (int k = 0; k < number.Length; k++)
            {
                int digit = number[number.Length - k - 1] - '0';
                int dest = 268 - (int)Math.Round(8.5 * k) - (k >= 3 ? 4 : 0);
                for (int y = 0; y < 10; y++)
                for (int x = 0; x < 8; x++)
                    copy.RGB[(cy + 345 + y) * p.Width + cx + dest + x] =
                        p.At(cx + sourceX[digit] + x, cy + sourceY[digit] + y);
            }
            for (int y = 353; y <= 358; y++)
            for (int x = 247; x <= 249; x++)
                copy.RGB[(cy + y) * p.Width + cx + x] = p.At(cx + x, cy + y);
            var loop = new RoundLoop(true);
            var area = Crop(copy, new Rectangle(cx, cy, 360, 635));
            if (loop.Read(area, 0).Action != MenuAction.None || loop.Read(area, 110).Action != MenuAction.None)
                return false;
            var result = loop.Read(area, 340);
            Console.WriteLine("Test {0} -> {1}", number, result.Action);
            if (result.Action != expected || result.Digits != number.Length) return false;
            if (number.Length == 0) return true;

            // F10 with no accessible text, but a stable score at the end of play.
            int score = int.Parse(number);
            var stats = new RoundStats(new Strategy());
            stats.Observe(score, 450);
            if (stats.FinalPoints(480) >= 0) return false;
            stats.Observe(score, 480);
            if (stats.FinalPoints(900) >= 0) return false;
            loop.Change(Phase.Results, 500);
            Func<Menu, int> read = m => Duel.ResultScore(stats.FinalPoints(500), m.Digits, -1, false);
            if (loop.Read(area, 500, read).Action != MenuAction.None ||
                loop.Read(area, 650, read).Action != MenuAction.None) return false;
            result = loop.Read(area, 810, read);
            var game = new Duel();
            if (result.Points != score || game.Wins(score) != (expected == MenuAction.Goal)) return false;
            if (score == 111950 && !CheckUnavailableText(area)) return false;
            if (score == 99999 && !CheckSwitch(new Duel(95000), score)) return false;
            if (score == 134176)
            {
                var fromSecond = new Duel(130000, 1);
                int actual = Duel.ResultScore(126865, result.Digits, score, true);
                if (new Duel(140000).Wins(actual) || actual != score || !CheckSwitch(fromSecond, actual) ||
                    fromSecond.Active != 0 || fromSecond.Goal != 134177) return false;
            }
            return !game.Wins(score) || CheckSwitch(game, result.Points);
        }

        // Reproduce the F10 log: a valid HUD score, then a cached property
        // throwing UIA_E_ELEMENTNOTAVAILABLE while reading the ranking.
        static bool CheckUnavailableText(Pixels area)
        {
            var loop = new RoundLoop(true);
            var game = new Duel(20000);
            bool stale = false;
            Func<Menu, int> read = menu =>
            {
                string text;
                if (!ScoreAccess.TryRead<string>(() =>
                {
                    if (stale) throw new COMException("", unchecked((int)0x80040201));
                    return "111,950";
                }, out text)) return -1;
                return Duel.ParseScore(text, menu.Digits);
            };
            if (loop.Read(area, 0, m => Duel.ResultScore(111950, m.Digits, -1, false)).Action != MenuAction.None)
                return false;
            stale = true;
            if (loop.Read(area, 95, read).Action != MenuAction.None ||
                loop.Read(area, 240, read).Action != MenuAction.None) return false;
            stale = false;
            if (loop.Read(area, 340, read).Action != MenuAction.None ||
                loop.Read(area, 500, read).Action != MenuAction.None || game.Active != 0 || game.Goal != 20000)
                return false;
            Menu confirmed = loop.Read(area, 650, read);
            if (confirmed.Points != 111950 || !CheckSwitch(game, confirmed.Points) ||
                game.Active != 1 || game.Goal != 111951) return false;
            try
            {
                int unused;
                ScoreAccess.TryRead<int>(() => { throw new COMException("other", unchecked((int)0x80004005)); },
                    out unused);
                return false;
            }
            catch (COMException ex) { return ex.HResult == unchecked((int)0x80004005); }
        }

        static bool CheckSwitch(Duel game, int score)
        {
            int original = game.Active, other = game.Other, goal = game.Goal;
            game.BeginSwitch(score);
            return game.CheckSwitch(original, 0) == TabStep.Select &&
                game.CheckSwitch(other, 120) == TabStep.Wait && game.Active == original && game.Goal == goal &&
                game.CheckSwitch(other, 360) == TabStep.Confirmed && game.Active == other &&
                game.Goal == score + 1 && !game.Wins(score) && game.Wins(score + 1);
        }

        static bool CheckSwitchDelays()
        {
            var game = new Duel();
            game.BeginSwitch(113482);
            if (game.CheckSwitch(0, 0) != TabStep.Select || game.CheckSwitch(0, 900) != TabStep.Wait ||
                game.CheckSwitch(-1, 1200) != TabStep.Wait || game.CheckSwitch(0, 1400) != TabStep.Retry ||
                game.CheckSwitch(1, 1500) != TabStep.Wait || game.CheckSwitch(-1, 1650) != TabStep.Wait ||
                game.CheckSwitch(1, 1800) != TabStep.Wait || game.Active != 0 || game.Goal != 100000 ||
                game.CheckSwitch(1, 2050) != TabStep.Confirmed || game.Active != 1 || game.Goal != 113483)
                return false;
            if (game.Wins(69704) || game.Wins(113482) || !CheckSwitch(game, 143190)) return false;
            game.BeginSwitch(150000);
            return game.CheckSwitch(0, 0) == TabStep.Select && game.CheckSwitch(0, 1200) == TabStep.Retry &&
                game.CheckSwitch(0, 2400) == TabStep.Click && game.CheckSwitch(0, 4000) == TabStep.Wait &&
                game.CheckSwitch(0, 6000) == TabStep.Failed && game.Active == 0 && game.Goal == 143191;
        }

        static bool CheckDuel(Pixels screen)
        {
            var game = new Duel();
            if (game.Active != 0 || game.Wins(99999) || !game.Wins(100000) || !CheckSwitchDelays()) return false;
            if (Duel.ParseGoal("85.000") != 85000 || Duel.ParseGoal("134,176") != 134176 ||
                Duel.ParseGoal("1") != 1 || Duel.ParseGoal("999999999") != Duel.MaxGoal ||
                Duel.ParseGoal("0") >= 0 || Duel.ParseGoal("-100") >= 0 || Duel.ParseGoal("12.34") >= 0 ||
                Duel.ParseGoal("1000000000") >= 0 || Duel.ParseGoal("") >= 0 ||
                Duel.ParseScore("107,092", 6) != 107092 || Duel.ParseScore("107092", 6) != 107092 ||
                Duel.ParseScore("113.482", 6) != 113482 || Duel.ParseScore("143\u00a0190", 6) != 143190 ||
                Duel.ParseScore("1.107,092", 7) >= 0 || Duel.ResultScore(113482, 5, -1, false) >= 0 ||
                Duel.ResultScore(-1, 6, -1, false) >= 0 || Duel.ResultScore(113482, 6, 110482, false) >= 0 ||
                Duel.ParseScore("107,092", 5) >= 0 || Duel.ParseScore("1,07,092", 6) >= 0 ||
                Duel.ParseScore("20. Ti", 6) >= 0 || Duel.ParseScore("", 0) >= 0) return false;
            if (!CheckSwitch(game, 100000) || !CheckSwitch(game, 107093)) return false;
            for (int i = 0; i < 1000; i++)
            {
                if (!CheckSwitch(game, 107094 + i) || game.Active != (i + 1) % 2) return false;
            }
            var loop = new RoundLoop(true);
            var image = Crop(screen, Menus.Results(screen).Area);
            int score = 64149;
            Func<Menu,int> read = menu => Duel.ParseScore(score.ToString(), menu.Digits);
            if (loop.Read(image, 0, read).Action != MenuAction.None ||
                loop.Read(image, 150, read).Action != MenuAction.None) return false;
            score = 64200;
            if (loop.Read(image, 300, read).Action != MenuAction.None) return false;
            score = -1;
            if (loop.Read(image, 460, read).Action != MenuAction.None) return false;
            score = 64149;
            if (loop.Read(image, 600, read).Action != MenuAction.None ||
                loop.Read(image, 750, read).Action != MenuAction.None) return false;
            var last = loop.Read(image, 900, read);
            return last.Points == 64149 && last.Action == MenuAction.Again;
        }

        static int CheckLoop(string path)
        {
            var info = new ProcessStartInfo("ffmpeg.exe", "-v error -i \"" + Path.GetFullPath(path) +
                "\" -an -vf fps=10,scale=1458:854 -pix_fmt bgra -f rawvideo -");
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            info.CreateNoWindow = true;
            var p = new Pixels(1458, 854);
            var bytes = new byte[p.RGB.Length * 4];
            var loop = new RoundLoop(true);
            var area = Rectangle.Empty;
            bool boundary = false, active = false, countdown = false;
            int n = 0, clicks = 0, errors = 0;
            using (var proc = Process.Start(info))
            {
                while (Next(proc.StandardOutput.BaseStream, bytes))
                {
                    Buffer.BlockCopy(bytes, 0, p.RGB, 0, bytes.Length);
                    long now = n++ * 100L;
                    if (now == 0)
                    {
                        area = Menus.Results(p).Area;
                        bool duel = !area.IsEmpty && CheckDuel(p);
                        Console.WriteLine("F10, kašnjenje, ponovni pokušaj, prekid i 1000 potvrđenih prelaza: {0}", duel);
                        boundary = duel && CheckTarget(p, "99999", MenuAction.Again) &&
                            CheckTarget(p, "100000", MenuAction.Goal) &&
                            CheckTarget(p, "111111", MenuAction.Goal) &&
                            CheckTarget(p, "111950", MenuAction.Goal) &&
                            CheckTarget(p, "113482", MenuAction.Goal) &&
                            CheckTarget(p, "134176", MenuAction.Goal) &&
                            CheckTarget(p, "143190", MenuAction.Goal) &&
                            CheckTarget(p, "", MenuAction.None);
                    }
                    if (area.IsEmpty) { errors++; continue; }
                    if (loop.State == Phase.Results)
                    {
                        Menu menu = loop.Read(Crop(p, area), now);
                        if (menu.Action == MenuAction.None) continue;
                        Point target = menu.Button;
                        target.Offset(area.Location);
                        if (menu.Action != MenuAction.Again || menu.Digits != 5 ||
                            !new Rectangle(922, 684, 62, 17).Contains(target)) errors++;
                        clicks++;
                        loop.Change(Phase.Loading, now);
                    }
                    else if (loop.State == Phase.Loading)
                    {
                        var next = Locator.Find(p);
                        if (next.IsEmpty) continue;
                        area = next;
                        loop.Change(Phase.Playing, now);
                        countdown = !new Vision(area).Read(p).Active;
                    }
                    else if (new Vision(area).Read(p).Active) active = true;
                }
                proc.WaitForExit();
                if (proc.ExitCode != 0) return 2;
            }
            Console.WriteLine("Igraj opet {0}, odbrojavanje {1}, aktivna tabla {2}, greške {3}.", clicks, countdown, active, errors);
            return boundary && active && countdown && clicks == 1 && loop.Round == 1 && errors == 0 ? 0 : 1;
        }

        // Recording 170026, 30 fps. The old app shows the target in the
        // sidebar. Each of these launches is followed by a 200 point loss.
        // Negative X means a vertical shot at the center from the far left.
        static readonly Dictionary<int, int> BadLaunches = new Dictionary<int, int>
        {
            {763, 24}, {1017, 24}, {1882, 363}, {2275, -29},
            {2547, -21}, {2637, -25}, {2738, 25}, {3454, 364}
        };

        static int CheckAim(string path)
        {
            var info = new ProcessStartInfo("ffmpeg.exe", "-v error -i \"" + Path.GetFullPath(path) +
                "\" -an -vf crop=360:635:773:158:exact=1 -pix_fmt bgra -f rawvideo -");
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            info.CreateNoWindow = true;
            var p = new Pixels(360, 635);
            var vision = new Vision(new Rectangle(0, 0, p.Width, p.Height));
            var bytes = new byte[p.RGB.Length * 4];
            var brain = new Strategy();
            long busy = -1;
            int n = 0, penalties = 0, previous = -1, errors = 0, early = 0;
            var checkedShots = new HashSet<int>();
            var cans = new HashSet<int>();
            int[] moves = new int[4];
            using (var proc = Process.Start(info))
            {
                while (Next(proc.StandardOutput.BaseStream, bytes))
                {
                    Buffer.BlockCopy(bytes, 0, p.RGB, 0, bytes.Length);
                    var board = vision.Read(p);
                    if (n == 1753) brain = new Strategy();
                    if (board.Active && board.Score >= 0 && previous - board.Score == 200) penalties++;
                    previous = board.Active ? board.Score : -1;
                    if ((n == 1456 && board.Score != 41637) || (n == 3510 && board.Score != 96029)) errors++;
                    long ms = n * 1000L / 30;
                    var move = ms >= busy ? brain.Choose(board, ms) : null;
                    int x;
                    if (BadLaunches.TryGetValue(n, out x))
                    {
                        var box = board.Gifts.Find(g => Math.Abs(g.X - Math.Abs(x)) <= 6);
                        if (x > 0)
                        {
                            if (box != null && board.Obscured(box)) checkedShots.Add(n);
                            Console.WriteLine("Kadar {0}, bljesak, zaštićeno {1}.", n, checkedShots.Contains(n));
                        }
                        else if (box == null || box.Kind != Item.Red) errors++;
                    }
                    if (move != null)
                    {
                        if (!ValidMove(board, move) || board.Gifts.Exists(g => board.Obscured(g) &&
                            Math.Abs(g.X - move.Start.X) <= 20 && g.Kind == move.Kind)) errors++;
                        if (move.Column == 1 && move.Start.X < 150) early++;
                        // Check a window, since a better plan can shift the time
                        // of a gesture relative to the one in the recording.
                        foreach (var shot in BadLaunches)
                        {
                            if (n < shot.Key - 4 || n > shot.Key + 3) continue;
                            if (shot.Value < 0 && move.Column == 1 && move.Start.X < 80 && move.Kind == Item.Red &&
                                move.End.X > move.Start.X && move.End.Y < move.Start.Y)
                            {
                                checkedShots.Add(shot.Key);
                                Console.WriteLine("Kadar {0}, sredina ukoso {1} -> {2}.", n, move.Start, move.End);
                            }
                            if (shot.Value > 0 && move.Kind != Item.Can &&
                                Math.Abs(shot.Value - move.Start.X) < 40) errors++;
                        }
                        moves[move.Column + 1]++;
                        if (move.Kind == Item.Can) cans.Add(n < 1753 ? move.TrackId : -move.TrackId);
                        busy = ms + move.Duration;
                        brain.Sent(move, busy);
                    }
                    n++;
                }
                proc.WaitForExit();
                if (proc.ExitCode != 0) return 2;
            }
            Console.WriteLine("Kazne na snimku {0}, provereno {1}/{2}, greške u odlukama {3}.",
                penalties, checkedShots.Count, BadLaunches.Count, errors);
            Console.WriteLine("Predlozi levo {0}, sredina {1}, desno {2}, limenke {3}, rano ka sredini {4}.",
                moves[1], moves[2], moves[3], cans.Count, early);
            return penalties == 8 && checkedShots.Count == BadLaunches.Count && errors == 0 &&
                cans.Count == 7 && early >= 3 && moves[1] > 0 && moves[2] > early && moves[3] > 0 ? 0 : 1;
        }

        static bool Next(Stream src, byte[] buffer)
        {
            for (int offset = 0; offset < buffer.Length; )
            {
                int read = src.Read(buffer, offset, buffer.Length - offset);
                if (read == 0) return false;
                offset += read;
            }
            return true;
        }
        static int Main(string[] args)
        {
            if (Array.IndexOf(args, "--check-log") >= 0)
            {
                bool ok = CheckLog();
                Console.WriteLine("Log, prazna greška, trag poziva, zaključan fajl i nastavak upisa: {0}", ok);
                return ok ? 0 : 1;
            }
            if (args.Length == 0 || !File.Exists(args[0]))
            {
                Console.Error.WriteLine("Prosledi putanju do MP4 snimka.");
                return 2;
            }
            if (Array.IndexOf(args, "--check-loop") >= 0) return CheckLoop(args[0]);
            if (Array.IndexOf(args, "--check-aim") >= 0)
            {
                if (!CheckStrategy() || !CheckPlan() || !CheckOrdering() || !CheckRetry()) return 1;
                return CheckAim(args[0]);
            }
            bool bot = Array.IndexOf(args, "--check-bot") >= 0;
            bool check = bot || Array.IndexOf(args, "--check") >= 0;
            var references = bot ? BotFrames : Expected;
            int fps = bot || !check ? 30 : 15;
            int width = bot ? 1382 : 1342;
            if (args.Length > 1 && args[1] != "--check" && args[1] != "--check-bot" &&
                (!int.TryParse(args[1], out width) || width < 640 || width > 3840))
            {
                Console.Error.WriteLine("Širina mora biti između 640 i 3840.");
                return 2;
            }
            int height = (int)Math.Round(width * (bot ? 826.0 / 1382 : 800.0 / 1342));
            var info = new ProcessStartInfo("ffmpeg.exe", "-v error -i \"" + Path.GetFullPath(args[0]) +
                "\" -an -vf fps=" + fps + ",scale=" + width + ":" + height + " -pix_fmt bgra -f rawvideo -");
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            info.CreateNoWindow = true;
            var pixels = new Pixels(width, height);
            var bytes = new byte[width * height * 4];
            int n = 0, active = 0, found = 0, tries = 0, passed = 0, wrong = 0, outside = 0;
            int first = bot ? 197 : 221, last = bot ? 1953 : 889;
            bool lastOrange = false;
            bool sawNext = false, sawResult = false;
            if (!CheckStrategy()) { Console.Error.WriteLine("Greška u izboru poteza."); return 1; }
            if (!CheckPlan() || !CheckOrdering()) { Console.Error.WriteLine("Greška u planiranju."); return 1; }
            if (!CheckRetry()) { Console.Error.WriteLine("Greška u ponavljanju."); return 1; }
            if (!CheckHistory()) { Console.Error.WriteLine("Greška u istoriji."); return 1; }
            var area = Rectangle.Empty;
            var strategy = new Strategy();
            int[] moves = new int[4];
            long busyUntil = -1;
            var canIds = new HashSet<int>();
            var stats = new RoundStats(new Strategy());
            var simulation = new RoundStats(strategy);
            bool endCard = false;
            using (var process = Process.Start(info))
            {
                while (Next(process.StandardOutput.BaseStream, bytes))
                {
                    Buffer.BlockCopy(bytes, 0, pixels.RGB, 0, bytes.Length);
                    if (check && n == (bot ? 0 : 65 * fps))
                    {
                        var menu = Menus.Results(pixels);
                        sawResult = menu.Action == MenuAction.Again && menu.Digits == 5;
                    }
                    if (n % fps == 0 || area.IsEmpty)
                    {
                        Rectangle located = Locator.Find(pixels);
                        if (!located.IsEmpty) area = located;
                        if (n % fps == 0 && (!check || (n >= first && n <= last)))
                        {
                            tries++;
                            if (!located.IsEmpty && (!bot || Math.Abs(located.Width * 1382.0 / width - 360) < 5))
                                found++;
                        }
                    }
                    if (!area.IsEmpty)
                    {
                        var board = new Vision(area).Read(pixels);
                        if (check && n == (bot ? 69 * fps : 61 * fps + 7))
                            sawNext = Menus.Next(Crop(pixels, area)).Action == MenuAction.Next;
                        if (board.Active) active++;
                        string expected;
                        if (check && references.TryGetValue(n, out expected))
                        {
                            string actual = Describe(board);
                            if (actual == expected) passed++;
                            else Console.Error.WriteLine("Kadar {0}: {1} != {2}", n, actual, expected);
                        }
                        long ms = n * 1000L / fps;
                        if (bot && RecordedThrows.Contains(n))
                            stats.Sent(new Move(new Gift { Kind = Item.Blue }, 0, 0, n), ms);
                        if (n >= first && ms <= last * 1000L / fps + 445)
                        {
                            stats.Observe(board.Score, ms);
                            if (ms > last * 1000L / fps + 380 && board.Dimmed) endCard = true;
                        }
                        Move choice = ms < busyUntil ? null : strategy.Choose(board, ms);
                        if (!ValidMove(board, choice)) wrong++;
                        if (choice != null)
                        {
                            if (check && (n < first || n > last)) outside++;
                            if (bot && n >= 1890 && n <= 1913 && choice.Column == 2 && choice.Kind == Item.Orange)
                                lastOrange = true;
                            moves[choice.Column + 1]++;
                            if (choice.Kind == Item.Can) canIds.Add(choice.TrackId);
                            Console.WriteLine("{0,6:F2}  {1,-15} {2,-7} x={3} -> {4}", n / (double)fps,
                                Describe(board), choice.Kind, choice.Start.X, choice.Column < 0 ? "klik" : (choice.Column + 1).ToString());
                            busyUntil = ms + choice.Duration;
                            strategy.Sent(choice, busyUntil);
                        }
                    }
                    n++;
                }
                process.WaitForExit();
                if (process.ExitCode != 0) return 2;
            }
            Console.WriteLine("Kadrova {0}, aktivnih {1}, tabla {2}/{3}, neispravnih odluka {4}.", n, active, found, tries, wrong);
            if (check)
            {
                Console.WriteLine("Boje {0}/{1}. Poteza van runde {2}. Limenke {3}, klikova {4}.", passed, references.Count, outside, canIds.Count, moves[0]);
                Console.WriteLine("Dalje {0}, Igraj opet {1}.", sawNext, sawResult);
                int points = stats.FinalPoints(last * 1000L / fps);
                Console.WriteLine("Kraj {0}, poena {1}, pogodaka {2}, grešaka {3}, nepotvrđenih {4}, preuzetih limenki {5}.",
                    endCard, points, stats.Hits, stats.Wrong, stats.Unknown, simulation.Cans);
                if (!endCard || points != (bot ? 56395 : 10189)) return 1;
                if (bot && (stats.Hits != 36 || stats.Wrong != 3 || stats.Unknown != 1 || simulation.Cans != 4)) return 1;
                if (!sawNext || !sawResult) return 1;
                if (passed != references.Count || outside != 0 || found != tries || moves[1] == 0 || moves[3] == 0) return 1;
                if (active != last - first + 1 || moves[2] == 0) return 1;
                if (bot ? (!lastOrange || canIds.Count != 4 || moves[0] != 4) : canIds.Count != 2) return 1;
                if (moves[0] > canIds.Count * 2) return 1;
            }
            return active > 0 && wrong == 0 ? 0 : 1;
        }
    }
}
