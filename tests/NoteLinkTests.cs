using Md2h.Editor;

namespace Md2h.Tests;

/// <summary>Links and pictures in the editor's preview.</summary>
public sealed class NoteLinkTests : IDisposable {
   readonly string mFolder = Directory.CreateTempSubdirectory ("md2h-links").FullName;
   public void Dispose () => Directory.Delete (mFolder, true);

   string Make (string rel, string text = "") {
      var path = Path.GetFullPath (Path.Combine (mFolder, rel));
      Directory.CreateDirectory (Path.GetDirectoryName (path)!);
      File.WriteAllText (path, text);
      return path;
   }

   #region Links ----------------------------------------------------
   [Theory]
   [InlineData ("#section", "#section")]
   [InlineData ("https://example.com/a", "https://example.com/a")]
   [InlineData ("//example.com/a", "https://example.com/a")]
   [InlineData ("../private/other.md#part", "#")] // the PDF goes to other people: no folder names in it
   [InlineData ("C:/Users/me/x.pdf", "#")]
   public void LinksInAPdf (string link, string expected) => Assert.Equal (expected, NoteLinks.PrintUrl (link));

   [Theory]
   [InlineData ("#section")]
   [InlineData ("https://example.com/a?b=1#c")]
   [InlineData ("mailto:a@example.com")]
   public void WebAndSectionLinksStayAsTheyAre (string link) {
      Assert.Equal (link, NoteLinks.Url (link));
      Assert.Null (NoteLinks.Target (link));
   }

   [Theory]
   [InlineData ("other.md")]
   [InlineData ("../sub%20dir/b.md#größe")]
   [InlineData ("a+b & c=d?.md")]
   [InlineData ("javascript:alert(1)")]
   [InlineData ("")]
   public void OtherLinksComeBackAsWritten (string link) { // they used to arrive as "about:blank#blocked"
      var url = NoteLinks.Url (link);
      Assert.StartsWith (NoteLinks.Host, url);
      Assert.Equal (link, NoteLinks.Target (new Uri (url).AbsoluteUri));
   }

   [Fact]
   public void FindsTheNoteAndTheSection () {
      var note = Make ("sub dir/größe #1.md");
      Assert.Equal (new NoteLink (LinkKind.Note, note, "prüfung"), NoteLinks.Resolve ("sub%20dir/gr%C3%B6%C3%9Fe%20%231.md#pr%C3%BCfung", mFolder));
      Assert.Equal (new NoteLink (LinkKind.Note, note, ""), NoteLinks.Resolve ("../sub dir/größe %231.md", Path.Combine (mFolder, "elsewhere")));
      Assert.Equal (new NoteLink (LinkKind.Note, note, ""), NoteLinks.Resolve (new Uri (note).AbsoluteUri, mFolder));
      Assert.Equal (LinkKind.Missing, NoteLinks.Resolve ("other.md", mFolder).Kind);
   }

   [Theory]
   [InlineData ("a.PDF", "Document")]
   [InlineData ("a.png", "Document")]
   [InlineData ("a.docx", "Document")]
   [InlineData ("a.exe", "Other")]
   [InlineData ("a.bat", "Other")]
   [InlineData ("a.ps1", "Other")]
   [InlineData ("a.lnk", "Other")]
   [InlineData ("a.url", "Other")]
   [InlineData ("a.html", "Other")]
   [InlineData ("a.docm", "Other")]
   [InlineData ("a.pdf.exe", "Other")]
   [InlineData ("noextension", "Other")]
   public void OnlyHarmlessFilesAreOpened (string name, string kind) {
      Make (name);
      Assert.Equal (kind, NoteLinks.Resolve (name, mFolder).Kind.ToString ());
   }

   [Fact]
   public void AFolderIsShownWhateverItIsCalled () {
      Directory.CreateDirectory (Path.Combine (mFolder, "folder.pdf"));
      Assert.Equal (LinkKind.Other, NoteLinks.Resolve ("folder.pdf", mFolder).Kind);
   }

   [Theory]
   [InlineData ("javascript:alert(1)")]
   [InlineData ("ms-settings:display")]
   [InlineData ("vbscript:x")]
   [InlineData ("run.txt:hidden.pdf")]                 // a hidden stream inside a file
   [InlineData (@"\\server\share\a.pdf")]              // looking at it would already send the user's sign-in there
   [InlineData ("file://server/share/a.pdf")]
   [InlineData ("%2F%2Fserver/share/a.pdf")]
   [InlineData (@"\\?\C:\Windows\win.ini")]
   [InlineData (@"\\?\UNC\server\share\a.pdf")]
   [InlineData (@"\??\UNC\server\share\a.pdf")]        // Windows takes this for the same
   [InlineData ("%5C%3F%3F%5CUNC%5Cserver%5Cshare%5Ca.pdf")]
   [InlineData (@"\\.\GLOBALROOT\Device\Mup\server\share\a.pdf")]
   [InlineData ("//server/share/a.pdf?raw=true")]
   [InlineData ("")]
   [InlineData ("a\0b.md")]
   public void AnythingElseIsBlocked (string link) {
      Make ("run.txt");
      Assert.Equal (LinkKind.Blocked, NoteLinks.Resolve (link, mFolder).Kind);
   }

   [Fact]
   public void NotesOnAShareCanUseThatShare () {
      Assert.Equal (@"\\server\share\img\x.png", LocalPath.Find ("../img/x.png", @"\\server\share\notes"));
      Assert.Null (LocalPath.Find (@"\\other\share\x.png", @"\\server\share\notes"));
   }

   [Fact]
   public void LinksWrittenForGitHubWork () {
      Assert.Equal (new NoteLink (LinkKind.Note, Make ("b.md"), "part"), NoteLinks.Resolve ("b.md?plain=1#part", mFolder));
      Assert.Equal (Make ("p.png"), LocalPath.Find ("p.png?raw=true", mFolder));
   }

   [Fact]
   public void AnUntitledNoteHasNoFolder () {
      Assert.Equal (LinkKind.Blocked, NoteLinks.Resolve ("other.md", null).Kind);
      var note = Make ("n.md");
      Assert.Equal (new NoteLink (LinkKind.Note, note, ""), NoteLinks.Resolve (note, null));
   }
   #endregion

   #region Pictures -------------------------------------------------
   [Theory]
   [InlineData ("a b#ü.png", "a b#ü.png")]
   [InlineData ("a b#ü.png", "a%20b%23%C3%BC.png")]
   [InlineData ("../img/x.png", "../img/x.png")]
   public void PicturesGetAShortAddress (string file, string written) {
      var path = Make ("notes/" + file);
      var pictures = new PreviewPictures ();
      var url = pictures.Url (written, Path.Combine (mFolder, "notes"));
      Assert.StartsWith (NoteLinks.Host, url);
      Assert.True (url.Length < 120);
      Assert.Equal (path, pictures.File (url));
      Assert.Null (new PreviewPictures ().File (url)); // only what the note shows can be asked for
   }

   [Theory]
   [InlineData ("https://example.com/x.png")]
   [InlineData ("data:image/png;base64,AAAA//8=")]
   [InlineData (@"\\server\share\x.png")]
   public void OtherAddressesAreLeftAlone (string location) => Assert.Equal (location, new PreviewPictures ().Url (location, mFolder));

   [Fact]
   public void AReplacedPictureHasANewAddress () {
      var path = Make ("x.png", "old");
      var pictures = new PreviewPictures ();
      var url = pictures.Url ("x.png", mFolder);
      Assert.False (pictures.Changed ());
      File.WriteAllText (path, "newer");
      Assert.True (pictures.Changed ());
      Assert.NotEqual (url, pictures.Url ("x.png", mFolder));
   }

   [Fact]
   public void NoticesAPictureThatAppearsLater () {
      var pictures = new PreviewPictures ();
      pictures.Url ("later.png", mFolder);
      Assert.False (pictures.Changed ());
      Make ("later.png", "x");
      Assert.True (pictures.Changed ());
   }

   [Fact]
   public void AThousandPicturesKeepThePageSmall () { // the preview takes pages up to 1.5 MB; embedded pictures passed that quickly
      var big = Make ("big.png");
      File.WriteAllBytes (big, new byte[4_000_000]);
      var pictures = new PreviewPictures ();
      var markdown = string.Concat (Enumerable.Repeat ("![big](big.png)\n\n", 1000));
      var html = MdnToHtml.ToPreviewHtml (markdown, mFolder, imageUrl: l => pictures.Url (l, mFolder), linkUrl: NoteLinks.Url);
      Assert.True (html.Length < 500_000);
      Assert.Contains ("base64,", MdnToHtml.ToPreviewHtml ("![big](big.png)", mFolder)); // Export still embeds
   }
   #endregion
}
