using Md2h.Markdown;

namespace Md2h.Html;

/// <summary>Options for <see cref="HtmlRenderer"/>.</summary>
public sealed class RenderOptions {
   /// <summary>Rewrites an image path from the Markdown into the &lt;img src&gt; used in the page.</summary>
   public Func<string, string>? ImageUrl { get; init; }
   /// <summary>Rewrites a link target from the Markdown into the &lt;a href&gt; used in the page.</summary>
   public Func<string, string>? LinkUrl { get; init; }
   /// <summary>Adds data-line="N" (zero-based source line) to blocks, so a preview can scroll to match an editor.</summary>
   public bool SourceLines { get; init; }
}

/// <summary>Renders a parsed <see cref="MarkdownDocument"/> to an HTML fragment (the content of &lt;main&gt;).</summary>
public sealed class HtmlRenderer {
   #region Public API -----------------------------------------------
   public static string Render (string markdown, RenderOptions? options = null) =>
      Render (MarkdownDocument.Parse (markdown), options);

   public static string Render (MarkdownDocument document, RenderOptions? options = null) =>
      RenderDocument (document, options).Html;

   /// <summary>Renders the document and also returns its headings (with the ids used in the HTML), for a table of contents.</summary>
   public static RenderResult RenderDocument (MarkdownDocument document, RenderOptions? options = null) {
      var r = new HtmlRenderer (options ?? new RenderOptions ());
      r.Blocks (document.Children, tight: false);
      return new RenderResult (r.mSb.ToString (), r.mHeadings);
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
            mSb.Append ($"<h{h.Level} id=\"{id}\"{LineAttr (h)}>");
            Inlines (h.Inlines);
            mSb.Append ($"</h{h.Level}>\n");
            break;

         case ParagraphBlock p when tight: // paragraphs in tight list items have no <p>
            Inlines (p.Inlines);
            mSb.Append ('\n');
            break;

         case ParagraphBlock p:
            mSb.Append ($"<p{LineAttr (p)}>");
            Inlines (p.Inlines);
            mSb.Append ("</p>\n");
            break;

         case CodeBlock c:
            Code (c);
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
            mSb.Append (html.Html).Append ('\n');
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
      "ts" or "typescript" or "ng" or "angular" or "ang" => new AngularTypeScriptHighlighter ().Highlight (code),
      "js" or "javascript" or "jsx" or "mjs" => new JavaScriptHighLight ().Highlight (code),
      "html" or "htm" or "xhtml" => new HtmlHighLight ().Highlight (code),
      "css" => new CssHighLight ().Highlight (code),
      _ => Escape (code)
   };

   void List (ListBlock l) {
      var tag = l.Ordered ? "ol" : "ul";
      var start = l.Ordered && l.Start != 1 ? $" start=\"{l.Start}\"" : "";
      var cls = l.Items.Any (i => i.Checked is not null) ? " class=\"task-list\"" : "";
      mSb.Append ($"<{tag}{start}{cls}{LineAttr (l)}>\n");
      foreach (var item in l.Items) {
         mSb.Append (item.Checked is null ? $"<li{LineAttr (item)}>" : $"<li class=\"task-item\"{LineAttr (item)}>");
         if (item.Checked is { } done) mSb.Append (done ? "<input type=\"checkbox\" disabled checked> " : "<input type=\"checkbox\" disabled> ");
         if (!l.Tight && item.Children.Count > 0) mSb.Append ('\n');
         Blocks (item.Children, l.Tight);
         if (l.Tight && mSb.Length > 0 && mSb[^1] == '\n') mSb.Length--; // keep "<li>text</li>" on one line
         mSb.Append ("</li>\n");
      }
      mSb.Append ($"</{tag}>\n");
   }

   void Table (TableBlock t) {
      mSb.Append ($"<table{LineAttr (t)}>\n<thead>\n<tr>\n");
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
      mSb.Append ("</table>\n");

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
            case HtmlInline html: mSb.Append (html.Html); break;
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
            _ => ""
         });
      }
      return sb.ToString ();
   }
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
      var id = slug;
      for (int n = 1; !mIds.Add (id); n++) id = $"{slug}-{n}";
      return id;
   }

   string LineAttr (Block b) => mOptions.SourceLines ? $" data-line=\"{b.Line}\"" : "";
   static string TitleAttr (string? title) => title is null ? "" : $" title=\"{Escape (title)}\"";

   readonly RenderOptions mOptions;
   readonly StringBuilder mSb = new ();
   readonly HashSet<string> mIds = [];
   readonly List<HeadingInfo> mHeadings = [];
   #endregion
}

/// <summary>A heading as rendered: its level, the id attribute it was given, and its plain text.</summary>
public sealed record HeadingInfo (int Level, string Id, string Text);

/// <summary>Rendered HTML plus the document's headings.</summary>
public sealed record RenderResult (string Html, IReadOnlyList<HeadingInfo> Headings);
