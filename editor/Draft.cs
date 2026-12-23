using System.Text.Json;
using System.Text.Json.Serialization;

namespace Md2h.Editor;

/// <summary>What a draft holds. NoteHash is the version of the note the text was based on (see NoteFile.Hash).</summary>
sealed record DraftContent (string Text, string? NotePath, string? NoteHash, DateTime Time) {
   /// <summary>One line that lets the user recognise it: the note's name, or how an unnamed text begins.</summary>
   [JsonIgnore]
   public string Title {
      get {
         if (NotePath is not null) return $"Found unsaved changes to “{Path.GetFileName (NotePath)}” from {Time:g}";
         var line = Text.Split ('\n').Select (l => l.Trim (' ', '#', '\r', '\t')).FirstOrDefault (l => l.Length > 0) ?? "";
         return $"Found unsaved text from {Time:g}: “{(line.Length > 60 ? line[..60] + "…" : line)}”";
      }
   }
}

/// <summary>
/// A copy of text that isn't in the user's own file yet, kept in the editor's data folder so a crash, a power cut or a
/// Windows restart can't lose it. A window holds its draft's lock file open for as long as it runs; Windows lets go of
/// it when the window's process ends, however that happens. A draft that nobody holds was left behind.
/// </summary>
sealed class Draft : IDisposable {
   #region Making and finding ---------------------------------------
   Draft (string path, FileStream hold, DraftContent? content) => (mPath, mHold, Content) = (path, hold, content);

   /// <summary>A draft for this window. Nothing to recover until <see cref="Write"/>.</summary>
   public static Draft Create (string folder) {
      Directory.CreateDirectory (folder);
      var path = Path.Combine (folder, Guid.NewGuid ().ToString ("N") + ".json");
      return new (path, Hold (path), null);
   }

   /// <summary>Drafts whose window is gone, newest first. They are held by the caller until disposed.</summary>
   public static List<Draft> FindLeftBehind (string folder) {
      var found = new List<Draft> ();
      if (!Directory.Exists (folder)) return found;
      foreach (var path in Directory.GetFiles (folder, "*.json", new EnumerationOptions ())) {
         FileStream hold;
         try { hold = Hold (path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } // its window is still running
         try {
            if (JsonSerializer.Deserialize<DraftContent> (File.ReadAllText (path)) is { Text: not null } content) {
               var draft = new Draft (path, hold, content);
               if (!draft.IsSaved ()) { found.Add (draft); continue; }
               draft.Delete ();
            }
         } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { } // unreadable: leave it where it is
         hold.Dispose ();
      }
      return [.. found.OrderByDescending (d => d.Content!.Time)];
   }

   static FileStream Hold (string path) => new (path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
   #endregion

   #region Using ----------------------------------------------------
   public DraftContent? Content { get; private set; }

   public void Write (DraftContent content) {
      if (Content is not null && Content with { Time = content.Time } == content) return;
      // Written in full before it takes the old one's place, so there is a whole draft at every moment.
      using (var file = File.Create (mPath + ".tmp")) {
         JsonSerializer.Serialize (file, content);
         file.Flush (flushToDisk: true);
      }
      File.Move (mPath + ".tmp", mPath, overwrite: true);
      Content = content;
   }

   public void Delete () {
      File.Delete (mPath);
      Content = null;
   }

   /// <summary>Lets go of the draft. Unless it was deleted, the next window to start finds it.</summary>
   public void Dispose () => mHold.Dispose ();

   // The editor writes the draft before the note itself, so it can stop between saving the note and deleting the draft.
   bool IsSaved () {
      try { return Content!.NotePath is { } note && TextFile.Read (note).Text == Content.Text; } catch (Exception) { return false; }
   }

   readonly string mPath;
   readonly FileStream mHold;
   #endregion
}
