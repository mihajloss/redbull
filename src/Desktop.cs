using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Pokloni
{
    static class Desktop
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point where);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct KeyboardInput
        {
            public ushort Key, Scan;
            public uint Flags, Time;
            public UIntPtr Extra;
            // The native INPUT union also contains MOUSEINPUT, eight bytes larger.
            public uint Padding1, Padding2;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Input
        {
            public uint Type;
            public KeyboardInput Keyboard;
            public Input(Keys key, bool release)
            {
                Type = 1;
                Keyboard = new KeyboardInput { Key = (ushort)key, Flags = release ? 2u : 0u };
            }
        }

        public static bool SelectTab(IntPtr window, int number)
        {
            if (number != 1 && number != 2) return false;
            Keys digit = number == 1 ? Keys.D1 : Keys.D2;
            var keys = new[] { new Input(Keys.ControlKey, false), new Input(digit, false),
                new Input(digit, true), new Input(Keys.ControlKey, true) };
            if (GetForegroundWindow() != window || Down(Keys.ControlKey) || Down(Keys.ShiftKey) ||
                Down(Keys.Menu) || Down(Keys.LWin) || Down(Keys.RWin) || Down(digit) || Down(Keys.Escape))
                return false;
            int size = Marshal.SizeOf(typeof(Input));
            uint sent = SendInput(4, keys, size);
            if (sent > 0 && sent < 4)
                SendInput(2, new[] { keys[2], keys[3] }, size);
            return sent == 4;
        }

        public static bool Down(Keys key) { return GetAsyncKeyState((int)key) < 0; }
        public static bool Owned(Point p, IntPtr window)
        {
            return window != IntPtr.Zero && GetAncestor(WindowFromPoint(p), 2) == window;
        }

        public static Rectangle Locate(Screen screen, bool allowResults, out bool onResults)
        {
            onResults = false;
            var bounds = screen.Bounds;
            using (var capture = new Capture(bounds))
            {
                Pixels p = capture.Read();
                var rect = Locator.Find(p);
                if (allowResults && rect.IsEmpty)
                {
                    Menu result = Menus.Results(p);
                    if (result.Action != MenuAction.None)
                    {
                        rect = Rectangle.Intersect(new Rectangle(Point.Empty, bounds.Size), result.Area);
                        onResults = !rect.IsEmpty;
                    }
                }
                if (!rect.IsEmpty) rect.Offset(bounds.Location);
                return rect;
            }
        }

        public static bool Position(Point p)
        {
            if (!SetCursorPos(p.X, p.Y)) return false;
            Point actual = Cursor.Position;
            return Math.Abs(actual.X - p.X) <= 2 && Math.Abs(actual.Y - p.Y) <= 2;
        }

        public static void Left(bool pressed)
        {
            mouse_event(pressed ? 2u : 4u, 0, 0, 0, UIntPtr.Zero);
        }
    }

    sealed class Capture : IDisposable
    {
        readonly Bitmap bitmap;
        readonly Rectangle area;
        readonly Pixels pixels;
        public Capture(Rectangle area)
        {
            this.area = area;
            bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            pixels = new Pixels(area.Width, area.Height);
        }
        public Pixels Read()
        {
            using (Graphics g = Graphics.FromImage(bitmap))
                g.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);
            pixels.Load(bitmap);
            return pixels;
        }
        public void Dispose() { bitmap.Dispose(); }
    }

    // All state changes are made by the UI thread. The timer advances the gesture
    // one step at a time so the stop hotkey and window-close can always release the mouse.
    sealed class Session : IDisposable
    {
        public readonly bool Preview;
        public Rectangle Area { get; private set; }
        public RoundLoop Loop { get; private set; }
        public Board Board { get; private set; }
        public Move Suggestion { get; private set; }
        public RoundStats Stats { get; private set; }
        public int Planned { get { return strategy.PlanLength; } }
        GameTabs tabs;
        int requestedGoal;
        public Duel Duel { get { return tabs == null ? null : tabs.Game; } }
        Menu lastTutorial;
        int tutorialSteps;
        readonly History history;
        readonly RunLog log;
        string lastReading;
        int replayScore = -1;
        readonly IntPtr window;
        Capture capture;
        Vision vision;
        Strategy strategy;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long lastActive, pressedAt, boardSince, nextScan;
        bool recorded;
        Point from, to;
        bool pressed;
        MenuAction menuPress;

        public Session(bool preview, Rectangle area, IntPtr foreground, bool repeat, bool onResults, History history, RunLog log,
            GameTabs tabs = null, bool tutorial = false)
        {
            this.tabs = tabs;
            this.history = history;
            this.log = log;
            Preview = preview;
            window = foreground;
            if (repeat && !preview) Loop = new RoundLoop(onResults);
            if (tutorial) Loop.Change(Phase.Arriving, 0);
            SetArea(area, 0);
            Trace("POČETAK");
        }

        // Use only in-memory state, including when a Chrome call just failed.
        public string LogContext
        {
            get
            {
                string mode = Preview ? "F7" : Loop == null ? "F8" : Duel == null ? "F9" : "F10";
                string context = mode + " runda=" + (Loop == null ? 1 : Loop.Round) +
                    " faza=" + (Loop == null ? Phase.Playing : Loop.State);
                if (Duel != null) context += " tab=" + (Duel.Active + 1) + " cilj=" + Duel.Goal;
                if (requestedGoal > 0) context += " zahtev=F10 prag=" + requestedGoal;
                if (Stats.Points >= 0) context += " tabla=" + Stats.Points;
                if (menuPress != MenuAction.None) context += " dugme=" + menuPress;
                return context;
            }
        }

        void Trace(string message, Exception error = null)
        {
            log.Write(LogContext + " | " + message, error);
        }

        void Change(Phase phase, long now)
        {
            Phase previous = Loop.State;
            Loop.Change(phase, now);
            lastReading = null;
            replayScore = -1;
            Trace("PRELAZ iz=" + previous);
        }

        public void EnableRepeat()
        {
            if (!Preview && Loop == null)
            {
                Loop = new RoundLoop(false);
                Trace("Uključeno ponavljanje");
            }
        }

        public void EnableDuel(int initialGoal)
        {
            // Complete any in-flight mouse gesture before querying Chrome.
            requestedGoal = initialGoal;
        }

        void SetArea(Rectangle area, long now)
        {
            var replacement = new Capture(area);
            if (capture != null) capture.Dispose();
            Area = area;
            capture = replacement;
            vision = new Vision(new Rectangle(Point.Empty, Area.Size));
            strategy = new Strategy();
            Stats = new RoundStats(strategy);
            recorded = false;
            lastActive = -1;
            boardSince = now;
            Suggestion = null;
            Board = null;
        }

        void FinishRound()
        {
            if (Preview || recorded || lastActive < 0) return;
            recorded = true;
            history.Save(Stats, lastActive);
            Trace("KRAJ RUNDE poeni=" + Stats.FinalPoints(lastActive) + " bacanja=" + Stats.Throws +
                " pogoci=" + Stats.Hits + (history.Error ? " greška upisa statistika.csv" : ""));
        }

        static bool ManualInput()
        {
            return Desktop.Down(Keys.LButton) || Desktop.Down(Keys.RButton) ||
                Desktop.Down(Keys.ControlKey) || Desktop.Down(Keys.Menu) || Desktop.Down(Keys.ShiftKey);
        }

        int ReadScore(Menu menu)
        {
            string source;
            int score = tabs.ReadScore(Area, menu, lastActive < 0 ? -1 : Stats.FinalPoints(lastActive), out source);
            string reading = "OČITAVANJE poeni=" + score + " cifara=" + menu.Digits + " izvor=" + source;
            if (reading != lastReading) Trace(reading);
            lastReading = reading;
            return score;
        }

        bool CanSwitch()
        {
            return !ManualInput() && !Desktop.Down(Keys.Escape) && Desktop.GetForegroundWindow() == window &&
                Area.Contains(Cursor.Position) && Desktop.Owned(Cursor.Position, window);
        }

        string SwitchTab(long now)
        {
            nextScan = now + 120;
            int selected = tabs.SelectedIndex();
            TabStep step = Duel.CheckSwitch(selected, now - Loop.Since);
            if (step != TabStep.Wait)
                Trace("PROMENA TABA korak=" + step + " Chrome=" + (selected < 0 ? "?" : (selected + 1).ToString()) +
                    " trajanjeMs=" + (now - Loop.Since));
            if (step == TabStep.Failed)
                return "Chrome nije potvrdio prelazak na tab " + (Duel.Other + 1) + ". Proveri oba taba igre.";
            if (step == TabStep.Wait) return null;
            if (step == TabStep.Confirmed)
            {
                Change(Phase.Arriving, now);
                nextScan = now + 500;
                tutorialSteps = 0;
                lastTutorial = new Menu();
                return null;
            }

            const string interrupted = "Promena taba je prekinuta.";
            if (!CanSwitch()) return interrupted;
            if (step == TabStep.Select)
            {
                int shortcut = tabs.OtherShortcut();
                if (!CanSwitch()) return interrupted;
                if (shortcut != 0)
                {
                    bool sent = Desktop.SelectTab(window, shortcut);
                    Trace("Ctrl+" + shortcut + (sent ? " poslato" : " nije poslato"));
                    if (sent) return null;
                }
            }
            Point button;
            if (step != TabStep.Click || !tabs.TryTabPoint(out button) || !Desktop.Owned(button, window))
            {
                if (tabs.SelectedIndex() == Duel.Active && CanSwitch())
                {
                    try { tabs.SelectOther(); Trace("UI Automation Select poslat"); }
                    catch (InvalidOperationException ex) { Trace("Chrome je odbio Select", ex); }
                }
                return null;
            }

            // Chrome ignored Select. Verify the target again after moving the
            // pointer, then restore it to the game before the next timer tick.
            Point previous = Cursor.Position;
            if (!CanSwitch() || !Desktop.Position(button)) return interrupted;
            try
            {
                Point current;
                if (tabs.SelectedIndex() != Duel.Active || !tabs.TryTabPoint(out current) || current != button)
                    return null;
                if (ManualInput() || Desktop.Down(Keys.Escape) || Cursor.Position != button ||
                    !Desktop.Owned(button, window) || Desktop.GetForegroundWindow() != window) return interrupted;
                Desktop.Left(true);
                Desktop.Left(false);
            }
            finally
            {
                if (Cursor.Position == button) Desktop.Position(previous);
            }
            Trace("Klik na tab " + (Duel.Other + 1));
            return null;
        }

        string Arrive(long now)
        {
            nextScan = now + 220;
            if (!tabs.IsActive()) return null;
            var screen = Screen.FromRectangle(Area);
            bool result;
            Rectangle area = Desktop.Locate(screen, true, out result);
            if (!area.IsEmpty)
            {
                if (!area.Contains(Cursor.Position) || !Desktop.Owned(Cursor.Position, window))
                    return "Postavi obe igre na isto mesto u prozoru.";
                SetArea(area, now);
                Change(result ? Phase.Results : Phase.Playing, now);
                return null;
            }
            var intro = tabs.Tutorial(screen.Bounds);
            bool stable = intro.Action != MenuAction.None && intro.Action == lastTutorial.Action &&
                intro.Button == lastTutorial.Button;
            lastTutorial = intro;
            if (!stable) return null;
            if (tutorialSteps >= 6) return "Ne mogu da prođem kroz uputstvo.";
            if (!intro.Area.Contains(Cursor.Position)) return "Proveri položaj igre u oba taba.";
            if (Area != intro.Area) SetArea(intro.Area, now);
            return PressMenu(intro.Action, intro.Button, clock.ElapsedMilliseconds);
        }

        string AdvanceRound(long now)
        {
            if (now - Loop.Since > 16000)
                return Loop.State == Phase.Loading ? "Nova tabla se nije pojavila." :
                    Loop.State == Phase.Arriving ? "Tab je aktivan, ali ne vidim igru, rezultat ili uputstvo." :
                    Loop.State == Phase.Results && tabs != null ? "Ne mogu da pročitam poene iz plavog reda „Ti“." :
                    "Ne mogu da potvrdim rezultat ili dugme. Proveri ekran.";
            if (now < nextScan) return null;
            if (Loop.State == Phase.Switching) return SwitchTab(now);
            if (Loop.State == Phase.Arriving) return Arrive(now);
            if (tabs != null && !tabs.IsActive()) return "Promenjen je tab igre.";
            if (Loop.State == Phase.Loading)
            {
                nextScan = now + 350;
                bool unused;
                var area = Desktop.Locate(Screen.FromRectangle(Area), false, out unused);
                if (area.IsEmpty) return null;
                if (!area.Contains(Cursor.Position) || Math.Abs(area.Width - Area.Width) > Area.Width / 6 ||
                    !Desktop.Owned(Cursor.Position, window)) return "Promenjen je položaj igre.";
                SetArea(area, now);
                Change(Phase.Playing, now);
                return null;
            }

            nextScan = now + 85;
            Menu menu = tabs == null ? Loop.Read(capture.Read(), now) : Loop.Read(capture.Read(), now, ReadScore);
            if (menu.Action == MenuAction.None) return null;
            FinishRound();
            if (tabs != null && menu.Digits > 0)
            {
                if (Duel.Wins(menu.Points))
                {
                    Trace("ODLUKA poeni=" + menu.Points + " prelazak na tab " + (Duel.Other + 1));
                    Duel.BeginSwitch(menu.Points);
                    long start = clock.ElapsedMilliseconds;
                    Change(Phase.Switching, start);
                    return SwitchTab(start);
                }
                // A six-digit score can still be below or tied with the other tab.
                if (replayScore != menu.Points)
                {
                    replayScore = menu.Points;
                    Trace("ODLUKA poeni=" + menu.Points + " igraj opet u istom tabu");
                }
                menu.Action = MenuAction.Again;
                // Reading Chrome's text can take longer than the click deadline.
                // Recheck the button on a fresh frame before starting a replay.
                now = clock.ElapsedMilliseconds;
                Menu fresh = Menus.Results(capture.Read());
                if (fresh.Digits != menu.Digits || fresh.ScoreY != menu.ScoreY || fresh.Button != menu.Button)
                    return null;
            }
            if (menu.Action == MenuAction.Goal) return "Cilj dostignut u F9. Za dva taba pokreni F10 iznad rezultata.";
            Point button = menu.Button;
            button.Offset(Area.Location);
            return PressMenu(menu.Action, button, now);
        }

        string PressMenu(MenuAction action, Point button, long now)
        {
            if (tabs != null && !tabs.IsActive()) return "Promenjen je tab igre.";
            if (ManualInput() || Desktop.Down(Keys.Escape)) return "Ponavljanje je prekinuto.";
            if (!Area.Contains(button) || !Desktop.Owned(button, window) || Desktop.GetForegroundWindow() != window)
                return "Dugme je prekriveno.";
            if (clock.ElapsedMilliseconds - now > 100) return null;
            if (!Desktop.Position(button) || Desktop.Down(Keys.Escape) ||
                !Desktop.Owned(button, window) || Desktop.GetForegroundWindow() != window)
                return "Klik je prekinut.";
            pressedAt = clock.ElapsedMilliseconds;
            menuPress = action;
            pressed = true;
            Desktop.Left(true);
            return null;
        }

        public string Tick()
        {
            if (Desktop.Down(Keys.Escape)) return "Zaustavljeno tasterom Esc.";
            if (Desktop.GetForegroundWindow() != window) return "Promenjen je aktivni prozor.";
            long now = clock.ElapsedMilliseconds;
            if (!Preview && !Area.Contains(Cursor.Position)) return "Miš je izašao iz igre.";
            if (pressed)
            {
                long elapsed = now - pressedAt;
                if (elapsed > 280) return "Potez prekinut zbog kašnjenja.";
                if (menuPress != MenuAction.None)
                {
                    if (elapsed >= 45)
                    {
                        Release();
                        bool intro = menuPress == MenuAction.Tutorial;
                        if (intro) { tutorialSteps++; lastTutorial = new Menu(); }
                        Change(intro ? Phase.Arriving : menuPress == MenuAction.Next ? Phase.Results : Phase.Loading, now);
                        menuPress = MenuAction.None;
                        nextScan = now + (intro ? 850 : 450);
                    }
                    return null;
                }
                if (from != to)
                {
                    double f = Suggestion.Progress(elapsed);
                    Point next = new Point((int)Math.Round(from.X + (to.X - from.X) * f),
                        (int)Math.Round(from.Y + (to.Y - from.Y) * f));
                    if (!Desktop.Owned(next, window) || !Desktop.Position(next)) return "Potez prekinut.";
                }
                if (elapsed >= Suggestion.Duration)
                {
                    Release();
                    strategy.Sent(Suggestion, now);
                    Stats.Sent(Suggestion, now);
                }
                return null;
            }

            if (requestedGoal != 0)
            {
                tabs = new GameTabs(window, requestedGoal);
                requestedGoal = 0;
                EnableRepeat();
                if (Loop.State != Phase.Playing) Change(Loop.State, clock.ElapsedMilliseconds);
                Trace("Uključen F10");
                return null;
            }
            if (Loop != null && Loop.State != Phase.Playing) return AdvanceRound(now);
            Board = vision.Read(capture.Read());
            if (Board.Active || lastActive >= 0) Stats.Observe(Board.Score, now);
            Move choice = strategy.Choose(Board, now);
            if (!Board.Active)
            {
                Suggestion = null;
                if (lastActive < 0 && now - boardSince > 9000) return "Igra nije počela. Probaj ponovo.";
                if (lastActive >= 0 && now - lastActive > 380)
                {
                    if (Board.Dimmed) FinishRound();
                    if (Loop == null) return "Tabla više nije aktivna.";
                    Change(Phase.EndCard, now);
                }
                return null;
            }
            lastActive = now;
            Suggestion = choice;
            if (Preview || choice == null) return null;
            if (tabs != null && !tabs.IsActive()) return "Promenjen je tab igre.";
            if (ManualInput()) return "Otkriven je ručni unos.";
            from = Pokloni.Board.Map(Area, choice.Start.X, choice.Start.Y);
            to = Pokloni.Board.Map(Area, choice.End.X, choice.End.Y);
            if (!Area.Contains(from) || !Area.Contains(to) || !Desktop.Owned(from, window)
                || !Desktop.Owned(to, window) || Desktop.GetForegroundWindow() != window)
                return "Prozor igre je prekriven.";
            if (clock.ElapsedMilliseconds - now > 55) return null;
            if (!Desktop.Position(from) || Desktop.Down(Keys.Escape)
                || Desktop.GetForegroundWindow() != window) return "Potez prekinut.";
            pressed = true;
            pressedAt = clock.ElapsedMilliseconds;
            Desktop.Left(true);
            return null;
        }

        void Release()
        {
            if (pressed) Desktop.Left(false);
            pressed = false;
        }

        public void Dispose()
        {
            Release();
            capture.Dispose();
        }
    }
}
