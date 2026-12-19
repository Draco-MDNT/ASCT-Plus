using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ARKServerCreationTool
{
    /// <summary>
    /// The built-in "Need help?" page. Its topics come from docs/MANUAL.md (built into the app),
    /// so the help page and the manual always say the same thing.
    /// </summary>
    public class HelpView : UserControl
    {
        public const string DiscordUrl = "https://discord.gg/yFs3N3DaDN";
        public const string ManualUrl = "https://github.com/Draco-MDNT/ASCT-Plus/blob/main/docs/ASCTPlus-Manual.pdf";

        private sealed class Topic
        {
            public string Title = "";
            public string Body = "";
            public int Order;
        }

        private readonly List<Topic> topics;
        private readonly TextBox search;
        private readonly TextBlock searchHint;
        private readonly StackPanel results;
        private readonly TextBlock count;

        public HelpView()
        {
            // Everything on this page inherits the theme's text colour (white-ish in dark mode)
            SetResourceReference(ForegroundProperty, "TextBrush");
            topics = LoadTopics();

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header
            var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = "Need help?", Style = (Style)FindResource("SectionTitle") });
            titles.Children.Add(new TextBlock
            {
                Text = "Search how ASCT+ works. Everything here comes from the ASCT+ manual.",
                Style = (Style)FindResource("MutedText"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            header.Children.Add(titles);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var manual = new Button { Content = "Open the full manual (PDF)", Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 0), ToolTip = ManualUrl };
            manual.Click += (s, e) => OpenUrl(ManualUrl);
            var discord = new Button { Content = "Ask on Discord", Height = 34, Padding = new Thickness(14, 0, 14, 0), Style = (Style)FindResource("AccentButton"), ToolTip = "Opens the ASCT+ Discord in your browser" };
            discord.Click += (s, e) => OpenUrl(DiscordUrl);
            buttons.Children.Add(manual);
            buttons.Children.Add(discord);
            header.Children.Add(buttons);
            root.Children.Add(header);

            // Search box
            var searchArea = new Grid { Margin = new Thickness(0, 0, 8, 10) };
            search = new TextBox { Height = 38, Padding = new Thickness(32, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14 };
            search.TextChanged += (s, e) => Refresh();
            searchArea.Children.Add(search);
            searchArea.Children.Add(new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), Opacity = 0.55, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });
            searchHint = new TextBlock { Text = "Search, e.g. \"no players\", mods, backup, phone, port, crossplay", Style = (Style)FindResource("MutedText"), Margin = new Thickness(34, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            searchArea.Children.Add(searchHint);
            count = new TextBlock { Style = (Style)FindResource("MutedText"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsHitTestVisible = false };
            searchArea.Children.Add(count);
            Grid.SetRow(searchArea, 1);
            root.Children.Add(searchArea);

            // Results
            results = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            var scroll = new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            Grid.SetRow(scroll, 2);
            root.Children.Add(scroll);

            Content = root;
            Loaded += (s, e) => search.Focus();
            Refresh();
        }

        private void Refresh()
        {
            string q = search.Text.Trim();
            searchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            string[] words = q.ToLowerInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                              .Select(w => w.Trim('"', '?', '.')).Where(w => w.Length > 1).ToArray();

            IEnumerable<Topic> shown;
            if (words.Length == 0)
            {
                shown = topics;
            }
            else
            {
                shown = topics
                    .Select(t => (t, score: Score(t, words, q)))
                    .Where(x => x.score > 0)
                    .OrderByDescending(x => x.score).ThenBy(x => x.t.Order)
                    .Select(x => x.t)
                    .Take(25);
            }

            results.Children.Clear();
            int n = 0;
            foreach (Topic t in shown)
            {
                results.Children.Add(BuildCard(t, expanded: words.Length > 0 && n < 3));
                n++;
            }

            count.Text = words.Length == 0 ? "" : n == 0 ? "" : $"{n} result{(n == 1 ? "" : "s")}";
            if (n == 0)
            {
                var none = new StackPanel { Margin = new Thickness(4, 12, 0, 0) };
                none.Children.Add(new TextBlock { Text = "Nothing in the manual matches that.", FontWeight = FontWeights.SemiBold });
                none.Children.Add(new TextBlock { Text = "Try fewer or different words, or ask on the ASCT+ Discord.", Style = (Style)FindResource("MutedText"), Margin = new Thickness(0, 4, 0, 8) });
                var ask = new Button { Content = "Ask on Discord", Height = 34, Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)FindResource("AccentButton") };
                ask.Click += (s, e) => OpenUrl(DiscordUrl);
                none.Children.Add(ask);
                results.Children.Add(none);
            }
        }

        private static int Score(Topic t, string[] words, string phrase)
        {
            string title = t.Title.ToLowerInvariant();
            string body = t.Body.ToLowerInvariant();
            int score = 0;
            foreach (string w in words)
            {
                bool inTitle = title.Contains(w);
                bool inBody = body.Contains(w);
                if (!inTitle && !inBody) return 0; // every word has to be somewhere
                if (inTitle) score += 10;
                score += Math.Min(5, Regex.Matches(body, Regex.Escape(w)).Count);
            }
            string p = phrase.ToLowerInvariant().Trim('"');
            if (p.Contains(' ') && (title.Contains(p) || body.Contains(p))) score += 15;
            return score;
        }

        private FrameworkElement BuildCard(Topic t, bool expanded)
        {
            var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(16, 12, 16, 12) };
            // Use the theme's text colour so topics are readable in dark mode (light text) and light mode (dark text)
            var headerText = new TextBlock { Text = t.Title, FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap };
            headerText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var bodyText = new TextBlock { Text = t.Body, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 20 };
            bodyText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var expander = new Expander
            {
                IsExpanded = expanded,
                Header = headerText,
                Content = bodyText
            };
            expander.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            card.Child = expander;
            return card;
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show($"Couldn't open the browser:\n{ex.Message}\n\n{url}", "ASCT+"); }
        }

        public static void OpenDiscord() => OpenUrl(DiscordUrl);

        // ---------- Reading the manual ----------

        private static List<Topic> LoadTopics()
        {
            string text;
            try
            {
                using Stream? s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ASCT.Help.MANUAL.md");
                if (s == null) return Fallback();
                using var reader = new StreamReader(s);
                text = reader.ReadToEnd();
            }
            catch (Exception)
            {
                return Fallback();
            }

            var list = new List<Topic>();
            string? title = null;
            string? parent = null;
            var body = new List<string>();
            bool qaSection = false;

            void Flush()
            {
                if (title == null) return;
                string b = Clean(body);
                if (b.Length > 0 && !title.Equals("Contents", StringComparison.OrdinalIgnoreCase))
                    list.Add(new Topic { Title = title, Body = b, Order = list.Count });
                body.Clear();
            }

            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("# ")) continue;
                if (line.StartsWith("## ") || line.StartsWith("### "))
                {
                    Flush();
                    string h = StripNumber(line.TrimStart('#', ' '));
                    if (line.StartsWith("## ")) parent = h;
                    title = line.StartsWith("### ") && parent != null ? $"{parent} › {h}" : h;
                    qaSection = h.StartsWith("Troubleshooting", StringComparison.OrdinalIgnoreCase) || h.StartsWith("FAQ", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                // In Troubleshooting and the FAQ, every bold question is its own topic
                var q = Regex.Match(line, @"^\*\*(.+?)\*\*\s*(.*)$");
                if (qaSection && q.Success && parent != null)
                {
                    Flush();
                    title = $"{parent}: {Inline(q.Groups[1].Value)}";
                    if (q.Groups[2].Value.Length > 0) body.Add(q.Groups[2].Value);
                    continue;
                }

                body.Add(line);
            }
            Flush();
            return list.Count > 0 ? list : Fallback();
        }

        private static string StripNumber(string h) => Regex.Replace(h, @"^\d+(\.\d+)*\.?\s+", "");

        private static string Inline(string s)
        {
            s = Regex.Replace(s, @"!\[[^\]]*\]\([^)]*\)", "");          // pictures
            s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]*\)", "$1");       // links -> their text
            s = s.Replace("**", "").Replace("`", "");
            s = Regex.Replace(s, @"(?<![\w*])\*(?!\s)([^*]+?)\*(?!\w)", "$1"); // *italic*
            s = Regex.Replace(s, @"</?(p|img|br|a|b|i|span|div|sup|sub)\b[^>]*>", "", RegexOptions.IgnoreCase); // stray html, not <password>
            s = s.Replace("&nbsp;", " ");
            return s;
        }

        private static string Clean(List<string> lines)
        {
            var output = new List<string>();
            var paragraph = new List<string>();

            void EndParagraph()
            {
                if (paragraph.Count > 0) output.Add(string.Join(" ", paragraph));
                paragraph.Clear();
            }

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line == "---" || line.StartsWith("![")) { EndParagraph(); continue; }
                if (line.StartsWith(">")) line = line.TrimStart('>', ' ');

                if (line.StartsWith("|"))
                {
                    EndParagraph();
                    string[] cells = line.Trim('|').Split('|').Select(c => Inline(c.Trim())).ToArray();
                    if (cells.All(c => Regex.IsMatch(c, @"^:?-{2,}:?$")))
                    {
                        if (output.Count > 0 && output[^1].StartsWith("•  ")) output.RemoveAt(output.Count - 1); // the header row above it
                        continue;
                    }
                    output.Add("•  " + string.Join(" — ", cells.Where(c => c.Length > 0)));
                    continue;
                }

                var bullet = Regex.Match(line, @"^([-*]|\d+\.)\s+(.*)$");
                if (bullet.Success)
                {
                    EndParagraph();
                    string mark = bullet.Groups[1].Value is "-" or "*" ? "•" : bullet.Groups[1].Value;
                    paragraph.Add(mark + "  " + Inline(bullet.Groups[2].Value));
                    continue;
                }

                paragraph.Add(Inline(line));
            }
            EndParagraph();
            return string.Join("\n", output.Where(o => o.Trim().Length > 0)).Trim();
        }

        private static List<Topic> Fallback() => new List<Topic>
        {
            new Topic { Title = "The help topics couldn't be loaded", Body = "Open the full manual (PDF) or ask on the ASCT+ Discord with the buttons above." }
        };
    }
}
