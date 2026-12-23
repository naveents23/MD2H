// HTML and XML Syntax Highlighter: HTML spans with CSS classes per token
// - Colours comments (cm), tag names (kw), attribute names (type), attribute values (str) and entities (num).
// - <script> and <style> contents are coloured as JavaScript and CSS.
// - Preserves original whitespace and layout.
// - Safe HTML output via HtmlEncode.
// Note: This is a pragmatic tokenizer, not a full HTML parser; it covers common cases well.

using System.Text.RegularExpressions;

namespace Md2h {
   public partial class HtmlHighLight {
      /// <summary>
      /// Converts an HTML or XML source string to HTML with per-token <span class="{EToken}"> wrappers.
      /// </summary>
      /// <param name="text">Source code to highlight. May be multi-line.</param>
      /// <returns>HTML string with tokens wrapped and all text HTML-encoded.</returns>
      public string Highlight (string text) {
         if (text == null) return string.Empty;

         var sb = new StringBuilder (text.Length * 2);
         int last = 0;
         foreach (Match m in EmbeddedRx ().Matches (text)) {
            if (!m.Groups[1].Success) continue; // a comment
            sb.Append (UtilsSynHL.WrapGroups (TokenRx (), text[last..m.Index]));
            bool style = m.Groups[1].Value == "style";
            sb.Append (style ? new CssHighLight ().Highlight (m.Value) : new JavaScriptHighLight ().Highlight (m.Value));
            last = m.Index + m.Length;
         }
         return sb.Append (UtilsSynHL.WrapGroups (TokenRx (), text[last..])).ToString ();
      }

      // What stands between <script> and </script>, or <style> and </style>; comments are matched to skip them. Small letters only: <Style> in XAML is no CSS.
      [GeneratedRegex (@"<!--[\s\S]*?(?:-->|\z)|(?<=<(script|style)\b[^<>]*(?<!/)>)[\s\S]*?(?=</\1>)")]
      private static partial Regex EmbeddedRx ();

      [GeneratedRegex (
         @"(?<cm><!--[\s\S]*?(?:-->|\z))" +
         // CDATA is plain text
         @"|<!\[CDATA\[[\s\S]*?(?:\]\]>|\z)" +
         // Entity: &name; &#123; or &#xABC;
         @"|(?<num>&(?:#[0-9]+|#[xX][0-9a-fA-F]+|[a-zA-Z][a-zA-Z0-9]*);)" +
         // Tag, <?xml ...?> or <!DOCTYPE ...>: its name, then attribute values (also without quotes) and attribute names.
         // Other characters are skipped; an unclosed quote ends it.
         @"|<[/?!]?(?<kw>[a-zA-Z_][\w:.-]*)(?:\s+|(?<str>""[^""]*""|'[^']*'|(?<==)[^\s""'<>]+)|(?<type>[^\s""'<>=/?]+)|[=/?])*")]
      private static partial Regex TokenRx ();
   }
}
