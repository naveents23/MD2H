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

   #region Reading --------------------------------------------------
   [Fact]
   public void PagesInTheWindowsCodePageKeepTheirAccents () { // used to turn into "Caf\uFFFD M\uFFFDller"
      File.WriteAllBytes (Path.Combine (mDir, "old.md"), [.. "# Caf"u8, 0xE9, .. " M"u8, 0xFC, .. "ller"u8]);
      SiteBuilder.Build (mDir);
      if (System.Globalization.CultureInfo.InstalledUICulture.TextInfo.ANSICodePage == 1252) Assert.Contains ("Café Müller</h1>", Out ("old.html"));
      Assert.DoesNotContain ("\uFFFD", Out ("old.html"));
   }

   [Fact]
   public void LockedPageIsReportedAndItsOldOutputStays () { // used to stop the whole build
      Write ("a.md", "# A\n[b](b.md)");
      var locked = Write ("b.md", "# B\n![pic](img/b.png)");
      Write ("img/b.png", "png");
      SiteBuilder.Build (mDir);
      using var hold = new FileStream (locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
      var result = SiteBuilder.Build (mDir);
      Assert.Equal (["Could not read b.md: in use by another program"], result.Errors);
      Assert.Empty (result.Warnings); // the link to it is fine
      Assert.Equal (["a.md"], result.SourceFiles.Select (Path.GetFileName));
      Assert.Contains ("<h1 id=\"b\">B</h1>", Out ("b.html"));
      Assert.True (OutExists ("img/b.png"));
      Assert.Contains ("b.html", Out (".md2h-files"));
   }

   [Fact]
   public void LockedHomePageIsNotReplacedByAMadeUpOne () {
      var home = Write ("README.md", "# Welcome");
      Write ("a.md", "# A");
      SiteBuilder.Build (mDir);
      using (new FileStream (home, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) SiteBuilder.Build (mDir);
      Assert.Contains (">Welcome</h1>", Out ("index.html"));
   }

   [Fact]
   public void UnreadableFolderIsReportedAndDoesNotStopTheBuild () {
      if (!OperatingSystem.IsWindows ()) return;
      Write ("a.md", "# A");
      Write ("private/p.md", "# P");
      var gone = Write ("gone.md", "# Gone");
      SiteBuilder.Build (mDir);
      File.Delete (gone);
      var folder = Path.Combine (mDir, "private");
      Start ("icacls", $"\"{folder}\" /deny *S-1-1-0:(RD)"); // Everyone may not list the folder
      try {
         var result = SiteBuilder.Build (mDir);
         Assert.Equal (["Could not read private/: access denied"], result.Errors);
         Assert.True (OutExists ("a.html"));
         Assert.True (OutExists ("private/p.html"));
         Assert.False (OutExists ("gone.html")); // what is known to be gone is still removed
      } finally { Start ("icacls", $"\"{folder}\" /remove:d *S-1-1-0"); }
   }

   [Fact]
   public void FolderLinksAreFollowedButNotRoundInCircles () {
      if (!OperatingSystem.IsWindows ()) return;
      Write ("docs/sub/a.md", "# A");
      Write ("elsewhere/b.md", "# B");
      string back = Path.Combine (mDir, "docs", "sub", "back"), linked = Path.Combine (mDir, "docs", "linked");
      Start ("cmd", $"/c mklink /J \"{back}\" \"{Path.Combine (mDir, "docs")}\"");
      Start ("cmd", $"/c mklink /J \"{linked}\" \"{Path.Combine (mDir, "elsewhere")}\"");
      var log = new List<string> ();
      var result = SiteBuilder.Build (Path.Combine (mDir, "docs"), log.Add);
      Assert.Equal (["b.md", "a.md"], result.SourceFiles.Select (Path.GetFileName));
      Assert.Contains (log, l => l.StartsWith ("Skipped sub/back/ "));
      Assert.Empty (result.Errors);
      Directory.Delete (back); // deleting the whole folder in one go fails on these
      Directory.Delete (linked);
   }

   [Fact]
   public void NotesMarkedAsHiddenAreIncluded () {
      File.SetAttributes (Write ("secret.md", "# S"), FileAttributes.Hidden);
      Assert.Single (SiteBuilder.Build (mDir).SourceFiles);
   }

   [Fact]
   public void MarkdownExtensionIsAPageToo () {
      Write ("a.md", "# A\n[b](b.markdown) [other a](a.markdown)");
      Write ("a.markdown", "# Other A");
      Write ("b.markdown", "# B");
      var result = SiteBuilder.Build (mDir);
      Assert.Empty (result.Warnings);
      Assert.Contains (">A</h1>", Out ("a.html"));
      Assert.Contains (">Other A</h1>", Out ("a.markdown.html"));
      Assert.Contains ("href=\"b.html\">b</a> <a href=\"a.markdown.html\">", Out ("a.html"));
   }

   static void Start (string program, string arguments) {
      using var p = System.Diagnostics.Process.Start (new System.Diagnostics.ProcessStartInfo (program, arguments) { CreateNoWindow = true, RedirectStandardOutput = true })!;
      p.StandardOutput.ReadToEnd ();
      p.WaitForExit ();
      Assert.Equal (0, p.ExitCode);
   }
   #endregion

   #region Links ----------------------------------------------------
   [Fact]
   public void LinksToFoldersRootAndQueriesWork () {
      Write ("README.md", "[a](guide/) [b](guide) [c](/guide/setup.md) [d](guide/setup.md?plain=1#install) ![e](/img/a.png) ![f](img/a.png?raw=true) [g](/) [h](/api/x)");
      Write ("guide/README.md", "[up](../) [here](.)");
      Write ("guide/setup.md", "# Setup\n## Install");
      Write ("img/a.png", "png");
      var result = SiteBuilder.Build (mDir);
      var home = Out ("index.html");
      Assert.Contains ("href=\"guide/README.html\">a", home);
      Assert.Contains ("href=\"guide/README.html\">b", home);
      Assert.Contains ("href=\"guide/setup.html\">c", home);
      Assert.Contains ("href=\"guide/setup.html?plain=1#install\">d", home);
      Assert.Contains ("src=\"img/a.png\" alt=\"e\"", home);
      Assert.Contains ("src=\"img/a.png?raw=true\" alt=\"f\"", home);
      Assert.Contains ("href=\"/\">g", home);        // these can mean the top of the web server
      Assert.Contains ("href=\"/api/x\">h", home);
      Assert.Contains ("href=\"../index.html\">up", Out ("guide/README.html"));
      Assert.Contains ("href=\"../guide/README.html\">here", Out ("guide/README.html"));
      Assert.True (OutExists ("img/a.png"));
      Assert.Empty (result.Warnings);
   }

   [Fact]
   public void BrokenLinksAreReported () {
      Write ("docs/README.md", "[1](nope.md) ![2](nope.png) [3](guide/setup.md#nope) [4](../LICENSE) [5](guide) [6](#nope) [1 again](nope.md)");
      Write ("docs/guide/setup.md", "# Setup\n## Install");
      Write ("LICENSE", "free");
      var result = SiteBuilder.Build (Path.Combine (mDir, "docs"));
      Assert.Equal ([
         new ("README.md", "nope.md", "no such page"),
         new ("README.md", "nope.png", "no such file"),
         new ("README.md", "../LICENSE", "not part of the site"),
         new ("README.md", "guide", "the folder has no README.md or index.md"),
         new ("README.md", "guide/setup.md#nope", "no such section"),
         new ("README.md", "#nope", "no such section")
      ], result.Warnings);
      var home = File.ReadAllText (Path.Combine (result.OutputDir, "index.html"));
      Assert.Contains ("href=\"../LICENSE\">4", home);
   }

   [Fact]
   public void GoodLinksGiveNoFalseAlarm () {
      Write ("README.md", """
         [1](guide/setup.md#own) [2](guide/setup.md#old-name) [3](guide/setup.md#pr%C3%BCfung) [4](guide/setup.md#top) [5](#) [6](guide/setup.html)
         [7](https://example.com/x.md#y) [8](mailto:a@b.c) [9](#all-pages) [10](guide/spec.pdf#page=3) ![11](data:image/png;base64,AAAA)
         """);
      Write ("guide/setup.md", "# Setup\n## Prüfung\n<a id=\"own\"></a> and <a name=old-name></a>");
      Write ("guide/spec.pdf", "pdf");
      Assert.Empty (SiteBuilder.Build (mDir).Warnings);
   }

   [Fact]
   public void FilesAreLinkedByTheirNameOnDisk () { // worked on Windows only: web servers care about capitals
      Write ("a.md", "![pic](Images/LOGO.png)");
      Write ("images/logo.png", "png");
      SiteBuilder.Build (mDir);
      Assert.Contains ("src=\"images/logo.png\"", Out ("a.html"));
      Assert.Equal ("logo.png", Path.GetFileName (Directory.GetFiles (Path.Combine (mDir, "ZOut", "images")).Single ()));
      Assert.Contains ("images/logo.png", Out (".md2h-files"));
   }
   #endregion

   #region Output files ---------------------------------------------
   [Fact]
   public void ReadOnlyFilesDoNotBlockLaterBuilds () {
      var page = Write ("a.md", "# A\n![pic](x.png)");
      var image = Write ("x.png", "one");
      File.SetAttributes (image, FileAttributes.ReadOnly);
      SiteBuilder.Build (mDir);
      File.SetAttributes (image, FileAttributes.Normal);
      File.WriteAllText (image, "three");
      File.SetAttributes (image, FileAttributes.ReadOnly);
      foreach (var f in (string[])["x.png", "a.html"]) File.SetAttributes (Path.Combine (mDir, "ZOut", f), FileAttributes.ReadOnly);
      File.WriteAllText (page, "# B\n![pic](x.png)");
      Assert.Empty (SiteBuilder.Build (mDir).Errors);
      Assert.Equal ("three", Out ("x.png"));
      Assert.Contains (">B</h1>", Out ("a.html"));
      File.SetAttributes (Path.Combine (mDir, "ZOut", "x.png"), FileAttributes.ReadOnly);
      File.WriteAllText (page, "# C");
      Assert.Empty (SiteBuilder.Build (mDir).Errors);
      Assert.False (OutExists ("x.png"));
      Assert.True (File.GetAttributes (image).HasFlag (FileAttributes.ReadOnly)); // the source is left as it is
      File.SetAttributes (image, FileAttributes.Normal);
   }

   [Fact]
   public void FileThatCannotBeWrittenIsReportedAndTriedAgain () {
      var a = Write ("a.md", "# A");
      Write ("b.md", "# B");
      SiteBuilder.Build (mDir);
      File.Delete (a);
      using (new FileStream (Path.Combine (mDir, "ZOut", "a.html"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
         var error = Assert.Single (SiteBuilder.Build (mDir).Errors);
         Assert.StartsWith ("Could not delete ", error);
         Assert.EndsWith ("a.html: in use by another program", error);
      }
      Assert.Empty (SiteBuilder.Build (mDir).Errors);
      Assert.False (OutExists ("a.html"));
   }

   [Fact]
   public void UnchangedFilesKeepTheirDate () {
      Write ("a.md", "# A");
      Write ("b.md", "# B");
      SiteBuilder.Build (mDir);
      var old = new DateTime (2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
      string[] files = [.. Directory.GetFiles (Path.Combine (mDir, "ZOut"), "*", SearchOption.AllDirectories), Path.Combine (mDir, "Index.html")];
      foreach (var f in files) File.SetLastWriteTimeUtc (f, old);
      Write ("b.md", "# B\nmore");
      SiteBuilder.Build (mDir);
      Assert.Equal (["b.html", "search-index.js"], files.Where (f => File.GetLastWriteTimeUtc (f) != old).Select (Path.GetFileName).Order ());
   }

   [Fact]
   public void GitHubPagesKeepsTheStyles () { // it leaves out folders that start with "_", unless there is a .nojekyll file
      Write ("a.md", "# A");
      SiteBuilder.Build (mDir);
      Assert.Equal ("", Out (".nojekyll"));
      Assert.Contains (".nojekyll", Out (".md2h-files"));
   }

   [Fact]
   public void OutputFolderInsideTheSourceIsNotReadAsSource () {
      Write ("a.md", "# A");
      Write ("site/old.md", "# Not a page");
      var result = SiteBuilder.Build (mDir, outputDir: Path.Combine (mDir, "site"));
      Assert.Single (result.SourceFiles);
      Assert.True (File.Exists (Path.Combine (mDir, "site", "a.html")));
      Assert.False (File.Exists (Path.Combine (mDir, "Index.html"))); // the redirect only makes sense for ZOut
   }
   #endregion

   #region Building again -------------------------------------------
   [Fact]
   public void APageWrittenByHandStaysInAnotherOutputFolder () { // used to be replaced, or deleted with the note, because md2h had once made it
      var note = Write ("a.md", "# A");
      Write ("b.md", "# B");
      var output = Path.Combine (mDir, "site");
      Assert.Empty (SiteBuilder.Build (mDir, outputDir: output).Errors);
      var mine = Write ("site/a.html", "<p>mine</p>");
      Assert.Contains ("was not made by md2h", Assert.Single (SiteBuilder.Build (mDir, outputDir: output).Errors));
      Assert.Equal ("<p>mine</p>", File.ReadAllText (mine));
      File.Delete (note);
      SiteBuilder.Build (mDir, outputDir: output);
      Assert.Equal ("<p>mine</p>", File.ReadAllText (mine));
   }

   [Fact]
   public void AnotherOutputFolderWorksWithoutItsListOfFiles () { // for example when only the other files were uploaded and fetched again
      Write ("a.md", "# A");
      var output = Path.Combine (mDir, "site");
      SiteBuilder.Build (mDir, outputDir: output);
      File.Delete (Path.Combine (output, ".md2h-files"));
      Write ("site/_md2h/style.css", "old");
      Assert.Empty (SiteBuilder.Build (mDir, outputDir: output).Errors);
      Assert.NotEqual ("old", File.ReadAllText (Path.Combine (output, "_md2h", "style.css")));
   }

   [Fact]
   public void ALinkToTheMadeHomePageStaysTheSame () { // the second time, our own Index.html in the source folder was copied over it
      Write ("README.md", "# Home\n\nWelcome.");
      Write ("a/b.md", "[home](../index.html)");
      Assert.Empty (SiteBuilder.Build (mDir).Warnings);
      var (home, page) = (Out ("index.html"), Out ("a/b.html"));
      Assert.Empty (SiteBuilder.Build (mDir).Warnings);
      Assert.Contains ("Welcome.", home);
      Assert.Equal (home, Out ("index.html"));
      Assert.Equal (page, Out ("a/b.html"));
   }

   [Fact]
   public void ANoteWithNewCapitalsGetsAPageWithNewCapitals () { // most web servers tell Notes.html from notes.html
      var old = Write ("Notes.md", "# Notes");
      SiteBuilder.Build (mDir);
      File.Move (old, Path.Combine (mDir, "notes.md"));
      SiteBuilder.Build (mDir);
      Assert.Equal ("notes.html", Path.GetFileName (Assert.Single (Directory.GetFiles (Path.Combine (mDir, "ZOut"), "notes.html"))));
   }

   [Fact]
   public void AnOlderPictureOfTheSameSizeIsCopied () { // such as an earlier version put back from a backup
      Write ("a.md", "![p](p.bin)");
      var picture = Write ("p.bin", "new");
      SiteBuilder.Build (mDir);
      File.WriteAllText (picture, "old");
      File.SetLastWriteTimeUtc (picture, DateTime.UtcNow.AddDays (-9));
      SiteBuilder.Build (mDir);
      Assert.Equal ("old", Out ("p.bin"));
   }

   [Fact]
   public void LinksToFilesOnThisComputerAreReported () {
      Write ("a.md", "[plan](file:///C:/plans/plan.pdf)");
      Assert.Equal (new SiteWarning ("a.md", "file:///C:/plans/plan.pdf", "only works on this computer"), Assert.Single (SiteBuilder.Build (mDir).Warnings));
   }
   #endregion

   #region Titles and search ----------------------------------------
   [Fact]
   public void HeadingsCanHaveAnyName () { // "## Search" used to take the place of the search box, and links to it went there
      Write ("a.md", "# A\n## Search\n## Search list\n## Sidebar\n## Content\n## Top");
      SiteBuilder.Build (mDir);
      var ids = System.Text.RegularExpressions.Regex.Matches (Out ("a.html"), "\\sid=\"([^\"]*)\"").Select (m => m.Groups[1].Value).ToList ();
      Assert.Contains ("search", ids);
      Assert.Equal (ids.Distinct (), ids);
   }

   [Fact]
   public void EntitiesInTitlesAreRead () { // the title used to lose them
      Write ("a.md", "# Q&amp;A &ndash; R&D");
      SiteBuilder.Build (mDir);
      Assert.Contains ("<title>Q&amp;A – R&amp;D · ", Out ("a.html"));
   }

   [Fact]
   public void SiteIsNamedAfterTheHomePage () { // used to be the folder's name, often just "docs"
      Write ("README.md", "# Contoso Docs");
      Write ("a.md", "# A");
      SiteBuilder.Build (mDir);
      Assert.Contains ("<title>Contoso Docs</title>", Out ("index.html"));
      Assert.Contains ("<title>A · Contoso Docs</title>", Out ("a.html"));
      Assert.Contains ("href=\"index.html\">Contoso Docs</a>", Out ("a.html"));
      SiteBuilder.Build (mDir, title: "Other");
      Assert.Contains ("<title>A · Other</title>", Out ("a.html"));
   }

   [Fact]
   public void ATitleOnlyInTheFrontMatterIsShownOnThePage () {
      Write ("a.md", "---\ntitle: Setting up\n---\nText.");
      Write ("b.md", "---\ntitle: Short name\n---\n# A longer heading");
      SiteBuilder.Build (mDir);
      Assert.Contains ("<h1>Setting up</h1>\n<p>Text.</p>", Out ("a.html").Replace ("\r\n", "\n"));
      Assert.DoesNotContain ("<h1>Short name</h1>", Out ("b.html"));
      Assert.Contains ("<h1>Setting up</h1>", MdnToHtml.ToPreviewHtml ("---\ntitle: Setting up\n---\nText."));
   }

   [Fact]
   public void FrontMatterGivesTitleDescriptionAndLanguage () {
      Write ("README.md", "---\ntitle: Handbuch\nlang: de\n---\nHallo");
      Write ("a.md", "---\ntitle: Setting up\ndescription: How to \"start\"\nlang: en-GB\n---\n# Heading");
      Write ("b.md", "# B");
      SiteBuilder.Build (mDir);
      Assert.Contains ("<title>Handbuch</title>", Out ("index.html"));
      Assert.Contains ("<h1>Handbuch</h1>", Out ("index.html"));
      var a = Out ("a.html");
      Assert.Contains ("<title>Setting up · Handbuch</title>", a);
      Assert.Contains ("<meta name=\"description\" content=\"How to &quot;start&quot;\">", a);
      Assert.Contains ("<html lang=\"en-GB\"", a);
      Assert.Contains ("<html lang=\"de\"", Out ("b.html"));
      Assert.DoesNotContain ("name=\"description\"", Out ("b.html"));
   }

   [Fact]
   public void PagesHaveAnIconAndALanguage () {
      Write ("a.md", "# A");
      SiteBuilder.Build (mDir);
      Assert.Contains ("<link rel=\"icon\" href=\"data:image/svg+xml,", Out ("a.html"));
      Assert.Contains ("<html lang=\"en\"", Out ("a.html"));
   }

   [Fact]
   public void SearchIndexHasWholePagesCutIntoSections () { // used to stop after 4000 characters
      var filler = string.Concat (Enumerable.Repeat ("Lorem ipsum dolor. ", 1000));
      Write ("long.md", $"# Long\nIntro\n## First\n{filler}\n## Last part\nA **zebra**code in `code`, ![a diagram](https://x.com/d.png)\n<p>raw &amp; <b>bo</b>ld</p>\n");
      SiteBuilder.Build (mDir);
      var index = Out ("_md2h/search-index.js");
      Assert.Contains ("[\"\",\"\",\"Intro\"],[\"first\",\"First\",\"Lorem", index);
      Assert.Contains ("[\"last-part\",\"Last part\",\"A zebracode in code, a diagram raw \\u0026 bold\"]", index);
      Assert.DoesNotContain ("search-index.js\" defer", Out ("long.html")); // only fetched when someone searches
   }

   [Fact]
   public void ContentsListIsInTheSiteAndInExportsButNotInThePreview () {
      const string md = "# Title\n## One\n## Two";
      Write ("a.md", md);
      SiteBuilder.Build (mDir);
      const string list = "<details class=\"toc-inline\">\n<summary>On this page</summary>";
      Assert.Contains (list, Out ("a.html"));
      Assert.Contains (list, MdnToHtml.ToPreviewHtml (md, contents: true));
      Assert.DoesNotContain ("<details", MdnToHtml.ToPreviewHtml (md));
      Assert.DoesNotContain ("<details", MdnToHtml.ToPreviewHtml ("# Title\n## One", contents: true));
   }

   [Fact]
   public void ExportEmbedsImagesWrittenForGitHub () {
      Write ("p.png", "png");
      Assert.Contains ("src=\"data:image/png;base64,", MdnToHtml.ToPreviewHtml ("![a](p.png?raw=true)", mDir));
   }

   [Fact]
   public void ExportOnlyEmbedsPictures () { // a note from someone else could have named any file, and the page may be sent on
      Write ("p.png", "png");
      Write (".ssh/id_rsa", "secret");
      List<string> missing = [];
      var html = MdnToHtml.ToPreviewHtml ("![a](.ssh/id_rsa) ![b](p.png) ![c](gone.png) ![d](https://example.com/d.png)\n<img src=\".ssh/id_rsa\">", mDir, missing: missing);
      Assert.DoesNotContain (Convert.ToBase64String ("secret"u8), html);
      Assert.Contains ("src=\".ssh/id_rsa\"", html);
      Assert.Equal ([".ssh/id_rsa", "gone.png", ".ssh/id_rsa"], missing);
   }
   #endregion
}
