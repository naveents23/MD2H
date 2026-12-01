using System.Text;
using System.Text.RegularExpressions;

namespace Md2h.Markdown;

/// <summary>
/// Stage 2 of parsing: turns the text of a heading, paragraph or table cell into inlines.
/// Handles backslash escapes, `code`, *em*, **strong**, ~~strike~~, [links](url), ![images](url),
/// reference links [text][label], &lt;autolinks&gt;, bare http:// and www. links, raw HTML tags, entities and line breaks.
/// Emphasis uses the CommonMark delimiter-stack algorithm, so "snake_case" and "2 * 3 * 4" are left alone.
/// </summary>
internal sealed partial class InlineParser {
   #region Entry point ----------------------------------------------
   public static List<Inline> Parse (string text, IReadOnlyDictionary<string, LinkReference> references) =>
      new InlineParser (text, references).Run ();

   InlineParser (string text, IReadOnlyDictionary<string, LinkReference> references) {
      mSrc = text;
      mRefs = references;
   }

   List<Inline> Run () {
      while (mPos < mSrc.Length) {
         char c = mSrc[mPos];
         switch (c) {
            case '\\': Backslash (); break;
            case '`': CodeSpan (); break;
            case '*' or '_' or '~': DelimiterRun (c); break;
            case '[': OpenBracket (image: false); break;
            case '!' when Peek (1) == '[': OpenBracket (image: true); break;
            case ']': CloseBracket (); break;
            case '<': AngleBracket (); break;
            case '&': Entity (); break;
            case '\n': Newline (); break;
            case 'h' or 'w' when AtWordStart () && !InsideLinkText () && BareUrl (): break;
            default: mText.Append (c); mPos++; break;
         }
      }
      FlushText ();
      ProcessEmphasis (0);
      return Finish (mNodes);
   }
   #endregion

   #region Simple inlines -------------------------------------------
   void Backslash () {
      char next = Peek (1);
      if (next == '\n') { AddNode (new LineBreakInline (hard: true)); mPos += 2; SkipSpaces (); return; }
      if (next != '\0' && char.IsAscii (next) && char.IsPunctuation (next) | char.IsSymbol (next)) { mText.Append (next); mPos += 2; return; }
      mText.Append ('\\'); mPos++;
   }

   // `code` — the closing run of backticks must have the same length as the opening run.
   void CodeSpan () {
      int len = RunLength (mPos, '`');
      int search = mPos + len;
      while (search < mSrc.Length) {
         int open = mSrc.IndexOf ('`', search);
         if (open < 0) break;
         int closeLen = RunLength (open, '`');
         if (closeLen == len) {
            var code = mSrc[(mPos + len)..open].Replace ('\n', ' ');
            if (code.Length > 2 && code[0] == ' ' && code[^1] == ' ' && code.Trim ().Length > 0) code = code[1..^1];
            AddNode (new CodeInline (code));
            mPos = open + closeLen;
            return;
         }
         search = open + closeLen;
      }
      mText.Append ('`', len); mPos += len; // no closing run: plain backticks
   }

   void AngleBracket () {
      Match m;
      if ((m = AutolinkRx ().Match (mSrc, mPos)).Success) {
         var url = m.Groups[1].Value;
         AddNode (new LinkInline (url, null, [new TextInline (url)]));
      } else if ((m = EmailRx ().Match (mSrc, mPos)).Success) {
         var mail = m.Groups[1].Value;
         AddNode (new LinkInline ("mailto:" + mail, null, [new TextInline (mail)]));
      } else if ((m = HtmlTagRx ().Match (mSrc, mPos)).Success) {
         AddNode (new HtmlInline (m.Value));
      } else { mText.Append ('<'); mPos++; return; }
      mPos += m.Length;
   }

   void Entity () {
      var m = EntityRx ().Match (mSrc, mPos);
      if (m.Success) { AddNode (new HtmlInline (m.Value)); mPos += m.Length; } else { mText.Append ('&'); mPos++; }
   }

   // GitHub-style bare links: http://..., https://..., www....
   bool BareUrl () {
      var m = BareUrlRx ().Match (mSrc, mPos);
      if (!m.Success) return false;
      var url = m.Value;
      // Trailing punctuation belongs to the sentence, not the link; so does an unbalanced ')'.
      while (url.Length > 0 && "?!.,:*_~'\";".Contains (url[^1])) url = url[..^1];
      while (url.EndsWith (')') && url.Count (ch => ch == ')') > url.Count (ch => ch == '(')) url = url[..^1];
      if (url.Length <= 4 || url == "www." ) return false;
      var href = url.StartsWith ("www.", StringComparison.OrdinalIgnoreCase) ? "http://" + url : url;
      AddNode (new LinkInline (href, null, [new TextInline (url)]));
      mPos += url.Length;
      return true;
   }

   // A newline is a soft break, or a hard break when the line ended with two or more spaces.
   void Newline () {
      int spaces = 0;
      while (spaces < mText.Length && mText[mText.Length - 1 - spaces] == ' ') spaces++;
      mText.Length -= spaces;
      AddNode (new LineBreakInline (hard: spaces >= 2));
      mPos++;
      SkipSpaces ();
   }
   #endregion

   #region Emphasis -------------------------------------------------
   // A run of * _ or ~ is pushed as a delimiter; ProcessEmphasis later pairs openers with closers.
   void DelimiterRun (char c) {
      int len = RunLength (mPos, c);
      char before = mPos > 0 ? mSrc[mPos - 1] : '\n';
      char after = mPos + len < mSrc.Length ? mSrc[mPos + len] : '\n';
      bool leftFlanking = !IsWhite (after) && (!IsPunct (after) || IsWhite (before) || IsPunct (before));
      bool rightFlanking = !IsWhite (before) && (!IsPunct (before) || IsWhite (after) || IsPunct (after));
      bool canOpen, canClose;
      if (c == '_') { // intraword underscores never open or close (snake_case)
         canOpen = leftFlanking && (!rightFlanking || IsPunct (before));
         canClose = rightFlanking && (!leftFlanking || IsPunct (after));
      } else {
         canOpen = leftFlanking;
         canClose = rightFlanking;
      }
      if (c == '~' && len != 2 || !canOpen && !canClose) { mText.Append (c, len); mPos += len; return; }
      var node = AddNode (new DelimRun (c, len));
      mDelims.Add (new Delimiter (node, c, len, canOpen, canClose));
      mPos += len;
   }

   // CommonMark "process emphasis": walk closers left to right, match each with the nearest suitable opener.
   void ProcessEmphasis (int bottom) {
      var openersBottom = new Dictionary<(char, bool, int), int> ();
      int ci = bottom;
      while (ci < mDelims.Count) {
         var closer = mDelims[ci];
         if (!closer.CanClose) { ci++; continue; }
         var key = (closer.Ch, closer.CanOpen, closer.OrigLen % 3);
         int lowest = openersBottom.TryGetValue (key, out var lb) ? Math.Max (lb, bottom) : bottom;
         int oi = -1;
         for (int k = ci - 1; k >= lowest; k--) {
            var o = mDelims[k];
            if (o.Ch != closer.Ch || !o.CanOpen) continue;
            if (closer.Ch == '~') { if (o.Run.Count != closer.Run.Count) continue; } // "rule of 3" below is for * and _ only
            else if ((o.CanClose || closer.CanOpen) && (o.OrigLen + closer.OrigLen) % 3 == 0
                     && !(o.OrigLen % 3 == 0 && closer.OrigLen % 3 == 0)) continue;
            oi = k; break;
         }
         if (oi < 0) {
            openersBottom[key] = ci;
            if (!closer.CanOpen) mDelims.RemoveAt (ci); else ci++;
            continue;
         }

         var opener = mDelims[oi];
         int use = closer.Ch == '~' ? opener.Run.Count : closer.Run.Count >= 2 && opener.Run.Count >= 2 ? 2 : 1;
         opener.Run.Count -= use;
         closer.Run.Count -= use;

         var children = new List<Inline> ();
         for (var n = opener.Node.Next; n != null && n != closer.Node;) {
            var next = n.Next;
            children.Add (n.Value);
            mNodes.Remove (n);
            n = next;
         }
         Inline wrapped = closer.Ch == '~' ? new StrikeInline (Finish (children)) : new EmphasisInline (use == 2, Finish (children));
         mNodes.AddAfter (opener.Node, wrapped);

         mDelims.RemoveRange (oi + 1, ci - oi - 1); // delimiters inside the new element can no longer match outside it
         foreach (var k in openersBottom.Where (kv => kv.Value > oi).Select (kv => kv.Key).ToList ()) openersBottom.Remove (k);
         ci = oi + 1;
         if (opener.Run.Count == 0) { mNodes.Remove (opener.Node); mDelims.RemoveAt (oi); ci--; }
         if (closer.Run.Count == 0) { mNodes.Remove (closer.Node); mDelims.RemoveAt (ci); }
      }
      if (mDelims.Count > bottom) mDelims.RemoveRange (bottom, mDelims.Count - bottom);
   }
   #endregion

   #region Links and images -----------------------------------------
   void OpenBracket (bool image) {
      int len = image ? 2 : 1;
      var node = AddNode (new TextInline (image ? "![" : "["));
      mBrackets.Add (new Bracket (node, image, mDelims.Count, mPos + len));
      mPos += len;
   }

   void CloseBracket () {
      FlushText ();
      if (mBrackets.Count == 0) { mText.Append (']'); mPos++; return; }
      var b = mBrackets[^1];
      if (!b.Active) { mBrackets.RemoveAt (mBrackets.Count - 1); mText.Append (']'); mPos++; return; }

      string label = mSrc[b.SrcStart..mPos];
      int after = mPos + 1;
      string? url = null, title = null;
      int end = after;
      if (Peek (1) == '(' && TryLinkTail (after, out var u, out var t, out var e)) { url = u; title = t; end = e; }
      if (url is null) {
         // Reference link: [text][label], [label][] or [label]
         string refLabel = label;
         int refEnd = after;
         if (Peek (1) == '[') {
            int close = mSrc.IndexOf (']', after + 1);
            if (close > 0) {
               var inner = mSrc[(after + 1)..close];
               if (inner.Length > 0) refLabel = inner;
               refEnd = close + 1;
            }
         }
         if (mRefs.TryGetValue (LinkReference.Normalize (refLabel), out var r)) { url = r.Url; title = r.Title; end = refEnd; }
      }
      if (url is null) { mBrackets.RemoveAt (mBrackets.Count - 1); mText.Append (']'); mPos++; return; }

      ProcessEmphasis (b.DelimBottom);
      var children = new List<Inline> ();
      for (var n = b.Node.Next; n != null;) {
         var next = n.Next;
         children.Add (n.Value);
         mNodes.Remove (n);
         n = next;
      }
      Inline link = b.Image ? new ImageInline (url, title, Finish (children)) : new LinkInline (url, title, Finish (children));
      mNodes.AddAfter (b.Node, link);
      mNodes.Remove (b.Node);
      mBrackets.RemoveAt (mBrackets.Count - 1);
      if (!b.Image) foreach (var outer in mBrackets) if (!outer.Image) outer.Active = false; // no links inside links
      mPos = end;
   }

   // Parses "(url "title")" starting at the '('. Supports <url with spaces> and balanced parentheses in the url.
   bool TryLinkTail (int p, out string url, out string? title, out int end) {
      url = ""; title = null; end = p;
      int i = SkipWhite (p + 1);
      if (i < mSrc.Length && mSrc[i] == '<') {
         int close = mSrc.IndexOfAny (['>', '\n'], i + 1);
         if (close < 0 || mSrc[close] != '>') return false;
         url = mSrc[(i + 1)..close];
         i = close + 1;
      } else {
         int start = i, depth = 0;
         for (; i < mSrc.Length; i++) {
            char c = mSrc[i];
            if (c == '\\' && i + 1 < mSrc.Length) { i++; continue; }
            if (char.IsWhiteSpace (c)) break;
            if (c == '(') depth++;
            else if (c == ')') { if (depth == 0) break; depth--; }
         }
         url = mSrc[start..i];
      }
      int beforeTitle = i;
      i = SkipWhite (i);
      if (i < mSrc.Length && i > beforeTitle && mSrc[i] is '"' or '\'' or '(') {
         char closeCh = mSrc[i] == '(' ? ')' : mSrc[i];
         int close = i + 1;
         while (close < mSrc.Length && mSrc[close] != closeCh) close += mSrc[close] == '\\' ? 2 : 1;
         if (close >= mSrc.Length) return false;
         title = Unescape (mSrc[(i + 1)..close]);
         i = SkipWhite (close + 1);
      }
      if (i >= mSrc.Length || mSrc[i] != ')') return false;
      url = Unescape (url);
      end = i + 1;
      return true;
   }
   #endregion

   #region Helpers --------------------------------------------------
   LinkedListNode<Inline> AddNode (Inline inline) {
      FlushText ();
      return mNodes.AddLast (inline);
   }

   void FlushText () {
      if (mText.Length == 0) return;
      mNodes.AddLast (new TextInline (mText.ToString ()));
      mText.Clear ();
   }

   // Turns leftover delimiter runs back into text and merges neighbouring text nodes.
   static List<Inline> Finish (IEnumerable<Inline> nodes) {
      var result = new List<Inline> ();
      foreach (var node in nodes) {
         Inline n = node is DelimRun d ? new TextInline (new string (d.Ch, d.Count)) : node;
         if (n is TextInline { Text.Length: 0 }) continue;
         if (n is TextInline t && result.Count > 0 && result[^1] is TextInline prev) prev.Text += t.Text;
         else result.Add (n is TextInline tx ? new TextInline (tx.Text) : n);
      }
      return result;
   }

   static string Unescape (string s) => EscapeRx ().Replace (s, "$1");

   char Peek (int offset) => mPos + offset < mSrc.Length ? mSrc[mPos + offset] : '\0';
   int RunLength (int at, char c) { int n = 0; while (at + n < mSrc.Length && mSrc[at + n] == c) n++; return n; }
   int SkipWhite (int i) { while (i < mSrc.Length && char.IsWhiteSpace (mSrc[i])) i++; return i; }
   void SkipSpaces () { while (mPos < mSrc.Length && mSrc[mPos] == ' ') mPos++; }
   bool AtWordStart () => mPos == 0 || char.IsWhiteSpace (mSrc[mPos - 1]) || "(*_~".Contains (mSrc[mPos - 1]);
   bool InsideLinkText () => mBrackets.Any (b => b.Active && !b.Image);
   static bool IsWhite (char c) => char.IsWhiteSpace (c);
   static bool IsPunct (char c) => char.IsPunctuation (c) || char.IsSymbol (c);

   [GeneratedRegex (@"\G<([A-Za-z][A-Za-z0-9+.-]{1,31}:[^\s<>]*)>")] private static partial Regex AutolinkRx ();
   [GeneratedRegex (@"\G<([a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)*)>")] private static partial Regex EmailRx ();
   [GeneratedRegex (@"\G(?:<[A-Za-z][A-Za-z0-9-]*(?:\s+[A-Za-z_:][\w.:-]*(?:\s*=\s*(?:[^\s""'=<>`]+|'[^']*'|""[^""]*""))?)*\s*/?>|</[A-Za-z][A-Za-z0-9-]*\s*>|<!--[\s\S]*?-->)")] private static partial Regex HtmlTagRx ();
   [GeneratedRegex (@"\G&(?:#[0-9]{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z][A-Za-z0-9]{1,31});")] private static partial Regex EntityRx ();
   [GeneratedRegex (@"\G(?:https?://|www\.)[^\s<]+", RegexOptions.IgnoreCase)] private static partial Regex BareUrlRx ();
   [GeneratedRegex (@"\\([!-/:-@\[-`{-~])")] private static partial Regex EscapeRx ();
   #endregion

   #region Private types and fields ---------------------------------
   /// <summary>A run of * _ or ~ still waiting to be matched; becomes plain text if it never is.</summary>
   sealed class DelimRun (char ch, int count) : Inline {
      public char Ch { get; } = ch;
      public int Count { get; set; } = count;
   }

   sealed record Delimiter (LinkedListNode<Inline> Node, char Ch, int OrigLen, bool CanOpen, bool CanClose) {
      public DelimRun Run => (DelimRun)Node.Value;
   }

   sealed class Bracket (LinkedListNode<Inline> node, bool image, int delimBottom, int srcStart) {
      public LinkedListNode<Inline> Node { get; } = node;
      public bool Image { get; } = image;
      public bool Active { get; set; } = true;
      public int DelimBottom { get; } = delimBottom;   // delimiters above this index belong to the bracket's text
      public int SrcStart { get; } = srcStart;         // index just after '[' in the source, for reference labels
   }

   readonly string mSrc;
   readonly IReadOnlyDictionary<string, LinkReference> mRefs;
   readonly LinkedList<Inline> mNodes = new ();
   readonly List<Delimiter> mDelims = [];
   readonly List<Bracket> mBrackets = [];
   readonly StringBuilder mText = new ();
   int mPos;
   #endregion
}
