namespace Md2h.Markdown;

public class MarkDownParser {
   public MarkDown Parse (string markdownText) {
      if (string.IsNullOrWhiteSpace (markdownText))
         throw new ArgumentException ("Markdown text cannot be null or empty", nameof (markdownText));

      var markdown = new MarkDown ();
      var lines = markdownText.Split (['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

      foreach (var line in lines) {
         var trimmedLine = line.TrimStart ();
         
         // Parse headings (# H1, ## H2, etc.)
         if (trimmedLine.StartsWith ('#')) {
            var heading = ParseHeading (trimmedLine);
            if (heading is not null)
               markdown.AddMarkDownObject (heading);
         }
         // Add more parsing logic here for other markdown elements
         // - Lists
         // - Bold/Italic
         // - Code blocks
         // - Links
         // - Images
         // etc.
      }

      return markdown;
   }

   private IMarkDown? ParseHeading (string line) {
      int level = 0;
      while (level < line.Length && line[level] == '#')
         level++;

      if (level == 0 || level > 6)
         return null;

      var content = line[level..].Trim ();
      if (string.IsNullOrEmpty (content))
         return null;

      var headingLevel = (EHeadingLevel)level;
      return new Heading (content, headingLevel);
   }
}
