using Md2h.Html;
using Md2h.Markdown;
using Md2h.Site;

namespace Md2h;

/// <summary>Entry points used by the md2h command line and the editor.</summary>
public class MdnToHtml {
   /// <summary>
   /// Builds the website for a folder of Markdown files into &lt;folder&gt;/ZOut (see <see cref="SiteBuilder"/>),
   /// printing each converted file.
   /// </summary>
   public MdnToHtml (string currentDir) {
      var result = SiteBuilder.Build (currentDir, Console.WriteLine);
      ProcessedFiles = result.SourceFiles;
      HomePage = result.HomePage;
      Warnings = result.Warnings;
      Errors = result.Errors;
   }

   /// <summary>Markdown files converted by the constructor.</summary>
   public IReadOnlyList<string> ProcessedFiles { get; }

   /// <summary>The site's home page (ZOut/index.html), or null when the folder had no Markdown files.</summary>
   public string? HomePage { get; }

   /// <summary>Links in the website that lead nowhere.</summary>
   public IReadOnlyList<SiteWarning> Warnings { get; }

   /// <summary>Files and folders that could not be read or written, and why, one line each.</summary>
   public IReadOnlyList<string> Errors { get; }

   /// <summary>
   /// Converts Markdown text to one self-contained HTML page (CSS and JS inlined). Local images are resolved
   /// against <paramref name="docFolder"/> and embedded as data URIs. Nothing is written to disk.
   /// </summary>
   /// <param name="sourceLines">Adds data-line attributes so the editor can keep the preview scrolled to match.</param>
   /// <param name="theme">"light" or "dark" to force a theme; null to follow the system setting.</param>
   /// <param name="imageUrl">Replaces the embedding of images: gets the path from the Markdown, returns the address to use.</param>
   /// <param name="linkUrl">Rewrites link targets; null leaves them as written.</param>
   /// <param name="contents">Adds a folded "On this page" list above the text, when there are enough headings.</param>
   /// <param name="missing">Gets the local pictures that could not be embedded, as written in the Markdown.</param>
   public static string ToPreviewHtml (string markdown, string? docFolder = null, string title = "Preview",
                                       bool sourceLines = false, string? theme = null,
                                       Func<string, string>? imageUrl = null, Func<string, string>? linkUrl = null,
                                       bool contents = false, ICollection<string>? missing = null) {
      var options = new RenderOptions { ImageUrl = imageUrl ?? (loc => EmbedImage (loc, docFolder, missing)), LinkUrl = linkUrl, SourceLines = sourceLines };
      var document = MarkdownDocument.Parse (markdown ?? "");
      return PageTemplate.Standalone (title, document, HtmlRenderer.RenderDocument (document, options), theme, contents);
   }

   static string EmbedImage (string location, string? docFolder, ICollection<string>? missing) {
      if (docFolder is null || location.StartsWith ("//") || LocalPath.Find (location, docFolder) is not { } path) return location;
      try {
         var file = new FileInfo (path);
         string? mime = file.Extension.ToLowerInvariant () switch {
            ".png" => "image/png", ".jpg" or ".jpeg" or ".jfif" => "image/jpeg", ".gif" => "image/gif", ".avif" => "image/avif",
            ".svg" => "image/svg+xml", ".webp" => "image/webp", ".bmp" => "image/bmp", ".ico" => "image/x-icon",
            ".mp4" => "video/mp4", ".webm" => "video/webm", ".ogv" => "video/ogg",
            ".mp3" => "audio/mpeg", ".m4a" => "audio/mp4", ".wav" => "audio/wav", ".ogg" => "audio/ogg",
            _ => null // a note from someone else could name any file here, such as the user's keys, and the page may be sent on
         };
         if (mime is not null && file.Exists && file.Length <= MaxEmbedded) return $"data:{mime};base64,{Convert.ToBase64String (TextFile.ReadBytes (path))}";
      } catch (Exception) { }
      missing?.Add (location);
      return location;
   }

   const int MaxEmbedded = 50_000_000;
}
