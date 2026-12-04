using Md2h.Site;

namespace Md2h.Html;

/// <summary>Wraps rendered Markdown in a full HTML page.</summary>
public static class PageTemplate {
   #region Site page ------------------------------------------------
   /// <summary>
   /// A page of the generated website: header with search and theme toggle, page tree on the left,
   /// the content, an "On this page" list on the right, and previous/next links.
   /// </summary>
   public static string SitePage (SiteModel site, SitePage page, RenderResult rendered) {
      var root = SiteModel.RootPrefix (page);
      var title = page.IsHome ? site.Name : $"{page.Title} · {site.Name}";
      var sb = new StringBuilder ();
      sb.Append ($"""
         <!DOCTYPE html>
         <html lang="en" data-root="{root}">
         <head>
         <meta charset="UTF-8">
         <meta name="viewport" content="width=device-width, initial-scale=1">
         <meta name="generator" content="md2h">
         <title>{E (title)}</title>
         <script>{ThemeBootScript}</script>
         <link rel="stylesheet" href="{root}{SiteBuilder.AssetFolderName}/style.css">
         </head>
         <body>
         <a class="skip-link" href="#content">Skip to content</a>
         <header class="topbar">
         <button class="icon-btn menu-btn" type="button" aria-label="Show pages" aria-controls="sidebar" aria-expanded="false">{MenuIcon}</button>
         <a class="site-title" href="{root}index.html">{E (site.Name)}</a>
         <div class="search" role="search">
         {SearchIcon}<input id="search" type="search" placeholder="Search" aria-label="Search pages" autocomplete="off" spellcheck="false">
         <kbd class="search-key">/</kbd>
         <div class="search-results" role="listbox" hidden></div>
         </div>
         <button class="icon-btn theme-btn" type="button" aria-label="Switch between light and dark">{ThemeIcon}</button>
         </header>
         <div class="layout">
         <aside class="sidebar" id="sidebar">
         {Nav (site, page)}
         </aside>
         <main class="content" id="content">
         <article class="markdown-body">

         """);
      if (page.IsHome && !rendered.Headings.Any (h => h.Level == 1)) sb.Append ($"<h1>{E (site.Name)}</h1>\n");
      sb.Append (rendered.Html);
      sb.Append ("</article>\n");
      if (page.IsHome) sb.Append (PageIndex (site, page));
      sb.Append (Pager (site, page));
      var source = page.IsGenerated ? "" : $" from <code>{E (page.SourceRel)}</code>";
      sb.Append ($"""
         <footer class="page-footer">Made with md2h{source}</footer>
         </main>
         {Toc (rendered.Headings)}
         </div>
         <script src="{root}{SiteBuilder.AssetFolderName}/search-index.js" defer></script>
         <script src="{root}{SiteBuilder.AssetFolderName}/md2h.js" defer></script>
         </body>
         </html>

         """);
      return sb.ToString ();
   }

   // The page tree. Folders holding the current page start open, and the current page is marked.
   static string Nav (SiteModel site, SitePage current) {
      var root = SiteModel.RootPrefix (current);
      var sb = new StringBuilder ("<nav class=\"nav\" aria-label=\"Pages\">\n<ul>\n");
      var homeCurrent = current.IsHome ? " aria-current=\"page\"" : "";
      sb.Append ($"<li><a class=\"nav-home\" href=\"{root}index.html\"{homeCurrent}>{HomeIcon}Home</a></li>\n");
      Folder (site.Tree);
      sb.Append ("</ul>\n</nav>");
      return sb.ToString ();

      void Folder (NavFolder folder) {
         foreach (var page in folder.Pages) {
            var cur = page == current ? " aria-current=\"page\"" : "";
            sb.Append ($"<li><a href=\"{root}{Href (page.OutRel)}\"{cur}>{E (page.Title)}</a></li>\n");
         }
         foreach (var sub in folder.Folders) {
            var open = sub.Contains (current) ? " open" : "";
            sb.Append ($"<li class=\"nav-folder\"><details{open}><summary>{E (sub.Name)}</summary>\n<ul>\n");
            Folder (sub);
            sb.Append ("</ul>\n</details></li>\n");
         }
      }
   }

   // On the home page: every page, grouped by folder.
   static string PageIndex (SiteModel site, SitePage home) {
      var root = SiteModel.RootPrefix (home);
      var sb = new StringBuilder ("<section class=\"page-index\" aria-labelledby=\"all-pages\">\n<h2 id=\"all-pages\">All pages</h2>\n");
      Folder (site.Tree, 0);
      sb.Append ("</section>\n");
      return sb.ToString ();

      void Folder (NavFolder folder, int depth) {
         if (folder.Pages.Count > 0) {
            if (depth > 0) sb.Append ($"<h3 class=\"page-index-folder\">{E (folder.Path)}</h3>\n");
            sb.Append ("<ul class=\"page-index-list\">\n");
            foreach (var p in folder.Pages)
               sb.Append ($"<li><a href=\"{root}{Href (p.OutRel)}\">{E (p.Title)}</a><span>{E (p.SourceRel)}</span></li>\n");
            sb.Append ("</ul>\n");
         }
         foreach (var sub in folder.Folders) Folder (sub, depth + 1);
      }
   }

   static string Pager (SiteModel site, SitePage page) {
      var order = site.Ordered;
      int i = -1;
      for (int k = 0; k < order.Count; k++) if (order[k] == page) { i = k; break; }
      if (i < 0) return "";
      var root = SiteModel.RootPrefix (page);
      var prev = i > 0 ? order[i - 1] : null;
      var next = i + 1 < order.Count ? order[i + 1] : null;
      if (prev is null && next is null) return "";
      var sb = new StringBuilder ("<nav class=\"pager\" aria-label=\"Previous and next page\">\n");
      sb.Append (prev is null ? "<span></span>\n" : $"<a class=\"pager-prev\" href=\"{root}{Href (prev.OutRel)}\"><span>Previous</span>{E (prev.Title)}</a>\n");
      sb.Append (next is null ? "<span></span>\n" : $"<a class=\"pager-next\" href=\"{root}{Href (next.OutRel)}\"><span>Next</span>{E (next.Title)}</a>\n");
      sb.Append ("</nav>\n");
      return sb.ToString ();
   }

   // "On this page": level 2 and 3 headings, shown when there are at least two.
   static string Toc (IReadOnlyList<HeadingInfo> headings) {
      var items = headings.Where (h => h.Level is 2 or 3).ToList ();
      if (items.Count < 2) return "<aside class=\"toc\" aria-hidden=\"true\"></aside>";
      var sb = new StringBuilder ("<aside class=\"toc\">\n<nav aria-label=\"On this page\">\n<div class=\"toc-title\">On this page</div>\n<ul>\n");
      foreach (var h in items) sb.Append ($"<li class=\"toc-{h.Level}\"><a href=\"#{E (h.Id)}\">{E (h.Text)}</a></li>\n");
      sb.Append ("</ul>\n</nav>\n</aside>");
      return sb.ToString ();
   }
   #endregion

   #region Single page ----------------------------------------------
   /// <summary>
   /// One self-contained page (stylesheet and script inlined, no header or sidebar), used by the editor's preview
   /// and "Export as HTML page".
   /// </summary>
   /// <param name="theme">"light" or "dark" to force a theme; null to follow the system setting.</param>
   public static string Standalone (string title, string contentHtml, string? theme = null) {
      var themeAttr = theme is null ? "" : $" data-theme=\"{E (theme)}\"";
      return $"""
         <!DOCTYPE html>
         <html lang="en"{themeAttr}>
         <head>
         <meta charset="UTF-8">
         <meta name="viewport" content="width=device-width, initial-scale=1">
         <meta name="generator" content="md2h">
         <title>{E (title)}</title>
         <style>
         {Css.Build ()}
         </style>
         </head>
         <body class="standalone">
         <main class="content" id="content">
         <article class="markdown-body">
         {contentHtml}</article>
         </main>
         <script>
         {JS.Build ()}
         </script>
         </body>
         </html>

         """;
   }
   #endregion

   #region Helpers --------------------------------------------------
   static string E (string s) => HtmlRenderer.Escape (s);

   // Each path segment is percent-encoded, so file names with spaces or '#' still link correctly.
   static string Href (string rel) => string.Join ('/', rel.Split ('/').Select (Uri.EscapeDataString));

   // Applies a saved light/dark choice before the page draws, so it doesn't flash the other theme.
   const string ThemeBootScript = "try{var t=localStorage.getItem('md2h-theme');if(t)document.documentElement.dataset.theme=t}catch(e){}";

   const string MenuIcon = """<svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M3 6h18M3 12h18M3 18h18" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>""";
   const string SearchIcon = """<svg class="search-icon" viewBox="0 0 24 24" width="16" height="16" aria-hidden="true"><circle cx="11" cy="11" r="7" fill="none" stroke="currentColor" stroke-width="2"/><path d="m20 20-3.5-3.5" stroke="currentColor" stroke-width="2" stroke-linecap="round"/></svg>""";
   const string ThemeIcon = """<svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2"/><path d="M12 3a9 9 0 0 1 0 18z" fill="currentColor"/></svg>""";
   const string HomeIcon = """<svg viewBox="0 0 24 24" width="15" height="15" aria-hidden="true"><path d="M3 11.5 12 4l9 7.5M5.5 9.5V20h13V9.5" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/></svg>""";
   #endregion
}
