using Md2h;
using Md2h.Html;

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
   [InlineData ("####### seven", "<p>####### seven</p>")]
   [InlineData ("#NoSpace", "<p>#NoSpace</p>")]
   [InlineData ("Title\n===", "<h1 id=\"title\">Title</h1>")]
   [InlineData ("Sub\n---", "<h2 id=\"sub\">Sub</h2>")]
   public void Headings (string md, string html) => Assert.Equal (html, Html (md));

   [Fact]
   public void HeadingIdsAreUnique () =>
      Assert.Equal ("<h1 id=\"a\">A</h1>\n<h2 id=\"a-1\">A</h2>", Html ("# A\n## A"));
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
   public void Links (string md, string html) => Assert.Equal (html, Html (md));

   [Fact]
   public void ReferenceLinks () {
      var md = "[full][R] and [r][] and [r]\n\n[r]: http://r.com \"Title\"";
      var link = "<a href=\"http://r.com\" title=\"Title\">";
      Assert.Equal ($"<p>{link}full</a> and {link}r</a> and {link}r</a></p>", Html (md));
   }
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

   [Fact]
   public void CodeBlockHasCopyButton () =>
      Assert.Contains ("<button class=\"copy-btn\"", Html ("```\nx\n```"));
   #endregion

   #region Tables ---------------------------------------------------
   [Fact]
   public void TableWithAlignment () => Assert.Equal (
      "<table>\n<thead>\n<tr>\n<th style=\"text-align:left\">A</th>\n<th style=\"text-align:right\">B</th>\n</tr>\n</thead>\n" +
      "<tbody>\n<tr>\n<td style=\"text-align:left\"><strong>1</strong></td>\n<td style=\"text-align:right\">2</td>\n</tr>\n</tbody>\n</table>",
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

   [Fact]
   public void LinesAroundTableAreKept () { // used to drop the line after a table
      var html = Html ("Before\n| A |\n|---|\n| 1 |\n\nAfter");
      Assert.StartsWith ("<p>Before</p>\n<table>", html);
      Assert.EndsWith ("</table>\n<p>After</p>", html);
   }
   #endregion

   #region HTML -----------------------------------------------------
   [Theory]
   [InlineData ("<div>\n*x*\n</div>", "<div>\n*x*\n</div>")]
   [InlineData ("<!-- note -->", "<!-- note -->")]
   [InlineData ("<details>\n<summary>S</summary>\n\nBody\n</details>", "<details>\n<summary>S</summary>\n<p>Body</p>\n</details>")]
   public void HtmlBlocks (string md, string html) => Assert.Equal (html, Html (md));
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
