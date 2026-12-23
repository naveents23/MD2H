using System.Buffers;

namespace Md2h;

/// <summary>
/// The text of a file together with how it was stored, so it can be saved back the same way.
/// Older notes are often in the Windows code page rather than UTF-8; reading those as UTF-8 turns every
/// accented letter into "�", and saving then makes the damage permanent.
/// </summary>
public sealed record TextFile (string Text, Encoding Encoding, bool HasBom) {
   #region Reading --------------------------------------------------
   /// <summary>Reads a text file. Also works while another program has it open for writing.</summary>
   public static TextFile Read (string path) => Decode (ReadBytes (path));

   /// <summary>The raw bytes of a file, even when another program has it open for writing.</summary>
   public static byte[] ReadBytes (string path) {
      using var file = new FileStream (path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
      using var bytes = new MemoryStream ();
      file.CopyTo (bytes);
      return bytes.ToArray ();
   }

   /// <summary>Works out the encoding: a byte order mark if there is one, then UTF-8, then the Windows code page.</summary>
   public static TextFile Decode (byte[] bytes) {
      foreach (var enc in WithBom) { // UTF-32 comes before UTF-16, whose mark is the start of the UTF-32 one
         var bom = enc.GetPreamble ();
         if (bytes.AsSpan ().StartsWith (bom)) return new TextFile (enc.GetString (bytes, bom.Length, bytes.Length - bom.Length), enc, true);
      }
      try {
         return new TextFile (StrictUtf8.GetString (bytes), Utf8, false);
      } catch (DecoderFallbackException) {
         var ansi = AnsiEncoding ();
         if (MostlyUtf8 (bytes, ansi) is { } mixed) return new TextFile (mixed, Utf8, false);
         var text = ansi.GetString (bytes);
         // Latin-1 maps every byte to a character, so nothing is lost even if the guess was wrong.
         if (!ansi.GetBytes (text).AsSpan ().SequenceEqual (bytes)) { ansi = Encoding.Latin1; text = ansi.GetString (bytes); }
         return new TextFile (text, ansi, false);
      }
   }

   // UTF-8 with a few other bytes in it: a line added with "echo … >> note.md", or an end cut off in the middle of a letter.
   // Only those bytes are read with the code page. Null when there are not more UTF-8 letters than such bytes.
   static string? MostlyUtf8 (byte[] bytes, Encoding ansi) {
      var text = new StringBuilder (bytes.Length);
      int letters = 0, strays = 0;
      for (int i = 0, n; i < bytes.Length; i += n) {
         if (Rune.DecodeFromUtf8 (bytes.AsSpan (i), out var rune, out n) != OperationStatus.Done) { text.Append (ansi.GetString (bytes, i, n)); strays++; continue; }
         if (rune.IsBmp) text.Append ((char)rune.Value); else text.Append (rune.ToString ());
         if (n > 1) letters++;
      }
      return letters > strays ? text.ToString () : null;
   }
   #endregion

   #region Writing --------------------------------------------------
   /// <summary>The same file with new text. Switches to UTF-8 if the text has characters the old encoding can't hold.</summary>
   public TextFile With (string text) =>
      Encoding.GetString (Encoding.GetBytes (text)) == text ? this with { Text = text } : new TextFile (text, Utf8, false);

   /// <summary>The bytes to write to disk, with the byte order mark if the file had one.</summary>
   public byte[] ToBytes () => HasBom ? [.. Encoding.GetPreamble (), .. Encoding.GetBytes (Text)] : Encoding.GetBytes (Text);

   /// <summary>True for a file that is not stored as Unicode, i.e. in a Windows code page.</summary>
   public bool IsLegacy => Encoding.CodePage is not (65001 or 1200 or 1201 or 12000 or 12001);

   /// <summary>A new, empty file: UTF-8 without a byte order mark.</summary>
   public static TextFile Empty { get; } = new ("", new UTF8Encoding (false), false);
   #endregion

   #region Encodings ------------------------------------------------
   // The code page Windows uses for non-Unicode programs. If that is itself set to UTF-8, assume Western European.
   static Encoding AnsiEncoding () {
      var ansi = CodePagesEncodingProvider.Instance.GetEncoding (0);
      return ansi is null || ansi.CodePage == 65001 ? CodePagesEncodingProvider.Instance.GetEncoding (1252)! : ansi;
   }

   static readonly Encoding Utf8 = new UTF8Encoding (false);
   static readonly Encoding StrictUtf8 = new UTF8Encoding (false, throwOnInvalidBytes: true);
   static readonly Encoding[] WithBom = [new UTF8Encoding (true), new UTF32Encoding (false, true), new UTF32Encoding (true, true), Encoding.Unicode, Encoding.BigEndianUnicode];
   #endregion
}
