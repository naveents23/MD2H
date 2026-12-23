using System.Text.RegularExpressions;

namespace Md2h.Editor;

/// <summary>
/// Starting points for File → New from template and Today's note.
/// "{date}" and "{time}" are filled in when used; "{cursor}" marks where the caret goes.
/// </summary>
public static partial class NoteTemplates {
   public sealed record Template (string Name, string Text);

   public static readonly Template Daily = new ("_Daily note", """
      # {date}

      ## Focus
      - [ ] {cursor}

      ## Notes
      -

      ## Done today
      -
      """);

   public static readonly Template[] All = [
      Daily,
      new ("_Meeting notes", """
         # Meeting: {cursor}

         **Date:** {date} {time}

         **Attendees:**

         ## Agenda
         1.

         ## Notes
         -

         ## Decisions
         -

         ## Action items
         - [ ] Who: what, by when
         """),
      new ("_Document / report", """
         # {cursor}Title

         *Author · {date}*

         ## Summary
         One paragraph that says what this document is about and what the reader should take away.

         ## Background

         ## Details

         ## Next steps
         1.

         ## References
         - [Link text](https://)
         """),
      new ("_To-do list", """
         # To do

         ## Today
         - [ ] {cursor}

         ## This week
         - [ ]

         ## Later
         - [ ]
         """),
   ];

   /// <summary>The template text with dates filled in, and the caret offset ({cursor}, or the end).</summary>
   public static (string Text, int Caret) Fill (string text, DateTime now) {
      text = text.Replace ("\r\n", "\n").Replace ("{date}", now.ToString ("yyyy-MM-dd")).Replace ("{time}", now.ToString ("HH:mm"));
      // A list marker or "**Attendees:**" needs a space after it for the text typed there to count. Added here, because
      // editors like to strip spaces from line ends.
      text = OpenEndRx ().Replace (text, "$0 ");
      int caret = text.IndexOf ("{cursor}", StringComparison.Ordinal);
      if (caret < 0) return (text, text.Length);
      return (text.Remove (caret, "{cursor}".Length), caret);
   }

   [GeneratedRegex (@"^(?: *(?:[-+*]|\d+[.)])(?: \[ \])?|\*\*.+:\*\*)$", RegexOptions.Multiline)]
   private static partial Regex OpenEndRx ();
}
