using System.Net;
using System.Text.RegularExpressions;
using Md2h.Markdown;

namespace Md2h.Html;

/// <summary>Options for <see cref="HtmlRenderer"/>.</summary>
public sealed class RenderOptions {
   /// <summary>Rewrites an image path into the &lt;img src&gt; used in the page. Also gets pictures, video and sound written as raw HTML.</summary>
   public Func<string, string>? ImageUrl { get; init; }
   /// <summary>Rewrites a link target into the &lt;a href&gt; used in the page. Also gets links written as raw HTML.</summary>
   public Func<string, string>? LinkUrl { get; init; }
   /// <summary>Adds data-line="N" (zero-based source line) to blocks, so a preview can scroll to match an editor.</summary>
   public bool SourceLines { get; init; }
}

/// <summary>Renders a parsed <see cref="MarkdownDocument"/> to an HTML fragment (the content of &lt;main&gt;).</summary>
public sealed partial class HtmlRenderer {
   #region Public API -----------------------------------------------
   public static string Render (string markdown, RenderOptions? options = null) =>
      Render (MarkdownDocument.Parse (markdown), options);

   public static string Render (MarkdownDocument document, RenderOptions? options = null) =>
      RenderDocument (document, options).Html;

   /// <summary>Renders the document and also returns its headings (with the ids used in the HTML), for a table of contents.</summary>
   public static RenderResult RenderDocument (MarkdownDocument document, RenderOptions? options = null) {
      var r = new HtmlRenderer (options ?? new RenderOptions ());
      r.Blocks (document.Children, tight: false);
      return new RenderResult (r.mSb.ToString (), r.mHeadings) { HasH1 = r.mHasH1 };
   }

   HtmlRenderer (RenderOptions options) => mOptions = options;
   #endregion

   #region Blocks ---------------------------------------------------
   void Blocks (List<Block> blocks, bool tight) {
      foreach (var block in blocks) Block (block, tight);
   }

   void Block (Block block, bool tight) {
      switch (block) {
         case HeadingBlock h:
            var text = PlainText (h.Inlines);
            var id = UniqueId (Slug (text));
            mHeadings.Add (new HeadingInfo (h.Level, id, text));
            mHasH1 |= h.Level == 1;
            mSb.Append ($"<h{h.Level} id=\"{id}\"{LineAttr (h)}>");
            Inlines (h.Inlines);
            mSb.Append ($"</h{h.Level}>\n");
            break;

         case ParagraphBlock p when tight: // paragraphs in tight list items have no <p>
            Inlines (p.Inlines);
            mSb.Append ('\n');
            break;

         case ParagraphBlock p:
            mSb.Append ($"<p{LineAttr (p)}>").Append (mCheckbox);
            mCheckbox = "";
            Inlines (p.Inlines);
            mSb.Append ("</p>\n");
            break;

         case CodeBlock c:
            Code (c);
            break;

         case QuoteBlock { Alert: { } alert } q:
            mSb.Append ($"<div class=\"alert alert-{alert}\"{LineAttr (q)}>\n<p class=\"alert-title\">{char.ToUpperInvariant (alert[0])}{alert[1..]}</p>\n");
            Blocks (q.Children, tight: false);
            mSb.Append ("</div>\n");
            break;

         case QuoteBlock q:
            mSb.Append ($"<blockquote{LineAttr (q)}>\n");
            Blocks (q.Children, tight: false);
            mSb.Append ("</blockquote>\n");
            break;

         case ListBlock l:
            List (l);
            break;

         case TableBlock t:
            Table (t);
            break;

         case ThematicBreakBlock hr:
            mSb.Append ($"<hr{LineAttr (hr)}>\n");
            break;

         case HtmlBlock html:
            mSb.Append (RawHtml (html.Html)).Append ('\n');
            break;
      }
   }

   void Code (CodeBlock c) {
      var lang = c.Language?.ToLowerInvariant ();
      var langClass = lang is null ? "" : $" class=\"language-{Escape (lang)}\"";
      mSb.Append ($"<div class=\"code-container\"{LineAttr (c)}>\n");
      mSb.Append ("<button class=\"copy-btn\" type=\"button\" aria-label=\"Copy code\">Copy</button>\n");
      mSb.Append ($"<pre class=\"code-block\"><code{langClass}>").Append (Highlight (c.Code, lang)).Append ("</code></pre>\n</div>\n");
   }

   // Uses the built-in highlighters for known languages; anything else is shown as plain, escaped text.
   static string Highlight (string code, string? lang) => lang switch {
      "cs" or "csharp" or "c#" => new CSharpHighLight ().Highlight (code),
      "ts" or "typescript" or "tsx" or "ng" or "angular" or "ang" => new AngularTypeScriptHighlighter ().Highlight (code),
      "js" or "javascript" or "jsx" or "mjs" or "cjs" => new JavaScriptHighLight ().Highlight (code),
      "html" or "htm" or "xhtml" or "xml" or "xaml" or "svg" or "csproj" or "cshtml" => new HtmlHighLight ().Highlight (code),
      "css" => new CssHighLight ().Highlight (code),
      _ => TableHighLight.Highlight (code, lang) ?? Escape (code)
   };

   void List (ListBlock l) {
      var tag = l.Ordered ? "ol" : "ul";
      var start = l.Ordered && l.Start != 1 ? $" start=\"{l.Start}\"" : "";
      var cls = l.Items.Any (i => i.Checked is not null) ? " class=\"task-list\"" : "";
      mSb.Append ($"<{tag}{start}{cls}{LineAttr (l)}>\n");
      foreach (var item in l.Items) {
         mSb.Append (item.Checked is null ? $"<li{LineAttr (item)}>" : $"<li class=\"task-item\"{LineAttr (item)}>");
         if (item.Checked is { } done) {
            var checkbox = done ? "<input type=\"checkbox\" disabled checked> " : "<input type=\"checkbox\" disabled> ";
            if (!l.Tight && item.Children is [ParagraphBlock, ..]) mCheckbox = checkbox; // goes inside the <p>, on the same line as the text
            else mSb.Append (checkbox);
         }
         if (!l.Tight && item.Children.Count > 0) mSb.Append ('\n');
         Blocks (item.Children, l.Tight);
         if (l.Tight && mSb.Length > 0 && mSb[^1] == '\n') mSb.Length--; // keep "<li>text</li>" on one line
         mSb.Append ("</li>\n");
      }
      mSb.Append ($"</{tag}>\n");
   }

   void Table (TableBlock t) {
      // The wrapper scrolls sideways when the table is too wide; tabindex lets the arrow keys do that too.
      mSb.Append ($"<div class=\"table-wrap\" tabindex=\"0\">\n<table{LineAttr (t)}>\n<thead>\n<tr>\n");
      for (int i = 0; i < t.Header.Count; i++) Cell ("th", t.Header[i], t.Aligns[i]);
      mSb.Append ("</tr>\n</thead>\n");
      if (t.Rows.Count > 0) {
         mSb.Append ("<tbody>\n");
         foreach (var row in t.Rows) {
            mSb.Append ("<tr>\n");
            for (int i = 0; i < row.Count; i++) Cell ("td", row[i], t.Aligns[i]);
            mSb.Append ("</tr>\n");
         }
         mSb.Append ("</tbody>\n");
      }
      mSb.Append ("</table>\n</div>\n");

      void Cell (string tag, List<Inline> content, TableAlign align) {
         var style = align switch {
            TableAlign.Left => " style=\"text-align:left\"",
            TableAlign.Center => " style=\"text-align:center\"",
            TableAlign.Right => " style=\"text-align:right\"",
            _ => ""
         };
         mSb.Append ($"<{tag}{style}>");
         Inlines (content);
         mSb.Append ($"</{tag}>\n");
      }
   }
   #endregion

   #region Inlines --------------------------------------------------
   void Inlines (List<Inline> inlines) {
      foreach (var inline in inlines) {
         switch (inline) {
            case TextInline t: mSb.Append (Escape (t.Text)); break;
            case CodeInline c: mSb.Append ("<code>").Append (Escape (c.Code)).Append ("</code>"); break;
            case EmphasisInline e:
               var tag = e.Strong ? "strong" : "em";
               mSb.Append ($"<{tag}>"); Inlines (e.Children); mSb.Append ($"</{tag}>");
               break;
            case StrikeInline s: mSb.Append ("<del>"); Inlines (s.Children); mSb.Append ("</del>"); break;
            case LinkInline l:
               var href = mOptions.LinkUrl?.Invoke (l.Url) ?? l.Url;
               mSb.Append ($"<a href=\"{Escape (href)}\"{TitleAttr (l.Title)}>"); Inlines (l.Children); mSb.Append ("</a>");
               break;
            case ImageInline img:
               var src = mOptions.ImageUrl?.Invoke (img.Url) ?? img.Url;
               mSb.Append ($"<img src=\"{Escape (src)}\" alt=\"{Escape (PlainText (img.Alt))}\"{TitleAttr (img.Title)}>");
               break;
            case LineBreakInline br: mSb.Append (br.Hard ? "<br>\n" : "\n"); break;
            case HtmlInline html: mSb.Append (RawHtml (html.Html)); break;
         }
      }
   }

   /// <summary>The text of inlines without any markup (for alt text and heading ids).</summary>
   public static string PlainText (IEnumerable<Inline> inlines) {
      var sb = new StringBuilder ();
      foreach (var i in inlines) {
         sb.Append (i switch {
            TextInline t => t.Text,
            CodeInline c => c.Code,
            EmphasisInline e => PlainText (e.Children),
            StrikeInline s => PlainText (s.Children),
            LinkInline l => PlainText (l.Children),
            ImageInline img => PlainText (img.Alt),
            LineBreakInline => " ",
            HtmlInline { Html: ['&', ..] } entity => WebUtility.HtmlDecode (entity.Html),
            _ => ""
         });
      }
      return sb.ToString ();
   }
   #endregion

   #region Raw HTML -------------------------------------------------
   // Sends the image and link addresses in raw HTML through the same functions as those written in Markdown.
   // Everything else stays exactly as it was written.
   string RawHtml (string html) => TagRx ().Replace (html, tag => {
      var name = tag.Groups[1].Value.ToLowerInvariant (); // empty for a comment, script, style, pre or textarea
      mHasH1 |= name == "h1";
      return name switch {
         "img" or "source" or "video" or "audio" => Rewrite (tag.Value, mOptions.ImageUrl, "src", "srcset", "poster"),
         "a" => Rewrite (tag.Value, mOptions.LinkUrl, "href"),
         _ => tag.Value
      };
   });

   static string Rewrite (string tag, Func<string, string>? url, params string[] attributes) =>
      url is null ? tag : AttributeRx ().Replace (tag, attr => {
         var name = attr.Groups[1].Value;
         if (!attributes.Contains (name, StringComparer.OrdinalIgnoreCase)) return attr.Value;
         var value = attr.Groups[2].Value;
         var old = WebUtility.HtmlDecode (value[0] is '"' or '\'' ? value[1..^1] : value);
         var now = name.Equals ("srcset", StringComparison.OrdinalIgnoreCase) ? SrcsetRx ().Replace (old, m => url (m.Value)) : url (old);
         return now == old ? attr.Value : $"{name}=\"{Escape (now)}\"";
      });

   // A start tag with its attributes. Comments and the content of script, style, pre and textarea are matched whole, to skip them.
   [GeneratedRegex (@"<!--[\s\S]*?(?:-->|\z)|<(?:script|style|pre|textarea)(?=[\s/>])[\s\S]*?(?:</(?:script|style|pre|textarea)|\z)" +
      @"|<(?>([a-z][\w-]*)(?:[^<>""']+|""[^""]*""|'[^']*')*)>", RegexOptions.IgnoreCase)]
   private static partial Regex TagRx ();
   [GeneratedRegex (@"(?<=[\s""'/])([^\s=<>""'/]+)\s*=\s*(""[^""]*""|'[^']*'|[^\s""'<>]+)|""[^""]*""|'[^']*'")]
   private static partial Regex AttributeRx ();
   // The addresses in "logo.png, large.png 2x": what comes first, or first after a comma.
   [GeneratedRegex (@"[^\s,](?<=(?:^|,)\s*.)(?:\S*[^\s,])?")]
   private static partial Regex SrcsetRx ();
   #endregion

   #region Helpers --------------------------------------------------
   /// <summary>Escapes text for HTML content and attribute values.</summary>
   public static string Escape (string text) =>
      text.Replace ("&", "&amp;").Replace ("<", "&lt;").Replace (">", "&gt;").Replace ("\"", "&quot;");

   // GitHub-style heading anchor: "Hello, World!" -> "hello-world"
   static string Slug (string text) {
      var sb = new StringBuilder ();
      foreach (var c in text.Trim ().ToLowerInvariant ()) {
         if (char.IsLetterOrDigit (c) || c is '-' or '_') sb.Append (c);
         else if (c == ' ') sb.Append ('-');
      }
      return sb.Length == 0 ? "section" : sb.ToString ();
   }

   string UniqueId (string slug) {
      if (mIds.TryAdd (slug, 0)) return slug;
      int n = mIds[slug]; // continue counting where the last heading with this text stopped
      string id;
      do id = $"{slug}-{++n}"; while (!mIds.TryAdd (id, 0));
      mIds[slug] = n;
      return id;
   }

   string LineAttr (Block b) => mOptions.SourceLines ? $" data-line=\"{b.Line}\"" : "";
   static string TitleAttr (string? title) => title is null ? "" : $" title=\"{Escape (title)}\"";

   readonly RenderOptions mOptions;
   readonly StringBuilder mSb = new ();
   readonly Dictionary<string, int> mIds = [];   // every id in use, with the last number added to it
   readonly List<HeadingInfo> mHeadings = [];
   bool mHasH1;
   string mCheckbox = "";                        // task list checkbox waiting for its paragraph to start
   #endregion
}

/// <summary>A heading as rendered: its level, the id attribute it was given, and its plain text.</summary>
public sealed record HeadingInfo (int Level, string Id, string Text);

/// <summary>Rendered HTML plus the document's headings.</summary>
public sealed record RenderResult (string Html, IReadOnlyList<HeadingInfo> Headings) {
   /// <summary>True when the page has a level 1 heading, written as Markdown or as a raw &lt;h1&gt; tag.</summary>
   public bool HasH1 { get; init; } = Headings.Any (h => h.Level == 1);
}
