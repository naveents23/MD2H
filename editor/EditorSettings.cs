using System.Text.Json;

namespace Md2h.Editor;

/// <summary>Editor preferences and recent files, kept in %LOCALAPPDATA%\Md2h\editor-settings.json.</summary>
sealed class EditorSettings {
   public List<string> RecentFiles { get; set; } = [];
   public bool SyncScroll { get; set; } = true;
   public bool WordWrap { get; set; } = true;
   public bool LineNumbers { get; set; } = true;

   const int MaxRecent = 10;

   static string FilePath => Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData), "Md2h", "editor-settings.json");

   public static EditorSettings Load () {
      try {
         if (File.Exists (FilePath)) return JsonSerializer.Deserialize<EditorSettings> (File.ReadAllText (FilePath)) ?? new ();
      } catch (Exception) { } // unreadable settings: start fresh rather than fail to open
      return new ();
   }

   public void Save () {
      try {
         Directory.CreateDirectory (Path.GetDirectoryName (FilePath)!);
         File.WriteAllText (FilePath, JsonSerializer.Serialize (this, new JsonSerializerOptions { WriteIndented = true }));
      } catch (Exception) { } // preferences are a convenience; never block editing over them
   }

   /// <summary>Moves (or adds) a file to the top of the recent list.</summary>
   public void AddRecent (string path) {
      RecentFiles.RemoveAll (p => string.Equals (p, path, StringComparison.OrdinalIgnoreCase));
      RecentFiles.Insert (0, path);
      if (RecentFiles.Count > MaxRecent) RecentFiles.RemoveRange (MaxRecent, RecentFiles.Count - MaxRecent);
      Save ();
   }

   public void RemoveRecent (string path) {
      RecentFiles.RemoveAll (p => string.Equals (p, path, StringComparison.OrdinalIgnoreCase));
      Save ();
   }
}
