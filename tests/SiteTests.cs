using Md2h;

namespace Md2h.Tests;

/// <summary>Folder conversion (what "md2h ." does) and the editor's single-page output.</summary>
public sealed class SiteTests : IDisposable {
   readonly string mDir = Directory.CreateDirectory (Path.Combine (Path.GetTempPath (), "md2h-tests-" + Guid.NewGuid ().ToString ("N"))).FullName;

   public void Dispose () { try { Directory.Delete (mDir, recursive: true); } catch (IOException) { } }

   string Write (string relative, string text) {
      var path = Path.Combine (mDir, relative);
      Directory.CreateDirectory (Path.GetDirectoryName (path)!);
      File.WriteAllText (path, text);
      return path;
   }

   [Fact]
   public void ConvertsFolder () {
      Write ("guide/intro.md", "# Intro\n\n![pic](images/p.png)");
      Write ("guide/images/p.png", "png");
      Write ("README.md", "# readme");

      var conv = new MdnToHtml (mDir);

      Assert.Single (conv.ProcessedFiles); // README.md is skipped
      var page = File.ReadAllText (Path.Combine (mDir, "ZOut", "Content", "intro.html"));
      Assert.Contains ("<h1 id=\"intro\">Intro</h1>", page);
      Assert.Contains ("<img src=\"../Img/p.png\" alt=\"pic\">", page);
      Assert.Contains ("<a href=\"intro.html\">intro</a>", page);          // sidebar
      Assert.Contains ("href=\"../Res/Style.css\"", page);
      Assert.True (File.Exists (Path.Combine (mDir, "ZOut", "Img", "p.png")));
      Assert.True (File.Exists (Path.Combine (mDir, "ZOut", "Res", "Style.css")));

      var index = File.ReadAllText (Path.Combine (mDir, "Index.html"));
      Assert.Contains ("<a href=\"ZOut/Content/intro.html\">intro</a>", index);
      Assert.Contains ("href=\"ZOut/Res/Style.css\"", index);
   }

   [Fact]
   public void ConvertingTwiceGivesTheSameResult () {
      Write ("a/x.md", "text");
      new MdnToHtml (mDir);
      var first = File.ReadAllText (Path.Combine (mDir, "ZOut", "Content", "x.html"));
      new MdnToHtml (mDir);
      Assert.Equal (first, File.ReadAllText (Path.Combine (mDir, "ZOut", "Content", "x.html")));
   }

   [Fact]
   public void FolderWithoutMarkdownDoesNotThrow () {
      var conv = new MdnToHtml (mDir);
      Assert.Empty (conv.ProcessedFiles);
      Assert.False (File.Exists (Path.Combine (mDir, "Index.html")));
   }

   [Fact]
   public void PreviewIsSelfContained () {
      Write ("p.png", "png");
      var html = MdnToHtml.ToPreviewHtml ("# T\n\n![a](p.png) ![w](https://x.com/w.png)", mDir, "Doc", sourceLines: true);
      Assert.Contains ("<style>", html);
      Assert.Contains ("<script>", html);
      Assert.DoesNotContain ("<aside>", html);
      Assert.Contains ("src=\"data:image/png;base64,", html);
      Assert.Contains ("src=\"https://x.com/w.png\"", html);
      Assert.Contains ("data-line=\"0\"", html);
      Assert.Contains ("<title>Doc</title>", html);
   }
}
