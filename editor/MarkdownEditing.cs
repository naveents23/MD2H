using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Md2h.Markdown;

namespace Md2h.Editor;

/// <summary>
/// Plain-text editing helpers for note taking: lists, headings, bold and the like, blocks, find and replace.
/// No WPF here, so the tests project can compile this file directly.
/// </summary>
public static partial class MarkdownEditing {
   /// <summary>A list item or quote line split into its parts.</summary>
   /// <param name="Indent">Leading spaces.</param>
   /// <param name="Marker">"-", "+", "*", "1." or "1)"; for a quote the "&gt; " prefix; empty if neither.</param>
   /// <param name="Gap">Spaces between the marker and the text.</param>
   /// <param name="Task">"[ ] " or "[x] " for a task item, else empty.</param>
   /// <param name="Content">The rest of the line.</param>
   public sealed record LinePrefix (string Indent, string Marker, string Gap, string Task, string Content) {
      public bool IsQuote => Marker.StartsWith ('>');
      public bool IsOrdered => Marker.Length > 0 && char.IsDigit (Marker[0]);
      /// <summary>Length of everything before the content.</summary>
      public int Length => Indent.Length + Marker.Length + Gap.Length + Task.Length;
      /// <summary>Column where a nested item's marker has to start.</summary>
      public int ContentColumn => Indent.Length + Marker.Length + Gap.Length;
   }

   /// <summary>Splits a list item or block quote line; null for any other line.</summary>
   public static LinePrefix? ParsePrefix (string line) {
      var m = ListRx ().Match (line);
      if (m.Success)
         return new (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value);
      m = QuoteRx ().Match (line);
      if (m.Success) return new (m.Groups[1].Value, m.Groups[2].Value, "", "", m.Groups[3].Value);
      return null;
   }

   /// <summary>
   /// What Enter should do on a list or quote line, with the caret at <paramref name="caret"/> (0-based column).
   /// Returns the text to insert at the caret ("\n" plus the next item's prefix), or "" to clear an empty item
   /// (pressing Enter on an empty bullet ends the list). Null means: let the editor insert a plain line break.
   /// </summary>
   public static string? OnEnter (string line, int caret) {
      if (ParsePrefix (line) is not { } p || caret < p.Length) return null;
      if (string.IsNullOrWhiteSpace (p.Content)) return "";
      string marker = p.Marker;
      if (p.IsOrdered) {
         int digits = marker.TakeWhile (char.IsDigit).Count ();
         if (long.TryParse (marker[..digits], out var n)) marker = (n + 1).ToString () + marker[digits..];
      }
      string task = p.Task.Length > 0 ? "[ ] " : "";
      return "\n" + p.Indent + marker + p.Gap + task;
   }

   /// <summary>
   /// Tab on a list item: nests it under the item above by moving it to that item's content column.
   /// <paramref name="linesAbove"/> are the document lines before <paramref name="line"/>, nearest last.
   /// Returns the new line, or null when the line is not a list item that can be nested.
   /// </summary>
   public static string? IndentListItem (IReadOnlyList<string> linesAbove, string line) {
      if (ParsePrefix (line) is not { IsQuote: false } p) return null;
      for (int i = linesAbove.Count - 1; i >= 0; i--) {
         var above = linesAbove[i];
         if (string.IsNullOrWhiteSpace (above)) continue;
         if (ParsePrefix (above) is not { IsQuote: false } q) {
            if (LeadingSpaces (above) > p.Indent.Length) continue; // continuation text of an item above
            return null;
         }
         if (q.Indent.Length == p.Indent.Length) return new string (' ', q.ContentColumn) + line.TrimStart (' ');
         if (q.Indent.Length < p.Indent.Length) return null;   // already the first child of its parent
      }
      return null;
   }

   /// <summary>Shift+Tab on a list item: moves it out to its parent's level. Null when it is not nested.</summary>
   public static string? OutdentListItem (IReadOnlyList<string> linesAbove, string line) {
      if (ParsePrefix (line) is not { IsQuote: false } p || p.Indent.Length == 0) return null;
      for (int i = linesAbove.Count - 1; i >= 0; i--) {
         if (ParsePrefix (linesAbove[i]) is { IsQuote: false } q && q.Indent.Length < p.Indent.Length)
            return q.Indent + line.TrimStart (' ');
      }
      return line.TrimStart (' ');
   }

   /// <summary>Makes the line a heading of the given level; the same level again turns it back into text.</summary>
   public static string SetHeading (string line, int level) {
      var m = HeadingRx ().Match (line);
      string text = m.Success ? m.Groups[2].Value : line.TrimStart ();
      if (m.Success && m.Groups[1].Length == level) return text;
      return new string ('#', level) + " " + text;
   }

   /// <summary>True for a heading of exactly this level.</summary>
   public static bool IsHeading (string line, int level) => HeadingRx ().Match (line) is { Success: true } m && m.Groups[1].Length == level;

   /// <summary>The column in a changed line that has the same text after it as <paramref name="column"/> had before.</summary>
   public static int KeepColumn (string before, string after, int column) => Math.Max (0, after.Length - (before.Length - column));

   /// <summary>Headings outside code blocks and front matter: (zero-based line, level, text).</summary>
   public static List<(int Line, int Level, string Text)> Outline (IReadOnlyList<string> lines) {
      var result = new List<(int, int, string)> ();
      string? fence = null;
      for (int i = MarkdownDocument.FrontMatterLength (lines); i < lines.Count; i++) {
         var t = lines[i].TrimStart ();
         if (LeadingSpaces (lines[i]) >= 4 && fence is null) continue;
         if (t.StartsWith ("```") || t.StartsWith ("~~~")) {
            var f = t[..3];
            if (fence is null) fence = f; else if (fence == f) fence = null;
            continue;
         }
         if (fence is not null) continue;
         var m = HeadingRx ().Match (lines[i]);
         if (m.Success) {
            var text = m.Groups[2].Value.TrimEnd ().TrimEnd ('#').TrimEnd ();
            result.Add ((i, m.Groups[1].Length, text.Length > 0 ? text : "(empty heading)"));
         }
      }
      return result;
   }

   /// <summary>A Markdown table with the given number of columns and body rows, header cells filled in.</summary>
   public static string Table (int columns, int rows) {
      columns = Math.Max (1, columns); rows = Math.Max (1, rows);
      var head = string.Join (" | ", Enumerable.Range (1, columns).Select (c => $"Column {c}"));
      var rule = string.Join (" | ", Enumerable.Range (1, columns).Select (c => new string ('-', $"Column {c}".Length)));
      var row = string.Join (" | ", Enumerable.Range (1, columns).Select (c => new string (' ', $"Column {c}".Length)));
      var lines = new List<string> { $"| {head} |", $"| {rule} |" };
      for (int r = 0; r < rows; r++) lines.Add ($"| {row} |");
      return string.Join ("\n", lines);
   }

   #region Bold, italic, struck, code and links ---------------------
   /// <summary>One change to the text and what is selected after it. All positions are offsets in the whole text.</summary>
   public readonly record struct TextEdit (int Start, int Length, string Text, int SelectionStart, int SelectionLength);

   /// <summary>
   /// Puts <paramref name="marker"/> ("**", "*", "~~" or "`") around the selection, or takes it off when all of the
   /// selection has it already. Without a selection it works on the word under the caret; where there is no word it
   /// inserts <paramref name="placeholder"/> to type over. Several lines are done one by one, after their list markers.
   /// Null when there is nothing to format. Code blocks stay as they are: there, markers would only be part of the code.
   /// </summary>
   public static TextEdit? ToggleInline (string text, int start, int length, string marker, string placeholder) {
      var code = CodeBlocks (text);
      if (length == 0 && InCode (code, start)) return null;
      var spans = InlineSpans (text, start, start + length, code);
      var same = spans.FindAll (s => s.Marker == marker);
      List<(int Start, int End)> parts;
      if (length > 0) {
         parts = SelectedParts (text, start, start + length, marker, code);
         if (parts.Count == 0) return null;
      } else {
         start = Math.Max (start, ContentStart (text, start)); // never in front of a list marker
         // At the end of formatted text the key means "done with bold": step out, so that typing goes on without it.
         if (same.Find (s => s.InnerEnd == start) is { } done) return new (start, 0, "", done.End, 0);
         if (same.Exists (s => s.Start <= start && start <= s.End)) parts = [(start, start)];
         else {
            parts = [WordAt (text, start)];
            if (parts[0].Start == parts[0].End) return new (start, 0, marker + placeholder + marker, start + marker.Length, placeholder.Length);
         }
      }

      var ops = new List<(int At, int Cut, string Add, bool Closes)> ();
      void Unmark (InlineSpan s) {
         ops.Add ((s.Start, s.Inner - s.Start, "", false));
         ops.Add ((s.InnerEnd, s.End - s.InnerEnd, "", false));
      }
      if (parts.TrueForAll (p => same.Exists (s => s.Start <= p.Start && p.End <= s.End))) {
         same.FindAll (s => parts.Exists (p => s.Start <= p.Start && p.End <= s.End)).ForEach (Unmark);
      } else {
         parts = Grow (parts, spans, marker);
         foreach (var (from, to) in parts) {
            var inside = same.FindAll (s => from <= s.Start && s.End <= to);
            inside.ForEach (Unmark); // one pair around everything, not pairs inside pairs
            var (open, close) = (marker, marker);
            if (marker == "`") {
               // Code that has backticks in it needs a longer fence, and a space where the two would touch.
               var plain = text[from..to];
               for (int i = inside.Count - 1; i >= 0; i--)
                  plain = plain.Remove (inside[i].InnerEnd - from, inside[i].End - inside[i].InnerEnd).Remove (inside[i].Start - from, inside[i].Inner - inside[i].Start);
               while (plain.Contains (close)) close += "`";
               open = close;
               if (plain.StartsWith ('`') || plain.EndsWith ('`')) (open, close) = (open + " ", " " + close);
            }
            ops.Add ((from, 0, open, false));
            ops.Add ((to, 0, close, true));
         }
      }

      ops = [.. ops.OrderBy (o => (o.At, o.Cut))]; // at the same place, add before cutting
      int first = ops[0].At, at = first;
      var sb = new StringBuilder ();
      foreach (var o in ops) { sb.Append (text, at, o.At - at).Append (o.Add); at = o.At + o.Cut; }
      // Where an old offset ends up. A caret at the end of a word goes past the closing marker; a selection stays inside.
      int Moved (int offset) => offset + ops.Where (o => o.At < offset || o.At == offset && (length == 0 || !o.Closes))
         .Sum (o => o.Add.Length - Math.Min (o.Cut, offset - o.At));
      int caret = Moved (length == 0 ? start : parts[0].Start);
      return new (first, at - first, sb.ToString (), caret, length == 0 ? 0 : Moved (parts[^1].End) - caret);
   }

   /// <summary>
   /// Makes the selection or the word under the caret a link, with the address selected to type over it.
   /// Inside a link it only selects the address.
   /// </summary>
   public static TextEdit Link (string text, int start, int length) {
      int line = LineStart (text, start), end = start + length;
      foreach (Match m in LinkRx ().Matches (text[line..LineEnd (text, start)])) {
         var address = m.Groups[1];
         bool inside = length > 0 ? line + m.Index <= start && end <= line + m.Index + m.Length : line + m.Index < start && start < line + m.Index + m.Length;
         if (inside) return new (line + address.Index, 0, "", line + address.Index, address.Length);
      }
      var (from, to) = length > 0 ? (start, start + length) : WordAt (text, start);
      var label = from < to ? text[from..to] : "link text";
      return new (from, to - from, $"[{label}](https://)", from + label.Length + 3, "https://".Length);
   }

   // The stretches of a selection to format: line by line without list markers and outer spaces; table rows cell by cell.
   static List<(int Start, int End)> SelectedParts (string text, int start, int end, string marker, List<(int Start, int End)> code) {
      var parts = new List<(int, int)> ();
      bool severalLines = text.IndexOf ('\n', start, end - start) >= 0;
      for (int line = start; line < end; line = LineEnd (text, line) + 1) {
         if (InCode (code, line)) continue;
         int from = Math.Max (line, ContentStart (text, line)), stop = Math.Min (LineEnd (text, line), end);
         bool table = IsTableRow (text[LineStart (text, line)..LineEnd (text, line)]);
         while (from < stop) {
            int bar = table ? text.IndexOf ('|', from, stop - from) : -1;
            int to = bar < 0 ? stop : bar, next = to + 1;
            var part = text.AsSpan (from, to - from).TrimEnd ();
            // A backslash that ends the line (a line break) would turn the closing marker into plain text.
            if (marker != "`" && part.EndsWith ("\\") && !part.EndsWith ("\\\\")) part = part[..^1].TrimEnd ();
            to = from + part.Length;
            from = to - part.TrimStart ().Length;
            // "**Price:**5" is not bold: a marker does not count between punctuation and a letter. "**Price**:5" is.
            if (marker != "`" && to - from > 1) {
               if (to < text.Length && char.IsLetterOrDigit (text[to]) && IsPunct (text[to - 1]) && !"*_~`)]>\\;".Contains (text[to - 1])) to--;
               if (from > 0 && char.IsLetterOrDigit (text[from - 1]) && IsPunct (text[from]) && !"*_~`([<\\&!".Contains (text[from])) from++;
            }
            // Between lines of text, leave rules, code fences and the like alone.
            if (from < to && !(severalLines && part.Trim ("-=*_:`~ \t").IsEmpty)) parts.Add ((from, to));
            from = next;
         }
      }
      return parts;
   }

   // Widens each part so that its markers can't cross other ones: "a **b" of "a **b** c" becomes "a **b**".
   static List<(int Start, int End)> Grow (List<(int Start, int End)> parts, List<InlineSpan> spans, string marker) {
      var grown = new List<(int Start, int End)> ();
      foreach (var part in parts) {
         var (from, to) = part;
         for (int i = 0; i < spans.Count; i++) {
            var s = spans[i];
            if (from <= s.Start && s.End <= to) continue; // all of it is inside the part
            bool join = s.Marker == marker ? from <= s.End && s.Start <= to  // also when they only touch
               : from < s.End && s.Start < to && (s.Marker == "`" || from < s.Inner || to > s.InnerEnd);
            if (!join) continue;
            (from, to) = (Math.Min (from, s.Start), Math.Max (to, s.End));
            i = -1; // the wider part may reach another one
         }
         if (grown.Count > 0 && from < grown[^1].End) grown[^1] = (Math.Min (from, grown[^1].Start), Math.Max (to, grown[^1].End));
         else grown.Add ((from, to));
      }
      return grown;
   }

   // The word around an offset. An apostrophe or underscore inside a word belongs to it (don't, snake_case).
   static (int Start, int End) WordAt (string text, int at) {
      bool Letter (int i) => i >= 0 && i < text.Length && (char.IsLetterOrDigit (text[i]) || char.IsSurrogate (text[i])
         || char.GetUnicodeCategory (text[i]) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark);
      bool Word (int i) => Letter (i) || i > 0 && i < text.Length && text[i] is '\'' or '\u2019' or '_' && Letter (i - 1) && Letter (i + 1);
      int start = at, end = at;
      while (Word (start - 1)) start--;
      while (Word (end)) end++;
      return (start, end);
   }

   /// <summary>Formatted text: the opening marker is Start to Inner, the closing one InnerEnd to End.</summary>
   sealed record InlineSpan (string Marker, int Start, int Inner, int InnerEnd, int End);

   // Where the fenced code blocks are, fences included. One that is not closed goes on to the end of the text.
   static List<(int Start, int End)> CodeBlocks (string text) {
      var blocks = new List<(int, int)> ();
      int start = -1;
      var fence = "";
      for (int line = 0; line < text.Length; line = LineEnd (text, line) + 1) {
         var m = FenceRx ().Match (text[line..LineEnd (text, line)]);
         if (!m.Success) continue;
         var (ticks, rest) = (m.Groups[1].Value, m.Groups[2].Value);
         if (start < 0) {
            if (ticks[0] != '`' || !rest.Contains ('`')) (start, fence) = (line, ticks); // else it is code in one line of text
         } else if (ticks.StartsWith (fence) && string.IsNullOrWhiteSpace (rest)) {
            blocks.Add ((start, LineEnd (text, line)));
            start = -1;
         }
      }
      if (start >= 0) blocks.Add ((start, text.Length));
      return blocks;
   }

   static bool InCode (List<(int Start, int End)> blocks, int at) => blocks.Exists (b => b.Start <= at && at <= b.End);

   // The formatted text in every paragraph, list item, heading and table row that the range touches.
   static List<InlineSpan> InlineSpans (string text, int start, int end, List<(int Start, int End)> code) {
      int line = LineStart (text, start);
      while (line > 0 && !IsBlank (line - 1)) line = LineStart (text, line - 1); // formatting can run over several lines
      var spans = new List<InlineSpan> ();
      int block = line;
      bool closed = false; // headings and table rows are one line
      for (; line < text.Length; line = LineEnd (text, line) + 1) {
         bool blank = IsBlank (line);
         if (blank && line > end) break;
         var s = text[line..LineEnd (text, line)];
         bool single = IsTableRow (s) || HeadingRx ().IsMatch (s);
         bool fenced = InCode (code, line);
         if (blank || single || closed || fenced || ParsePrefix (s) is { IsQuote: false }) { FindSpans (text, block, line, spans); block = line; }
         if (fenced) block = Math.Min (LineEnd (text, line) + 1, text.Length);
         closed = single;
      }
      FindSpans (text, block, Math.Min (line, text.Length), spans);
      return spans;

      bool IsBlank (int at) => string.IsNullOrWhiteSpace (text[LineStart (text, at)..LineEnd (text, at)]);
   }

   // Pairs up the markers between two offsets by the same rules as the renderer (core/Markdown/InlineParser.cs).
   static void FindSpans (string text, int from, int to, List<InlineSpan> spans) {
      var openers = new List<(char C, int Start, int Left, int Run, bool Both)> ();
      int Run (int i) { int n = 1; while (i + n < to && text[i + n] == text[i]) n++; return n; }

      for (int i = from, n; i < to; i += n) {
         char c = text[i];
         n = c == '\\' ? 2 : 1; // an escaped marker is plain text
         if (c is not ('*' or '_' or '~' or '`')) continue;
         n = Run (i);
         if (c == '`') {
            int close = i + n;
            while (close < to && (text[close] != '`' || Run (close) != n)) close += text[close] == '`' ? Run (close) : 1;
            if (close >= to) continue;
            // One space on each side of the code is not part of it.
            int pad = close - i - n > 2 && text[i + n] == ' ' && text[close - 1] == ' ' ? 1 : 0;
            spans.Add (new ("`", i, i + n + pad, close - pad, close + n));
            n = close + n - i;
            continue;
         }
         if (c == '~' && n != 2) continue;
         char before = i > from ? text[i - 1] : ' ', after = i + n < to ? text[i + n] : ' ';
         bool left = !char.IsWhiteSpace (after) && (!IsPunct (after) || char.IsWhiteSpace (before) || IsPunct (before));
         bool right = !char.IsWhiteSpace (before) && (!IsPunct (before) || char.IsWhiteSpace (after) || IsPunct (after));
         bool opens = left && (c != '_' || !right || IsPunct (before)), closes = right && (c != '_' || !left || IsPunct (after));
         int at = i, rest = n;
         for (int k = openers.Count - 1; closes && k >= 0 && rest > 0; k--) {
            var o = openers[k];
            if (o.C != c || (o.Both || opens) && (o.Run + n) % 3 == 0 && (o.Run % 3 != 0 || n % 3 != 0)) continue;
            openers.RemoveRange (k, openers.Count - k);
            while (rest > 0 && o.Left > 0) {
               int use = Math.Min (2, Math.Min (rest, o.Left)), inner = o.Start + o.Left;
               spans.Add (new (c == '~' ? "~~" : use == 2 ? "**" : "*", inner - use, inner, at, at + use));
               o.Left -= use; rest -= use; at += use;
            }
            if (o.Left > 0) openers.Add (o);
         }
         if (opens && rest > 0) openers.Add ((c, at, rest, n, closes));
      }
   }
   #endregion

   #region Blocks ---------------------------------------------------
   /// <summary>Makes the selected text a code block, or adds an empty one at the caret.</summary>
   public static TextEdit CodeBlock (string text, int start, int length) {
      if (length == 0) return InsertBlock (text, start, "```\n\n```", 4);
      int end = start + length, line = LineStart (text, start);
      if (string.IsNullOrWhiteSpace (text[line..start])) start = line; // keep the first line's indentation
      var code = text[start..end].Replace ("\r\n", "\n").Trim ('\n').TrimEnd ();
      var fence = "```";
      while (code.Contains (fence)) fence += "`";
      return PlaceBlock (text, start, end, $"{fence}\n{code}\n{fence}", fence.Length + 1 + code.Length, 0);
   }

   /// <summary>
   /// Adds a block on lines of its own, below the caret's line if that has text. <paramref name="block"/> uses \n;
   /// the caret goes to offset <paramref name="caret"/> in it, with <paramref name="selected"/> characters selected.
   /// </summary>
   public static TextEdit InsertBlock (string text, int at, string block, int caret, int selected = 0) {
      int start = LineStart (text, at), end = LineEnd (text, at);
      if (end > start && text[end - 1] == '\r') end--;
      return PlaceBlock (text, string.IsNullOrWhiteSpace (text[start..end]) ? start : end, end, block, caret, selected);
   }

   // Replaces start..end by the block, with a blank line on both sides: "---" right under a paragraph would make it a
   // heading, and text right under a table would become a row.
   static TextEdit PlaceBlock (string text, int start, int end, string block, int caret, int selected) {
      while (start > 0 && text[start - 1] is ' ' or '\t') start--;
      while (end < text.Length && text[end] is ' ' or '\t') end++;
      var above = text.AsSpan (0, start);
      var below = text.AsSpan (end);
      int breaksAbove = above[above.TrimEnd ().Length..].Count ('\n'), breaksBelow = below[..^below.TrimStart ().Length].Count ('\n');
      int addAbove = above.IsWhiteSpace () ? 0 : Math.Max (0, 2 - breaksAbove);
      int addBelow = Math.Max (0, (below.IsWhiteSpace () ? 1 : 2) - breaksBelow);
      var added = new string ('\n', addAbove) + block + new string ('\n', addBelow);
      var newLine = NewLineAt (text, start);
      caret += addAbove;
      caret += (added + "\n").AsSpan (0, caret).Count ('\n') * (newLine.Length - 1);
      return new (start, end - start, added.Replace ("\n", newLine), start + caret, selected);
   }

   // The line ending used around an offset, so that added lines match the file.
   static string NewLineAt (string text, int at) {
      int i = at > 0 ? text.LastIndexOf ('\n', at - 1) : -1;
      if (i < 0) i = text.IndexOf ('\n', at);
      return i < 0 ? Environment.NewLine : i > 0 && text[i - 1] == '\r' ? "\r\n" : "\n";
   }

   static int LineStart (string text, int at) => at == 0 ? 0 : text.LastIndexOf ('\n', at - 1) + 1;
   static int LineEnd (string text, int at) => text.IndexOf ('\n', at) is >= 0 and var i ? i : text.Length;
   static bool IsTableRow (string line) => line.TrimStart ().StartsWith ('|');

   // Where the text of the line at an offset begins: after quote and list markers, a check box and heading marks.
   static int ContentStart (string text, int at) {
      int start = LineStart (text, at);
      var line = text[start..LineEnd (text, at)];
      int skip = 0;
      while (ParsePrefix (line[skip..]) is { } p) skip += p.Length;
      if (HeadingRx ().Match (line[skip..]) is { Success: true } h) skip += h.Groups[2].Success ? h.Groups[2].Index : h.Length;
      return start + skip;
   }
   #endregion

   #region Find and replace -----------------------------------------
   /// <summary>Offsets of every place where <paramref name="find"/> occurs, first to last.</summary>
   public static List<int> FindAll (string text, string find, bool matchCase) {
      var found = new List<int> ();
      if (find.Length == 0) return found;
      for (int i = 0; (i = text.IndexOf (find, i, Comparison (matchCase))) >= 0; i += find.Length) found.Add (i);
      return found;
   }

   /// <summary>The next place at or after <paramref name="from"/>, or else the first one in the text; -1 if there is none.</summary>
   public static int FindNext (string text, string find, int from, bool matchCase) {
      if (find.Length == 0) return -1;
      int i = text.IndexOf (find, from, Comparison (matchCase));
      return i >= 0 ? i : text.IndexOf (find, Comparison (matchCase));
   }

   /// <summary>How search text is compared. Ordinal, so that what is found is always as long as what was typed.</summary>
   public static StringComparison Comparison (bool matchCase) => matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
   #endregion

   static bool IsPunct (char c) => char.IsPunctuation (c) || char.IsSymbol (c);
   static int LeadingSpaces (string s) => s.Length - s.TrimStart (' ').Length;

   [GeneratedRegex (@"^( *)([-+*]|\d{1,9}[.)])( +)(\[[ xX]\] )?(.*)$")]
   private static partial Regex ListRx ();
   [GeneratedRegex (@"^( *)((?:> ?)+)(.*)$")]
   private static partial Regex QuoteRx ();
   [GeneratedRegex (@"^ {0,3}(#{1,6})(?:[ \t]+(.*)|$)")]
   private static partial Regex HeadingRx ();
   [GeneratedRegex (@"\[(?:[^\[\]]|\[[^\[\]]*\])*\]\(<?([^()\s<>]*)[^()]*\)")]
   private static partial Regex LinkRx ();
   [GeneratedRegex (@"^[ >]*(?:(?:[-+*]|\d{1,9}[.)]) +)*(`{3,}|~{3,})(.*)$")]
   private static partial Regex FenceRx ();
}
