using System.Security.Cryptography;

namespace Md2h.Editor;

/// <summary>What happened to the open file since the editor last read or wrote it.</summary>
enum DiskState {
   Same,
   /// <summary>Another program changed the text in it.</summary>
   Changed,
   /// <summary>It was deleted, moved or renamed.</summary>
   Missing,
   /// <summary>Another program is using it right now; worth another try in a moment.</summary>
   Busy
}

/// <summary>
/// The file behind the open note. It remembers what the file held when the editor last read or wrote it, so a
/// change made by another program (a sync tool, git, a second editor) is noticed instead of overwritten.
/// Saving returns a new NoteFile, so a check running in the background never mixes with a save.
/// </summary>
sealed class NoteFile {
   #region Constructor ----------------------------------------------
   NoteFile (string path, TextFile content, string hash, Stamp? stamp) => (Path, mContent, Hash, mStamp) = (path, content, hash, stamp);

   /// <summary>Reads a file. Throws when it can't be read.</summary>
   public static NoteFile Open (string path) {
      path = System.IO.Path.GetFullPath (path);
      var stamp = StampOf (path); // before reading, so a change made meanwhile shows up in the next check
      var bytes = TextFile.ReadBytes (path);
      return new (path, TextFile.Decode (bytes), HashOf (bytes), stamp);
   }

   /// <summary>A file that is still to be written, stored the same way (encoding, byte order mark) as another one.</summary>
   public static NoteFile New (string path, NoteFile? like = null) => new (System.IO.Path.GetFullPath (path), like?.mContent ?? TextFile.Empty, "", null);

   /// <summary>The file a recovered draft was written for. The hash is that of the version the draft was based on, so <see cref="Check"/> tells whether it has changed since.</summary>
   public static NoteFile ForDraft (string path, string? hash) {
      var content = TextFile.Empty;
      try { content = TextFile.Read (path); } catch (Exception) { } // gone or locked: Check reports that
      return new (path, content, hash ?? "", null);
   }
   #endregion

   #region Properties -----------------------------------------------
   public string Path { get; }
   /// <summary>The text as last read or written.</summary>
   public string Text => mContent.Text;
   /// <summary>Identifies the content as last read or written.</summary>
   public string Hash { get; }
   public int CodePage => mContent.Encoding.CodePage;
   #endregion

   #region Checking and saving --------------------------------------
   /// <summary>Compares with the disk. For <see cref="DiskState.Changed"/> the second value is the file as it is now.</summary>
   public (DiskState State, NoteFile Disk) Check () {
      try {
         var stamp = StampOf (Path);
         if (stamp is null) { // some programs save by replacing the file, so it can be gone for an instant
            Thread.Sleep (300);
            stamp = StampOf (Path);
         }
         if (stamp is null) return (DiskState.Missing, this);
         if (stamp == mStamp) return (DiskState.Same, this);
         byte[] bytes;
         // No FileShare.Write: a file that is still being written must not be read half finished.
         using (var file = new FileStream (Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) bytes = ReadAll (file);
         var hash = HashOf (bytes);
         if (hash != Hash) return (DiskState.Changed, new (Path, TextFile.Decode (bytes), hash, stamp));
         mStamp = stamp; // only the date changed; no need to read it again next time
         return (DiskState.Same, this);
      } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (DiskState.Busy, this); }
   }

   /// <summary>
   /// Writes the text, unless another program changed or removed the file. Then nothing is written and the state says
   /// why. Throws when writing fails (no access, disk full …).
   /// </summary>
   /// <param name="overwrite">Write whatever the file holds now, and create it when it doesn't exist.</param>
   public (DiskState State, NoteFile Disk) Save (string text, bool overwrite = false) {
      var content = mContent.With (text);
      var bytes = content.ToBytes ();
      var hash = HashOf (bytes);
      Stamp stamp;
      try {
         // Compared and written through one handle, so nothing can slip in between.
         using (var file = new FileStream (Path, overwrite ? FileMode.OpenOrCreate : FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) {
            if (!overwrite) {
               var old = ReadAll (file);
               var oldHash = HashOf (old);
               if (oldHash != Hash && oldHash != hash) return (DiskState.Changed, new (Path, TextFile.Decode (old), oldHash, null));
               file.Position = 0;
            }
            if (bytes.Length > file.Length) file.SetLength (bytes.Length); // a full disk fails here, before any old text is gone
            file.Write (bytes);
            file.SetLength (bytes.Length);
            file.Flush (flushToDisk: true);
            stamp = new (File.GetLastWriteTimeUtc (file.SafeFileHandle), bytes.Length);
         }
      } catch (Exception ex) when (!overwrite && ex is FileNotFoundException or DirectoryNotFoundException) {
         return (DiskState.Missing, this);
      } catch (IOException ex) when (ex.HResult is SharingViolation or LockViolation) {
         return (DiskState.Busy, this);
      }
      return (DiskState.Same, new (Path, content, hash, stamp));
   }
   #endregion

   #region Helpers --------------------------------------------------
   /// <summary>A free name next to the file for a second version of it: "note (my version).md".</summary>
   public string CopyPath () {
      var stem = System.IO.Path.Combine (System.IO.Path.GetDirectoryName (Path)!, System.IO.Path.GetFileNameWithoutExtension (Path));
      var path = $"{stem} (my version){System.IO.Path.GetExtension (Path)}";
      for (int i = 2; File.Exists (path); i++) path = $"{stem} (my version {i}){System.IO.Path.GetExtension (Path)}";
      return path;
   }

   /// <summary>The one stretch of text to replace to get from one version to the other.</summary>
   public static (int Start, int Length, string Text) Difference (string from, string to) {
      int start = 0, end = 0, max = Math.Min (from.Length, to.Length);
      while (start < max && from[start] == to[start]) start++;
      while (end < max - start && from[^(end + 1)] == to[^(end + 1)]) end++;
      return (start, from.Length - start - end, to[start..^end]);
   }

   static Stamp? StampOf (string path) => new FileInfo (path) is { Exists: true } f ? new (f.LastWriteTimeUtc, f.Length) : null;
   static string HashOf (byte[] bytes) => Convert.ToHexString (SHA256.HashData (bytes));

   static byte[] ReadAll (FileStream file) {
      var bytes = new byte[file.Length];
      file.ReadExactly (bytes);
      return bytes;
   }

   sealed record Stamp (DateTime Time, long Length);
   const int SharingViolation = unchecked ((int)0x80070020), LockViolation = unchecked ((int)0x80070021);

   readonly TextFile mContent;
   Stamp? mStamp;           // date and size at that moment: a quick way to see that nothing changed
   #endregion
}
