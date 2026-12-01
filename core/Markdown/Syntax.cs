namespace Md2h.Markdown;

// The document tree produced by the parser and consumed by the renderer.
// Parsing happens in two stages: BlockParser splits the text into blocks (headings, lists, quotes, ...),
// then InlineParser turns the text inside each leaf block into inlines (emphasis, links, code, ...).

#region Blocks ------------------------------------------------------------------------------------
/// <summary>Base class for block-level elements.</summary>
public abstract class Block {
   /// <summary>Zero-based line in the source text where this block starts.</summary>
   public int Line { get; init; }
}

/// <summary>A block that holds other blocks (the document, block quotes, list items).</summary>
public abstract class ContainerBlock : Block {
   public List<Block> Children { get; } = [];
}

/// <summary>The root of a parsed Markdown document.</summary>
public sealed class MarkdownDocument : ContainerBlock {
   /// <summary>Parses Markdown text into a document tree.</summary>
   public static MarkdownDocument Parse (string text) => BlockParser.Parse (text);
}

public sealed class HeadingBlock : Block {
   public required int Level { get; init; }              // 1 to 6
   public required List<Inline> Inlines { get; init; }
}

public sealed class ParagraphBlock : Block {
   public required List<Inline> Inlines { get; init; }
}

public sealed class CodeBlock : Block {
   public string? Language { get; init; }                // from the fence info string, e.g. ```cs
   public required string Code { get; init; }
}

public sealed class QuoteBlock : ContainerBlock { }

public sealed class ListBlock : Block {
   public required bool Ordered { get; init; }
   public int Start { get; init; } = 1;                  // first number of an ordered list
   /// <summary>Tight lists (no blank lines between items) render their paragraphs without &lt;p&gt;.</summary>
   public bool Tight { get; set; } = true;
   public List<ListItemBlock> Items { get; } = [];
}

public sealed class ListItemBlock : ContainerBlock {
   /// <summary>null for a normal item; true/false for a task item "- [x]" / "- [ ]".</summary>
   public bool? Checked { get; init; }
}

public enum TableAlign { None, Left, Center, Right }

public sealed class TableBlock : Block {
   public required List<TableAlign> Aligns { get; init; }
   public required List<List<Inline>> Header { get; init; }
   public List<List<List<Inline>>> Rows { get; } = [];
}

public sealed class ThematicBreakBlock : Block { }

/// <summary>Raw HTML written directly in the Markdown; passed through unchanged.</summary>
public sealed class HtmlBlock : Block {
   public required string Html { get; init; }
}
#endregion

#region Inlines -----------------------------------------------------------------------------------
/// <summary>Base class for inline elements inside headings, paragraphs and table cells.</summary>
public abstract class Inline { }

public sealed class TextInline (string text) : Inline {
   public string Text { get; set; } = text;
}

public sealed class CodeInline (string code) : Inline {
   public string Code { get; } = code;
}

/// <summary>*em* / _em_ (Strong = false), **strong** / __strong__ (Strong = true).</summary>
public sealed class EmphasisInline (bool strong, List<Inline> children) : Inline {
   public bool Strong { get; } = strong;
   public List<Inline> Children { get; } = children;
}

/// <summary>~~strikethrough~~</summary>
public sealed class StrikeInline (List<Inline> children) : Inline {
   public List<Inline> Children { get; } = children;
}

public sealed class LinkInline (string url, string? title, List<Inline> children) : Inline {
   public string Url { get; } = url;
   public string? Title { get; } = title;
   public List<Inline> Children { get; } = children;
}

public sealed class ImageInline (string url, string? title, List<Inline> alt) : Inline {
   public string Url { get; } = url;
   public string? Title { get; } = title;
   /// <summary>The bracketed description; rendered as plain text in the alt attribute.</summary>
   public List<Inline> Alt { get; } = alt;
}

/// <summary>A line break inside a paragraph: soft (plain newline) or hard (two trailing spaces or a backslash).</summary>
public sealed class LineBreakInline (bool hard) : Inline {
   public bool Hard { get; } = hard;
}

/// <summary>Raw inline HTML tag or entity (e.g. &lt;kbd&gt;, &amp;copy;); passed through unchanged.</summary>
public sealed class HtmlInline (string html) : Inline {
   public string Html { get; } = html;
}
#endregion
