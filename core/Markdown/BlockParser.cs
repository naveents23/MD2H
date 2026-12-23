using System.Text.RegularExpressions;

namespace Md2h.Markdown;

/// <summary>
/// Stage 1 of parsing: splits Markdown text into blocks. Follows CommonMark for the common cases, plus
/// GitHub tables, task lists, alerts and strikethrough, and front matter.
/// Containers (block quotes, list items) collect their own lines, remove the "&gt; " or indentation,
/// and parse those lines recursively, up to <see cref="MaxNesting"/> levels deep.
/// Inline text is parsed afterwards (stage 2), once all [link]: definitions anywhere in the document are known.
/// </summary>
internal static partial class BlockParser {
   /// <summary>
   /// How deep blocks, and separately inlines, may nest; markers beyond that are plain text. Far more than any real
   /// document needs, and low enough that walking the tree cannot overflow the stack, which would end the program.
   /// </summary>
   public const int MaxNesting = 100;

   #region Entry point ----------------------------------------------
   public static MarkdownDocument Parse (string text) {
      var ctx = new Context ();
      var doc = new MarkdownDocument ();
      var lines = SplitLines (text ?? "");
      int skip = FrontMatterLength (lines.ConvertAll (l => l.Text));
      for (int i = 1; i < skip - 1; i++) ReadFrontMatter (lines[i].Text, doc.FrontMatter);
      doc.Children.AddRange (ParseBlocks (lines[skip..], ctx, depth: 0));
      foreach (var (target, raw) in ctx.PendingInlines)
         target.AddRange (InlineParser.Parse (raw, ctx.References));
      return doc;
   }

   /// <summary>A source line and its zero-based line number in the original text.</summary>
   readonly record struct Ln (string Text, int No);

   sealed class Context {
      public Dictionary<string, LinkReference> References { get; } = [];
      public List<(List<Inline> Target, string Raw)> PendingInlines { get; } = [];

      // Leaf blocks get an empty inline list now; it is filled after the whole document is read.
      public List<Inline> Inlines (string raw) {
         List<Inline> list = [];
         PendingInlines.Add ((list, raw));
         return list;
      }
   }

   static List<Ln> SplitLines (string text) {
      var raw = text.ReplaceLineEndings ("\n").Split ('\n');
      int count = raw.Length;
      if (count > 0 && raw[^1].Length == 0) count--; // a trailing newline doesn't start another line
      var lines = new List<Ln> (count);
      for (int i = 0; i < count; i++) lines.Add (new Ln (ExpandLeadingTabs (raw[i]), i));
      return lines;
   }

   // Tabs in indentation count as spaces to the next multiple of 4, as in CommonMark.
   static string ExpandLeadingTabs (string line) {
      if (!line.Contains ('\t')) return line;
      var sb = new System.Text.StringBuilder ();
      int i = 0;
      for (; i < line.Length && (line[i] == ' ' || line[i] == '\t'); i++) {
         if (line[i] == ' ') sb.Append (' ');
         else sb.Append (' ', 4 - sb.Length % 4);
      }
      return sb.Append (line, i, line.Length - i).ToString ();
   }
   #endregion

   #region Front matter ---------------------------------------------
   // Front matter is "---" on the very first line, then "key: value" lines, then "---" or "...".
   // If anything else stands between the two, the first line is an ordinary horizontal rule.
   public static int FrontMatterLength (IReadOnlyList<string> lines) {
      if (lines.Count == 0 || lines[0].TrimEnd () != "---") return 0;
      bool hasKey = false;
      for (int i = 1; i < lines.Count; i++) {
         var t = lines[i].TrimEnd ();
         if (t is "---" or "...") return hasKey ? i + 1 : 0;
         if (KeyRx ().IsMatch (t)) hasKey = true;
         else if (!(t.Length == 0 || t[0] is ' ' or '\t' or '#' || t == "-" || t.StartsWith ("- "))) return 0;
      }
      return 0;
   }

   static void ReadFrontMatter (string line, Dictionary<string, string> values) {
      if (KeyRx ().Match (line) is not { Success: true } m) return;
      var value = m.Groups[2].Value.Trim ();
      if (value.Length == 0 || value[0] is '|' or '>') return; // the value is a list or text on the lines below
      if (value.Length > 1 && value[0] == value[^1]) {
         if (value[0] == '"') value = value[1..^1].Replace ("\\\"", "\"");
         else if (value[0] == '\'') value = value[1..^1].Replace ("''", "'");
      }
      values[m.Groups[1].Value.TrimEnd ()] = value;
   }
   #endregion

   #region Block loop -----------------------------------------------
   static List<Block> ParseBlocks (List<Ln> lines, Context ctx, int depth) {
      var blocks = new List<Block> ();
      int i = 0;
      while (i < lines.Count) {
         var t = lines[i].Text;
         if (IsBlank (t)) { i++; continue; }
         int ind = Indent (t);
         if (ind >= 4) { blocks.Add (IndentedCode (lines, ref i)); continue; }
         var s = t[ind..];

         Match m;
         if ((m = FenceRx ().Match (s)).Success) blocks.Add (FencedCode (lines, ref i, ind, m));
         else if ((m = AtxRx ().Match (s)).Success) {
            blocks.Add (new HeadingBlock { Line = lines[i].No, Level = m.Groups[1].Length, Inlines = ctx.Inlines (HeadingText (m.Groups[2].Value)) });
            i++;
         } else if (HrRx ().IsMatch (s)) { blocks.Add (new ThematicBreakBlock { Line = lines[i].No }); i++; }
         else if (depth < MaxNesting && s.StartsWith ('>')) blocks.Add (Quote (lines, ref i, ctx, depth));
         else if (depth < MaxNesting && ListMarker.TryParse (s, out var marker)) blocks.Add (List (lines, ref i, ctx, marker, depth));
         else if (HtmlBlockKind (s, interrupting: false) is { } kind) blocks.Add (Html (lines, ref i, kind));
         else if (IsTableStart (lines, i)) blocks.Add (Table (lines, ref i, ctx));
         else if (Paragraph (lines, ref i, ctx) is { } para) blocks.Add (para);
      }
      return blocks;
   }
   #endregion

   #region Leaf blocks ----------------------------------------------
   // "Title ##" is just "Title", but "C#" keeps its #.
   static string HeadingText (string s) {
      s = s.TrimEnd ();
      var open = s.TrimEnd ('#');
      return open.Length == 0 || open[^1] is ' ' or '\t' ? open.TrimEnd () : s;
   }

   static CodeBlock IndentedCode (List<Ln> lines, ref int i) {
      int start = lines[i].No;
      var code = new List<string> ();
      for (; i < lines.Count; i++) {
         var t = lines[i].Text;
         if (IsBlank (t)) code.Add (t.Length > 4 ? t[4..] : "");
         else if (Indent (t) >= 4) code.Add (t[4..]);
         else break;
      }
      while (code.Count > 0 && IsBlank (code[^1])) code.RemoveAt (code.Count - 1);
      return new CodeBlock { Line = start, Code = string.Join ("\n", code) };
   }

   static CodeBlock FencedCode (List<Ln> lines, ref int i, int fenceIndent, Match open) {
      int start = lines[i].No;
      char fenceChar = open.Groups[1].Value[0];
      int fenceLen = open.Groups[1].Length;
      var info = open.Groups[2].Value.Trim ();
      var code = new List<string> ();
      for (i++; i < lines.Count; i++) {
         var t = lines[i].Text;
         int ind = Indent (t);
         if (ind < 4 && IsClosingFence (t[ind..], fenceChar, fenceLen)) { i++; break; }
         code.Add (RemoveIndent (t, fenceIndent)); // content is un-indented by the fence's own indent
      }
      var language = info.Split (' ', '\t', '{', ',', ':')[0]; // the rest, like {1,2} or title="x", is for other tools
      return new CodeBlock { Line = start, Language = language.Length == 0 ? null : language, Code = string.Join ("\n", code) };
   }

   static bool IsClosingFence (string s, char fenceChar, int fenceLen) {
      s = s.TrimEnd ();
      return s.Length >= fenceLen && s.All (c => c == fenceChar);
   }

   enum HtmlKind { Comment, Raw, UntilBlank }

   static HtmlBlock Html (List<Ln> lines, ref int i, (HtmlKind Kind, string Tag) kind) {
      int start = lines[i].No;
      var html = new List<string> ();
      for (; i < lines.Count; i++) {
         var t = lines[i].Text;
         if (kind.Kind == HtmlKind.UntilBlank && IsBlank (t)) break;
         html.Add (t);
         bool end = kind.Kind switch {
            HtmlKind.Comment => t.Contains ("-->"),
            HtmlKind.Raw => t.Contains ("</" + kind.Tag, StringComparison.OrdinalIgnoreCase),
            _ => false
         };
         if (end) { i++; break; }
      }
      return new HtmlBlock { Line = start, Html = string.Join ("\n", html) };
   }

   // Returns what kind of HTML block starts here, or null if none.
   // A lone custom tag (e.g. <my-widget>) only starts a block when it does not interrupt a paragraph.
   static (HtmlKind, string)? HtmlBlockKind (string s, bool interrupting) {
      if (s.StartsWith ("<!--")) return (HtmlKind.Comment, "");
      var m = HtmlTagRx ().Match (s);
      if (!m.Success) return null;
      var tag = m.Groups[1].Value.ToLowerInvariant ();
      if (RawTags.Contains (tag) && !s.StartsWith ("</")) return (HtmlKind.Raw, tag);
      if (BlockTags.Contains (tag)) return (HtmlKind.UntilBlank, tag);
      if (!interrupting && LoneTagRx ().IsMatch (s)) return (HtmlKind.UntilBlank, tag);
      return null;
   }

   static readonly HashSet<string> RawTags = ["pre", "script", "style", "textarea"];
   static readonly HashSet<string> BlockTags = [
      "address", "article", "aside", "blockquote", "body", "caption", "center", "col", "colgroup", "dd", "details",
      "dialog", "div", "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5",
      "h6", "head", "header", "hr", "html", "iframe", "legend", "li", "main", "menu", "nav", "ol", "p", "section",
      "summary", "table", "tbody", "td", "tfoot", "th", "thead", "title", "tr", "ul"];

   static ParagraphBlock? ParagraphOrNull (List<string> text, int line, Context ctx) {
      // [label]: url "title" lines at the start of a paragraph are link definitions, not text.
      while (text.Count > 0 && RefDefRx ().Match (text[0]) is { Success: true } d) {
         var label = LinkReference.Normalize (d.Groups[1].Value);
         var url = InlineParser.Unescape (d.Groups[2].Success ? d.Groups[2].Value : d.Groups[3].Value);
         var title = d.Groups[4];
         int used = 1;
         if (!title.Success && text.Count > 1 && TitleRx ().Match (text[1]) is { Success: true } t) { // title on a line of its own
            title = t.Groups[1];
            used = 2;
         }
         ctx.References.TryAdd (label, new LinkReference (url, title.Success ? InlineParser.Unescape (title.Value[1..^1]) : null)); // first definition wins
         text.RemoveRange (0, used);
         line += used;
      }
      if (text.Count == 0) return null;
      text[^1] = text[^1].TrimEnd ();
      return new ParagraphBlock { Line = line, Inlines = ctx.Inlines (string.Join ("\n", text)) };
   }

   // A paragraph runs until a blank line or a line that starts another block.
   // "Text" followed by "===" or "---" is a setext heading instead.
   static Block? Paragraph (List<Ln> lines, ref int i, Context ctx) {
      int start = lines[i].No;
      var text = new List<string> { lines[i].Text.TrimStart () };
      for (i++; i < lines.Count; i++) {
         var t = lines[i].Text;
         if (IsBlank (t)) break;
         int ind = Indent (t);
         if (ind < 4) {
            var s = t[ind..];
            if (SetextRx ().Match (s) is { Success: true } st) {
               i++;
               var heading = string.Join ("\n", text).Trim ();
               return new HeadingBlock { Line = start, Level = st.Groups[1].Value[0] == '=' ? 1 : 2, Inlines = ctx.Inlines (heading) };
            }
            if (InterruptsParagraph (s) || IsTableStart (lines, i)) break;
         }
         text.Add (t.TrimStart ());
      }
      return ParagraphOrNull (text, start, ctx);
   }

   // Things that may start right after a paragraph line, without a blank line in between.
   static bool InterruptsParagraph (string s) =>
      s.Length > 0 && !char.IsLetter (s[0]) // most lines start with a letter, which saves the checks below
      && (FenceRx ().IsMatch (s) || AtxRx ().IsMatch (s) || HrRx ().IsMatch (s) || s.StartsWith ('>')
      || (ListMarker.TryParse (s, out var m) && !m.Empty && (!m.Ordered || m.Number == 1))
      || HtmlBlockKind (s, interrupting: true) is not null);
   #endregion

   #region Tables ---------------------------------------------------
   // A table is a header row containing '|' followed by a delimiter row like |---|:--:| with the same cell count.
   static bool IsTableStart (List<Ln> lines, int i) {
      if (i + 1 >= lines.Count) return false;
      var head = lines[i].Text;
      var delim = lines[i + 1].Text;
      if (Indent (head) >= 4 || Indent (delim) >= 4 || !head.Contains ('|') || !delim.Contains ('|')) return false;
      if (!TableDelimRx ().IsMatch (delim.Trim ())) return false;
      return SplitRow (head).Count == SplitRow (delim).Count;
   }

   static TableBlock Table (List<Ln> lines, ref int i, Context ctx) {
      int start = lines[i].No;
      var header = SplitRow (lines[i].Text);
      var aligns = SplitRow (lines[i + 1].Text).Select (c => (c.StartsWith (':'), c.EndsWith (':')) switch {
         (true, true) => TableAlign.Center,
         (true, false) => TableAlign.Left,
         (false, true) => TableAlign.Right,
         _ => TableAlign.None
      }).ToList ();
      var table = new TableBlock { Line = start, Aligns = aligns, Header = [.. header.Select (ctx.Inlines)] };
      int padding = 100_000; // limit on added empty cells, so a very wide header above many short rows cannot fill the memory
      for (i += 2; i < lines.Count; i++) {
         var t = lines[i].Text;
         if (IsBlank (t)) break;
         int ind = Indent (t);
         if (ind < 4 && InterruptsParagraph (t[ind..])) break;
         var cells = SplitRow (t);
         for (; cells.Count < header.Count && padding > 0; padding--) cells.Add ("");
         table.Rows.Add ([.. cells.Take (header.Count).Select (ctx.Inlines)]);
      }
      return table;
   }

   // Splits "| a | b |" into ["a", "b"]. A pipe inside `code` or escaped as \| does not split.
   static List<string> SplitRow (string row) {
      row = row.Trim ();
      if (row.StartsWith ('|')) row = row[1..];
      if (row.EndsWith ('|') && !row.EndsWith ("\\|")) row = row[..^1];
      var cells = new List<string> ();
      var sb = new System.Text.StringBuilder ();
      int codeTicks = 0;
      var unclosed = new HashSet<int> (); // lengths that are not looked for again, or a line full of ` would take minutes
      for (int k = 0; k < row.Length; k++) {
         char c = row[k];
         if (c == '\\' && k + 1 < row.Length && row[k + 1] == '|') { sb.Append ('|'); k++; continue; }
         if (c == '\\' && k + 1 < row.Length && codeTicks == 0) { sb.Append (c).Append (row[++k]); continue; } // \` is not code
         if (c == '`') {
            int run = TickRun (row, k);
            if (codeTicks == run) codeTicks = 0;
            else if (codeTicks == 0 && !unclosed.Contains (run)) {
               if (HasClosingTicks (row, k + run, run)) codeTicks = run; else unclosed.Add (run);
            }
            sb.Append ('`', run); k += run - 1; continue;
         }
         if (c == '|' && codeTicks == 0) { cells.Add (sb.ToString ().Trim ()); sb.Clear (); continue; }
         sb.Append (c);
      }
      cells.Add (sb.ToString ().Trim ());
      return cells;
   }

   static int TickRun (string s, int at) {
      int n = 0;
      while (at + n < s.Length && s[at + n] == '`') n++;
      return n;
   }

   // Backticks only start code when a run of the same length follows; a lone ` is just a character.
   static bool HasClosingTicks (string row, int from, int run) {
      for (int k = row.IndexOf ('`', from); k >= 0; k = row.IndexOf ('`', k)) {
         int n = TickRun (row, k);
         if (n == run) return true;
         k += n;
      }
      return false;
   }
   #endregion

   #region Containers -----------------------------------------------
   // Lines starting with '>' (plus "lazy" paragraph lines without it) form the quote's content.
   static QuoteBlock Quote (List<Ln> lines, ref int i, Context ctx, int depth) {
      int start = lines[i].No;
      var inner = new List<Ln> ();
      bool inParagraph = false;
      for (; i < lines.Count; i++) {
         var t = lines[i].Text;
         int ind = Indent (t);
         if (ind < 4 && t[ind..].StartsWith ('>')) {
            var rest = t[(ind + 1)..];
            if (rest.StartsWith (' ')) rest = rest[1..];
            inner.Add (new Ln (rest, lines[i].No));
            var r = rest.TrimStart ();
            inParagraph = !IsBlank (rest) && Indent (rest) < 4 && !InterruptsParagraph (r);
         } else if (inParagraph && !IsBlank (t) && !InterruptsParagraph (t.TrimStart ()) && !IsTableStart (lines, i)) {
            inner.Add (new Ln (t, lines[i].No)); // lazy continuation of a quoted paragraph
         } else break;
      }
      // GitHub alert: "[!NOTE]" alone on the first line, with some text below it.
      string? alert = null;
      if (AlertRx ().Match (inner[0].Text) is { Success: true } m && inner.Skip (1).Any (l => !IsBlank (l.Text))) {
         alert = m.Groups[1].Value.ToLowerInvariant ();
         inner.RemoveAt (0);
      }
      var quote = new QuoteBlock { Line = start, Alert = alert };
      quote.Children.AddRange (ParseBlocks (inner, ctx, depth + 1));
      return quote;
   }

   static ListBlock List (List<Ln> lines, ref int i, Context ctx, ListMarker first, int depth) {
      var list = new ListBlock { Line = lines[i].No, Ordered = first.Ordered, Start = first.Ordered ? first.Number : 1 };
      while (i < lines.Count) {
         var t = lines[i].Text;
         int ind = Indent (t);
         if (ind >= 4 || !ListMarker.TryParse (t[ind..], out var marker) || !marker.SameListAs (first)) break;

         // Item content is everything indented at least as far as the text after the marker.
         int width = ind + marker.ContentOffset;
         int itemLine = lines[i].No;
         var s = t[ind..];
         var item = new List<Ln> { new (s.Length > marker.ContentOffset ? s[marker.ContentOffset..] : "", itemLine) };
         bool prevBlank = marker.Empty, hasFence = false;
         for (i++; i < lines.Count; i++) {
            hasFence |= FenceRx ().IsMatch (item[^1].Text.TrimStart ());
            var u = lines[i].Text;
            if (IsBlank (u)) {
               if (marker.Empty && item.Count == 1) break; // an item can start with at most one blank line
               item.Add (new Ln ("", lines[i].No)); prevBlank = true; continue;
            }
            int uInd = Indent (u);
            if (uInd >= width) { item.Add (new Ln (u[width..], lines[i].No)); prevBlank = false; continue; }
            var us = u[uInd..];
            if (!prevBlank && !hasFence && !InterruptsParagraph (us) && !ListMarker.TryParse (us, out _) && IsParagraphText (item[^1].Text)) {
               item.Add (new Ln (us, lines[i].No)); continue; // lazy continuation
            }
            break;
         }

         int trailingBlanks = 0;
         while (item.Count > 1 && IsBlank (item[^1].Text)) { item.RemoveAt (item.Count - 1); trailingBlanks++; }

         // Task list item: "- [ ] todo" / "- [x] done"
         bool? isChecked = null;
         if (TaskRx ().Match (item[0].Text) is { Success: true } task) {
            isChecked = task.Groups[1].Value != " ";
            item[0] = item[0] with { Text = item[0].Text[task.Length..] };
         }

         var block = new ListItemBlock { Line = itemLine, Checked = isChecked };
         block.Children.AddRange (ParseBlocks (item, ctx, depth + 1));
         list.Items.Add (block);

         // Blank lines between this item's own blocks make the list loose.
         if (block.Children.Count > 1 && item.Skip (1).Any (l => IsBlank (l.Text))) list.Tight = false;

         bool nextIsSibling = i < lines.Count && Indent (lines[i].Text) < 4
            && ListMarker.TryParse (lines[i].Text.TrimStart (), out var next) && next.SameListAs (first);
         if (trailingBlanks > 0 && nextIsSibling) list.Tight = false; // blank line between items
         if (!nextIsSibling) break;
      }
      return list;
   }

   static bool IsParagraphText (string s) => !IsBlank (s) && Indent (s) < 4 && !InterruptsParagraph (s.TrimStart ());

   /// <summary>A list item marker: "-", "+", "*", "1." or "1)" followed by a space or end of line.</summary>
   readonly record struct ListMarker (bool Ordered, char Delimiter, int Number, int ContentOffset, bool Empty) {
      public static bool TryParse (string s, out ListMarker marker) {
         marker = default;
         var m = ListRx ().Match (s);
         if (!m.Success || HrRx ().IsMatch (s)) return false; // "* * *" is a rule, not a list
         bool ordered = m.Groups[2].Success;
         int markerLen = ordered ? m.Groups[2].Length + 1 : 1;
         char delim = ordered ? m.Groups[3].Value[0] : m.Groups[1].Value[0];
         int spaces = m.Groups[4].Length;
         bool empty = IsBlank (s[m.Length..]);
         // 1-4 spaces after the marker set the content column; 5+ means indented code starts after one space.
         int offset = empty || spaces > 4 ? markerLen + 1 : markerLen + spaces;
         marker = new ListMarker (ordered, delim, ordered ? int.Parse (m.Groups[2].Value) : 0, offset, empty);
         return true;
      }
      public bool SameListAs (ListMarker other) => Ordered == other.Ordered && Delimiter == other.Delimiter;
   }
   #endregion

   #region Helpers --------------------------------------------------
   static bool IsBlank (string s) => string.IsNullOrWhiteSpace (s);

   static int Indent (string s) {
      int n = 0;
      while (n < s.Length && s[n] == ' ') n++;
      return n;
   }

   static string RemoveIndent (string s, int count) {
      int n = 0;
      while (n < count && n < s.Length && s[n] == ' ') n++;
      return s[n..];
   }

   // A link title in quotes or parentheses.
   const string Title = @"(""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|\((?:\\.|[^()\\])*\))";

   [GeneratedRegex (@"^(\w[\w .-]*):(?:[ \t]+(.*))?$")] private static partial Regex KeyRx ();
   [GeneratedRegex (@"^((?>`{3,}|~{3,}))([^`]*)$")] private static partial Regex FenceRx ();
   [GeneratedRegex (@"^(#{1,6})(?:[ \t]+(.*))?$")] private static partial Regex AtxRx ();
   [GeneratedRegex (@"^(?:(?:\*[ \t]*){3,}|(?:-[ \t]*){3,}|(?:_[ \t]*){3,})$")] private static partial Regex HrRx ();
   [GeneratedRegex (@"^(=+|-+)[ \t]*$")] private static partial Regex SetextRx ();
   [GeneratedRegex (@"^(?:([-+*])|(\d{1,9})([.)]))([ \t]+|$)")] private static partial Regex ListRx ();
   [GeneratedRegex (@"^\[([ xX])\](?:[ \t]+|$)")] private static partial Regex TaskRx ();
   [GeneratedRegex (@"^ {0,3}\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\][ \t]*$", RegexOptions.IgnoreCase)] private static partial Regex AlertRx ();
   [GeneratedRegex (@"^\|?[ \t]*:?-+:?[ \t]*(?:\|[ \t]*:?-+:?[ \t]*)*\|?$")] private static partial Regex TableDelimRx ();
   [GeneratedRegex (@"^</?([A-Za-z][A-Za-z0-9-]*)(?:[\s/>]|$)")] private static partial Regex HtmlTagRx ();
   [GeneratedRegex (@"^</?[A-Za-z][A-Za-z0-9-]*(?:\s[^<>]*)?/?>\s*$")] private static partial Regex LoneTagRx ();
   // A label starting with ^ is a footnote; its text must stay on the page.
   [GeneratedRegex (@"^ {0,3}\[(?!\^)([^\]]+)\]:[ \t]*(?:<([^<>]*)>|([^\s<]\S*))(?:[ \t]+" + Title + @")?[ \t]*$")] private static partial Regex RefDefRx ();
   [GeneratedRegex (@"^" + Title + @"[ \t]*$")] private static partial Regex TitleRx ();
   #endregion
}

/// <summary>Target of a reference-style link, from a "[label]: url "title"" line.</summary>
public sealed record LinkReference (string Url, string? Title) {
   /// <summary>Labels match case-insensitively with whitespace collapsed.</summary>
   public static string Normalize (string label) =>
      string.Join (' ', label.Split ((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant ();
}
