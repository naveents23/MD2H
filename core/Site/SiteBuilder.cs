using System.Text.Json;
using Md2h.Html;
using Md2h.Markdown;

namespace Md2h.Site;

/// <summary>A Markdown file that becomes one page of the site.</summary>
public sealed class SitePage {
   /// <summary>Path of the .md file relative to the source folder, with '/' separators (e.g. "guide/intro.md").</summary>
   public required string SourceRel { get; init; }
   /// <summary>Path of the generated page relative to the output folder (e.g. "guide/intro.html").</summary>
   public required string OutRel { get; init; }
   public required string Title { get; init; }
   public required MarkdownDocument Document { get; init; }
   /// <summary>True for the site's home page (index.html), made from README.md or index.md in the source folder.</summary>
   public bool IsHome { get; init; }
   /// <summary>True for a home page made up by md2h because the folder has no README.md or index.md.</summary>
   public bool IsGenerated { get; init; }

   /// <summary>Folder part of <see cref="SourceRel"/> ("" for the top folder).</summary>
   public string Folder => SourceRel.Contains ('/') ? SourceRel[..SourceRel.LastIndexOf ('/')] : "";
}

/// <summary>Result of <see cref="SiteBuilder.Build"/>.</summary>
public sealed record SiteResult (string OutputDir, string? HomePage, IReadOnlyList<string> SourceFiles);

/// <summary>
/// Turns a folder of Markdown files into a static website in &lt;folder&gt;/ZOut:
/// the folder structure is mirrored (guide/intro.md → ZOut/guide/intro.html), links between .md files are
/// rewritten to .html, files that pages link to (images, PDFs, ...) are copied next to them, and
/// README.md / index.md in the top folder becomes the home page, ZOut/index.html.
/// Files left over from an earlier build whose source is gone are removed.
/// </summary>
public static class SiteBuilder {
   public const string OutputFolderName = "ZOut";
   public const string AssetFolderName = "_md2h";
   const string ManifestName = ".md2h-files";
   const string RedirectMarker = "<!-- md2h-redirect -->";

   public static SiteResult Build (string sourceDir, Action<string>? log = null) {
      var root = Path.GetFullPath (sourceDir);
      var outDir = Path.Combine (root, OutputFolderName);
      var files = FindMarkdown (root);
      if (files.Count == 0) return new SiteResult (outDir, null, []);

      var name = new DirectoryInfo (root).Name;
      var site = new SiteModel (root, outDir, name, LoadPages (root, files, name));
      Directory.CreateDirectory (outDir);

      foreach (var page in site.Ordered) {
         var html = RenderPage (site, page);
         site.Write (page.OutRel, html);
         log?.Invoke ($"{(page.IsGenerated ? "(home page)" : page.SourceRel)} -> {OutputFolderName}/{page.OutRel}");
      }

      site.Write ($"{AssetFolderName}/style.css", Css.Build ());
      site.Write ($"{AssetFolderName}/md2h.js", JS.Build ());
      site.Write ($"{AssetFolderName}/search-index.js", SearchIndex (site));
      site.RemoveStaleFiles (ManifestName);
      WriteRootRedirect (root, log);

      return new SiteResult (outDir, Path.Combine (outDir, "index.html"), [.. files]);
   }

   #region Pages ----------------------------------------------------
   static List<SitePage> LoadPages (string root, List<string> files, string siteName) {
      var rels = files.Select (f => Path.GetRelativePath (root, f).Replace ('\\', '/')).ToList ();
      // index.md in the top folder is the home page; otherwise README.md is.
      var home = rels.FirstOrDefault (r => r.Equals ("index.md", StringComparison.OrdinalIgnoreCase))
              ?? rels.FirstOrDefault (r => r.Equals ("README.md", StringComparison.OrdinalIgnoreCase));
      var pages = new List<SitePage> ();
      for (int i = 0; i < files.Count; i++) {
         var rel = rels[i];
         var doc = MarkdownDocument.Parse (File.ReadAllText (files[i]));
         bool isHome = rel == home;
         var firstH1 = doc.Children.OfType<HeadingBlock> ().FirstOrDefault (h => h.Level == 1);
         var title = firstH1 is null ? Path.GetFileNameWithoutExtension (rel) : HtmlRenderer.PlainText (firstH1.Inlines);
         if (string.IsNullOrWhiteSpace (title)) title = Path.GetFileNameWithoutExtension (rel);
         pages.Add (new SitePage {
            SourceRel = rel, Document = doc, Title = title.Trim (), IsHome = isHome,
            OutRel = isHome ? "index.html" : rel[..^Path.GetExtension (rel).Length] + ".html"
         });
      }
      // No README.md or index.md: the home page is just the site name and the list of pages.
      if (home is null)
         pages.Add (new SitePage { SourceRel = "", OutRel = "index.html", Title = siteName, Document = new MarkdownDocument (), IsHome = true, IsGenerated = true });
      return pages;
   }

   static string RenderPage (SiteModel site, SitePage page) {
      var options = new RenderOptions {
         LinkUrl = url => site.ResolveLink (page, url),
         ImageUrl = url => site.ResolveLink (page, url)
      };
      var rendered = HtmlRenderer.RenderDocument (page.Document, options);
      return PageTemplate.SitePage (site, page, rendered);
   }

   static string SearchIndex (SiteModel site) {
      var entries = site.Ordered.Select (p => new {
         t = p.Title,
         u = p.OutRel,
         f = p.Folder,
         h = p.Document.Children.OfType<HeadingBlock> ().Where (h => h.Level > 1).Select (h => HtmlRenderer.PlainText (h.Inlines)).ToArray (),
         x = Truncate (DocumentText (p.Document), 4000)
      });
      return "window.MD2H_SEARCH = " + JsonSerializer.Serialize (entries) + ";\n";
   }

   /// <summary>All the readable text of a document, for search.</summary>
   static string DocumentText (MarkdownDocument doc) {
      var sb = new StringBuilder ();
      void Walk (IEnumerable<Block> blocks) {
         foreach (var b in blocks) {
            switch (b) {
               case HeadingBlock h: sb.Append (HtmlRenderer.PlainText (h.Inlines)).Append (' '); break;
               case ParagraphBlock p: sb.Append (HtmlRenderer.PlainText (p.Inlines)).Append (' '); break;
               case ContainerBlock c: Walk (c.Children); break;
               case ListBlock l: foreach (var item in l.Items) Walk (item.Children); break;
               case TableBlock t:
                  foreach (var cell in t.Header.Concat (t.Rows.SelectMany (r => r))) sb.Append (HtmlRenderer.PlainText (cell)).Append (' ');
                  break;
               case CodeBlock code: sb.Append (code.Code).Append (' '); break;
            }
         }
      }
      Walk (doc.Children);
      return string.Join (' ', sb.ToString ().Split ((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
   }

   static string Truncate (string s, int max) => s.Length <= max ? s : s[..max];
   #endregion

   #region Files ----------------------------------------------------
   // Folders that never contain source pages: the output itself, version control, build output, hidden folders.
   static readonly HashSet<string> SkipFolders = new (StringComparer.OrdinalIgnoreCase) { OutputFolderName, "bin", "obj", "node_modules" };

   static List<string> FindMarkdown (string root) {
      var result = new List<string> ();
      void Walk (string dir) {
         foreach (var f in Directory.EnumerateFiles (dir, "*.md")) result.Add (f);
         foreach (var d in Directory.EnumerateDirectories (dir)) {
            var name = Path.GetFileName (d);
            if (name.StartsWith ('.') || SkipFolders.Contains (name)) continue;
            Walk (d);
         }
      }
      Walk (root);
      result.Sort (NaturalComparer.Instance);
      return result;
   }

   // The old md2h wrote a full page to Index.html in the source folder; it now just points to ZOut/index.html.
   // A user's own Index.html (no md2h marker, not an old md2h page) is left alone.
   static void WriteRootRedirect (string root, Action<string>? log) {
      var path = Path.Combine (root, "Index.html");
      if (File.Exists (path)) {
         var existing = File.ReadAllText (path);
         bool ours = existing.Contains (RedirectMarker) || existing.Contains ("ZOut/Res/Style.css");
         if (!ours) { log?.Invoke ("Index.html already exists and was not made by md2h; leaving it unchanged."); return; }
      }
      File.WriteAllText (path, $$"""
         <!DOCTYPE html>
         {{RedirectMarker}}
         <html lang="en"><head><meta charset="UTF-8"><title>Redirecting…</title>
         <meta http-equiv="refresh" content="0; url={{OutputFolderName}}/index.html"></head>
         <body><a href="{{OutputFolderName}}/index.html">Open the site</a></body></html>
         """);
   }
   #endregion
}

/// <summary>Everything about one build: pages, their order and navigation, and the files written.</summary>
public sealed class SiteModel {
   internal SiteModel (string root, string outDir, string name, List<SitePage> pages) {
      Root = root;
      OutDir = outDir;
      Name = name;
      Pages = pages;
      BySource = pages.ToDictionary (p => p.SourceRel, StringComparer.OrdinalIgnoreCase);
      Home = pages.FirstOrDefault (p => p.IsHome);
      Tree = NavFolder.Build (pages.Where (p => !p.IsHome));
      Ordered = Home is null ? [.. Tree.AllPages ()] : [Home, .. Tree.AllPages ()];
   }

   public string Root { get; }
   public string OutDir { get; }
   /// <summary>Site name shown in the header: the source folder's name.</summary>
   public string Name { get; }
   public IReadOnlyList<SitePage> Pages { get; }
   public SitePage? Home { get; }
   public NavFolder Tree { get; }
   /// <summary>Pages in reading order (home, then the sidebar from top to bottom); used for previous/next links.</summary>
   public IReadOnlyList<SitePage> Ordered { get; }
   internal Dictionary<string, SitePage> BySource { get; }

   /// <summary>"../" repeated once per folder level of the page, to reach the site root.</summary>
   public static string RootPrefix (SitePage page) => string.Concat (Enumerable.Repeat ("../", page.OutRel.Count (c => c == '/')));

   /// <summary>
   /// Rewrites a link or image path written in <paramref name="page"/>: links to .md pages become links to their
   /// .html page; other local files are copied into the site at the same relative place. Web links are unchanged.
   /// </summary>
   public string ResolveLink (SitePage page, string url) {
      if (url.Length == 0 || url.StartsWith ('#') || url.StartsWith ('/') || url.StartsWith ("//")
          || url.Contains (':') && Uri.TryCreate (url, UriKind.Absolute, out _)) return url;
      var hash = url.IndexOf ('#');
      var path = hash < 0 ? url : url[..hash];
      var fragment = hash < 0 ? "" : url[hash..];
      if (path.Length == 0) return url;

      string target;
      try { target = Path.GetFullPath (Path.Combine (Root, page.Folder, Uri.UnescapeDataString (path))); } catch (Exception) { return url; }
      if (!IsInside (target, Root) || IsInside (target, OutDir)) return url;
      var targetRel = Path.GetRelativePath (Root, target).Replace ('\\', '/');

      if (path.EndsWith (".md", StringComparison.OrdinalIgnoreCase)) {
         if (!BySource.TryGetValue (targetRel, out var linked)) return path[..^3] + ".html" + fragment;
         return RootPrefix (page) + EscapePath (linked.OutRel) + fragment;
      }
      if (File.Exists (target)) CopyAsset (target, targetRel);
      return url; // the copy sits at the same relative place, so the original path still works
   }

   static string EscapePath (string rel) => string.Join ('/', rel.Split ('/').Select (Uri.EscapeDataString));

   void CopyAsset (string source, string rel) {
      if (!mWritten.Add (rel)) return;
      var dest = Path.Combine (OutDir, rel);
      Directory.CreateDirectory (Path.GetDirectoryName (dest)!);
      var src = new FileInfo (source);
      var dst = new FileInfo (dest);
      if (!dst.Exists || dst.Length != src.Length || dst.LastWriteTimeUtc < src.LastWriteTimeUtc) File.Copy (source, dest, overwrite: true);
   }

   internal void Write (string rel, string content) {
      mWritten.Add (rel);
      var path = Path.Combine (OutDir, rel);
      Directory.CreateDirectory (Path.GetDirectoryName (path)!);
      File.WriteAllText (path, content);
   }

   // Deletes files that the previous build wrote but this one did not (e.g. the page of a deleted .md file).
   internal void RemoveStaleFiles (string manifestName) {
      var manifest = Path.Combine (OutDir, manifestName);
      if (File.Exists (manifest)) {
         foreach (var rel in File.ReadAllLines (manifest)) {
            if (rel.Length == 0 || mWritten.Contains (rel)) continue;
            var path = Path.GetFullPath (Path.Combine (OutDir, rel));
            if (!IsInside (path, OutDir) || !File.Exists (path)) continue;
            File.Delete (path);
            for (var dir = Path.GetDirectoryName (path); dir is not null && IsInside (dir, OutDir) && !dir.Equals (OutDir, StringComparison.OrdinalIgnoreCase)
                 && !Directory.EnumerateFileSystemEntries (dir).Any (); dir = Path.GetDirectoryName (dir))
               Directory.Delete (dir);
         }
      }
      File.WriteAllLines (manifest, mWritten.Order (StringComparer.Ordinal));
   }

   static bool IsInside (string path, string folder) =>
      path.StartsWith (folder.TrimEnd (Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

   readonly HashSet<string> mWritten = new (StringComparer.OrdinalIgnoreCase);
}

/// <summary>A folder in the sidebar: its pages, then its sub-folders, each in natural order ("2" before "10").</summary>
public sealed class NavFolder {
   public required string Name { get; init; }
   public required string Path { get; init; }       // relative to the source folder, '/' separated; "" for the top
   public List<SitePage> Pages { get; } = [];
   public List<NavFolder> Folders { get; } = [];

   public static NavFolder Build (IEnumerable<SitePage> pages) {
      var root = new NavFolder { Name = "", Path = "" };
      foreach (var page in pages) {
         var folder = root;
         if (page.Folder.Length > 0) {
            foreach (var part in page.Folder.Split ('/')) {
               var sub = folder.Folders.FirstOrDefault (f => f.Name.Equals (part, StringComparison.OrdinalIgnoreCase));
               if (sub is null) {
                  sub = new NavFolder { Name = part, Path = folder.Path.Length == 0 ? part : folder.Path + "/" + part };
                  folder.Folders.Add (sub);
               }
               folder = sub;
            }
         }
         folder.Pages.Add (page);
      }
      root.Sort ();
      return root;
   }

   void Sort () {
      // A folder's README/index page comes first, then the rest by file name.
      static int Rank (SitePage p) => System.IO.Path.GetFileNameWithoutExtension (p.SourceRel).ToLowerInvariant () is "readme" or "index" ? 0 : 1;
      Pages.Sort ((a, b) => Rank (a) != Rank (b) ? Rank (a) - Rank (b) : NaturalComparer.Instance.Compare (a.SourceRel, b.SourceRel));
      Folders.Sort ((a, b) => NaturalComparer.Instance.Compare (a.Name, b.Name));
      foreach (var f in Folders) f.Sort ();
   }

   public IEnumerable<SitePage> AllPages () => Pages.Concat (Folders.SelectMany (f => f.AllPages ()));

   public bool Contains (SitePage page) => AllPages ().Contains (page);
}

/// <summary>Compares strings so that embedded numbers sort by value: "Step 2" before "Step 10".</summary>
sealed class NaturalComparer : IComparer<string> {
   public static readonly NaturalComparer Instance = new ();

   public int Compare (string? x, string? y) {
      if (x is null || y is null) return string.Compare (x, y, StringComparison.OrdinalIgnoreCase);
      int i = 0, j = 0;
      while (i < x.Length && j < y.Length) {
         if (char.IsDigit (x[i]) && char.IsDigit (y[j])) {
            int si = i, sj = j;
            while (i < x.Length && char.IsDigit (x[i])) i++;
            while (j < y.Length && char.IsDigit (y[j])) j++;
            var a = x[si..i].TrimStart ('0');
            var b = y[sj..j].TrimStart ('0');
            if (a.Length != b.Length) return a.Length - b.Length;
            int c = string.CompareOrdinal (a, b);
            if (c != 0) return c;
         } else {
            int c = char.ToLowerInvariant (x[i]).CompareTo (char.ToLowerInvariant (y[j]));
            if (c != 0) return c;
            i++; j++;
         }
      }
      return (x.Length - i) - (y.Length - j);
   }
}
