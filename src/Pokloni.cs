using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.9.2.0")]

namespace Pokloni
{
    sealed class Dashboard : Form
    {
        sealed class BoardView : Panel
        {
            public BoardView() { DoubleBuffered = true; }
        }

        const string GameUrl = "https://www.redbull.com/rs-sr/cartoons/proleces-kroz-praznike#igraj";
        static readonly Color Ink = Color.FromArgb(235, 242, 252);
        static readonly Color Muted = Color.FromArgb(172, 190, 213);
        static readonly Color Accent = Color.FromArgb(97, 232, 187);
        static readonly Color[] Palette = { Color.FromArgb(50, 65, 87), Color.DeepSkyBlue,
            Color.FromArgb(255, 65, 96), Color.LightGreen, Color.DarkOrange, Color.Gold, Color.White };
        static readonly string[] Names = { "", "Plavi", "Crveni", "Zeleni", "Narandžasti", "Žuti", "Limenka" };
        static readonly string[] Columns = { "levo", "sredina", "desno" };
        readonly Timer timer = new Timer { Interval = 15 };
        readonly Timer retryKeys = new Timer { Interval = 1500 };
        readonly Label status, note, stats, results, totals;
        readonly TextBox threshold;
        readonly RunLog log = new RunLog(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pokloni.log"));
        readonly string goalPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "prag-f10.txt");
        int savedGoal = Duel.DefaultGoal;
        readonly History history = new History(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "statistika.csv"));
        readonly Panel view;
        readonly Stopwatch refresh = Stopwatch.StartNew();
        Session session;
        bool previewKey, playKey, repeatKey, duelKey;

        [STAThread]
        static void Main()
        {
            Desktop.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Dashboard());
        }

        public Dashboard()
        {
            Text = "Pokloni 1.9.2";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(Screen.PrimaryScreen.WorkingArea.Left + 16, Screen.PrimaryScreen.WorkingArea.Top + 34);
            ClientSize = new Size(320, 619);
            BackColor = Color.FromArgb(14, 23, 39);
            ForeColor = Ink;
            LabelAt("Pokloni", 16, 12, 160, 37, 22, Ink, true);
            var link = new LinkLabel { Text = "Otvori igru ↗", Bounds = new Rectangle(179, 18, 122, 26),
                LinkColor = Accent, ActiveLinkColor = Ink, VisitedLinkColor = Accent,
                Font = new Font("Segoe UI", 14, GraphicsUnit.Pixel), TextAlign = ContentAlignment.MiddleRight };
            link.LinkClicked += delegate
            {
                try { Process.Start(new ProcessStartInfo(GameUrl) { UseShellExecute = true }); }
                catch { note.Text = "Ne mogu da otvorim pregledač."; }
            };
            Controls.Add(link);
            LabelAt("Postavi miš na tablu ili rezultat.\nZa F10 otvori dva taba igre u Chrome-u.", 16, 53, 294, 45, 14, Muted, false);
            string[] keys = { "F7", "F8", "F9", "F10", "Esc" };
            string[] actions = { "Provera bez pomeranja miša", "Odigraj jednu rundu", "Jedan tab do 100.000 poena", "Dva taba naizmenično", "Zaustavi" };
            for (int i = 0; i < keys.Length; i++)
            {
                Label key = LabelAt(keys[i], 18, 101 + i * 29, 44, 25, 14, Accent, true);
                key.TextAlign = ContentAlignment.MiddleCenter;
                key.BackColor = Color.FromArgb(34, 50, 71);
                LabelAt(actions[i], 72, 101 + i * 29, 240, 25, 14, Ink, false);
            }
            LabelAt("Početni prag za F10", 18, 253, 155, 28, 14, Ink, true);
            LoadGoal();
            threshold = new TextBox { Bounds = new Rectangle(177, 254, 125, 28), TextAlign = HorizontalAlignment.Right,
                BackColor = Color.FromArgb(34, 50, 71), ForeColor = Accent, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel), MaxLength = 16,
                AccessibleName = "Početni prag za F10", Text = savedGoal.ToString("N0") };
            threshold.Leave += delegate { SaveGoal(); };
            Controls.Add(threshold);
            status = LabelAt("SPREMNO", 16, 292, 295, 24, 14, Accent, true);
            view = new BoardView { Bounds = new Rectangle(18, 323, 284, 129), BackColor = Color.FromArgb(23, 36, 56) };
            view.Paint += DrawBoard;
            Controls.Add(view);
            note = LabelAt("Čekam da uključiš proveru ili igru.", 16, 458, 293, 48, 14, Ink, false);
            stats = LabelAt("", 16, 509, 295, 23, 14, Muted, false);
            results = LabelAt("", 16, 532, 295, 23, 13, Muted, false);
            totals = LabelAt("", 16, 561, 295, 45, 14, Accent, true);
            UpdateStats();
            timer.Tick += delegate { RunTick(); };
            retryKeys.Tick += delegate { RegisterKeys(); };
        }

        void LoadGoal()
        {
            try
            {
                if (!File.Exists(goalPath)) return;
                int value = Duel.ParseGoal(File.ReadAllText(goalPath));
                if (value > 0) savedGoal = value;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        int SaveGoal()
        {
            int value = Duel.ParseGoal(threshold.Text);
            threshold.ForeColor = value > 0 ? Accent : Color.Gold;
            if (value < 1)
            {
                note.Text = "Unesi početni prag za F10 od 1 do 999.999.999 poena.";
                return -1;
            }
            threshold.Text = value.ToString("N0");
            if (value != savedGoal)
            {
                try
                {
                    File.WriteAllText(goalPath, value.ToString());
                    savedGoal = value;
                }
                catch (IOException) { note.Text = "Ne mogu da sačuvam prag u prag-f10.txt."; }
                catch (UnauthorizedAccessException) { note.Text = "Nemam dozvolu da sačuvam prag."; }
            }
            return value;
        }

        Label LabelAt(string text, int x, int y, int w, int h, int size, Color color, bool bold)
        {
            var label = new Label { Text = text, Bounds = new Rectangle(x, y, w, h), ForeColor = color,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel) };
            Controls.Add(label);
            return label;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!log.Write("OTVORENO " + Text + " pragF10=" + savedGoal))
                note.Text = "Ne mogu da pišem u pokloni.log. Proveri da li je fajl zaključan.";
            RegisterKeys();
        }

        void RegisterKeys()
        {
            if (!previewKey) previewKey = Desktop.RegisterHotKey(Handle, 7, 0x4000, (uint)Keys.F7);
            if (!playKey) playKey = Desktop.RegisterHotKey(Handle, 8, 0x4000, (uint)Keys.F8);
            if (!repeatKey) repeatKey = Desktop.RegisterHotKey(Handle, 9, 0x4000, (uint)Keys.F9);
            if (!duelKey) duelKey = Desktop.RegisterHotKey(Handle, 10, 0x4000, (uint)Keys.F10);
            bool wasBusy = retryKeys.Enabled;
            retryKeys.Enabled = !playKey || !previewKey || !repeatKey || !duelKey;
            if (session != null || wasBusy == retryKeys.Enabled) return;
            status.Text = retryKeys.Enabled ? "ZAUZET TASTER " +
                (!duelKey ? "F10" : !repeatKey ? "F9" : !playKey ? "F8" : "F7") : "SPREMNO";
            status.ForeColor = retryKeys.Enabled ? Color.Gold : Accent;
            log.Write(status.Text);
            note.Text = retryKeys.Enabled ? "Zatvori staru verziju ili program koji koristi taster. Pokušaću ponovo." :
                "Tasteri su spremni. Za dva taba pokreni F10.";
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SaveGoal();
            Stop("Zatvoreno.");
            if (previewKey) Desktop.UnregisterHotKey(Handle, 7);
            if (playKey) Desktop.UnregisterHotKey(Handle, 8);
            if (repeatKey) Desktop.UnregisterHotKey(Handle, 9);
            if (duelKey) Desktop.UnregisterHotKey(Handle, 10);
            timer.Dispose();
            retryKeys.Dispose();
            base.OnFormClosed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0312)
            {
                try
                {
                    int key = message.WParam.ToInt32();
                    log.Write("TASTER F" + key);
                    bool preview = key == 7;
                    if (key == 10 && session != null && session.Duel == null && !session.Preview)
                    {
                        int goal = SaveGoal();
                        if (goal > 0) session.EnableDuel(goal);
                    }
                    else if (key == 9 && session != null && !session.Preview && session.Loop == null)
                    {
                        session.EnableRepeat();
                        Render();
                    }
                    else if (session != null && (preview == session.Preview || !session.Preview))
                        Stop("Zaustavljeno.");
                    else Start(preview, key == 9, key == 10);
                }
                catch (Exception ex) { Stop("Obrada tastera", ex); }
                return;
            }
            base.WndProc(ref message);
        }

        void Start(bool preview, bool repeat, bool dual)
        {
            if (session != null) Stop("Promena režima.");
            var foreground = Desktop.GetForegroundWindow();
            Point cursor = Cursor.Position;
            Screen screen = Screen.FromPoint(cursor);
            int goal = dual ? SaveGoal() : 0;
            if (goal < 0) { log.Write("F10 neispravan prag"); return; }
            if (dual) log.Write("F10 tražim tabove prag=" + goal);
            GameTabs tabs = dual && foreground != Handle ? new GameTabs(foreground, goal) : null;
            bool tutorial = false;
            repeat = repeat || dual;
            bool onResults;
            Rectangle rect = Desktop.Locate(screen, repeat, out onResults);
            if (tabs != null && rect.IsEmpty)
            {
                rect = tabs.Tutorial(screen.Bounds).Area;
                tutorial = onResults = !rect.IsEmpty;
            }
            if (rect.IsEmpty || !rect.Contains(cursor) || foreground == Handle || !Desktop.Owned(cursor, foreground))
            {
                Stop(dual ? "Postavi miš na igru ili red „Ti“ u prvom tabu pa pritisni F10." :
                    repeat ? "Postavi miš na tablu ili iznad svog rezultata pa pritisni F9." :
                    "Prikaži celu tablu, klikni u igru i ostavi miš iznad nje. Pokušaj ponovo.");
                System.Media.SystemSounds.Beep.Play();
                return;
            }
            var work = screen.WorkingArea;
            if (WindowState == FormWindowState.Normal && work.Height >= Height &&
                Math.Max(rect.Left - work.Left, work.Right - rect.Right) >= Width + 14)
            {
                int x = rect.Left - work.Left >= Width + 14 ? work.Left + 8 : work.Right - Width - 8;
                Location = new Point(x, work.Top + Math.Min(32, work.Height - Height));
                TopMost = true;
            }
            session = new Session(preview, rect, foreground, repeat, onResults, history, log, tabs, tutorial);
            status.ForeColor = preview ? Color.Gold : Accent;
            timer.Start();
            Render();
        }

        void Stop(string reason, Exception error = null)
        {
            timer.Stop();
            string context = "";
            if (session != null)
            {
                session.Dispose();
                context = session.LogContext + " | ";
                UpdateStats();
                session = null;
            }
            bool written = log.Write(context + (error == null ? "STOP " : "GREŠKA ") + reason, error);
            TopMost = false;
            threshold.ReadOnly = false;
            bool goal = error == null && reason.StartsWith("Cilj dostignut");
            status.Text = error != null ? "GREŠKA" : goal ? "F9   •   CILJ DOSTIGNUT" : "ZAUSTAVLJENO";
            status.ForeColor = goal ? Accent : Muted;
            note.Text = error == null ? reason : RunLog.Describe(error);
            if (!written) note.Text = "Upis u pokloni.log nije uspeo. " + note.Text;
            else if (error != null) status.Text = "GREŠKA   •   VIDI pokloni.log";
            view.Invalidate();
        }

        void RunTick()
        {
            if (session == null) return;
            try
            {
                string reason = session.Tick();
                if (reason != null) Stop(reason);
                else if (refresh.ElapsedMilliseconds >= 66) Render();
            }
            catch (Exception ex) { Stop("Obrada runde", ex); }
        }

        void UpdateStats()
        {
            string last = history.Last < 0 ? "—" : history.Last.ToString("N0");
            totals.Text = (history.Error ? "Greška pri pristupu statistika.csv" : "Poslednja runda   " + last) +
                "\n" + (history.Count == 0 ? "Rekord   —      •      Prosek   —" :
                "Rekord   " + history.Best.ToString("N0") + "     •     Prosek   " + history.Average.ToString("N0"));
            totals.ForeColor = history.Error ? Color.Gold : Accent;
            if (session == null) return;
            RoundStats round = session.Stats;
            stats.Text = (session.Loop == null || session.Loop.Round == 0 ? "" : "Runda " + session.Loop.Round + "   •   ") +
                "Poeni " + (round.Points < 0 ? "—" : round.Points.ToString("N0")) + "   •   Limenke " + round.Cans;
            results.Text = session.Preview ? "Planirani potezi   " + session.Planned :
                "Bacanja " + round.Throws + "   •   Pogoci " + round.Hits + "   •   Greške " + round.Wrong;
        }

        void Render()
        {
            var move = session.Suggestion;
            threshold.ReadOnly = session.Duel != null;
            status.Text = session.Duel != null ?
                "F10   •   TAB " + (session.Duel.Active + 1) + "   •   CILJ " + session.Duel.Goal.ToString("N0") :
                session.Preview ? "F7   •   PROVERA BEZ KLIKOVA" :
                session.Loop != null ? "F9   •   JEDAN TAB   •   CILJ 100.000" : "F8   •   JEDNA RUNDA";
            if (session.Loop != null && session.Loop.State == Phase.Switching)
                note.Text = "Čekam da Chrome aktivira tab " + (session.Duel.Other + 1) + "…";
            else if (session.Loop != null && session.Loop.State == Phase.Arriving) note.Text = "Proveravam tab i tražim igru…";
            else if (session.Loop != null && session.Loop.State == Phase.EndCard) note.Text = "Čekam dugme „Dalje“…";
            else if (session.Loop != null && session.Loop.State == Phase.Results) note.Text = "Proveravam rezultat u redu „Ti“…";
            else if (session.Loop != null && session.Loop.State == Phase.Loading) note.Text = "Čekam novu tablu…";
            else if (session.Board == null || !session.Board.Active) note.Text = "Čekam početak runde…";
            else if (move == null) note.Text = "Pratim traku i čekam poklapanje.";
            else if (move.Kind == Item.Can) note.Text = "Klik na limenku";
            else note.Text = Names[(int)move.Kind] + " poklon  →  " + Columns[move.Column];
            UpdateStats();
            view.Invalidate();
            refresh.Restart();
        }

        void DrawBoard(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Board board = session == null ? null : session.Board;
            for (int i = 0; i < 9; i++)
            {
                Color color = board == null ? Palette[0] : Palette[(int)board.Lamps[i]];
                using (var brush = new SolidBrush(color))
                    g.FillEllipse(brush, 19 + i / 3 * 94 + i % 3 * 22, 17, 14, 14);
            }
            using (var line = new Pen(Palette[0], 2)) g.DrawLine(line, 8, 111, 276, 111);
            if (board == null) return;
            foreach (var gift in board.Gifts)
            {
                int x = gift.X * 268 / 400 + 8;
                using (var brush = new SolidBrush(board.Obscured(gift) ? Muted : Palette[(int)gift.Kind]))
                {
                    if (gift.Kind == Item.Can) g.FillRectangle(brush, x - 4, 83, 9, 23);
                    else
                    {
                        g.FillRectangle(brush, x - 11, 87, 23, 19);
                        g.FillRectangle(brush, x - 13, 82, 27, 4);
                        using (var tape = new Pen(view.BackColor, 3)) g.DrawLine(tape, x, 82, x, 106);
                    }
                }
            }
            var move = session.Suggestion;
            if (move == null) return;
            using (var arrow = new Pen(Accent, 2))
            {
                int x = move.Start.X * 268 / 400 + 8;
                if (move.Column < 0) g.DrawEllipse(arrow, x - 15, 78, 30, 32);
                else
                {
                    arrow.EndCap = LineCap.ArrowAnchor;
                    g.DrawLine(arrow, x, 77, 47 + move.Column * 94, 38);
                }
            }
        }
    }
}
