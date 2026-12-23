using Md2h;
using Md2h.Html;
using Md2h.Markdown;
using Md2h.Site;

namespace Md2h.Tests;

/// <summary>Markdown → HTML behaviour of the parser and renderer.</summary>
public class MarkdownTests {
   static string Html (string md) => HtmlRenderer.Render (md).TrimEnd ('\n');

   #region Headings -------------------------------------------------
   [Theory]
   [InlineData ("# A", "<h1 id=\"a\">A</h1>")]
   [InlineData ("###### F", "<h6 id=\"f\">F</h6>")]
   [InlineData ("## Title ##", "<h2 id=\"title\">Title</h2>")]
   [InlineData ("# C#", "<h1 id=\"c\">C#</h1>")]
   [InlineData ("# C# ##  ", "<h1 id=\"c\">C#</h1>")]
   [InlineData ("## ##", "<h2 id=\"section\"></h2>")]
   [InlineData ("####### seven", "<p>####### seven</p>")]
   [InlineData ("#NoSpace", "<p>#NoSpace</p>")]
   [InlineData ("Title\n===", "<h1 id=\"title\">Title</h1>")]
   [InlineData ("Sub\n---", "<h2 id=\"sub\">Sub</h2>")]
   public void Headings (string md, string html) => Assert.Equal (html, Html (md));

   [Theory]
   [InlineData ("# A\n## A", "<h1 id=\"a\">A</h1>\n<h2 id=\"a-1\">A</h2>")]
   [InlineData ("# A-1\n# A\n# A\n# A", "<h1 id=\"a-1\">A-1</h1>\n<h1 id=\"a\">A</h1>\n<h1 id=\"a-2\">A</h1>\n<h1 id=\"a-3\">A</h1>")]
   public void HeadingIdsAreUnique (string md, string html) => Assert.Equal (html, Html (md));
   #endregion

   #region Paragraphs and breaks ------------------------------------
   [Theory]
   [InlineData ("a\nb", "<p>a\nb</p>")]
   [InlineData ("a\n\nb", "<p>a</p>\n<p>b</p>")]
   [InlineData ("a  \nb", "<p>a<br>\nb</p>")]
   [InlineData ("a\\\nb", "<p>a<br>\nb</p>")]
   [InlineData ("---", "<hr>")]
   [InlineData ("* * *", "<hr>")]
   [InlineData ("___", "<hr>")]
   [InlineData ("a\n\n---\nb", "<p>a</p>\n<hr>\n<p>b</p>")]
   public void ParagraphsAndBreaks (string md, string html) => Assert.Equal (html, Html (md));
   #endregion

   #region Inlines --------------------------------------------------
   [Theory]
   [InlineData ("*a* **b** ***c***", "<p><em>a</em> <strong>b</strong> <em><strong>c</strong></em></p>")]
   [InlineData ("_a_ __b__", "<p><em>a</em> <strong>b</strong></p>")]
   [InlineData ("my_var_name and _em_", "<p>my_var_name and <em>em</em></p>")]
   [InlineData ("2 * 3 * 4", "<p>2 * 3 * 4</p>")]
   [InlineData ("**bold *nested* text**", "<p><strong>bold <em>nested</em> text</strong></p>")]
   [InlineData ("~~gone~~ but ~5 min", "<p><del>gone</del> but ~5 min</p>")]
   [InlineData ("`a<b`", "<p><code>a&lt;b</code></p>")]
   [InlineData ("`` a`b ``", "<p><code>a`b</code></p>")]
   [InlineData ("`*not em*`", "<p><code>*not em*</code></p>")]
   [InlineData ("\\*not em\\*", "<p>*not em*</p>")]
   [InlineData ("a < b & c", "<p>a &lt; b &amp; c</p>")]
   [InlineData ("press <kbd>K</kbd> &copy;", "<p>press <kbd>K</kbd> &copy;</p>")]
   [InlineData ("C:\\a_b\\c_d", "<p>C:\\a_b\\c_d</p>")]
   public void Inlines (string md, string html) => Assert.Equal (html, Html (md));

   [Theory]
   [InlineData ("[x](http://a.com \"T\")", "<p><a href=\"http://a.com\" title=\"T\">x</a></p>")]
   [InlineData ("[**b**](u)", "<p><a href=\"u\"><strong>b</strong></a></p>")]
   [InlineData ("[x](<a b.md>)", "<p><a href=\"a b.md\">x</a></p>")]
   [InlineData ("[x](a_(b))", "<p><a href=\"a_(b)\">x</a></p>")]
   [InlineData ("[x](http://x.com/a_b_c)", "<p><a href=\"http://x.com/a_b_c\">x</a></p>")]
   [InlineData ("[not a link]", "<p>[not a link]</p>")]
   [InlineData ("![alt *e*](p.png)", "<p><img src=\"p.png\" alt=\"alt e\"></p>")]
   [InlineData ("<https://a.com>", "<p><a href=\"https://a.com\">https://a.com</a></p>")]
   [InlineData ("<me@x.com>", "<p><a href=\"mailto:me@x.com\">me@x.com</a></p>")]
   [InlineData ("see https://a.com/x.", "<p>see <a href=\"https://a.com/x\">https://a.com/x</a>.</p>")]
   [InlineData ("(www.x.com)", "<p>(<a href=\"http://www.x.com\">www.x.com</a>)</p>")]
   [InlineData ("(www.x.com/a_(b)))).", "<p>(<a href=\"http://www.x.com/a_(b)\">www.x.com/a_(b)</a>))).</p>")]
   public void Links (string md, string html) => Assert.Equal (html, Html (md));

   [Theory] // &amp; in an address used to become &amp;amp;
   [InlineData ("[a](https://x.com/?a=1&amp;b=2)", "<p><a href=\"https://x.com/?a=1&amp;b=2\">a</a></p>")]
   [InlineData ("[a](https://x.com/?a=1&copy=2)", "<p><a href=\"https://x.com/?a=1&amp;copy=2\">a</a></p>")]
   [InlineData ("[a](u \"&uuml;\")", "<p><a href=\"u\" title=\"\u00FC\">a</a></p>")]
   [InlineData ("[a](u\\&amp;)", "<p><a href=\"u&amp;amp;\">a</a></p>")]
   [InlineData ("https://a.com/?q=a&amp;b=1", "<p><a href=\"https://a.com/?q=a&amp;b=1\">https://a.com/?q=a&amp;b=1</a></p>")]
   [InlineData ("<https://a.com/?q=a&amp;b=1>", "<p><a href=\"https://a.com/?q=a&amp;b=1\">https://a.com/?q=a&amp;b=1</a></p>")]
   [InlineData ("https://a.com/x&quot; b", "<p><a href=\"https://a.com/x\">https://a.com/x</a>&quot; b</p>")]
   public void EntitiesInLinks (string md, string html) => Assert.Equal (html, Html (md));

   [Fact]
   public void ReferenceLinks () {
      var md = "[full][R] and [r][] and [r]\n\n[r]: http://r.com \"Title\"";
      var link = "<a href=\"http://r.com\" title=\"Title\">";
      Assert.Equal ($"<p>{link}full</a> and {link}r</a> and {link}r</a></p>", Html (md));
   }

   [Theory]
   [InlineData ("[r]: <my file.md>", "<p><a href=\"my file.md\">r</a></p>")]
   [InlineData ("[r]: http://x \"a \\\"q\\\" b\"", "<p><a href=\"http://x\" title=\"a &quot;q&quot; b\">r</a></p>")]
   [InlineData ("[r]: http://x?a&amp;b '&uuml;'", "<p><a href=\"http://x?a&amp;b\" title=\"\u00FC\">r</a></p>")]
   [InlineData ("[r]: http://x\n  (T)", "<p><a href=\"http://x\" title=\"T\">r</a></p>")]
   [InlineData ("[r]: http://x\n\"T\" text", "<p><a href=\"http://x\">r</a></p>\n<p>&quot;T&quot; text</p>")]
   public void ReferenceDefinitions (string definition, string html) => Assert.Equal (html, Html ("[r]\n\n" + definition));

   [Theory] // a one-word footnote used to disappear from the page and turn into a link
   [InlineData ("Text[^1].\n\n[^1]: Note", "<p>Text[^1].</p>\n<p>[^1]: Note</p>")]
   [InlineData ("Text[^1].\n\n[^1]: Longer note.", "<p>Text[^1].</p>\n<p>[^1]: Longer note.</p>")]
   public void FootnotesKeepTheirText (string md, string html) => Assert.Equal (html, Html (md));
   #endregion

   #region Lists ----------------------------------------------------
   [Theory]
   [InlineData ("- a\n- b", "<ul>\n<li>a</li>\n<li>b</li>\n</ul>")]
   [InlineData ("* x\n* y", "<ul>\n<li>x</li>\n<li>y</li>\n</ul>")]
   [InlineData ("1. a\n2. b", "<ol>\n<li>a</li>\n<li>b</li>\n</ol>")]
   [InlineData ("3) a\n4) b", "<ol start=\"3\">\n<li>a</li>\n<li>b</li>\n</ol>")]
   [InlineData ("- a\n  - b", "<ul>\n<li>a\n<ul>\n<li>b</li>\n</ul></li>\n</ul>")]
   [InlineData ("- a\n\n- b", "<ul>\n<li>\n<p>a</p>\n</li>\n<li>\n<p>b</p>\n</li>\n</ul>")]
   [InlineData ("- a\n* b", "<ul>\n<li>a</li>\n</ul>\n<ul>\n<li>b</li>\n</ul>")]
   [InlineData ("Text\n- a", "<p>Text</p>\n<ul>\n<li>a</li>\n</ul>")]
   [InlineData ("- a\nlazy", "<ul>\n<li>a\nlazy</li>\n</ul>")]
   [InlineData ("Year\n2024. was good", "<p>Year\n2024. was good</p>")]
   public void Lists (string md, string html) => Assert.Equal (html, Html (md));

   [Fact]
   public void TaskLists () => Assert.Equal (
      "<ul class=\"task-list\">\n<li class=\"task-item\"><input type=\"checkbox\" disabled> todo</li>\n" +
      "<li class=\"task-item\"><input type=\"checkbox\" disabled checked> done</li>\n</ul>",
      Html ("- [ ] todo\n- [x] done"));

   [Theory] // the checkbox used to stand on a line of its own above the text
   [InlineData ("- [ ] Call Anna\n\n- [x] Send",
      "<ul class=\"task-list\">\n<li class=\"task-item\">\n<p><input type=\"checkbox\" disabled> Call Anna</p>\n</li>\n" +
      "<li class=\"task-item\">\n<p><input type=\"checkbox\" disabled checked> Send</p>\n</li>\n</ul>")]
   [InlineData ("- [ ] a\n\n  more",
      "<ul class=\"task-list\">\n<li class=\"task-item\">\n<p><input type=\"checkbox\" disabled> a</p>\n<p>more</p>\n</li>\n</ul>")]
   [InlineData ("- [ ] # H\n\n  more",
      "<ul class=\"task-list\">\n<li class=\"task-item\"><input type=\"checkbox\" disabled> \n<h1 id=\"h\">H</h1>\n<p>more</p>\n</li>\n</ul>")]
   public void TaskListsWithBlankLines (string md, string html) => Assert.Equal (html, Html (md));

   [Fact]
   public void CodeInsideListItem () {
      var html = Html ("1. step\n\n   ```\n   run\n   ```");
      Assert.Contains ("<li>\n<p>step</p>\n<div class=\"code-container\">", html);
      Assert.Contains ("<code>run</code>", html);
   }
   #endregion

   #region Quotes ---------------------------------------------------
   [Theory]
   [InlineData ("> a\n> b", "<blockquote>\n<p>a\nb</p>\n</blockquote>")]
   [InlineData ("> a\nlazy", "<blockquote>\n<p>a\nlazy</p>\n</blockquote>")]
   [InlineData ("> > x", "<blockquote>\n<blockquote>\n<p>x</p>\n</blockquote>\n</blockquote>")]
   [InlineData ("> - a\n> - b", "<blockquote>\n<ul>\n<li>a</li>\n<li>b</li>\n</ul>\n</blockquote>")]
   [InlineData ("> # T", "<blockquote>\n<h1 id=\"t\">T</h1>\n</blockquote>")]
   public void Quotes (string md, string html) => Assert.Equal (html, Html (md));

   [Theory]
   [InlineData ("> [!NOTE]\n> a", "<div class=\"alert alert-note\">\n<p class=\"alert-title\">Note</p>\n<p>a</p>\n</div>")]
   [InlineData ("> [!tip]\n> - a", "<div class=\"alert alert-tip\">\n<p class=\"alert-title\">Tip</p>\n<ul>\n<li>a</li>\n</ul>\n</div>")]
   [InlineData ("> [!IMPORTANT]\n>\n> a", "<div class=\"alert alert-important\">\n<p class=\"alert-title\">Important</p>\n<p>a</p>\n</div>")]
   [InlineData ("> [!WARNING]  \na", "<div class=\"alert alert-warning\">\n<p class=\"alert-title\">Warning</p>\n<p>a</p>\n</div>")]
   [InlineData ("> [!CAUTION]\n> a\n>\n> b", "<div class=\"alert alert-caution\">\n<p class=\"alert-title\">Caution</p>\n<p>a</p>\n<p>b</p>\n</div>")]
   [InlineData ("> [!NOTE]", "<blockquote>\n<p>[!NOTE]</p>\n</blockquote>")]
   [InlineData ("> [!NOTE] a\n> b", "<blockquote>\n<p>[!NOTE] a\nb</p>\n</blockquote>")]
   [InlineData ("> [!OTHER]\n> a", "<blockquote>\n<p>[!OTHER]\na</p>\n</blockquote>")]
   [InlineData ("> a\n> [!NOTE]\n> b", "<blockquote>\n<p>a\n[!NOTE]\nb</p>\n</blockquote>")]
   public void Alerts (string md, string html) => Assert.Equal (html, Html (md));

   [Fact]
   public void AlertsKeepSourceLines () =>
      Assert.Equal ("<p data-line=\"0\">x</p>\n<div class=\"alert alert-note\" data-line=\"2\">\n<p class=\"alert-title\">Note</p>\n<p data-line=\"3\">a</p>\n</div>",
         HtmlRenderer.Render ("x\n\n> [!NOTE]\n> a", new RenderOptions { SourceLines = true }).TrimEnd ());
   #endregion

   #region Code -----------------------------------------------------
   [Fact]
   public void FencedCodeIsEscaped () =>
      Assert.Contains ("<pre class=\"code-block\"><code>&lt;div&gt; &amp;</code></pre>", Html ("```\n<div> &\n```"));

   [Fact]
   public void FencedCodeKeepsIndentationAndBlankLines () =>
      Assert.Contains ("<code>a\n\n    b</code>", Html ("~~~\na\n\n    b\n~~~"));

   [Fact]
   public void UnclosedFenceRunsToEnd () => Assert.Contains ("<code>x\n# not a heading</code>", Html ("```\nx\n# not a heading"));

   [Fact]
   public void IndentedCode () => Assert.Contains ("<code>code &lt;here&gt;</code>", Html ("    code <here>"));

   [Fact]
   public void CSharpIsHighlighted () {
      var html = Html ("```cs\nint x;\n```");
      Assert.Contains ("<code class=\"language-cs\">", html);
      Assert.Contains (new CSharpHighLight ().Highlight ("int x;"), html);
   }

   [Fact]
   public void CssUsesTheCssHighlighterNotCSharp () =>
      Assert.Contains (new CssHighLight ().Highlight ("a { color: red; }"), Html ("```css\na { color: red; }\n```"));

   [Theory] // only the first word of the line after ``` is the language
   [InlineData ("cs {1,2}", "cs")]
   [InlineData ("cs{1,2}", "cs")]
   [InlineData ("js title=\"a.js\"", "js")]
   [InlineData ("C#", "c#")]
   [InlineData ("c++", "c++")]
   [InlineData ("ts:app.ts", "ts")]
   public void LanguageIsTheFirstWord (string info, string language) =>
      Assert.Contains ($"<code class=\"language-{language}\">", Html ($"```{info}\nx\n```"));

   [Fact]
   public void CodeBlockHasCopyButton () =>
      Assert.Contains ("<button class=\"copy-btn\"", Html ("```\nx\n```"));
   #endregion

   #region Tables ---------------------------------------------------
   [Fact]
   public void TableWithAlignment () => Assert.Equal (
      "<div class=\"table-wrap\" tabindex=\"0\">\n" +
      "<table>\n<thead>\n<tr>\n<th style=\"text-align:left\">A</th>\n<th style=\"text-align:right\">B</th>\n</tr>\n</thead>\n" +
      "<tbody>\n<tr>\n<td style=\"text-align:left\"><strong>1</strong></td>\n<td style=\"text-align:right\">2</td>\n</tr>\n</tbody>\n</table>\n</div>",
      Html ("| A | B |\n|:--|--:|\n| **1** | 2 |"));

   [Fact]
   public void TableWithoutOuterPipesAndShortRows () {
      var html = Html ("A | B\n--|--\n1");
      Assert.Contains ("<td>1</td>\n<td></td>", html);
   }

   [Fact]
   public void EscapedPipeAndPipeInCodeStayInCell () {
      var html = Html ("| A | B |\n|---|---|\n| a \\| b | `x|y` |");
      Assert.Contains ("<td>a | b</td>", html);
      Assert.Contains ("<td><code>x|y</code></td>", html);
   }

   [Theory] // a single backtick used to swallow the rest of the row
   [InlineData ("| \\` | Tick | x |", "`", "Tick", "x")]
   [InlineData ("| ` | Tick | x |", "`", "Tick", "x")]
   [InlineData ("| ``` | `a` | x |", "```", "<code>a</code>", "x")]
   [InlineData ("| `C:\\temp\\` | `a|b` | C:\\x\\ |", "<code>C:\\temp\\</code>", "<code>a|b</code>", "C:\\x\\")]
   [InlineData ("| `` a`|b `` | \\*x\\* | a\\|b |", "<code>a`|b</code>", "*x*", "a|b")]
   public void BackticksInTableRows (string row, string a, string b, string c) =>
      Assert.Contains ($"<tr>\n<td>{a}</td>\n<td>{b}</td>\n<td>{c}</td>\n</tr>", Html ("| A | B | C |\n|---|---|---|\n" + row));

   [Fact]
   public void LinesAroundTableAreKept () { // used to drop the line after a table
      var html = Html ("Before\n| A |\n|---|\n| 1 |\n\nAfter");
      Assert.StartsWith ("<p>Before</p>\n<div class=\"table-wrap\" tabindex=\"0\">\n<table>", html);
      Assert.EndsWith ("</table>\n</div>\n<p>After</p>", html);
   }

   [Fact]
   public void SourceLineOfTableIsOnTheTable () =>
      Assert.Contains ("<div class=\"table-wrap\" tabindex=\"0\">\n<table data-line=\"0\">", HtmlRenderer.Render ("| A |\n|---|", new RenderOptions { SourceLines = true }));
   #endregion

   #region HTML -----------------------------------------------------
   [Theory]
   [InlineData ("<div>\n*x*\n</div>", "<div>\n*x*\n</div>")]
   [InlineData ("<!-- note -->", "<!-- note -->")]
   [InlineData ("<details>\n<summary>S</summary>\n\nBody\n</details>", "<details>\n<summary>S</summary>\n<p>Body</p>\n</details>")]
   public void HtmlBlocks (string md, string html) => Assert.Equal (html, Html (md));

   static readonly RenderOptions Rewriting = new () { ImageUrl = u => "img/" + u, LinkUrl = u => u.Replace (".md", ".html") };

   [Theory] // addresses in raw HTML used to stay as written, so those images and pages were missing from the site
   [InlineData ("<p align=\"center\">\n<img src=\"a.png\" width=\"200\">\n</p>", "<p align=\"center\">\n<img src=\"img/a.png\" width=\"200\">\n</p>")]
   [InlineData ("x <img width=20 src=a.png>", "<p>x <img width=20 src=\"img/a.png\"></p>")]
   [InlineData ("x <IMG SRC = 'a.png'/>", "<p>x <IMG SRC=\"img/a.png\"/></p>")]
   [InlineData ("<div><video src='v.mp4' poster=\"p.png\"></video></div>", "<div><video src=\"img/v.mp4\" poster=\"img/p.png\"></video></div>")]
   [InlineData ("<div><picture><source srcset=\"b.png 2x\"><img src=\"a.png\"></picture></div>", "<div><picture><source srcset=\"img/b.png 2x\"><img src=\"img/a.png\"></picture></div>")]
   [InlineData ("x <img src=\"a.png\" srcset=\"a.png, b.png 2x\">", "<p>x <img src=\"img/a.png\" srcset=\"img/a.png, img/b.png 2x\"></p>")]
   [InlineData ("<audio src=\"s.mp3\"></audio>", "<p><audio src=\"img/s.mp3\"></audio></p>")]
   [InlineData ("see <a class=\"b\" href=\"guide/setup.md\">x</a>", "<p>see <a class=\"b\" href=\"guide/setup.html\">x</a></p>")]
   [InlineData ("<div><a href=\"a.md?x=1&amp;y=2\">x</a></div>", "<div><a href=\"a.html?x=1&amp;y=2\">x</a></div>")]
   [InlineData ("<div><a href=\"a.txt?x=1&y='2'\">x</a></div>", "<div><a href=\"a.txt?x=1&y='2'\">x</a></div>")]
   [InlineData ("<div><img alt=\"a > src='b'\" src=\"a.png\"></div>", "<div><img alt=\"a > src='b'\" src=\"img/a.png\"></div>")]
   [InlineData ("<div><img data-src=\"a.png\" alt='src=\"b\"'><iframe src=\"c\"></iframe></div>", "<div><img data-src=\"a.png\" alt='src=\"b\"'><iframe src=\"c\"></iframe></div>")]
   [InlineData ("<!-- <img src=\"a.png\"> -->", "<!-- <img src=\"a.png\"> -->")]
   [InlineData ("x <!-- <a href=\"a.md\"> --> y", "<p>x <!-- <a href=\"a.md\"> --> y</p>")]
   [InlineData ("<script>s = '<img src=\"a.png\">';</script><img src=\"b.png\">", "<script>s = '<img src=\"a.png\">';</script><img src=\"img/b.png\">")]
   [InlineData ("<div><pre><a href=\"a.md\"></pre><textarea>\n<img src=a.png></textarea></div>", "<div><pre><a href=\"a.md\"></pre><textarea>\n<img src=a.png></textarea></div>")]
   public void AddressesInRawHtml (string md, string html) => Assert.Equal (html, HtmlRenderer.Render (md, Rewriting).TrimEnd ('\n'));

   [Theory]
   [InlineData ("<h1 align=\"center\">T</h1>", true)]
   [InlineData ("<div>\n<H1>T</H1>\n</div>", true)]
   [InlineData ("# T", true)]
   [InlineData ("## T\n\n<h2>x</h2>\n\n<header>y</header>", false)]
   [InlineData ("<!-- <h1>T</h1> -->", false)]
   public void HasH1 (string md, bool expected) =>
      Assert.Equal (expected, HtmlRenderer.RenderDocument (MarkdownDocument.Parse (md)).HasH1);

   [Fact]
   public void SiteCopiesFilesUsedInRawHtml () {
      var dir = Directory.CreateTempSubdirectory ("md2h-tests-").FullName;
      try {
         Directory.CreateDirectory (Path.Combine (dir, "images"));
         File.WriteAllText (Path.Combine (dir, "images", "logo.png"), "png");
         File.WriteAllText (Path.Combine (dir, "setup.md"), "# Setup");
         var readme = "<p align=\"center\"><img src=\"images/logo.png\" width=\"200\"></p>\n\nSee <a href=\"setup.md\">setup</a>.";
         File.WriteAllText (Path.Combine (dir, "README.md"), readme);
         SiteBuilder.Build (dir);
         Assert.True (File.Exists (Path.Combine (dir, "ZOut", "images", "logo.png")));
         Assert.Contains ("<a href=\"setup.html\">setup</a>", File.ReadAllText (Path.Combine (dir, "ZOut", "index.html")));
         Assert.Contains ("<img src=\"data:image/png;base64,cG5n\" width=\"200\">", MdnToHtml.ToPreviewHtml (readme, dir));
      } finally { Directory.Delete (dir, recursive: true); }
   }
   #endregion

   #region Front matter ---------------------------------------------
   [Fact]
   public void FrontMatterIsNotShown () { // used to become a rule and a large heading
      var doc = MarkdownDocument.Parse ("---\ntitle: \"My: Page\"\nauthor: 'It''s me'\ndate created: 2024-01-01\ntags:\n  - a\n- b\n# note\n\nsummary: >\n  Long\n---\n\n# Hello");
      Assert.Equal ("<h1 id=\"hello\" data-line=\"13\">Hello</h1>\n", HtmlRenderer.Render (doc, new RenderOptions { SourceLines = true }));
      Assert.Equal (["author=It's me", "date created=2024-01-01", "title=My: Page"], doc.FrontMatter.Select (kv => $"{kv.Key}={kv.Value}").Order ());
      Assert.Equal ("My: Page", doc.FrontMatter["Title"]);
   }

   [Theory]
   [InlineData ("---\ntitle: x\n---\nText", 3)]
   [InlineData ("---  \r\ntitle: x\r\n...\r\nText", 3)]
   [InlineData ("---\ntitle:\n---", 3)]
   [InlineData ("---\ntitle: x\n\nText", 0)]          // never closed
   [InlineData ("---\n\nSome text.\n\n---", 0)]       // two rules around text
   [InlineData ("---\ntitle: x\nSome text\n---", 0)]
   [InlineData ("---\nhttp://x.com\n---", 0)]
   [InlineData ("---\n- a\n# b\n---", 0)]             // no key
   [InlineData ("---\n---", 0)]
   [InlineData ("\n---\ntitle: x\n---", 0)]           // not on the first line
   [InlineData (" ---\ntitle: x\n---", 0)]
   [InlineData ("----\ntitle: x\n---", 0)]
   [InlineData ("", 0)]
   public void FrontMatterLength (string md, int lines) {
      Assert.Equal (lines, MarkdownDocument.FrontMatterLength (md.Split ('\n')));
      Assert.Equal (lines == 0, Html (md) == Html ("\n" + md)); // without front matter, everything is shown
   }
   #endregion

   #region Options --------------------------------------------------
   [Fact]
   public void SourceLinesAddDataLine () =>
      Assert.Equal ("<h1 id=\"t\" data-line=\"0\">T</h1>\n<p data-line=\"2\">x</p>",
         HtmlRenderer.Render ("# T\n\nx", new RenderOptions { SourceLines = true }).TrimEnd ());

   [Fact]
   public void UrlRewriters () {
      var options = new RenderOptions { ImageUrl = u => "img/" + u, LinkUrl = u => u.Replace (".md", ".html") };
      Assert.Equal ("<p><a href=\"b.html\">b</a> <img src=\"img/p.png\" alt=\"p\"></p>",
         HtmlRenderer.Render ("[b](b.md) ![p](p.png)", options).TrimEnd ());
   }

   [Fact]
   public void WindowsLineEndingsAndTabs () =>
      Assert.Equal ("<ul>\n<li>a\n<ul>\n<li>b</li>\n</ul></li>\n</ul>", Html ("- a\r\n\t- b\r\n"));

   [Fact]
   public void EmptyInput () => Assert.Equal ("", Html (""));

   // Random Markdown-ish text must never throw or hang, however broken it is.
   [Fact]
   public void FuzzNeverThrows () {
      const string alphabet = "ab *_~`[]()!<>#-+|:\\\n\n  1.>&=x\t";
      var rnd = new Random (12345);
      for (int n = 0; n < 5000; n++) {
         var chars = new char[rnd.Next (0, 60)];
         for (int i = 0; i < chars.Length; i++) chars[i] = alphabet[rnd.Next (alphabet.Length)];
         var md = new string (chars);
         var ex = Record.Exception (() => HtmlRenderer.Render (md));
         Assert.True (ex is null, $"Input {System.Text.Json.JsonSerializer.Serialize (md)} threw {ex}");
      }
   }

   [Theory]
   [InlineData ("[[[[")]
   [InlineData ("*a **b* c**")]
   [InlineData ("- ")]
   [InlineData ("1.")]
   [InlineData (">")]
   [InlineData ("```")]
   [InlineData ("|")]
   [InlineData ("![")]
   [InlineData ("[a](")]
   [InlineData ("<")]
   public void EdgeCasesDoNotThrow (string md) => Assert.Null (Record.Exception (() => HtmlRenderer.Render (md)));
   #endregion
}
