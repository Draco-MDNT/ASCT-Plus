using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ARKServerCreationTool
{
    /// <summary>
    /// The Mods tab on a server's page: turn mods on and off, change the load order, remove them (with Undo),
    /// add them by ID, and copy ticked mods to other servers. Nothing is saved until "Save mods".
    /// </summary>
    public partial class ModsView : UserControl
    {
        /// <summary>One mod in the list.</summary>
        public class ModRow : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler? PropertyChanged;
            private void Changed([CallerMemberName] string name = "") => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

            public ulong Id { get; init; }
            public string IdText => Id.ToString();

            private string name = string.Empty;
            public string Name { get => name; set { name = value; Changed(); Changed(nameof(DisplayName)); } }
            public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"Mod {Id} (name unknown)" : Name;

            private bool active = true;
            public bool Active { get => active; set { active = value; Changed(); } }

            private bool isSelected;
            public bool IsSelected { get => isSelected; set { isSelected = value; Changed(); } }

            private int position;
            public int Position { get => position; set { position = value; Changed(); } }
        }

        private readonly int serverID;
        private readonly ObservableCollection<ModRow> rows = new ObservableCollection<ModRow>();
        private bool dirty;
        private List<ModRow>? undoRows;
        private readonly DispatcherTimer undoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };

        private ASCTGlobalConfig config => ASCTGlobalConfig.Instance;
        private ASCTServerConfig server => config.Servers.First(s => s.ID == serverID);

        public ModsView(int serverID)
        {
            this.serverID = serverID;
            InitializeComponent();

            undoTimer.Tick += (s, e) => HideBanner();
            Load();
        }

        /// <summary>Reads the server's saved mod list again, unless there are unsaved changes here.</summary>
        public void ReloadIfUnchanged()
        {
            if (!dirty) Load();
        }

        private void Load()
        {
            rows.Clear();
            foreach (ulong id in server.modIDs)
            {
                rows.Add(new ModRow
                {
                    Id = id,
                    Name = config.GetModDisplayName(id) ?? string.Empty,
                    Active = !server.disabledModIDs.Contains(id)
                });
            }
            dirty = false;
            Refresh();
        }

        /// <summary>Renumbers, applies the search filter and updates the counts and bars.</summary>
        private void Refresh()
        {
            for (int i = 0; i < rows.Count; i++) rows[i].Position = i + 1;

            string q = txt_search.Text.Trim();
            ic_mods.ItemsSource = q.Length == 0
                ? rows
                : rows.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || r.IdText.Contains(q)).ToList();

            int on = rows.Count(r => r.Active);
            lbl_sub.Text = rows.Count == 0 ? "No mods" : $"{on} on · {rows.Count - on} off · top of the list loads first";
            lbl_empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (q.Length > 0 && rows.Count > 0 && !rows.Any(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || r.IdText.Contains(q)))
            {
                lbl_empty.Text = "No mods match that search.";
                lbl_empty.Visibility = Visibility.Visible;
            }
            else
            {
                lbl_empty.Text = "No mods yet. Paste a mod ID above to add one.";
            }

            UpdateSelectionBar();
            UpdateFooter();
        }

        private void MarkDirty()
        {
            dirty = true;
            UpdateFooter();
        }

        private void UpdateFooter()
        {
            lbl_footer.Text = dirty
                ? "You have changes that aren't saved yet."
                : "The server picks up mod changes on its next restart.";
            lbl_footer.SetResourceReference(TextBlock.ForegroundProperty, dirty ? "WarningBrush" : "TextBrush");
        }

        private void UpdateSelectionBar()
        {
            int count = rows.Count(r => r.IsSelected);
            lbl_selected.Text = count == 1 ? "1 selected" : $"{count} selected";

            bool show = count > 0;
            if (show && bar_selection.Visibility != Visibility.Visible)
            {
                bar_selection.Visibility = Visibility.Visible;
                Motion.AnimateIn(bar_selection, fromY: 18, scaleFrom: 0.97, ms: 420);
            }
            else if (!show)
            {
                bar_selection.Visibility = Visibility.Collapsed;
            }
        }

        private static ModRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as ModRow;

        // ---------------- Search / add ----------------

        private void txt_search_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (IsLoaded) Refresh();
        }

        private void txt_add_TextChanged(object sender, TextChangedEventArgs e)
        {
        }

        private void txt_add_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                btn_add_Click(sender, e);
            }
        }

        private async void btn_add_Click(object sender, RoutedEventArgs e)
        {
            var invalid = new List<string>();
            List<(ulong id, string name)> parsed = ServerConfigurationWindow.ParseModInput(txt_add.Text, invalid);

            if (invalid.Count > 0)
            {
                MessageBox.Show($"These aren't mod IDs: {string.Join(", ", invalid)}\n\nA mod ID is the number on the mod's CurseForge page, e.g. 928708.", "Add Mods");
                return;
            }
            if (parsed.Count == 0) return;

            int added = 0;
            foreach (var (id, name) in parsed)
            {
                ModRow? existing = rows.FirstOrDefault(r => r.Id == id);
                if (existing != null)
                {
                    if (name.Length > 0) existing.Name = name;
                    continue;
                }
                rows.Add(new ModRow { Id = id, Name = name.Length > 0 ? name : config.GetModDisplayName(id) ?? string.Empty, Active = true });
                added++;
            }

            txt_add.Clear();
            MarkDirty();
            Refresh();
            ShowBanner(added == 1 ? "Added 1 mod. Save to keep it." : $"Added {added} mods. Save to keep them.", canUndo: false);
            scroll.ScrollToEnd();

            // Fill in names we don't know yet
            var unnamed = rows.Where(r => string.IsNullOrWhiteSpace(r.Name)).ToList();
            if (unnamed.Count > 0) await LookUpNamesAsync(unnamed, quiet: true);
        }

        private async void btn_lookup_Click(object sender, RoutedEventArgs e)
        {
            var unnamed = rows.Where(r => string.IsNullOrWhiteSpace(r.Name)).ToList();
            if (unnamed.Count == 0)
            {
                MessageBox.Show("All mods already have names.", "Look Up Names");
                return;
            }
            await LookUpNamesAsync(unnamed, quiet: false);
        }

        private async Task LookUpNamesAsync(List<ModRow> unnamed, bool quiet)
        {
            btn_lookup.IsEnabled = false;
            btn_lookup.Content = "Looking up…";
            try
            {
                await ModNameLookup.LookupAsync(unnamed.Select(r => r.Id), config.Servers);
                int named = 0;
                foreach (ModRow row in unnamed)
                {
                    string found = config.GetModDisplayName(row.Id) ?? string.Empty;
                    if (found.Length > 0) { row.Name = found; named++; }
                }
                if (!quiet && named < unnamed.Count)
                {
                    MessageBox.Show($"Found names for {named} of {unnamed.Count} mod(s).\n\n" +
                                    "Names come from mods the server has already downloaded (start it once with the mod), " +
                                    "or from CurseForge if you add a free CurseForge API key in ASCT Settings.", "Look Up Names");
                }
            }
            catch (Exception ex)
            {
                if (!quiet) MessageBox.Show(ex.Message, "Look Up Names");
            }
            finally
            {
                btn_lookup.IsEnabled = true;
                btn_lookup.Content = "Show mod names";
            }
        }

        // ---------------- Row buttons ----------------

        private void row_select_Click(object sender, RoutedEventArgs e) => UpdateSelectionBar();

        private void row_active_Click(object sender, RoutedEventArgs e)
        {
            MarkDirty();
            Refresh();
        }

        private void Move(ModRow row, int newIndex)
        {
            int old = rows.IndexOf(row);
            newIndex = Math.Clamp(newIndex, 0, rows.Count - 1);
            if (old < 0 || old == newIndex) return;
            rows.Move(old, newIndex);
            MarkDirty();
            Refresh();
        }

        private void row_top_Click(object sender, RoutedEventArgs e) { if (RowOf(sender) is ModRow row) Move(row, 0); }
        private void row_up_Click(object sender, RoutedEventArgs e) { if (RowOf(sender) is ModRow row) Move(row, rows.IndexOf(row) - 1); }
        private void row_down_Click(object sender, RoutedEventArgs e) { if (RowOf(sender) is ModRow row) Move(row, rows.IndexOf(row) + 1); }

        private void row_page_Click(object sender, RoutedEventArgs e)
        {
            if (RowOf(sender) is ModRow row)
            {
                try { Process.Start(new ProcessStartInfo($"https://www.curseforge.com/projects/{row.Id}") { UseShellExecute = true }); }
                catch (Exception) { }
            }
        }

        private void row_remove_Click(object sender, RoutedEventArgs e)
        {
            if (RowOf(sender) is not ModRow row) return;

            // Fade and slide the row out, then take it out of the list
            FrameworkElement? rowElement = FindRow(sender as DependencyObject);
            Remove(new List<ModRow> { row }, rowElement);
        }

        private static FrameworkElement? FindRow(DependencyObject? element)
        {
            while (element != null)
            {
                if (element is Border b && Equals(b.Tag, "row")) return b;
                element = VisualTreeHelper.GetParent(element);
            }
            return null;
        }

        private void Remove(List<ModRow> toRemove, FrameworkElement? animateRow)
        {
            if (toRemove.Count == 0) return;
            undoRows = rows.ToList();

            void Finish()
            {
                foreach (ModRow row in toRemove)
                {
                    row.IsSelected = false;
                    rows.Remove(row);
                }
                MarkDirty();
                Refresh();
                string what = toRemove.Count == 1 ? $"Removed {Trim(toRemove[0].DisplayName)}" : $"Removed {toRemove.Count} mods";
                ShowBanner($"{what}. Not saved yet.", canUndo: true);
            }

            if (animateRow != null && Motion.Enabled)
            {
                var move = new TranslateTransform();
                animateRow.RenderTransform = move;
                var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
                var fade = new DoubleAnimation(0, new Duration(TimeSpan.FromMilliseconds(260))) { EasingFunction = ease };
                fade.Completed += (s, e) => Finish();
                animateRow.BeginAnimation(OpacityProperty, fade);
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-24, new Duration(TimeSpan.FromMilliseconds(260))) { EasingFunction = ease });
            }
            else
            {
                Finish();
            }
        }

        private static string Trim(string text) => text.Length > 34 ? text.Substring(0, 32) + "…" : text;

        // ---------------- Selection bar ----------------

        private List<ModRow> Selected => rows.Where(r => r.IsSelected).ToList();

        private void sel_toggle_Click(object sender, RoutedEventArgs e)
        {
            List<ModRow> picked = Selected;
            bool turnOn = picked.Any(r => !r.Active); // if any are off, turn them all on; otherwise all off
            foreach (ModRow row in picked) row.Active = turnOn;
            MarkDirty();
            Refresh();
        }

        private void sel_top_Click(object sender, RoutedEventArgs e)
        {
            List<ModRow> picked = Selected;
            for (int i = 0; i < picked.Count; i++) rows.Move(rows.IndexOf(picked[i]), i);
            MarkDirty();
            Refresh();
            scroll.ScrollToTop();
        }

        private void sel_remove_Click(object sender, RoutedEventArgs e) => Remove(Selected, null);

        private void sel_clear_Click(object sender, RoutedEventArgs e)
        {
            foreach (ModRow row in rows) row.IsSelected = false;
            UpdateSelectionBar();
        }

        private void sel_copy_Click(object sender, RoutedEventArgs e)
        {
            List<ModRow> picked = Selected;
            if (picked.Count == 0) return;

            var dialog = new CopyModsWindow(server, picked.Select(r => r.DisplayName).ToList()) { Owner = Window.GetWindow(this) };
            if (dialog.ShowDialog() != true || dialog.TargetServerIDs.Count == 0) return;

            int changedServers = 0;
            foreach (ASCTServerConfig target in config.Servers.Where(s => dialog.TargetServerIDs.Contains(s.ID)))
            {
                // Keep the target's order, add new mods at the end
                List<ulong> order = target.modIDs.ToList();
                var disabled = new HashSet<ulong>(target.disabledModIDs);
                bool changed = false;

                foreach (ModRow row in picked)
                {
                    bool has = order.Contains(row.Id);
                    if (has && dialog.SkipExisting) continue;
                    if (!has) { order.Add(row.Id); changed = true; }

                    bool wantOff = dialog.KeepOnOff && !row.Active;
                    if (wantOff && disabled.Add(row.Id)) changed = true;
                    if (!wantOff && disabled.Remove(row.Id)) changed = true;
                }

                if (!changed) continue;
                target.modIDs = new HashSet<ulong>(order);
                target.disabledModIDs = new HashSet<ulong>(disabled.Where(order.Contains));
                ActivityLog.Write(target.Name, $"{picked.Count} mod(s) copied from {server.Name}. Applies on next start.");
                changedServers++;
            }

            foreach (ModRow row in picked.Where(r => !string.IsNullOrWhiteSpace(r.Name))) config.ModNames[row.Id] = row.Name.Trim();
            config.Save();

            foreach (ModRow row in rows) row.IsSelected = false;
            UpdateSelectionBar();

            ShowBanner(changedServers == 0
                ? "Those servers already had these mods."
                : $"Copied {picked.Count} mod{(picked.Count == 1 ? "" : "s")} to {changedServers} server{(changedServers == 1 ? "" : "s")}.", canUndo: false);
        }

        // ---------------- Banner (Undo) ----------------

        private void ShowBanner(string text, bool canUndo)
        {
            lbl_undo.Text = text;
            btn_undo.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
            if (!canUndo) undoRows = null;

            bool wasHidden = bar_undo.Visibility != Visibility.Visible;
            bar_undo.Visibility = Visibility.Visible;
            if (wasHidden) Motion.AnimateIn(bar_undo, fromY: -10, scaleFrom: 0.97, ms: 380);

            undoTimer.Stop();
            undoTimer.Start();
        }

        private void HideBanner()
        {
            undoTimer.Stop();
            bar_undo.Visibility = Visibility.Collapsed;
            undoRows = null;
        }

        private void btn_undo_Click(object sender, RoutedEventArgs e)
        {
            if (undoRows == null) return;
            rows.Clear();
            foreach (ModRow row in undoRows) rows.Add(row);
            undoRows = null;
            MarkDirty();
            Refresh();
            HideBanner();
        }

        // ---------------- Save ----------------

        private void Apply(ASCTServerConfig target)
        {
            target.modIDs = new HashSet<ulong>(rows.Select(r => r.Id));                 // keeps the order
            target.disabledModIDs = new HashSet<ulong>(rows.Where(r => !r.Active).Select(r => r.Id));
        }

        private void SaveNames()
        {
            foreach (ModRow row in rows.Where(r => !string.IsNullOrWhiteSpace(r.Name))) config.ModNames[row.Id] = row.Name.Trim();
        }

        private void btn_save_Click(object sender, RoutedEventArgs e)
        {
            Apply(server);
            SaveNames();
            config.Save();

            int on = rows.Count(r => r.Active);
            ActivityLog.Write(server.Name, $"Mod list changed ({on} on, {rows.Count - on} off). Applies on next start.");

            dirty = false;
            UpdateFooter();
            ShowBanner(server.IsRunning ? "Saved. Restart the server to load the new mods." : "Saved. The mods load the next time the server starts.", canUndo: false);
        }

        private void btn_useAll_Click(object sender, RoutedEventArgs e)
        {
            int others = config.Servers.Count - 1;
            if (others <= 0)
            {
                btn_save_Click(sender, e);
                return;
            }

            if (MessageBox.Show($"Give all {config.Servers.Count} servers exactly this mod list ({rows.Count} mods, in this order)?\n\nTheir current mod lists are replaced.",
                    "Use on All Servers", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            foreach (ASCTServerConfig target in config.Servers)
            {
                Apply(target);
                if (target.ID != serverID) ActivityLog.Write(target.Name, $"Mod list copied from {server.Name}. Applies on next start.");
            }
            SaveNames();
            config.Save();
            ActivityLog.Write(server.Name, "Mod list saved and copied to every server.");

            dirty = false;
            UpdateFooter();
            ShowBanner($"Saved for all {config.Servers.Count} servers. Each loads them on its next start.", canUndo: false);
        }
    }
}
