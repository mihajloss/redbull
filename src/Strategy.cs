using System;
using System.Collections.Generic;
using System.Drawing;

namespace Pokloni
{
    class Move
    {
        public readonly int Lamp, TrackId;
        public int Column { get { return Lamp < 0 ? -1 : Lamp / 3; } }
        public readonly Item Kind;
        public readonly Point Start, End;
        public const int SwipeMs = 75, ClickMs = 35, SwipePause = 50, ClickPause = 100;
        public int Duration { get { return Kind == Item.Can ? ClickMs : SwipeMs; } }
        public int Cooldown { get { return Kind == Item.Can ? ClickPause : SwipePause; } }
        const double InputDelay = 0.022;

        // The middle can be targeted from the left, but not after the box
        // has passed its lane. Include belt travel until mouse-up.
        static double BeltTravel(double speed)
        {
            return speed * (SwipeMs + 15) / 1000.0;
        }

        public static bool CenterReachable(double x, double speed)
        {
            double down = x + speed * InputDelay;
            return down >= 20 && down + BeltTravel(speed) <= 250;
        }

        public Move(Gift gift, int lamp, double speed, int trackId)
        {
            Kind = gift.Kind;
            Lamp = lamp;
            TrackId = trackId;
            int x = gift.X + (int)Math.Round(speed * InputDelay);
            // Grip a little farther inside the board at the very edge, to
            // leave room for a diagonal without moving off the gift.
            if (Column == 0 && x < 65) x += 9;
            if (Column == 2 && x > 335) x -= 9;
            Start = new Point(x, gift.Y);
            if (Column < 0) End = Start;
            else if (Column == 1)
            {
                // A vertical swipe from the left lands left, while dragging
                // all the way to x=200 can overshoot into the right chimney.
                // Taper the diagonal as the box approaches the middle lane.
                const double centerPull = 0.25;
                int dx = x < 150 ? (int)Math.Round((200 - x - BeltTravel(speed)) * centerPull) : 0;
                End = new Point(x + dx, 394);
            }
            else
            {
                int endX = Column == 0 ? Math.Max(6, x - 305) : Math.Min(393, x + 305);
                int rise = Math.Min(173, 2 * Math.Abs(x - endX));
                End = new Point(endX, gift.Y - rise);
            }
        }

        public double Progress(long elapsed)
        {
            // Reach the destination before the mouse-up tick.
            return Math.Min(1, Math.Max(0, (elapsed - 6.0) / (SwipeMs - 21)));
        }
    }

    class Strategy
    {
        class Track
        {
            public int Id, FirstX, X, Attempts, Lamp, SeenAfter, ReleaseX;
            public long First, Last, Released, ClearSince = -1;
            public Item Kind;
            public double Speed;
            public bool Sent;
            public Gift Visible;
        }

        readonly List<Track> tracks = new List<Track>();
        readonly List<Track> candidates = new List<Track>();
        readonly Item[] colors = new Item[9], reserved = new Item[9];
        readonly int[] singleByColor = new int[(int)Item.Can + 1];
        readonly long[] since = new long[9], until = new long[9];
        readonly int[] owner = new int[9];
        long ready, lastActive = -1;
        int nextId;
        double speed = 100;
        public event Action<int> MissedPickup;
        public event Action CollectedCan;
        public int PlanLength { get; private set; }

        public void Sent(Move move, long now)
        {
            if (move.Lamp >= 0)
            {
                int i = move.Lamp;
                until[i] = now + 1480;
                reserved[i] = move.Kind;
                owner[i] = move.TrackId;
            }
            ready = now + move.Cooldown;
            foreach (var t in tracks)
            {
                if (t.Id != move.TrackId) continue;
                t.Sent = true;
                t.Attempts++;
                t.Lamp = move.Lamp;
                t.Released = now;
                t.ReleaseX = t.X;
                t.SeenAfter = 0;
                break;
            }
        }

        Track Observe(Gift gift, long now)
        {
            Track match = null;
            double distance = 46;
            foreach (var t in tracks)
            {
                if (t.Kind != gift.Kind || t.Last == now || gift.X < t.X - 9) continue;
                double error = Math.Abs(gift.X - t.X - t.Speed * (now - t.Last) / 1000);
                if (error < distance) { distance = error; match = t; }
            }
            if (match == null)
            {
                match = new Track { Id = ++nextId, Kind = gift.Kind, FirstX = gift.X, First = now, Speed = speed };
                tracks.Add(match);
            }
            // A track may survive a brief occlusion. Its color still needs
            // fresh consecutive observations before the next throw.
            if (match.Last != lastActive) match.ClearSince = -1;
            match.Visible = gift;
            match.X = gift.X;
            match.Last = now;
            long elapsed = now - match.First;
            if (elapsed >= 60)
            {
                double v = 1000.0 * (gift.X - match.FirstX) / elapsed;
                if (v > 5 && v < 360)
                {
                    match.Speed = v;
                    speed = 0.75 * speed + 0.25 * v;
                }
            }
            // An image lingering for a frame is normal. Only a box that keeps
            // moving down the belt after release can be picked up again.
            if (match.Sent && ++match.SeenAfter >= 3 && now - match.Released >= 180 &&
                gift.X >= match.ReleaseX + 4)
            {
                int i = match.Lamp;
                if (i >= 0 && owner[i] == match.Id) until[i] = 0;
                match.Sent = false;
                if (MissedPickup != null) MissedPickup(match.Id);
            }
            return match;
        }

        // Rebuild a short plan every capture. Never commit a future gesture
        // until the corresponding gift and request have been seen again.
        struct Plan
        {
            public int Count, Finished, Lamp, Index;
            public double Urgency;
        }

        Plan Search(int depth, int taken, int lamps, int delay)
        {
            Plan best = new Plan();
            if (depth == 4) return best;
            int priority = 4;
            for (int k = 0; k < candidates.Count; k++)
            {
                if ((taken & (1 << k)) != 0) continue;
                Track t = candidates[k];
                bool can = t.Kind == Item.Can;
                double x = t.X + t.Speed * delay / 1000.0;
                if (x > (can ? 375 : 365)) continue;
                // A lone middle lamp takes priority as soon as the gift is visible.
                int preferred = singleByColor[(int)t.Kind] & lamps;
                const int middle = 7 << 3;
                bool centerReachable = Move.CenterReachable(x, t.Speed);
                if (!centerReachable) preferred &= ~middle;
                for (int col = can ? -1 : 0; col < (can ? 0 : 3); col++)
                {
                    if (col == 1 && !centerReachable) continue;
                    int lamp = -1, count = 0;
                    if (!can)
                    {
                        for (int i = col * 3; i < col * 3 + 3; i++)
                        {
                            if ((lamps & (1 << i)) == 0) continue;
                            count++;
                            if (colors[i] == t.Kind && lastActive - since[i] >= 50) lamp = i;
                        }
                        if (lamp < 0 || (preferred != 0 && (preferred & (1 << lamp)) == 0)) continue;
                    }
                    if (count > priority) continue;
                    int remaining = can ? lamps : lamps & ~(1 << lamp);
                    Plan next = Search(depth + 1, taken | (1 << k), remaining,
                        delay + (can ? Move.ClickMs + Move.ClickPause : Move.SwipeMs + Move.SwipePause));
                    var plan = new Plan { Index = k, Lamp = lamp, Count = next.Count + 1,
                        Finished = next.Finished + (count == 1 ? 1 : 0),
                        Urgency = x + next.Urgency * 0.5 };
                    if (count < priority || plan.Finished > best.Finished ||
                        (plan.Finished == best.Finished && (plan.Count > best.Count ||
                        (plan.Count == best.Count && plan.Urgency > best.Urgency))))
                    {
                        priority = count;
                        best = plan;
                    }
                }
            }
            return best;
        }

        public Move Choose(Board board, long now)
        {
            PlanLength = 0;
            if (!board.Active)
            {
                if (now - lastActive > 120) Array.Clear(colors, 0, colors.Length);
                return null;
            }
            for (int i = tracks.Count - 1; i >= 0; i--)
            {
                var track = tracks[i];
                if (now - track.Last <= 240) continue;
                if (track.Kind == Item.Can && track.Sent && track.X < 360 && CollectedCan != null)
                    CollectedCan();
                tracks.RemoveAt(i);
            }
            candidates.Clear();
            foreach (var gift in board.Gifts)
            {
                var t = Observe(gift, now);
                if (board.Obscured(gift))
                {
                    t.ClearSince = -1;
                    continue;
                }
                if (t.ClearSince < 0) t.ClearSince = now;
                if (t.Sent || t.Attempts >= 2 || now - t.ClearSince < 30 || gift.X - t.FirstX < 1) continue;
                if (gift.Kind == Item.Can)
                {
                    if (gift.X < 24 || gift.X > 375) continue;
                }
                else if (gift.Width < 40 || gift.X < 20 || gift.X > 365) continue;
                candidates.Add(t);
            }
            lastActive = now;
            int lamps = 0;
            for (int i = 0; i < colors.Length; i++)
            {
                if (colors[i] != board.Lamps[i])
                {
                    colors[i] = board.Lamps[i];
                    since[i] = now;
                }
                if (now < until[i] && colors[i] != reserved[i] && now - since[i] >= 50 &&
                    (colors[i] != Item.None || until[i] - now < 700)) until[i] = 0;
                if (now >= until[i] && colors[i] != Item.None) lamps |= 1 << i;
            }
            // Count visible lamps before excluding gifts in flight. Search
            // intersects these targets with the still unclaimed lamps.
            Array.Clear(singleByColor, 0, singleByColor.Length);
            for (int start = 0; start < colors.Length; start += 3)
            {
                int only = -1;
                for (int i = start; i < start + 3; i++)
                {
                    if (colors[i] == Item.None) continue;
                    if (only >= 0) { only = -1; break; }
                    only = i;
                }
                if (only >= 0) singleByColor[(int)colors[only]] |= 1 << only;
            }
            Plan best = Search(0, 0, lamps, 0);
            PlanLength = best.Count;
            if (now < ready || best.Count == 0) return null;
            Track first = candidates[best.Index];
            return new Move(first.Visible, best.Lamp, first.Speed, first.Id);
        }
    }
}
