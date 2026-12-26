using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Pokloni
{
    // Keep references to two real tab controls, even if other tabs are reordered.
    sealed class GameTabs
    {
        const string Title = "Prolećeš kroz praznike?";
        readonly AutomationElement root;
        readonly AutomationElement[] tabs = new AutomationElement[2];
        readonly SelectionItemPattern[] selection = new SelectionItemPattern[2];
        public readonly Duel Game;

        static bool IsGame(AutomationElement tab)
        {
            string name = tab.Current.Name.Trim();
            return name == Title || name.StartsWith(Title + " - ", StringComparison.Ordinal) ||
                name.StartsWith(Title + " – ", StringComparison.Ordinal);
        }

        AutomationElementCollection Find(ControlType type)
        {
            return root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, type));
        }

        public GameTabs(IntPtr window, int initialGoal)
        {
            root = AutomationElement.FromHandle(window);
            int count = 0;
            foreach (AutomationElement tab in Find(ControlType.TabItem))
            {
                if (!IsGame(tab)) continue;
                object pattern;
                if (count >= 2 || !tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                    throw new InvalidOperationException("Potrebna su tačno dva taba igre u istom prozoru.");
                tabs[count] = tab;
                selection[count++] = (SelectionItemPattern)pattern;
            }
            int active = count == 2 ? SelectedIndex() : -1;
            if (active < 0)
                throw new InvalidOperationException("Otvori dva taba igre u istom prozoru i izaberi jedan.");
            Game = new Duel(initialGoal, active);
        }

        public bool IsActive()
        {
            return selection[Game.Active].Current.IsSelected && IsGame(tabs[Game.Active]);
        }

        public int SelectedIndex()
        {
            if (!IsGame(tabs[0]) || !IsGame(tabs[1]))
                throw new InvalidOperationException("Proveri da li su oba taba igre i dalje otvorena.");
            bool first = selection[0].Current.IsSelected;
            bool second = selection[1].Current.IsSelected;
            return first == second ? -1 : first ? 0 : 1;
        }

        public void SelectOther()
        {
            selection[Game.Other].Select();
        }

        // Use Chrome's absolute shortcuts only for a verified two-tab strip.
        // Re-read the order so a drag between rounds cannot redirect a shortcut.
        public int OtherShortcut()
        {
            var strip = Find(ControlType.TabItem);
            if (strip.Count != 2 || SelectedIndex() != Game.Active) return 0;
            for (int i = 0; i < 2; i++)
                if (Automation.Compare(strip[i], tabs[Game.Other]) &&
                    Automation.Compare(strip[1 - i], tabs[Game.Active])) return i + 1;
            return 0;
        }

        // Use the center of the original tab only if hit testing returns that
        // exact control. Never click the close button, another tab or a popup.
        public bool TryTabPoint(out Point point)
        {
            point = Point.Empty;
            AutomationElement tab = tabs[Game.Other];
            var rect = tab.Current.BoundingRectangle;
            if (rect.IsEmpty || rect.Width < 64 || rect.Height < 12 || tab.Current.IsOffscreen ||
                !tab.Current.IsEnabled) return false;
            point = new Point((int)(rect.Left + rect.Width / 2), (int)(rect.Top + rect.Height / 2));
            return Automation.Compare(tab, AutomationElement.FromPoint(new System.Windows.Point(point.X, point.Y)));
        }

        // The score must be on the same line as Ti, inside the highlighted
        // row independently detected by the menu reader, with matching digits.
        public int ReadScore(Rectangle area, Menu menu, int finalPoints, out string source)
        {
            source = "neaktivan tab";
            if (!IsActive()) return -1;
            double center = area.Left + menu.Area.Left + menu.Area.Width * 0.5;
            double scale = menu.Area.Width / 400.0;
            double row = area.Top + menu.ScoreY;
            bool player = false;
            int points = -1;
            var cache = new CacheRequest();
            cache.Add(AutomationElement.NameProperty);
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.IsOffscreenProperty);
            // Returning -1 discards the current sample. RoundLoop will require
            // three fresh readings, within the usual results timeout.
            source = "0x80040201 privremeno nedostupan tekst, ponavljam očitavanje";
            AutomationElementCollection items;
            using (cache.Activate())
            {
                if (!ScoreAccess.TryRead(() => Find(ControlType.Text), out items)) return -1;
            }
            int skipped = 0;
            foreach (AutomationElement item in items)
            {
                System.Windows.Rect bounds;
                if (!ScoreAccess.TryRead(() => item.Cached.BoundingRectangle, out bounds))
                {
                    skipped++;
                    continue;
                }
                // Filter unrelated browser text before touching IsOffscreen.
                if (bounds.IsEmpty ||
                    Math.Abs(bounds.Top + 0.5 * bounds.Height - row) > 9 * scale) continue;
                if (bounds.Left < center - 126 * scale || bounds.Right > center + 119 * scale) continue;
                if (bounds.Right >= center && bounds.Right < center + 96 * scale) continue;
                string name;
                if (!ScoreAccess.TryRead(() => item.Cached.IsOffscreen ? null : item.Cached.Name, out name))
                    return -1;
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (bounds.Right < center && Regex.IsMatch(name, @"^\s*(?:[0-9]+\.\s*)?Ti\s*$"))
                    player = true;
                if (bounds.Right < center + 96 * scale) continue;
                int number = Duel.ParseScore(name, menu.Digits);
                if (number < 0) continue;
                if (points >= 0 && points != number)
                {
                    source = "više različitih rezultata u redu";
                    return -1;
                }
                points = number;
            }
            if (skipped > 0 && (!player || points < 0)) return -1;
            int score = Duel.ResultScore(finalPoints, menu.Digits, points, player);
            source = player && points >= 0 ? "red Ti" : score >= 0 ? "tabla" : "nepotvrđeno";
            if (skipped > 0) source += " preskočeno nedostupnih elemenata=" + skipped;
            return score;
        }

        // The two tutorial buttons have a shared baseline. The isolated
        // final "Dalje" and offscreen page controls must never match here.
        public Menu Tutorial(Rectangle screen)
        {
            Point back = Point.Empty, forward = Point.Empty;
            MenuAction action = MenuAction.None;
            double scale = 0;
            foreach (AutomationElement item in Find(ControlType.Button))
            {
                string name = item.Current.Name;
                if (name != "Nazad" && name != "Dalje" && name != "Igraj igricu") continue;
                var rect = item.Current.BoundingRectangle;
                if (rect.IsEmpty || item.Current.IsOffscreen || !item.Current.IsEnabled) continue;
                Point point = new Point((int)(rect.Left + rect.Width / 2), (int)(rect.Top + rect.Height / 2));
                if (!screen.Contains(point)) continue;
                if (name == "Nazad")
                {
                    back = point;
                    scale = rect.Width / 90.0;
                }
                else
                {
                    forward = point;
                    action = name == "Dalje" ? MenuAction.Tutorial : MenuAction.StartGame;
                }
            }
            if (back.IsEmpty || forward.IsEmpty || scale < 0.45 || Math.Abs(back.Y - forward.Y) > 4 * scale ||
                forward.X - back.X < 82 * scale || forward.X - back.X > 135 * scale) return new Menu();
            int cx = back.X + (int)Math.Round((action == MenuAction.Tutorial ? 47 : 69) * scale);
            var area = new Rectangle(cx - (int)Math.Round(200 * scale), back.Y - (int)Math.Round(570 * scale),
                (int)Math.Round(400 * scale), (int)Math.Round(706 * scale));
            if (!screen.Contains(area)) return new Menu();
            return new Menu { Action = action, Area = area, Button = forward };
        }
    }
}
