using Md2h.Html;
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
   }

   /// <summary>Markdown files converted by the constructor.</summary>
   public IReadOnlyList<string> ProcessedFiles { get; }

   /// <summary>The site's home page (ZOut/index.html), or null when the folder had no Markdown files.</summary>
   public string? HomePage { get; }

   /// <summary>
   /// Converts Markdown text to one self-contained HTML page (CSS and JS inlined). Local images are resolved
   /// against <paramref name="docFolder"/> and embedded as data URIs. Nothing is written to disk.
   /// </summary>
   /// <param name="sourceLines">Adds data-line attributes so the editor can keep the preview scrolled to match.</param>
   /// <param name="theme">"light" or "dark" to force a theme; null to follow the system setting.</param>
   public static string ToPreviewHtml (string markdown, string? docFolder = null, string title = "Preview",
                                       bool sourceLines = false, string? theme = null) {
      var options = new RenderOptions { ImageUrl = loc => EmbedImage (loc, docFolder), SourceLines = sourceLines };
      return PageTemplate.Standalone (title, HtmlRenderer.Render (markdown ?? "", options), theme);
   }

   static string EmbedImage (string location, string? docFolder) {
      if (docFolder is null || location.StartsWith ("//") || Uri.TryCreate (location, UriKind.Absolute, out var u) && !u.IsFile) return location;
      try {
         var path = Path.GetFullPath (Path.Combine (docFolder, Uri.UnescapeDataString (location)));
         var info = new FileInfo (path);
         if (!info.Exists || info.Length > 5_000_000) return location;
         string mime = info.Extension.ToLowerInvariant () switch {
            ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif",
            ".svg" => "image/svg+xml", ".webp" => "image/webp", ".bmp" => "image/bmp", ".ico" => "image/x-icon",
            _ => "application/octet-stream"
         };
         return $"data:{mime};base64,{Convert.ToBase64String (File.ReadAllBytes (path))}";
      } catch (Exception) { return location; }
   }
}
