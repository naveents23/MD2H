using System.Net;
using System.Text.RegularExpressions;

namespace Md2h.Site;

/// <summary>Takes the readable text out of a rendered page, for the search index.</summary>
static partial class SearchText {
   // Characters per page. Far more than any normal page has; it stops one giant file from slowing down every search.
   const int Limit = 200_000;

   /// <summary>The page's text cut at its headings, each piece as [id, heading, text]. Text above the first section has no id.</summary>
   public static List<string[]> Sections (string html, string pageTitle) {
      var sections = new List<string[]> ();
      string id = "", heading = "";
      int start = 0, left = Limit;
      foreach (Match m in HeadingRx ().Matches (html)) {
         Add (m.Index);
         start = m.Index + m.Length;
         (id, heading) = (WebUtility.HtmlDecode (m.Groups["id"].Value), PlainText (m.Groups["text"].Value));
         if (m.Groups["level"].Value == "1" && heading == pageTitle) id = heading = ""; // the page itself, not a section of it
      }
      Add (html.Length);
      return sections;

      void Add (int end) {
         var text = PlainText (html[start..end]);
         if (text.Length > left) text = text[..left];
         left -= text.Length;
         if (text.Length > 0 || heading.Length > 0) sections.Add ([id, heading, text]);
      }
   }

   // Tags inside a word ("<b>bold</b>ly") leave no gap, all others do.
   static string PlainText (string html) {
      var text = TagRx ().Replace (html, m => m.Groups["tag"].Value.ToLowerInvariant () switch {
         "a" or "b" or "code" or "del" or "em" or "i" or "kbd" or "mark" or "s" or "span" or "strong" or "sub" or "sup" or "u" => "",
         "img" => $" {AltRx ().Match (m.Value).Groups[1].Value} ",
         _ => " "
      });
      return string.Join (' ', WebUtility.HtmlDecode (text).Split ((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
   }

   [GeneratedRegex ("""<h(?<level>[1-6])\b[^>]*?\sid="(?<id>[^"]*)"[^>]*>(?<text>.*?)</h\k<level>\s*>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
   private static partial Regex HeadingRx ();

   // A comment, or a script, style sheet or "Copy" button with its contents, or a single tag.
   [GeneratedRegex ("""<!--.*?-->|<(?<skip>script|style|button)\b.*?</\k<skip>\s*>|</?(?<tag>[a-z][a-z0-9]*)(?>(?:[^>"']|"[^"]*"|'[^']*')*)>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
   private static partial Regex TagRx ();

   [GeneratedRegex (@"\salt=""([^""]*)""", RegexOptions.IgnoreCase)] private static partial Regex AltRx ();
}
