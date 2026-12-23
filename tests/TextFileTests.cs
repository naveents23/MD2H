using System.Text;
using Md2h;

namespace Md2h.Tests;

/// <summary>Reading text files that are not UTF-8, and saving them back without damage.</summary>
public class TextFileTests {
   static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding (1252)!;

   [Fact]
   public void ReadsUtf8 () {
      var file = TextFile.Decode (new UTF8Encoding (false).GetBytes ("# Müller – 日本"));
      Assert.Equal ("# Müller – 日本", file.Text);
      Assert.False (file.HasBom);
      Assert.False (file.IsLegacy);
   }

   [Fact]
   public void ReadsOlderWindowsFiles () { // used to turn every umlaut into "�", and saving made that permanent
      var bytes = Encoding.Latin1.GetBytes ("# Caf\u00E9 M\u00FCller");
      var file = TextFile.Decode (bytes);
      Assert.True (file.IsLegacy);
      Assert.DoesNotContain ('\uFFFD', file.Text);
      Assert.Equal (bytes, file.ToBytes ());
   }

   [Theory] // one such byte used to turn every other letter of the file into two wrong ones
   [InlineData (new byte[] { 0x0A, 0x66, 0xFC, 0x72 })] // a line added in another encoding
   [InlineData (new byte[] { 0xE2, 0x80 })]             // the end is cut off in the middle of a letter
   public void AFewStrayBytesDoNotSpoilUtf8 (byte[] stray) {
      var file = TextFile.Decode ([.. new UTF8Encoding (false).GetBytes ("Größe – 日本 😀"), .. stray]);
      Assert.StartsWith ("Größe – 日本 😀", file.Text);
      Assert.DoesNotContain ('\uFFFD', file.Text);
      Assert.False (file.IsLegacy);
      Assert.Equal (file.Text, new UTF8Encoding (false, true).GetString (file.ToBytes ()));
   }

   [Fact]
   public void AnyBytesSurviveARoundTrip () {
      var bytes = Enumerable.Range (0, 256).Select (i => (byte)i).ToArray ();
      Assert.Equal (bytes, TextFile.Decode (bytes).ToBytes ());
   }

   public static TheoryData<Encoding> BomEncodings => [new UTF8Encoding (true), Encoding.Unicode, Encoding.BigEndianUnicode, new UTF32Encoding (false, true)];

   [Theory]
   [MemberData (nameof (BomEncodings))]
   public void KeepsTheByteOrderMark (Encoding encoding) {
      byte[] bytes = [.. encoding.GetPreamble (), .. encoding.GetBytes ("Größe")];
      var file = TextFile.Decode (bytes);
      Assert.Equal ("Größe", file.Text);
      Assert.Equal (bytes, file.ToBytes ());
      Assert.Equal ([.. bytes, .. encoding.GetBytes ("!")], file.With ("Größe!").ToBytes ());
   }

   [Fact]
   public void SwitchesToUtf8WhenTheTextNoLongerFits () {
      var file = new TextFile ("M\u00FCller", Windows1252, false);
      Assert.Equal (Windows1252.GetBytes ("M\u00FCllers"), file.With ("M\u00FCllers").ToBytes ());
      var wider = file.With ("M\u00FCller \u65E5\u672C");
      Assert.False (wider.IsLegacy);
      Assert.Equal (new UTF8Encoding (false).GetBytes ("M\u00FCller \u65E5\u672C"), wider.ToBytes ());
   }

   [Fact]
   public void ReadsAFileThatIsOpenElsewhere () {
      var path = Path.GetTempFileName ();
      try {
         File.WriteAllText (path, "text");
         using var other = new FileStream (path, FileMode.Open, FileAccess.Write, FileShare.Read);
         Assert.Equal ("text", TextFile.Read (path).Text);
      } finally { File.Delete (path); }
   }
}
