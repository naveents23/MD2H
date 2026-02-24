namespace Md2h.Markdown;

public class MarkDownReader {
   private readonly MarkDownParser _parser;

   public MarkDownReader () {
      _parser = new MarkDownParser ();
   }

   public MarkDownReader (MarkDownParser parser) {
      _parser = parser ?? throw new ArgumentNullException (nameof (parser));
   }

   public MarkDown ReadFromFile (string filePath) {
      if (string.IsNullOrWhiteSpace (filePath))
         throw new ArgumentException ("File path cannot be null or empty", nameof (filePath));

      if (!File.Exists (filePath))
         throw new FileNotFoundException ($"Markdown file not found: {filePath}", filePath);

      var markdownText = File.ReadAllText (filePath);
      return _parser.Parse (markdownText);
   }

   public async Task<MarkDown> ReadFromFileAsync (string filePath, CancellationToken cancellationToken = default) {
      if (string.IsNullOrWhiteSpace (filePath))
         throw new ArgumentException ("File path cannot be null or empty", nameof (filePath));

      if (!File.Exists (filePath))
         throw new FileNotFoundException ($"Markdown file not found: {filePath}", filePath);

      var markdownText = await File.ReadAllTextAsync (filePath, cancellationToken);
      return _parser.Parse (markdownText);
   }
}
