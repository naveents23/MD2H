namespace Md2h;

/// <summary>Finds the files that a note points to. A note can come from someone else, so some paths are never looked at.</summary>
public static class LocalPath {
   /// <summary>
   /// The full path for a path as written in a note in <paramref name="folder"/>. Null for web addresses, and for files on
   /// another computer (unless the note is there too): even looking at one sends that computer the user's sign-in.
   /// </summary>
   public static string? Find (string location, string? folder) {
      try {
         var path = location.StartsWith ("file:", StringComparison.OrdinalIgnoreCase) ? new Uri (location).LocalPath : Uri.UnescapeDataString (location);
         if (path.StartsWith (@"\??\", StringComparison.Ordinal)) return null; // another way to write \\?\, which reaches other computers too
         path = path.Split ('?')[0]; // "?raw=true" is for GitHub; a file name can't have a "?"
         if (path.Length == 0 || folder is null && !Path.IsPathFullyQualified (path)) return null;
         path = folder is null ? Path.GetFullPath (path) : Path.GetFullPath (path, folder);
         if (path.IndexOf (':', 2) >= 0) return null; // "https:…", "javascript:…", "ms-settings:…" and hidden streams of a file
         if (path.StartsWith (@"\\", StringComparison.Ordinal) && !string.Equals (Path.GetPathRoot (path), Path.GetPathRoot (folder), StringComparison.OrdinalIgnoreCase)) return null;
         return path;
      } catch (Exception) { return null; } // not a possible path
   }
}
