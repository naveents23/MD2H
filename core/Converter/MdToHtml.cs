using Md2h.Html;

namespace Md2h;

/// <summary>
/// Builds the HTML site for a folder of Markdown files (what "md2h ." does), and renders single
/// self-contained pages for the editor's preview and export.
/// </summary>
public class MdnToHtml {
   #region Constructor ----------------------------------------------
   /// <summary>
   /// Converts every .md file under <paramref name="currentDir"/> (except Readme.md) into ZOut/Content/*.html,
   /// copies images into ZOut/Img, writes the stylesheet and script into ZOut/Res, and writes Index.html.
   /// </summary>
   public MdnToHtml (string currentDir) {
      var root = Path.GetFullPath (currentDir);
      var aside = new Aside (BuildTree (root));
      var contentDir = PrepareOutput (root);
      var files = MarkdownFiles (root);

      HtmlPage? last = null;
      foreach (var file in files) {
         var title = Path.GetFileNameWithoutExtension (file);
         last = new HtmlPage { Title = title, Aside = aside, Content = HtmlRenderer.Render (File.ReadAllText (file), SiteOptions) };
         last.Save (Path.Combine (contentDir, title));
         Console.WriteLine (file + "..................................... Processed");
      }
      // Index.html in the folder itself shows the last page, with links adjusted for its location.
      if (last is not null) {
         last.IsIndex = true;
         last.Save (Path.Combine (root, "Index"));
      }
      ProcessedFiles = files;
   }
   #endregion

   #region Properties -----------------------------------------------
   /// <summary>Markdown files converted by the constructor.</summary>
   public IReadOnlyList<string> ProcessedFiles { get; }
   #endregion

   #region Single pages ---------------------------------------------
   /// <summary>
   /// Converts Markdown text to one self-contained HTML page (CSS and JS inlined, no sidebar). Local images are
   /// resolved against <paramref name="docFolder"/> and embedded as data URIs. Nothing is written to disk.
   /// </summary>
   /// <param name="sourceLines">Adds data-line attributes so the editor can keep the preview scrolled to match.</param>
   public static string ToPreviewHtml (string markdown, string? docFolder = null, string title = "Preview", bool sourceLines = false) {
      var options = new RenderOptions { ImageUrl = loc => EmbedImage (loc, docFolder), SourceLines = sourceLines };
      var page = new HtmlPage { Title = title, Content = HtmlRenderer.Render (markdown ?? "", options), Standalone = true };
      return page.Build ();
   }
   #endregion

   #region Implementation -------------------------------------------
   // Site pages live in ZOut/Content and all images are copied flat into ZOut/Img, so a relative
   // image path becomes ../Img/<file name>. Web addresses are left alone.
   static readonly RenderOptions SiteOptions = new () {
      ImageUrl = loc => IsExternal (loc) ? loc : "../Img/" + Path.GetFileName (loc.Replace ('\\', '/'))
   };

   static bool IsExternal (string url) =>
      url.StartsWith ("//") || url.StartsWith ("data:", StringComparison.OrdinalIgnoreCase)
      || Uri.TryCreate (url, UriKind.Absolute, out var u) && !u.IsFile;

   static string EmbedImage (string location, string? docFolder) {
      if (docFolder is null || IsExternal (location)) return location;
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

   static List<string> MarkdownFiles (string root) =>
      [.. Directory.EnumerateFiles (root, "*.md", SearchOption.AllDirectories)
         .Where (f => !IsReadme (f) && !f.Contains (Path.DirectorySeparatorChar + "ZOut" + Path.DirectorySeparatorChar))];

   static bool IsReadme (string path) => Path.GetFileName (path).Equals ("Readme.md", StringComparison.OrdinalIgnoreCase);

   // Creates ZOut/{Content,Img,Res}, writes the stylesheet and script, and copies images. Returns the Content folder.
   static string PrepareOutput (string root) {
      var imgDir = Directory.CreateDirectory (Path.Combine (root, "ZOut", "Img"));
      var contentDir = Directory.CreateDirectory (Path.Combine (root, "ZOut", "Content"));
      var resDir = Directory.CreateDirectory (Path.Combine (root, "ZOut", "Res"));
      File.WriteAllText (Path.Combine (resDir.FullName, "Style.css"), Css.Build ());
      File.WriteAllText (Path.Combine (resDir.FullName, "JS.js"), JS.Build ());

      string[] imgExt = [".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp", ".bmp", ".ico"];
      var images = Directory.EnumerateFiles (root, "*", SearchOption.AllDirectories)
         .Where (f => imgExt.Contains (Path.GetExtension (f), StringComparer.OrdinalIgnoreCase)
                      && !f.StartsWith (imgDir.FullName, StringComparison.OrdinalIgnoreCase));
      foreach (var img in images) {
         var dest = Path.Combine (imgDir.FullName, Path.GetFileName (img));
         if (!File.Exists (dest)) File.Copy (img, dest);
      }
      return contentDir.FullName;
   }

   // One sidebar group per sub-folder (one level deep), listing that folder's Markdown pages.
   static Node BuildTree (string root) {
      var tree = new Node { DName = "root", Child = [] };
      HashSet<string> skip = [".git", "Content", "Res", "Img", "ZOut"];
      foreach (var dir in new DirectoryInfo (root).EnumerateDirectories ()) {
         if (skip.Contains (dir.Name)) continue;
         var node = new Node { DName = dir.Name, IsFolder = true, Child = [] };
         tree.Child.Add (node);
         foreach (var file in dir.GetFiles ("*.md").Where (f => !IsReadme (f.Name)))
            node.Child.Add (new Node { DName = Path.GetFileNameWithoutExtension (file.Name), Child = [] });
      }
      return tree;
   }
   #endregion
}

/// <summary>A folder or page in the sidebar tree.</summary>
public class Node {
   public required string DName { get; set; } // display name
   public bool IsFolder;
   public List<Node?>? Child;
}
