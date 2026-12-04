using Md2h.Editor;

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
}
