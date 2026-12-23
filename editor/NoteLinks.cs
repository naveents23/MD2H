using System.Security.Cryptography;
using System.Text;

namespace Md2h.Editor;

enum LinkKind {
   /// <summary>A Markdown file: opens in the editor.</summary>
   Note,
   /// <summary>A picture, PDF, text or Office document: safe to open in its usual program.</summary>
   Document,
   /// <summary>Any other file, or a folder: only shown in Explorer, because opening it could run a program.</summary>
   Other,
   Missing,
   /// <summary>Not a file on this computer, or a kind of address the editor doesn't open.</summary>
   Blocked
}

/// <summary>Where a link leads: the full path of the file (for Blocked, the link as written) and the heading in it, if any.</summary>
sealed record NoteLink (LinkKind Kind, string Path, string Section);

/// <summary>
/// Links between notes. The preview is a page without an address of its own, so "other.md" would lead nowhere. Such links
/// get an address under a made-up host, which the editor turns back into the link as written when it is clicked.
/// </summary>
static class NoteLinks {
   /// <summary>Never reaches the network: ".invalid" is reserved for names that don't exist.</summary>
   public const string Host = "https://md2h.invalid/";

   /// <summary>The address to use in the preview for a link target from the Markdown.</summary>
   public static string Url (string target) =>
      target.StartsWith ('#') || IsWeb (target) ? target
      : target.StartsWith ("//") ? "https:" + target
      : LinkPrefix + Uri.EscapeDataString (target);

   /// <summary>
   /// The address to use in a PDF. It is read elsewhere, where a link to another note leads nowhere and would only show
   /// the names of the user's folders, so such a link goes nowhere.
   /// </summary>
   public static string PrintUrl (string target) => Url (target) is var url && Target (url) is null ? url : "#";

   /// <summary>The link as written in the Markdown for an address made by <see cref="Url"/>; null for any other address.</summary>
   public static string? Target (string url) => url.StartsWith (LinkPrefix, StringComparison.Ordinal) ? Uri.UnescapeDataString (url[LinkPrefix.Length..]) : null;

   /// <summary>True for addresses that belong in the browser or mail program.</summary>
   public static bool IsWeb (string address) => Uri.TryCreate (address, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto";

   /// <summary>Finds out where a link target from the Markdown leads. Notes can come from other people, so anything unknown is not opened.</summary>
   public static NoteLink Resolve (string target, string? folder) {
      int hash = target.IndexOf ('#');
      var section = hash < 0 ? "" : Uri.UnescapeDataString (target[(hash + 1)..]);
      if (LocalPath.Find (hash < 0 ? target : target[..hash], folder) is not { } path) return new (LinkKind.Blocked, target, section);
      var kind = Directory.Exists (path) ? LinkKind.Other
         : !File.Exists (path) ? LinkKind.Missing
         : Path.GetExtension (path).ToLowerInvariant () switch {
            ".md" or ".markdown" => LinkKind.Note,
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".tif" or ".tiff" or ".pdf" or ".txt" or ".csv"
               or ".docx" or ".xlsx" or ".pptx" or ".odt" or ".ods" or ".odp" => LinkKind.Document,
            _ => LinkKind.Other // includes .docm and .xlsm, which hold macros, and .html and .svg, which hold scripts
         };
      return new (kind, path, section);
   }

   const string LinkPrefix = Host + "link?to=";
}

/// <summary>
/// The local pictures of the note in the preview. Embedding them made pages too big for the preview to load, so each gets
/// a short address instead and the editor hands over the file when the page asks for it. Only pictures the note
/// shows have an address, so nothing in the page can ask for other files.
/// </summary>
sealed class PreviewPictures {
   /// <summary>The address to use in the preview for an image path from the Markdown.</summary>
   public string Url (string location, string? folder) {
      if (location.StartsWith ("//")) return "https:" + location;
      if (LocalPath.Find (location, folder) is not { } path) return location; // on the web
      var url = Address (path);
      mFiles[url] = path;
      return url;
   }

   /// <summary>The file behind an address, or null.</summary>
   public string? File (string url) => mFiles.GetValueOrDefault (url);

   /// <summary>True when a picture was added, replaced or removed on disk since its address was made.</summary>
   public bool Changed () => mFiles.Any (f => Address (f.Value) != f.Key);

   public void Clear () => mFiles.Clear ();

   // The date and size are part of it, so a replaced picture has a new address and can't come from a cache.
   static string Address (string path) {
      var file = new FileInfo (path);
      var id = file.Exists ? $"{path}|{file.LastWriteTimeUtc.Ticks}|{file.Length}" : path;
      return $"{NoteLinks.Host}picture/{Convert.ToHexString (SHA256.HashData (Encoding.UTF8.GetBytes (id)))}";
   }

   readonly Dictionary<string, string> mFiles = [];
}
