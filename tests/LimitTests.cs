using System.Diagnostics;
using Md2h.Html;
using Md2h.Markdown;

namespace Md2h.Tests;

/// <summary>Extreme input: nothing may overflow the stack (which would end the program) or take ages.</summary>
public class LimitTests {
   static string Repeat (string s, int count) => string.Concat (Enumerable.Repeat (s, count));

   // Renders on a thread with a 1 MB stack, like the editor's main thread. A stack overflow ends the whole test run.
   static string Render (string md) {
      var html = "";
      Exception? error = null;
      var thread = new Thread (() => { try { html = HtmlRenderer.Render (md, new RenderOptions { SourceLines = true }); } catch (Exception ex) { error = ex; } }, 1 << 20);
      var watch = Stopwatch.StartNew ();
      thread.Start ();
      thread.Join ();
      Assert.Null (error);
      Assert.True (watch.ElapsedMilliseconds < 3000, $"\"{md[..Math.Min (md.Length, 20)]}...\" took {watch.ElapsedMilliseconds} ms");
      return html;
   }

   [Theory]
   [InlineData (">")]
   [InlineData ("> ")]
   [InlineData ("- ")]
   [InlineData ("+ ")]
   [InlineData ("1. ")]
   [InlineData ("*a ")]
   [InlineData ("**a ")]
   [InlineData ("[")]
   [InlineData ("![")]
   [InlineData ("~~a ")]
   [InlineData ("> - ")]
   [InlineData ("- > 1. ")]
   [InlineData ("- *a ")]
   [InlineData ("[*a ![")]
   public void DeepNestingIsSafe (string marker) {
      Render (Repeat (marker, 10_000));
      Render (Repeat (marker, 10_000) + "x");
      Render (Repeat (marker, 100) + Repeat ("**a *b ", 5_000) + Repeat ("c* d** ", 5_000)); // deep blocks and deep inlines together
   }

   [Theory]
   [InlineData ("*a ", "b* ")]
   [InlineData ("**a ", "b** ")]
   [InlineData ("~~a ", "b~~ ")]
   [InlineData ("![", "](u)")]
   [InlineData ("[", "](u)")]
   [InlineData ("[", "]")]
   [InlineData ("*a ![", "](u) b* ")]
   public void DeepClosedNestingIsSafe (string open, string close) => Render (Repeat (open, 10_000) + "x" + Repeat (close, 10_000));

   [Fact]
   public void TextBelowTheLimitIsKept () {
      var html = Render (Repeat ("> ", 150) + "end");
      Assert.Equal (100, html.Split ("<blockquote").Length - 1);
      Assert.Contains (Repeat ("&gt; ", 50) + "end</p>", html);

      html = Render (Repeat ("*a ", 150) + "`x` " + Repeat ("b* ", 150));
      Assert.Equal (100, html.Split ("<em>").Length - 1);
      Assert.Contains (Repeat ("a ", 50), html);
      Assert.Contains ("<code>x</code>", html);
   }

   [Fact]
   public void PlainTextOfDeepNestingIsSafe () {
      var inlines = ((ParagraphBlock)MarkdownDocument.Parse (Repeat ("*a ", 10_000) + Repeat ("b* ", 10_000)).Children[0]).Inlines;
      var length = 0;
      var thread = new Thread (() => length = HtmlRenderer.PlainText (inlines).Length, 1 << 20);
      thread.Start ();
      thread.Join ();
      Assert.True (length > 30_000);
   }

   [Theory] // each of these took between several seconds and minutes at 100 KB
   [InlineData ("# a\n")]             // the same heading again and again
   [InlineData ("- a\nb\n")]
   [InlineData ("[a](b (")]
   [InlineData ("[a](")]
   [InlineData ("![ h")]
   [InlineData ("[")]
   [InlineData ("<!--")]
   [InlineData ("*a")]
   public void RepeatedTextIsFast (string s) => Render (Repeat (s, 100_000 / s.Length));

   [Fact]
   public void LongRunsAreFast () {
      Render ("- a\n" + Repeat ("b\n", 50_000));
      Render ("http://a" + new string (')', 100_000));
      Render (Repeat ("[", 50_000) + Repeat ("[a](b)", 8_000));
      Render (Repeat ("> ", 90) + "# a" + new string (' ', 100_000) + "x");
      Render (new string ('~', 50_000) + new string ('a', 50_000) + "`");
      Render (Repeat ("a|", 20_000) + "\n" + Repeat ("-|", 20_000) + "\n" + Repeat ("1\n", 10_000)); // 200 million missing cells
      Render ("<div>\n" + Repeat ("<a ", 33_000));
      Render ("<div>\n<" + new string ('a', 100_000));
      Render (Repeat ("\\``", 33_000)); // code that seems to start again and again and never ends
      Render ("a|b\n-|-\n" + Repeat ("\\``", 33_000));
   }
}
