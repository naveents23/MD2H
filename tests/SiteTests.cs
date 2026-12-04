using Md2h;
using Md2h.Site;

namespace Md2h.Tests;

/// <summary>Website generation (what "md2h ." does) and the editor's single-page output.</summary>
public sealed class SiteTests : IDisposable {
   readonly string mDir = Directory.CreateDirectory (Path.Combine (Path.GetTempPath (), "md2h-tests-" + Guid.NewGuid ().ToString ("N"))).FullName;

   public void Dispose () { try { Directory.Delete (mDir, recursive: true); } catch (IOException) { } }

   string Write (string relative, string text) {
      var path = Path.Combine (mDir, relative);
      Directory.CreateDirectory (Path.GetDirectoryName (path)!);
      File.WriteAllText (path, text);
      return path;
   }

   string Out (string relative) => File.ReadAllText (Path.Combine (mDir, "ZOut", relative));
   bool OutExists (string relative) => File.Exists (Path.Combine (mDir, "ZOut", relative));

   [Fact]
   public void MirrorsFolderStructure () {
      Write ("intro.md", "# Intro");
      Write ("guide/setup.md", "# Setup");
      Write ("guide/deep/more.md", "# More");
      var result = SiteBuilder.Build (mDir);
      Assert.Equal (3, result.SourceFiles.Count);
      Assert.True (OutExists ("intro.html"));
      Assert.True (OutExists ("guide/setup.html"));
      Assert.True (OutExists ("guide/deep/more.html"));
      Assert.True (OutExists ("_md2h/style.css"));
      Assert.True (OutExists ("_md2h/md2h.js"));
      Assert.True (OutExists ("_md2h/search-index.js"));
   }

   [Fact]
   public void SameFileNameInTwoFoldersDoesNotCollide () { // used to overwrite each other in ZOut/Content
      Write ("a/notes.md", "# Notes A");
      Write ("b/notes.md", "# Notes B");
      SiteBuilder.Build (mDir);
      Assert.Contains ("Notes A", Out ("a/notes.html"));
      Assert.Contains ("Notes B", Out ("b/notes.html"));
   }

   [Fact]
   public void ReadmeBecomesHomePageWithPageList () { // Index.html used to be a copy of the last page
      Write ("README.md", "# My Docs\n\nWelcome.");
      Write ("guide/setup.md", "# Setup");
      var result = SiteBuilder.Build (mDir);
      Assert.EndsWith (Path.Combine ("ZOut", "index.html"), result.HomePage);
      var home = Out ("index.html");
      Assert.Contains ("Welcome.", home);
      Assert.Contains ("<h2 id=\"all-pages\">All pages</h2>", home);
      Assert.Contains ("href=\"guide/setup.html\">Setup</a>", home);
      Assert.False (OutExists ("README.html"));
   }

   [Fact]
   public void HomePageWithoutReadmeUsesFolderName () {
      Write ("page.md", "# Page");
      SiteBuilder.Build (mDir);
      Assert.Contains ($"<h1>{new DirectoryInfo (mDir).Name}</h1>", Out ("index.html"));
   }

   [Fact]
   public void RootIndexRedirectsToSite () {
      Write ("page.md", "# Page");
      SiteBuilder.Build (mDir);
      Assert.Contains ("url=ZOut/index.html", File.ReadAllText (Path.Combine (mDir, "Index.html")));
   }

   [Fact]
   public void OwnIndexHtmlIsNotOverwritten () {
      Write ("page.md", "# Page");
      Write ("Index.html", "<p>mine</p>");
      SiteBuilder.Build (mDir);
      Assert.Equal ("<p>mine</p>", File.ReadAllText (Path.Combine (mDir, "Index.html")));
   }

   [Fact]
   public void MarkdownLinksPointToHtmlPages () { // .md links used to stay .md and break
      Write ("README.md", "[setup](guide/setup.md#install)");
      Write ("guide/setup.md", "[home](../README.md) [sibling](other.md) [missing](gone.md) [web](https://x.com/a.md) [top](#top)");
      Write ("guide/other.md", "# Other");
      SiteBuilder.Build (mDir);
      Assert.Contains ("href=\"guide/setup.html#install\"", Out ("index.html"));
      var setup = Out ("guide/setup.html");
      Assert.Contains ("href=\"../index.html\">home", setup);
      Assert.Contains ("href=\"../guide/other.html\">sibling", setup);
      Assert.Contains ("href=\"gone.html\">missing", setup);
      Assert.Contains ("href=\"https://x.com/a.md\">web", setup);
      Assert.Contains ("href=\"#top\">top", setup);
   }

   [Fact]
   public void LinkedFilesAreCopiedNextToPages () { // images with the same name used to collide in ZOut/Img
      Write ("a/page.md", "![pic](img/logo.png) [pdf](files/spec.pdf)");
      Write ("a/img/logo.png", "A");
      Write ("a/files/spec.pdf", "pdf");
      Write ("b/page.md", "![pic](img/logo.png)");
      Write ("b/img/logo.png", "B");
      Write ("unused.png", "x");
      SiteBuilder.Build (mDir);
      Assert.Contains ("src=\"img/logo.png\"", Out ("a/page.html"));
      Assert.Equal ("A", Out ("a/img/logo.png"));
      Assert.Equal ("B", Out ("b/img/logo.png"));
      Assert.Equal ("pdf", Out ("a/files/spec.pdf"));
      Assert.False (OutExists ("unused.png"));
   }

   [Fact]
   public void SidebarShowsWholeTreeAndMarksCurrentPage () { // used to be one level deep, without top-level files
      Write ("top.md", "# Top");
      Write ("guide/setup.md", "# Setup");
      Write ("guide/deep/more.md", "# More");
      SiteBuilder.Build (mDir);
      var page = Out ("guide/deep/more.html");
      Assert.Contains ("href=\"../../top.html\">Top</a>", page);
      Assert.Contains ("href=\"../../guide/setup.html\">Setup</a>", page);
      Assert.Contains ("href=\"../../guide/deep/more.html\" aria-current=\"page\">More</a>", page);
      Assert.Contains ("<details open><summary>deep</summary>", page);
      Assert.Contains ("href=\"../../_md2h/style.css\"", page);
   }

   [Fact]
   public void PagesSortNaturallyWithPrevNext () {
      Write ("10-last.md", "# Last");
      Write ("2-middle.md", "# Middle");
      Write ("1-first.md", "# First");
      SiteBuilder.Build (mDir);
      var middle = Out ("2-middle.html");
      Assert.True (middle.IndexOf (">First<") < middle.IndexOf (">Middle<") && middle.IndexOf (">Middle<") < middle.IndexOf (">Last<"));
      Assert.Contains ("class=\"pager-prev\" href=\"1-first.html\"><span>Previous</span>First", middle);
      Assert.Contains ("class=\"pager-next\" href=\"10-last.html\"><span>Next</span>Last", middle);
   }

   [Fact]
   public void TableOfContentsListsSections () {
      Write ("page.md", "# Title\n## One\n### One A\n## Two");
      SiteBuilder.Build (mDir);
      var page = Out ("page.html");
      Assert.Contains ("<li class=\"toc-2\"><a href=\"#one\">One</a></li>", page);
      Assert.Contains ("<li class=\"toc-3\"><a href=\"#one-a\">One A</a></li>", page);
   }

   [Fact]
   public void SearchIndexListsPages () {
      Write ("guide/setup.md", "# Setup\n## Install\nRun the installer.");
      SiteBuilder.Build (mDir);
      var index = Out ("_md2h/search-index.js");
      Assert.StartsWith ("window.MD2H_SEARCH = [", index);
      Assert.Contains ("\"t\":\"Setup\"", index);
      Assert.Contains ("\"u\":\"guide/setup.html\"", index);
      Assert.Contains ("Run the installer.", index);
   }

   [Fact]
   public void DeletedPagesAreRemovedOnRebuild () {
      Write ("keep.md", "# Keep");
      var gone = Write ("sub/gone.md", "# Gone");
      SiteBuilder.Build (mDir);
      Assert.True (OutExists ("sub/gone.html"));
      File.Delete (gone);
      SiteBuilder.Build (mDir);
      Assert.False (OutExists ("sub/gone.html"));
      Assert.False (Directory.Exists (Path.Combine (mDir, "ZOut", "sub")));
      Assert.True (OutExists ("keep.html"));
   }

   [Fact]
   public void SkipsOutputAndHiddenFolders () {
      Write ("page.md", "# Page");
      Write (".git/x.md", "# hidden");
      Write ("bin/y.md", "# build");
      SiteBuilder.Build (mDir);
      var result = SiteBuilder.Build (mDir); // a second run must not pick up anything inside ZOut
      Assert.Single (result.SourceFiles);
   }

   [Fact]
   public void FileNamesWithSpacesAreLinkedCorrectly () {
      Write ("My Notes.md", "# Notes");
      SiteBuilder.Build (mDir);
      Assert.True (OutExists ("My Notes.html"));
      Assert.Contains ("href=\"My%20Notes.html\"", Out ("index.html"));
   }

   [Fact]
   public void FolderWithoutMarkdownWritesNothing () {
      var conv = new MdnToHtml (mDir);
      Assert.Empty (conv.ProcessedFiles);
      Assert.Null (conv.HomePage);
      Assert.False (Directory.Exists (Path.Combine (mDir, "ZOut")));
      Assert.False (File.Exists (Path.Combine (mDir, "Index.html")));
   }

   [Fact]
   public void PreviewIsSelfContained () {
      Write ("p.png", "png");
      var html = MdnToHtml.ToPreviewHtml ("# T\n\n![a](p.png) ![w](https://x.com/w.png)", mDir, "Doc", sourceLines: true, theme: "dark");
      Assert.Contains ("<style>", html);
      Assert.Contains ("<script>", html);
      Assert.DoesNotContain ("class=\"sidebar\"", html);
      Assert.Contains ("<html lang=\"en\" data-theme=\"dark\">", html);
      Assert.Contains ("src=\"data:image/png;base64,", html);
      Assert.Contains ("src=\"https://x.com/w.png\"", html);
      Assert.Contains ("data-line=\"0\"", html);
      Assert.Contains ("<title>Doc</title>", html);
   }
}
