using Md2h.Site;

namespace Md2h.Tests;

/// <summary>What "md2h ..." does with its arguments: the result, the messages and the exit code.</summary>
public sealed class CommandLineTests : IDisposable {
   readonly string mDir = Directory.CreateDirectory (Path.Combine (Path.GetTempPath (), "md2h-tests-" + Guid.NewGuid ().ToString ("N"))).FullName;
   readonly StringWriter mOut = new (), mError = new ();
   readonly List<string> mOpened = [];

   public void Dispose () { try { Directory.Delete (mDir, recursive: true); } catch (IOException) { } }

   int Run (params string[] args) {
      mOut.GetStringBuilder ().Clear ();
      mError.GetStringBuilder ().Clear ();
      return CommandLine.Run (args, mOut, mError, mOpened.Add);
   }

   string Write (string relative, string text) {
      var path = Path.Combine (mDir, relative);
      Directory.CreateDirectory (Path.GetDirectoryName (path)!);
      File.WriteAllText (path, text);
      return path;
   }

   string LastLine => mOut.ToString ().TrimEnd ().Split ('\n')[^1].Trim ();

   [Theory]
   [InlineData ("--help")]
   [InlineData ("-h")]
   [InlineData ("-?")]
   [InlineData ("/?")]
   public void HelpIsShown (string arg) { // used to end in a stack trace
      Assert.Equal (0, Run (arg));
      Assert.Contains ("--output", mOut.ToString ());
      Assert.Empty (mError.ToString ());
   }

   [Fact]
   public void VersionIsShown () {
      Assert.Equal (0, Run ("--version"));
      Assert.Matches (@"^md2h \d+\.\d+\.\d+\s*$", mOut.ToString ());
   }

   [Theory]
   [InlineData (2, "Which folder or file?", "--open")]
   [InlineData (2, "The folder or file name is empty.", "")]
   [InlineData (2, "Unknown option --watch.", ".", "--watch")]
   [InlineData (2, "Only one folder or file at a time, but there is also b.", "a", "b")]
   [InlineData (2, "-o needs a folder after it.", ".", "-o")]
   [InlineData (2, "-o needs a folder after it.", ".", "-o", "--open")]
   [InlineData (2, "--title needs a text after it.", ".", "--title", "")]
   [InlineData (1, "no-such-folder does not exist.", "no-such-folder")]
   public void MistakesGetOneLineAndAnExitCode (int code, string message, params string[] args) {
      Assert.Equal (code, Run (args));
      Assert.StartsWith (message, mError.ToString ());
      Assert.Single (mError.ToString ().TrimEnd ().Split ('\n'));
      Assert.Empty (mOut.ToString ());
   }

   [Fact]
   public void NoArgumentsShowHelpButCountAsAMistake () {
      Assert.Equal (2, Run ());
      Assert.Contains ("--output", mOut.ToString ());
   }

   [Fact]
   public void OtherFilesInTheOutputFolderAreNotReplaced () {
      Write ("docs/README.md", "# Docs\n\n![logo](logo.png) [about](about.md)");
      Write ("docs/about.md", "# About");
      Write ("docs/logo.png", "from docs");
      Write ("public/about.html", "<p>mine</p>");
      Write ("public/logo.png", "my own logo");
      Write ("public/.nojekyll", "");
      for (int build = 1; build <= 2; build++) { // also when the first build has left its list of files there
         Assert.Equal (1, Run (Path.Combine (mDir, "docs"), "-o", Path.Combine (mDir, "public")));
         Assert.Equal (2, mError.ToString ().Split ("Did not replace").Length - 1);
         Assert.Equal ("<p>mine</p>", File.ReadAllText (Path.Combine (mDir, "public", "about.html")));
         Assert.Equal ("my own logo", File.ReadAllText (Path.Combine (mDir, "public", "logo.png")));
      }
      Assert.Contains ("Docs", File.ReadAllText (Path.Combine (mDir, "public", "index.html")));
   }

   [Fact]
   public void FolderBecomesAWebsite () {
      Write ("a.md", "# A");
      Write ("b.md", "# B");
      Assert.Equal (0, Run (mDir + "\"")); // what Windows makes of "C:\my docs\"
      Assert.Equal ($"Made 2 pages. To read them, open {Path.Combine (mDir, "ZOut", "index.html")}", LastLine);
      Assert.Empty (mOpened);
   }

   [Fact]
   public void FolderWithoutMarkdownIsAFailure () {
      Assert.Equal (1, Run (mDir));
      Assert.StartsWith ("There are no Markdown files", mError.ToString ());
   }

   [Fact]
   public void OutputTitleAndOpen () {
      Write ("docs/a.md", "# A");
      var site = Path.Combine (mDir, "public");
      Assert.Equal (0, Run (Path.Combine (mDir, "docs"), "-o", site, "--title", "My project", "--open"));
      Assert.Contains ("<title>A · My project</title>", File.ReadAllText (Path.Combine (site, "a.html")));
      Assert.Equal ([Path.Combine (site, "index.html")], mOpened);
      Assert.Equal (["a.md"], Directory.GetFileSystemEntries (Path.Combine (mDir, "docs")).Select (Path.GetFileName)); // no ZOut, no Index.html
   }

   [Fact]
   public void OutputMayNotReplaceTheSourceOrAnotherWebsite () {
      Write ("docs/a.md", "# A");
      var docs = Path.Combine (mDir, "docs");
      Assert.Equal (2, Run (docs, "-o", docs + Path.DirectorySeparatorChar));
      Assert.Equal (2, Run (docs, "-o", mDir));
      Assert.StartsWith ("The output folder can't be the source folder", mError.ToString ());
      var mine = Write ("web/index.html", "<p>mine</p>");
      Assert.Equal (1, Run (docs, "-o", Path.Combine (mDir, "web")));
      Assert.Equal ("<p>mine</p>", File.ReadAllText (mine));
      Assert.Single (Directory.GetFiles (docs));
   }

   [Fact]
   public void BrokenLinksAreListedByPageAndFailOnlyWhenStrict () {
      Write ("a.md", "[x](gone.md) [y](gone.png)");
      Write ("b.md", "[z](#gone)");
      Assert.Equal (0, Run (mDir));
      Assert.Contains (string.Join (Environment.NewLine, "Broken links: 3", "  a.md", "    gone.md (no such page)", "    gone.png (no such file)", "  b.md", "    #gone (no such section)"), mOut.ToString ());
      Assert.StartsWith ("Made 2 pages.", LastLine);
      Assert.Equal (1, Run (mDir, "--strict"));
   }

   [Fact]
   public void UnreadablePageGivesAnErrorAndTheRestIsMade () {
      Write ("a.md", "# A");
      using var hold = new FileStream (Write ("b.md", "# B"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
      Assert.Equal (1, Run (mDir));
      Assert.Equal ("Could not read b.md: in use by another program", mError.ToString ().Trim ());
      Assert.StartsWith ("Made 1 page.", LastLine);
   }

   [Fact]
   public void SingleFileBecomesOnePageNextToIt () {
      var page = Path.ChangeExtension (Write ("note.md", "# My note\n## One\n## Two\n![p](p.png)"), ".html");
      Write ("p.png", "png");
      Assert.Equal (0, Run (Path.Combine (mDir, "note.md"), "--open"));
      var html = File.ReadAllText (page);
      Assert.Contains ("<title>My note</title>", html);
      Assert.Contains ("src=\"data:image/png;base64,", html);
      Assert.Contains ("<details class=\"toc-inline\">", html);
      Assert.Equal ($"Made 1 page. To read it, open {page}", LastLine);
      Assert.Equal ([page], mOpened);
      Assert.Equal (0, Run (Path.Combine (mDir, "note.md"), "--title", "Again")); // its own page may be replaced
      Assert.Contains ("<title>Again</title>", File.ReadAllText (page));
      Assert.Equal (0, Run (Path.Combine (mDir, "note.md"), "-o", Path.Combine (mDir, "out")));
      Assert.True (File.Exists (Path.Combine (mDir, "out", "note.html")));
   }

   [Fact]
   public void PicturesThatAreNotInThePageAreListed () { // the page used to look fine only on the computer it was made on
      Write ("secret.key", "keep this to yourself");
      Assert.Equal (0, Run (Write ("note.md", "![a](gone.png) ![b](secret.key) ![c](https://example.com/c.png)")));
      Assert.Contains ("Pictures not included", mOut.ToString () + mError);
      Assert.Contains ("gone.png", mOut.ToString () + mError);
      Assert.Contains ("secret.key", mOut.ToString () + mError);
      Assert.DoesNotContain ("example.com", mOut.ToString () + mError);
      Assert.DoesNotContain ("base64,", File.ReadAllText (Path.Combine (mDir, "note.html")).Split ("<main")[^1]);
   }

   [Fact]
   public void TheHomePageCanBeMadeOnItsOwnAfterTheSite () { // on Windows, index.html is the Index.html that points to the site
      var md = Write ("index.md", "# Start");
      Assert.Equal (0, Run (mDir));
      Assert.Equal (0, Run (md));
      Assert.Contains ("<title>Start</title>", File.ReadAllText (Path.Combine (mDir, "index.html")));
   }

   [Fact]
   public void SingleFileNeverReplacesSomeoneElsesPage () {
      var md = Write ("note.md", "# My note");
      var mine = Write ("note.html", "<p>mine</p>");
      Assert.Equal (1, Run (md));
      Assert.Contains ("was not made by md2h", mError.ToString ());
      Assert.Equal ("<p>mine</p>", File.ReadAllText (mine));
   }

   [Fact]
   public void OtherFilesAndStrictWithOneFileAreMistakes () {
      Assert.Equal (2, Run (Write ("p.png", "png")));
      Assert.Contains ("is not a Markdown file", mError.ToString ());
      Assert.Equal (2, Run (Write ("a.md", "# A"), "--strict"));
      Assert.False (File.Exists (Path.Combine (mDir, "a.html")));
   }
}
