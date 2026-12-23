using System.Text.RegularExpressions;
using Md2h.Editor;
using Md2h.Html;

namespace Md2h.Tests;

public class EditingTests {
   [Theory]
   [InlineData ("- item", 6, "\n- ")]
   [InlineData ("  * nested", 10, "\n  * ")]
   [InlineData ("3. third", 8, "\n4. ")]
   [InlineData ("9) ninth", 8, "\n10) ")]
   [InlineData ("- [x] done", 10, "\n- [ ] ")]
   [InlineData ("> quoted", 8, "\n> ")]
   [InlineData ("- ", 2, "")]          // empty item ends the list
   [InlineData ("- [ ] ", 6, "")]
   [InlineData ("plain text", 5, null)]
   [InlineData ("- item", 1, null)]     // caret inside the marker: normal Enter
   public void EnterContinuesLists (string line, int caret, string? expected) =>
      Assert.Equal (expected, MarkdownEditing.OnEnter (line, caret));

   [Fact]
   public void TabNestsUnderTheItemAbove () {
      Assert.Equal ("  - b", MarkdownEditing.IndentListItem (["- a"], "- b"));
      Assert.Equal ("   - b", MarkdownEditing.IndentListItem (["1. a"], "- b"));
      Assert.Equal ("    - c", MarkdownEditing.IndentListItem (["- a", "  - b"], "  - c"));
      Assert.Null (MarkdownEditing.IndentListItem (["- a"], "  - b"));          // already the first child
      Assert.Null (MarkdownEditing.IndentListItem (["Some text"], "- first"));   // nothing to nest under
      Assert.Null (MarkdownEditing.IndentListItem ([], "plain"));
   }

   [Fact]
   public void ShiftTabMovesToTheParentLevel () {
      Assert.Equal ("- b", MarkdownEditing.OutdentListItem (["- a"], "  - b"));
      Assert.Equal ("  - c", MarkdownEditing.OutdentListItem (["- a", "  - b"], "    - c"));
      Assert.Null (MarkdownEditing.OutdentListItem (["- a"], "- b"));
   }

   [Theory]
   [InlineData ("Title", 1, "# Title")]
   [InlineData ("# Title", 2, "## Title")]
   [InlineData ("## Title", 2, "Title")]   // same level toggles off
   [InlineData ("", 3, "### ")]
   public void Headings (string line, int level, string expected) =>
      Assert.Equal (expected, MarkdownEditing.SetHeading (line, level));

   [Fact]
   public void OutlineSkipsCodeBlocks () {
      string[] lines = ["# One", "text", "```", "# not a heading", "```", "## Two ##", "    # indented code"];
      var outline = MarkdownEditing.Outline (lines);
      Assert.Equal ([(0, 1, "One"), (5, 2, "Two")], outline);
   }

   [Fact]
   public void TableHasHeaderRuleAndRows () {
      var lines = MarkdownEditing.Table (2, 1).Split ('\n');
      Assert.Equal (3, lines.Length);
      Assert.Equal ("| Column 1 | Column 2 |", lines[0]);
      Assert.StartsWith ("| --------", lines[1]);
   }

   [Fact]
   public void TemplatesFillDateAndCaret () {
      var (text, caret) = NoteTemplates.Fill (NoteTemplates.Daily.Text, new DateTime (2026, 12, 4, 9, 30, 0));
      Assert.StartsWith ("# 2026-12-04", text);
      Assert.DoesNotContain ("{cursor}", text);
      Assert.Equal ("- [ ] ", text[(caret - 6)..caret]);
      foreach (var t in NoteTemplates.All) Assert.DoesNotContain ("{", NoteTemplates.Fill (t.Text, DateTime.Now).Text);
   }

   #region Texts with a caret or a selection ------------------------
   // Texts are written with "^" for the caret, or with "{" and "}" around the selection.
   static (string Text, int Start, int Length) Read (string s) {
      int start = s.IndexOfAny (['^', '{']), end = s.IndexOf ('}');
      return end < 0 ? (s.Remove (start, 1), start, 0) : (s.Remove (end, 1).Remove (start, 1), start, end - start - 1);
   }

   static string Show (string text, MarkdownEditing.TextEdit? edit) {
      if (edit is not { } e) return "(nothing)";
      text = text.Remove (e.Start, e.Length).Insert (e.Start, e.Text);
      return e.SelectionLength == 0 ? text.Insert (e.SelectionStart, "^")
         : text.Insert (e.SelectionStart + e.SelectionLength, "}").Insert (e.SelectionStart, "{");
   }

   static string Toggle (string s, string marker) {
      var (text, start, length) = Read (s);
      return Show (text, MarkdownEditing.ToggleInline (text, start, length, marker, "text"));
   }

   static string Block (string s, string block, int caret) {
      var (text, start, _) = Read (s);
      return Show (text, MarkdownEditing.InsertBlock (text, start, block, caret));
   }

   static string Code (string s) {
      var (text, start, length) = Read (s);
      return Show (text, MarkdownEditing.CodeBlock (text, start, length));
   }

   static string Html (string shown) => HtmlRenderer.Render (Regex.Replace (shown, "[{}^]", ""));
   #endregion

   #region Bold, italic, struck and code ----------------------------
   [Theory]
   [InlineData ("{hello} world", "**", "**{hello}** world")]
   [InlineData ("say {hello}", "*", "say *{hello}*")]
   [InlineData ("{hello}", "~~", "~~{hello}~~")]
   [InlineData ("a {b} c", "`", "a `{b}` c")]
   [InlineData ("a {hello } b", "**", "a **{hello}**  b")]         // the space stays outside
   [InlineData ("he^llo world", "**", "**he^llo** world")]           // no selection: the word under the caret
   [InlineData ("don^'t stop", "*", "*don^'t* stop")]
   [InlineData ("say hello^", "**", "say **hello**^")]               // typing goes on after the word
   [InlineData ("(^hello)", "**", "(**^hello**)")]
   [InlineData ("- ^item", "**", "- **^item**")]
   [InlineData ("^- item", "**", "- **^item**")]                     // never in front of the list marker
   [InlineData ("one {two} three", "~~", "one ~~{two}~~ three")]
   public void PressingAgainTakesTheFormattingOff (string before, string marker, string after) {
      Assert.Equal (after, Toggle (before, marker));
      Assert.Equal (Regex.Replace (before, "[{}^]", ""), Regex.Replace (Toggle (after, marker), "[{}^]", ""));
   }

   [Theory]
   [InlineData ("**{hello}** world", "**", "{hello} world")]         // markers outside the selection
   [InlineData ("{**hello**} world", "**", "{hello} world")]         // and inside it
   [InlineData ("**hello wor^ld**", "**", "hello wor^ld")]
   [InlineData ("**hello {world}**", "**", "hello {world}")]
   [InlineData ("__hel^lo__", "**", "hel^lo")]                       // underscores mean the same
   [InlineData ("_hel^lo_", "*", "hel^lo")]
   [InlineData ("**one\r\nt^wo**", "**", "one\r\nt^wo")]             // formatting over a line break
   [InlineData ("****{hello}****", "**", "{hello}")]                 // left behind by the old toggle
   [InlineData ("`` {a ` b} ``", "`", "{a ` b}")]
   public void FindsTheMarkersAroundTheText (string before, string marker, string after) => Assert.Equal (after, Toggle (before, marker));

   [Theory]
   [InlineData ("**{hello}**", "*", "***{hello}***")]
   [InlineData ("{**hello**}", "*", "*{**hello**}*")]
   [InlineData ("*{hello}*", "**", "***{hello}***")]
   [InlineData ("***{both}***", "*", "**{both}**")]
   [InlineData ("***{both}***", "**", "*{both}*")]
   [InlineData ("**a *b^b* c**", "*", "**a b^b c**")]
   [InlineData ("**a *b^b* c**", "**", "a *b^b* c")]
   [InlineData ("*a{b}c*", "**", "*a**{b}**c*")]
   [InlineData ("*a**{b}**c*", "**", "*a{b}c*")]
   public void BoldAndItalicAreToldApart (string before, string marker, string after) => Assert.Equal (after, Toggle (before, marker));

   [Theory]
   [InlineData ("{one **two** three}", "**", "**{one two three}**")]
   [InlineData ("{one **tw}o** three", "**", "**{one two}** three")]
   [InlineData ("{one **tw}o** three", "*", "*{one **two**}* three")] // markers never cross
   [InlineData ("{foo}**bar**", "**", "**{foobar}**")]
   [InlineData ("run `git pu^ll` now", "**", "run **`git pu^ll`** now")]
   [InlineData ("{a ` b}", "`", "``{a ` b}``")]                       // backticks inside code
   [InlineData ("{`a}", "`", "`` {`a} ``")]
   [InlineData ("{a `b` c}", "`", "`{a b c}`")]
   [InlineData (@"\*{hello}\*", "**", @"\***{hello}**\*")]            // escaped stars are text
   public void KeepsMarkersInPairs (string before, string marker, string after) => Assert.Equal (after, Toggle (before, marker));

   [Theory]
   [InlineData ("{one\n\ntwo}", "**{one**\n\n**two}**")]
   [InlineData ("{one\r\n\r\ntwo\r\n}", "**{one**\r\n\r\n**two}**\r\n")]
   [InlineData ("{- one\n  * two\n3. three}", "- **{one**\n  * **two**\n3. **three}**")]
   [InlineData ("{- [ ] one\n- [x] two\n> three\n# four}", "- [ ] **{one**\n- [x] **two**\n> **three**\n# **four}**")]
   [InlineData ("{- **one**\n- two}", "- **{one**\n- **two}**")]
   [InlineData ("{one\\\ntwo}", "**{one**\\\n**two}**")]              // the line break stays a line break
   [InlineData ("{one\n\n---\n\ntwo}", "**{one**\n\n---\n\n**two}**")]
   [InlineData ("{| a | b |\n|---|---|\n| c | |}", "| **{a** | **b** |\n|---|---|\n| **c}** | |")]
   public void SeveralLinesAreDoneOneByOne (string before, string after) {
      Assert.Equal (after, Toggle (before, "**"));
      Assert.DoesNotContain ("**", Html (after));
      Assert.DoesNotContain ("**", Toggle (after, "**")); // and off again
   }

   [Theory]
   [InlineData ("^", "**{text}**")]
   [InlineData ("one ^ two", "one **{text}** two")]
   [InlineData ("- ^", "- **{text}**")]
   [InlineData ("one\r\n^", "one\r\n**{text}**")]
   public void WithoutAWordThereIsTextToTypeOver (string before, string after) => Assert.Equal (after, Toggle (before, "**"));

   // Ctrl+B, type, Ctrl+B: the second press must end the bold, not remove it.
   [Theory]
   [InlineData ("**hello^**", "**", "**hello**^")]
   [InlineData ("***hello^***", "**", "***hello**^*")]
   [InlineData ("`code^` ", "`", "`code`^ ")]
   public void AtTheEndOfFormattedTextTheCaretStepsOut (string before, string marker, string after) => Assert.Equal (after, Toggle (before, marker));

   [Fact]
   public void NothingToFormat () {
      Assert.Equal ("(nothing)", Toggle ("one{  }two", "**"));
      Assert.Equal ("(nothing)", Toggle ("one{\n\n}two", "**"));
      Assert.Equal ("(nothing)", Toggle ("{- }item", "**"));
   }

   [Theory]
   [InlineData ("```\ngit pu^ll\n```", "**")] // used to break the code block and everything after it
   [InlineData ("```bash\ngit pu^ll\n```", "`")]
   [InlineData ("```bash\n{git pull}\n```", "`")]
   [InlineData ("- item\n  ~~~\n  a\n\n  ^b\n  ~~~\n", "*")]
   [InlineData ("```\nnot clo^sed", "**")]
   public void CodeBlocksAreLeftAlone (string before, string marker) => Assert.Equal ("(nothing)", Toggle (before, marker));

   [Fact]
   public void ACodeBlockInTheSelectionIsSkipped () {
      Assert.Equal ("{**one**\n```cs\nint a;\n\nint b;\n```\n**two**}".Replace ("{**", "**{").Replace ("**}", "}**"), Toggle ("{one\n```cs\nint a;\n\nint b;\n```\ntwo}", "**"));
      Assert.Equal ("```\n* a\n```\n**wo^rd** `x`", Toggle ("```\n* a\n```\nwo^rd `x`", "**").Replace ("**word^**", "**wo^rd**"));
      Assert.Equal ("use ```x``` **he^re**", Toggle ("use ```x``` he^re", "**"));
   }

   [Theory]
   [InlineData ("{Price:}5 euro", "**{Price}**:5 euro")] // "**Price:**5" is not bold
   [InlineData ("a{“b”}c", "a“**{b}**”c")]
   [InlineData ("{Price:} 5", "**{Price:}** 5")]
   [InlineData ("{[a](b)}c", "**{[a](b)}**c")]           // a link stays whole
   public void PunctuationNextToALetterStaysOutside (string before, string after) => Assert.Equal (after, Toggle (before, "**"));

   [Theory]
   [InlineData ("he^llo world", "[hello]({https://}) world")]
   [InlineData ("{hello world}", "[hello world]({https://})")]
   [InlineData ("^", "[link text]({https://})")]
   [InlineData ("see [the pa^ge](https://a.b \"t\") now", "see [the page]({https://a.b} \"t\") now")] // used to put a link in the link
   [InlineData ("[hello]({https://}) world", "[hello]({https://}) world")]
   public void LinksUseTheSelectionOrTheWord (string before, string after) {
      var (text, start, length) = Read (before);
      Assert.Equal (after, Show (text, MarkdownEditing.Link (text, start, length)));
   }

   [Theory]
   [InlineData ("hello world", 3, "# hello world", 5)]
   [InlineData ("### hello", 6, "# hello", 4)]
   [InlineData ("# hello", 4, "hello", 2)]
   [InlineData ("# hello", 1, "hello", 0)]      // was in the marker that went
   [InlineData ("", 0, "# ", 2)]
   public void HeadingKeepsTheCaretInTheText (string line, int column, string expected, int expectedColumn) {
      var updated = MarkdownEditing.SetHeading (line, 1);
      Assert.Equal ((expected, expectedColumn), (updated, MarkdownEditing.KeepColumn (line, updated, column)));
   }
   #endregion

   #region Code blocks, tables and lines ----------------------------
   [Theory]
   [InlineData ("{int a;\r\nint b;\r\nint c;}", "```\r\nint a;\r\nint b;\r\nint c;^\r\n```\r\n")]
   [InlineData ("{int a;\nint b;\n}", "```\nint a;\nint b;^\n```\n")]                       // all of an LF file
   [InlineData ("before\r\n{int a;\r\n}after\r\n", "before\r\n\r\n```\r\nint a;^\r\n```\r\n\r\nafter\r\n")]
   [InlineData ("x\n\n  {if (a)\n    b;}\n\ny", "x\n\n```\n  if (a)\n    b;^\n```\n\ny")]   // keeps the first indent
   [InlineData ("use {a} here\n", "use\n\n```\na^\n```\n\nhere\n")]
   [InlineData ("{```\na\n```}\n", "````\n```\na\n```^\n````\n")]                            // a longer fence around fences
   [InlineData ("text\r\n^", "text\r\n\r\n```\r\n^\r\n```\r\n")]
   public void CodeBlocks (string before, string after) => Assert.Equal (after, Code (before));

   [Theory]
   [InlineData ("Totals agreed.\r\n^", "Totals agreed.\r\n\r\n---\r\n^")]
   [InlineData ("Tot^als agreed.", null)]
   [InlineData ("Totals agreed.\r\n^\r\nMore", "Totals agreed.\r\n\r\n---\r\n^\r\nMore")]
   [InlineData ("one^  \r\ntwo", "one\r\n\r\n---\r\n^\r\ntwo")]
   [InlineData ("one\n\n^\n\ntwo", "one\n\n---\n^\ntwo")]
   [InlineData ("one\r\n\r\n^\r\n\r\ntwo", "one\r\n\r\n---\r\n^\r\ntwo")]
   public void HorizontalLines (string before, string? after) {
      var result = Block (before, "---", 4);
      Assert.Equal (after ?? $"Totals agreed.{Environment.NewLine}{Environment.NewLine}---{Environment.NewLine}^", result);
      Assert.Contains ("<hr>", Html (result));
      Assert.DoesNotContain ("<h2", Html (result));
   }

   [Fact]
   public void TableIsKeptApartFromTheTextAround () {
      var result = Block ("above\r\n^\r\nbelow", MarkdownEditing.Table (2, 1), 2);
      Assert.StartsWith ("above\r\n\r\n| ^Column 1", result);
      Assert.DoesNotContain ("\n", result.Replace ("\r\n", ""));
      var html = Html (result);
      Assert.Contains ("<p>above</p>", html);
      Assert.Contains ("<p>below</p>", html);
      Assert.Contains ("<table", html);
   }

   [Fact]
   public void BlocksInAnEmptyDocument () {
      var nl = Environment.NewLine;
      Assert.Equal ($"```{nl}^{nl}```{nl}", Code ("^"));
      Assert.Equal ($"---{nl}^", Block ("^", "---", 4));
   }
   #endregion

   #region Templates and front matter -------------------------------
   [Fact]
   public void TypingAfterATemplateMarkerMakesAList () {
      foreach (var t in NoteTemplates.All) {
         var lines = NoteTemplates.Fill (t.Text, DateTime.Now).Text.Split ('\n');
         foreach (var line in lines.Where (l => Regex.IsMatch (l, @"^ *([-+*]|\d+[.)])( \[ \])? *$"))) {
            Assert.EndsWith (" ", line);
            var html = HtmlRenderer.Render (line + "call Bob\n");
            Assert.Contains ("<li", html);
            Assert.Equal (line.Contains ("[ ]"), html.Contains ("checkbox"));
            Assert.NotNull (MarkdownEditing.OnEnter (line + "call Bob", line.Length + 8)); // Enter goes on with the list
         }
      }
   }

   [Fact]
   public void MeetingDateAndAttendeesAreSeparateLines () {
      var text = NoteTemplates.Fill (NoteTemplates.All.Single (t => t.Name == "_Meeting notes").Text, new DateTime (2026, 12, 4, 9, 30, 0)).Text;
      var html = HtmlRenderer.Render (text.Replace ("**Attendees:** ", "**Attendees:** Ann, Bob"));
      Assert.Contains ("<p><strong>Date:</strong> 2026-12-04 09:30</p>", html);
      Assert.Contains ("<p><strong>Attendees:</strong> Ann, Bob</p>", html);
   }

   [Fact]
   public void OutlineSkipsFrontMatter () {
      Assert.Equal ([(6, 1, "Title")], MarkdownEditing.Outline ("---\r\ntitle: x\r\n# comment\r\ntags:\r\n  - a\r\n---\r\n# Title".Split ('\n')));
      Assert.Equal ([(1, 1, "One"), (4, 1, "Two")], MarkdownEditing.Outline (["---", "# One", "text", "---", "# Two"])); // a line, no settings
      Assert.Equal ([(2, 1, "One")], MarkdownEditing.Outline (["---", "title: x", "# One"])); // never closed
      Assert.Empty (MarkdownEditing.Outline ([""]));
   }
   #endregion

   #region Find and replace -----------------------------------------
   [Fact]
   public void FindAllAndFindNext () {
      Assert.Equal ([0, 4], MarkdownEditing.FindAll ("Bob bob", "bob", matchCase: false));
      Assert.Equal ([4], MarkdownEditing.FindAll ("Bob bob", "bob", matchCase: true));
      Assert.Equal ([0, 2], MarkdownEditing.FindAll ("aaaaa", "aa", matchCase: false)); // no overlaps
      Assert.Empty (MarkdownEditing.FindAll ("Bob", "", matchCase: false));
      Assert.Empty (MarkdownEditing.FindAll ("", "a", matchCase: false));

      Assert.Equal (4, MarkdownEditing.FindNext ("Bob bob", "bob", 1, matchCase: false));
      Assert.Equal (0, MarkdownEditing.FindNext ("Bob bob", "bob", 7, matchCase: false)); // starts again at the top
      Assert.Equal (-1, MarkdownEditing.FindNext ("Bob bob", "ann", 0, matchCase: false));
      Assert.Equal (-1, MarkdownEditing.FindNext ("", "", 0, matchCase: false));
   }
   #endregion
}
