using System.Text.RegularExpressions;

namespace Md2h.Editor;

/// <summary>
/// Plain-text editing helpers for note taking: list continuation, list indentation and headings.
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

   /// <summary>Headings outside code blocks: (zero-based line, level, text).</summary>
   public static List<(int Line, int Level, string Text)> Outline (IReadOnlyList<string> lines) {
      var result = new List<(int, int, string)> ();
      string? fence = null;
      for (int i = 0; i < lines.Count; i++) {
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

   static int LeadingSpaces (string s) => s.Length - s.TrimStart (' ').Length;

   [GeneratedRegex (@"^( *)([-+*]|\d{1,9}[.)])( +)(\[[ xX]\] )?(.*)$")]
   private static partial Regex ListRx ();
   [GeneratedRegex (@"^( *)((?:> ?)+)(.*)$")]
   private static partial Regex QuoteRx ();
   [GeneratedRegex (@"^ {0,3}(#{1,6})(?:[ \t]+(.*)|$)")]
   private static partial Regex HeadingRx ();
}
