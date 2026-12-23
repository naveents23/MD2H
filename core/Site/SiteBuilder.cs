using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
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

/// <summary>A link that leads nowhere: the .md file it is in, the link as written, and what is wrong with it.</summary>
public sealed record SiteWarning (string Page, string Link, string Reason);

/// <summary>Result of <see cref="SiteBuilder.Build"/>.</summary>
public sealed record SiteResult (string OutputDir, string? HomePage, IReadOnlyList<string> SourceFiles) {
   /// <summary>Links to pages, files and sections that are not in the site.</summary>
   public IReadOnlyList<SiteWarning> Warnings { get; init; } = [];
   /// <summary>What could not be read or written, and why, one line each. The rest of the site was made.</summary>
   public IReadOnlyList<string> Errors { get; init; } = [];
}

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
   const string RedirectMarker = "<!-- md2h-redirect -->";

   /// <param name="log">Gets a line for each page made.</param>
   /// <param name="outputDir">Where to put the site; null for &lt;folder&gt;/ZOut, with an Index.html in the folder that points to it.</param>
   /// <param name="title">Name of the site; null for the title of its home page.</param>
   public static SiteResult Build (string sourceDir, Action<string>? log = null, string? outputDir = null, string? title = null) {
      var root = Path.TrimEndingDirectorySeparator (Path.GetFullPath (sourceDir));
      var outDir = Path.TrimEndingDirectorySeparator (Path.GetFullPath (outputDir ?? Path.Combine (root, OutputFolderName)));
      if (outputDir is not null) CheckOutput (root, outDir);

      var unread = new List<Unread> ();
      var pages = LoadPages (root, FindMarkdown (root, outDir, unread, log), unread);
      if (pages.Count == 0) return new SiteResult (outDir, null, []) { Errors = [.. unread.Select (u => u.ToString ())] };
      List<string> sources = [.. pages.Select (p => Path.GetFullPath (p.SourceRel, root))];

      var home = pages.Find (p => p.IsHome);
      var name = title ?? (home is null ? null : OwnTitle (home.Document)) ?? new DirectoryInfo (root).Name;
      // No README.md or index.md: the home page is just the site name and the list of pages.
      if (home is null)
         pages.Add (new SitePage { SourceRel = "", OutRel = "index.html", Title = name, Document = new MarkdownDocument (), IsHome = true, IsGenerated = true });

      var site = new SiteModel (root, outDir, name, pages, unread, ownFolder: outputDir is null);
      Directory.CreateDirectory (outDir);
      // When the README.md is there but can't be read just now, its page from the last build is better than a made-up one.
      bool keepHome = unread.Any (u => HomeNames.Contains (u.Rel, StringComparer.OrdinalIgnoreCase)) && File.Exists (Path.Combine (outDir, "index.html"));
      var search = new List<object> ();
      foreach (var page in site.Ordered) {
         if (page.IsGenerated && keepHome) continue;
         var rendered = HtmlRenderer.RenderDocument (page.Document, new RenderOptions {
            LinkUrl = url => site.ResolveLink (page, url),
            ImageUrl = url => site.ResolveLink (page, url)
         });
         var html = PageTemplate.SitePage (site, page, rendered);
         site.Write (page.OutRel, html);
         site.AddSections (page, html);
         search.Add (new { t = page.Title, u = page.OutRel, f = page.Folder, s = SearchText.Sections (rendered.Html, page.Title) });
         log?.Invoke ($"{(page.IsGenerated ? "(home page)" : page.SourceRel)} -> {Path.GetFileName (outDir)}/{page.OutRel}");
      }
      site.CheckSections ();

      site.Write ($"{AssetFolderName}/style.css", Css.Build ());
      site.Write ($"{AssetFolderName}/md2h.js", JS.Build ());
      site.Write ($"{AssetFolderName}/search-index.js", "window.MD2H_SEARCH = " + JsonSerializer.Serialize (search) + ";\n");
      if (!site.IsForeign (".nojekyll")) site.Write (".nojekyll", ""); // without it, GitHub Pages leaves out folders that start with "_"
      site.RemoveStaleFiles ();
      if (outputDir is null) WriteRootRedirect (site, log);

      return new SiteResult (outDir, Path.Combine (outDir, "index.html"), sources) {
         Warnings = [.. site.Warnings.Distinct ()],
         Errors = [.. unread.Select (u => u.ToString ()), .. site.Errors]
      };
   }

   // Writing a site over its own source files, or over someone else's website, would destroy them.
   static void CheckOutput (string root, string outDir) {
      if (outDir.Equals (root, StringComparison.OrdinalIgnoreCase) || IsInside (root, outDir))
         throw new ArgumentException ("The output folder can't be the source folder or a folder that contains it.");
      var index = Path.Combine (outDir, "index.html");
      if (!CanReplace (index)) throw new IOException ($"{index} was not made by md2h. Choose another output folder.");
   }

   /// <summary>True when writing this .html file loses nobody's work: it does not exist yet, or md2h made it.</summary>
   internal static bool CanReplace (string path) =>
      !File.Exists (path) || File.ReadAllText (path) is var text && (text.Contains (PageTemplate.Generator) || text.Contains (RedirectMarker));

   #region Pages ----------------------------------------------------
   // The first of these in the top folder is the home page. In any other folder, a link to the folder opens it.
   internal static readonly string[] HomeNames = ["index.md", "index.markdown", "README.md", "README.markdown"];

   static List<SitePage> LoadPages (string root, List<string> files, List<Unread> unread) {
      var rels = files.Select (f => Path.GetRelativePath (root, f).Replace ('\\', '/')).ToList ();
      var all = new HashSet<string> (rels, StringComparer.OrdinalIgnoreCase);
      var home = HomeNames.FirstOrDefault (all.Contains);
      var pages = new List<SitePage> ();
      foreach (var rel in rels) {
         var name = rel[..^Path.GetExtension (rel).Length];
         bool isHome = rel.Equals (home, StringComparison.OrdinalIgnoreCase);
         // notes.markdown next to notes.md: they can't both be notes.html.
         bool taken = !rel.EndsWith (".md", StringComparison.OrdinalIgnoreCase) && all.Contains (name + ".md");
         try {
            var doc = MarkdownDocument.Parse (TextFile.Read (Path.Combine (root, rel)).Text);
            pages.Add (new SitePage {
               SourceRel = rel, Document = doc, Title = PageTitle (doc, rel), IsHome = isHome,
               OutRel = isHome ? "index.html" : (taken ? rel : name) + ".html"
            });
         } catch (Exception ex) when (IsFileError (ex)) { unread.Add (new Unread (rel, Reason (ex))); }
      }
      return pages;
   }

   /// <summary>A page's title: "title:" at the top of the file, else the first # heading, else the file name.</summary>
   public static string PageTitle (MarkdownDocument doc, string path) => OwnTitle (doc) ?? Path.GetFileNameWithoutExtension (path);

   static string? OwnTitle (MarkdownDocument doc) {
      var title = doc.FrontMatter.GetValueOrDefault ("title");
      if (string.IsNullOrWhiteSpace (title) && doc.Children.OfType<HeadingBlock> ().FirstOrDefault (h => h.Level == 1) is { } h1)
         title = HtmlRenderer.PlainText (h1.Inlines);
      return string.IsNullOrWhiteSpace (title) ? null : title.Trim ();
   }
   #endregion

   #region Files ----------------------------------------------------
   // Folders that never contain source pages: the output itself, version control, build output, hidden folders.
   static readonly HashSet<string> SkipFolders = new (StringComparer.OrdinalIgnoreCase) { OutputFolderName, "bin", "obj", "node_modules" };

   static List<string> FindMarkdown (string root, string outDir, List<Unread> unread, Action<string>? log) {
      var result = new List<string> ();
      Walk (root, Path.GetDirectoryName (root) ?? root, []);
      result.Sort (NaturalComparer.Instance);
      return result;

      // parent is where the folder holding dir really is; above has the same for every link followed on the way here.
      void Walk (string dir, string parent, string[] above) {
         var rel = Path.GetRelativePath (root, dir).Replace ('\\', '/') + "/";
         try {
            var real = new DirectoryInfo (dir).ResolveLinkTarget (returnFinalTarget: true)?.FullName;
            if (real is not null) {
               above = [.. above, parent];
               if (above.Any (a => a.Equals (real, StringComparison.OrdinalIgnoreCase) || IsInside (a, real))) {
                  log?.Invoke ($"Skipped {rel} because it links back to a folder it is in.");
                  return;
               }
            }
            real ??= Path.Combine (parent, Path.GetFileName (dir));
            result.AddRange (Directory.GetFiles (dir).Where (IsMarkdown)); // also files with the "hidden" attribute
            foreach (var d in Directory.GetDirectories (dir)) {
               var name = Path.GetFileName (d);
               if (name.StartsWith ('.') || SkipFolders.Contains (name) || d.Equals (outDir, StringComparison.OrdinalIgnoreCase)) continue;
               Walk (d, real, above);
            }
         } catch (Exception ex) when (IsFileError (ex)) { unread.Add (new Unread (rel, Reason (ex))); }
      }
   }

   // The old md2h wrote a full page to Index.html in the source folder; it now just points to ZOut/index.html.
   // A user's own Index.html (no md2h marker, not an old md2h page) is left alone.
   static void WriteRootRedirect (SiteModel site, Action<string>? log) {
      var path = Path.Combine (site.Root, "Index.html");
      try {
         if (File.Exists (path)) {
            var existing = File.ReadAllText (path);
            bool ours = existing.Contains (RedirectMarker) || existing.Contains ("ZOut/Res/Style.css");
            if (!ours) { log?.Invoke ("Index.html already exists; leaving it unchanged."); return; }
         }
      } catch (Exception ex) when (IsFileError (ex)) { site.Errors.Add ($"Could not read Index.html: {Reason (ex)}"); return; }
      site.Save (path, $$"""
         <!DOCTYPE html>
         {{RedirectMarker}}
         <html lang="en"><head><meta charset="UTF-8"><title>Redirecting…</title>
         <meta http-equiv="refresh" content="0; url={{OutputFolderName}}/index.html"></head>
         <body><a href="{{OutputFolderName}}/index.html">Open the site</a></body></html>
         """, ours: true);
   }

   internal static bool IsMarkdown (string path) => Path.GetExtension (path).ToLowerInvariant () is ".md" or ".markdown";

   internal static bool IsInside (string path, string folder) =>
      path.StartsWith (folder.TrimEnd (Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

   internal static bool IsFileError (Exception ex) => ex is IOException or UnauthorizedAccessException;

   internal static string Reason (Exception ex) => ex switch {
      UnauthorizedAccessException => "access denied",
      IOException when (ex.HResult & 0xFFFF) is 32 or 33 => "in use by another program", // sharing and lock violations
      _ => ex.Message
   };
   #endregion
}

/// <summary>A source file, or a folder with a '/' at the end, that could not be read. Relative to the source folder.</summary>
sealed record Unread (string Rel, string Reason) {
   public override string ToString () => $"Could not read {Rel}: {Reason}";
}

/// <summary>Everything about one build: pages, their order and navigation, and the files written.</summary>
public sealed partial class SiteModel {
   internal SiteModel (string root, string outDir, string name, List<SitePage> pages, List<Unread> unread, bool ownFolder) {
      Root = root;
      OutDir = outDir;
      Name = name;
      Pages = pages;
      BySource = pages.ToDictionary (p => p.SourceRel, StringComparer.OrdinalIgnoreCase);
      Home = pages.FirstOrDefault (p => p.IsHome);
      Tree = NavFolder.Build (pages.Where (p => !p.IsHome));
      Ordered = Home is null ? [.. Tree.AllPages ()] : [Home, .. Tree.AllPages ()];
      mUnread = unread;
      mOwnFolder = ownFolder;
      if (File.Exists (ManifestPath)) mPrevious.UnionWith (File.ReadAllLines (ManifestPath));
   }

   public string Root { get; }
   public string OutDir { get; }
   /// <summary>Site name shown in the header: the title of the home page, or the source folder's name.</summary>
   public string Name { get; }
   public IReadOnlyList<SitePage> Pages { get; }
   public SitePage? Home { get; }
   public NavFolder Tree { get; }
   /// <summary>Pages in reading order (home, then the sidebar from top to bottom); used for previous/next links.</summary>
   public IReadOnlyList<SitePage> Ordered { get; }
   internal Dictionary<string, SitePage> BySource { get; }
   internal List<SiteWarning> Warnings { get; } = [];
   internal List<string> Errors { get; } = [];

   #region Links ----------------------------------------------------
   /// <summary>"../" repeated once per folder level of the page, to reach the site root.</summary>
   public static string RootPrefix (SitePage page) => string.Concat (Enumerable.Repeat ("../", page.OutRel.Count (c => c == '/')));

   /// <summary>
   /// Rewrites a link or image path written in <paramref name="page"/>: links to .md pages and to folders become links
   /// to the .html page; other local files are copied into the site at the same relative place. Web links are
   /// unchanged. Links that lead nowhere are added to <see cref="Warnings"/>.
   /// </summary>
   public string ResolveLink (SitePage page, string url) {
      if (url.Length == 0 || url.StartsWith ("//")) return url;
      if (url.Contains (':') && Uri.TryCreate (url, UriKind.Absolute, out var address)) {
         if (address.IsFile) Warnings.Add (new SiteWarning (page.SourceRel, url, "only works on this computer"));
         return url;
      }
      var hash = url.IndexOf ('#');
      var (path, fragment) = hash < 0 ? (url, "") : (url[..hash], url[hash..]);
      var mark = path.IndexOf ('?');
      (path, var query) = mark < 0 ? (path, "") : (path[..mark], path[mark..]);
      if (path.Length == 0) { mSectionLinks.Add ((page, url, page, fragment)); return url; }

      bool rooted = path[0] == '/';
      string target;
      try {
         target = Path.GetFullPath (Path.Combine (Root, rooted ? "" : page.Folder, Uri.UnescapeDataString (path.TrimStart ('/'))));
         target = Path.TrimEndingDirectorySeparator (target);
      } catch (Exception) { return url; }
      var rel = Path.GetRelativePath (Root, target).Replace ('\\', '/'); // "." for the source folder itself
      var linked = BySource.GetValueOrDefault (rel);
      // Checked first: a path can lead to another computer, and just looking there sends it the user's sign-in.
      bool inside = rel == "." || SiteBuilder.IsInside (target, Root);
      bool isFile = inside && linked is null && File.Exists (target), isFolder = inside && linked is null && Directory.Exists (target);
      // "/x" may also mean the top of the web server, so it is only taken as a file of ours if there is one.
      if (rooted && (path.Length == 1 || linked is null && !isFile && !isFolder)) return url;
      if (!inside || SiteBuilder.IsInside (target, OutDir)) return Broken (NotInSite, url);
      if (isFolder) linked = FolderPage (rel);
      if (linked is not null) {
         mSectionLinks.Add ((page, url, linked, fragment));
         return RootPrefix (page) + EscapePath (linked.OutRel) + query + fragment;
      }
      if (isFolder) return Broken ("the folder has no README.md or index.md", url);
      if (SiteBuilder.IsMarkdown (rel))
         return Broken (isFile ? NotInSite : "no such page", path[..^Path.GetExtension (path).Length] + ".html" + query + fragment);
      // Written as a link to the .html page. Before the files, because our own Index.html may be one of them.
      if (Pages.FirstOrDefault (p => p.OutRel.Equals (rel, StringComparison.OrdinalIgnoreCase)) is { } made)
         return made.OutRel == rel && !rooted ? url : RootPrefix (page) + EscapePath (made.OutRel) + query + fragment;
      if (isFile) {
         var copy = CopyAsset (rel);
         // The copy sits at the same relative place, so a path that is spelled right still works.
         return copy == rel && !rooted ? url : RootPrefix (page) + EscapePath (copy) + query + fragment;
      }

      return Broken ("no such file", url);

      string Broken (string reason, string result) {
         // A page that could not be read is reported once, not again for every link to it.
         if (!mUnread.Any (u => rel.StartsWith (u.Rel, StringComparison.OrdinalIgnoreCase))) Warnings.Add (new SiteWarning (page.SourceRel, url, reason));
         return result;
      }
   }

   SitePage? FolderPage (string rel) =>
      rel == "." ? Home : SiteBuilder.HomeNames.Select (n => BySource.GetValueOrDefault ($"{rel}/{n}")).FirstOrDefault (p => p is not null);

   static string EscapePath (string rel) => string.Join ('/', rel.Split ('/').Select (Uri.EscapeDataString));

   /// <summary>Remembers what a "#..." link to this page can lead to: its headings, and any id or name in raw HTML.</summary>
   internal void AddSections (SitePage page, string html) =>
      mSections[page] = [.. IdRx ().Matches (html).Select (m => WebUtility.HtmlDecode (m.Groups["id"].Value))];

   /// <summary>Finds "#..." links to sections that don't exist. Can only be done when all pages are known.</summary>
   internal void CheckSections () {
      foreach (var (page, url, linked, fragment) in mSectionLinks) {
         var id = Uri.UnescapeDataString (fragment.TrimStart ('#'));
         if (id.Length == 0 || id.Equals ("top", StringComparison.OrdinalIgnoreCase) || id.StartsWith (":~:")) continue; // work on every page
         if (mSections.TryGetValue (linked, out var ids) && !ids.Contains (id)) Warnings.Add (new SiteWarning (page.SourceRel, url, "no such section"));
      }
   }

   [GeneratedRegex ("""\s(?:id|name)\s*=\s*(?:"(?<id>[^"]*)"|'(?<id>[^']*)'|(?<id>[^\s"'>]+))""", RegexOptions.IgnoreCase)] private static partial Regex IdRx ();

   const string NotInSite = "not part of the site";
   readonly List<(SitePage Page, string Url, SitePage Linked, string Fragment)> mSectionLinks = [];
   readonly Dictionary<SitePage, HashSet<string>> mSections = [];
   readonly List<Unread> mUnread;
   #endregion

   #region Output files ---------------------------------------------
   // Copies a linked file into the site. Returns its path as spelled on disk: a link to Images/A.png finds
   // images/a.png on Windows, but not on most web servers.
   string CopyAsset (string rel) {
      if (mAssets.TryGetValue (rel, out var real)) return real;
      real = rel;
      try {
         var source = Root;
         foreach (var part in rel.Split ('/'))
            source = new DirectoryInfo (source).EnumerateFileSystemInfos (part).FirstOrDefault ()?.FullName ?? Path.Combine (source, part);
         real = Path.GetRelativePath (Root, source).Replace ('\\', '/');
         var src = new FileInfo (source);
         var dst = new FileInfo (Path.Combine (OutDir, real));
         bool same = dst.Exists && dst.Length == src.Length && dst.LastWriteTimeUtc == src.LastWriteTimeUtc; // a copy keeps the date
         if (IsForeign (real)) { if (!same) ReportForeign (real); }
         else if (mWritten.Add (real)) {
            FixCapitals (real);
            if (same) return mAssets[rel] = real;
            dst.Directory!.Create ();
            if (dst.Exists && mPrevious.Contains (real)) dst.IsReadOnly = false;
            src.CopyTo (dst.FullName, overwrite: true).IsReadOnly = false; // or the next build could not replace it
         }
      } catch (Exception ex) when (SiteBuilder.IsFileError (ex)) { Errors.Add ($"Could not copy {rel}: {SiteBuilder.Reason (ex)}"); }
      return mAssets[rel] = real;
   }

   internal void Write (string rel, string content) {
      if (IsForeign (rel)) { ReportForeign (rel); return; }
      mWritten.Add (rel);
      FixCapitals (rel);
      Save (Path.Combine (OutDir, rel), content, ours: mPrevious.Contains (rel));
   }

   /// <summary>
   /// True for a file in the way that md2h did not make: an output folder chosen by the user may hold other things.
   /// ZOut is always md2h's own, also when an old version made it that kept no list of its files.
   /// </summary>
   internal bool IsForeign (string rel) {
      if (mOwnFolder || mWritten.Contains (rel) || rel.StartsWith (SiteBuilder.AssetFolderName + "/", StringComparison.OrdinalIgnoreCase)) return false;
      // A page in our list may have been replaced by one the user wrote. Other files can't be told apart.
      if (mPrevious.Contains (rel) && !Pages.Any (p => p.OutRel == rel)) return false;
      try { return !SiteBuilder.CanReplace (Path.Combine (OutDir, rel)); } catch (Exception ex) when (SiteBuilder.IsFileError (ex)) { return true; }
   }

   void ReportForeign (string rel) => Errors.Add ($"Did not replace {Path.Combine (OutDir, rel)}: it was not made by md2h. Delete it if you don't need it.");

   // Notes.md was renamed to notes.md: Windows would keep the old name of the page, and most web servers would not find it.
   void FixCapitals (string rel) {
      if (!mPrevious.TryGetValue (rel, out var old) || old == rel) return;
      try { File.Move (Path.Combine (OutDir, old), Path.Combine (OutDir, rel)); } catch (Exception ex) when (SiteBuilder.IsFileError (ex)) { }
   }

   /// <summary>
   /// Writes a file unless it already has this content, so that backup and upload tools only see real changes.
   /// A read-only file is replaced only when md2h made it (<paramref name="ours"/>).
   /// </summary>
   internal void Save (string path, string content, bool ours) {
      try {
         var bytes = Encoding.UTF8.GetBytes (content);
         var file = new FileInfo (path);
         if (file.Exists && file.Length == bytes.Length && File.ReadAllBytes (path).AsSpan ().SequenceEqual (bytes)) return;
         file.Directory!.Create ();
         if (file.Exists && ours) file.IsReadOnly = false;
         File.WriteAllBytes (path, bytes);
      } catch (Exception ex) when (SiteBuilder.IsFileError (ex)) { Errors.Add ($"Could not write {path}: {SiteBuilder.Reason (ex)}"); }
   }

   // Deletes files that the previous build wrote but this one did not (e.g. the page of a deleted .md file).
   internal void RemoveStaleFiles () {
      // What belongs to something that could not be read stays. For a folder that is all it holds; for a page it can be
      // anything, because its pictures may be in any folder.
      var keep = mUnread.Select (u => u.Rel.EndsWith ('/') ? u.Rel : "").ToList ();
      foreach (var rel in mPrevious) {
         if (rel.Length == 0 || mWritten.Contains (rel)) continue;
         var path = Path.GetFullPath (Path.Combine (OutDir, rel));
         if (!SiteBuilder.IsInside (path, OutDir) || !File.Exists (path)) continue;
         if (keep.Any (k => rel.StartsWith (k, StringComparison.OrdinalIgnoreCase))) { mWritten.Add (rel); continue; }
         try {
            // Written by the user in the meantime. A copy of a linked .html file looks the same and is left behind too.
            if (!mOwnFolder && path.EndsWith (".html", StringComparison.OrdinalIgnoreCase) && !SiteBuilder.CanReplace (path)) continue;
            new FileInfo (path).IsReadOnly = false;
            File.Delete (path);
            for (var dir = Path.GetDirectoryName (path); dir is not null && SiteBuilder.IsInside (dir, OutDir)
                 && !Directory.EnumerateFileSystemEntries (dir).Any (); dir = Path.GetDirectoryName (dir))
               Directory.Delete (dir);
         } catch (Exception ex) when (SiteBuilder.IsFileError (ex)) {
            Errors.Add ($"Could not delete {path}: {SiteBuilder.Reason (ex)}");
            mWritten.Add (rel); // so the next build tries again
         }
      }
      Save (ManifestPath, string.Join ('\n', mWritten.Order (StringComparer.Ordinal)) + "\n", ours: true);
   }

   string ManifestPath => Path.Combine (OutDir, ".md2h-files");

   readonly bool mOwnFolder;
   readonly HashSet<string> mWritten = new (StringComparer.OrdinalIgnoreCase);
   readonly HashSet<string> mPrevious = new (StringComparer.OrdinalIgnoreCase);          // written by the last build
   readonly Dictionary<string, string> mAssets = new (StringComparer.OrdinalIgnoreCase); // path in a link -> path on disk
   #endregion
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
