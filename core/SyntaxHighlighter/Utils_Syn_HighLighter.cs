using System.Text.RegularExpressions;

namespace Md2h;
public static class UtilsSynHL {
   /// <summary>
   /// Minimal HTML encoder to avoid breaking the HTML output.
   /// Encodes: &lt; &gt; &amp; &quot; and single quote.
   /// </summary>
   public static string HtmlEncode (string s) {
      if (string.IsNullOrEmpty (s)) return string.Empty;
      var sb = new StringBuilder (s.Length);
      foreach (var ch in s) {
         switch (ch) {
            case '&': sb.Append ("&amp;"); break;
            case '<': sb.Append ("&lt;"); break;
            case '>': sb.Append ("&gt;"); break;
            case '"': sb.Append ("&quot;"); break;
            case '\'': sb.Append ("&#39;"); break;
            default: sb.Append (ch); break;
         }
      }
      return sb.ToString ();
   }

   /// <summary>
   /// Highlight tokens based on type.
   /// </summary>
   /// <param name="token"></param>
   /// <param name="cls"></param>
   /// <returns>wrapped text  for css highlight </returns>
   public static string Wrap (string token, EToken cls)
          => $"<span class=\"{cls}\">{HtmlEncode (token)}</span>";

   /// <summary>
   /// Highlights code with a pattern whose groups are named after the <see cref="EToken"/> to give them.
   /// Text outside the matches and outside the groups is kept as it is.
   /// </summary>
   public static string WrapGroups (Regex tokens, string text) {
      var sb = new StringBuilder (text.Length * 2);
      int last = 0;
      foreach (Match m in tokens.Matches (text)) {
         var parts = m.Groups.Cast<Group> ().Skip (1).SelectMany (g => g.Captures.Select (c => (Part: c, g.Name))).OrderBy (p => p.Part.Index);
         foreach (var (part, name) in parts) {
            sb.Append (HtmlEncode (text[last..part.Index])).Append (Wrap (part.Value, Enum.Parse<EToken> (name)));
            last = part.Index + part.Length;
         }
      }
      return sb.Append (HtmlEncode (text[last..])).ToString ();
   }

   /// <summary>
   /// Start of a tokenizer for JavaScript and TypeScript. Quotes only make a string when they close on the same line,
   /// so an apostrophe in JSX text stays text. A slash only starts a regular expression where a value can start,
   /// so a / b / c and &lt;/p&gt; are left alone; the length limits keep a line full of "/[" fast.
   /// </summary>
   public const string JsLiterals =
      // single-line and multi-line comment
      @"(?<cm>//[^\r\n]*)|(?<mlcm>/\*[\s\S]*?(?:\*/|\z))" +
      // template literal `...` with escapes (basic, non-nesting-aware)
      @"|(?<tmpl>`(?:\\[\s\S]|[^\\`])*`)" +
      // strings: "..." or '...'
      @"|(?<str>""(?:\\.|[^""\\\r\n])*""|'(?:\\.|[^'\\\r\n])*')" +
      // regular expression /.../ with optional flags
      @"|(?<regex>/(?<=(?:^|=>|[=(,:;!&|?{\[]|\b(?:return|typeof|case))\s*/)(?:\\.|\[(?:\\.|[^\]\\\r\n]){0,500}\]|[^/\\\[\r\n]){1,500}/[dgimsuvy]*)" +
      // a backslash outside a string always goes with the next character, which then cannot start a string
      @"|\\.";
}

// keyword ,type,number,string,template,decorator,comment,punctuation,Plain,added line,removed line
public enum EToken { kw, type, num, str, tmpl, dec, cm, pun, pln, ins, del }