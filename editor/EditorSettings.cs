using System.Text.Json;

namespace Md2h.Editor;

/// <summary>Editor preferences and recent files, kept in %LOCALAPPDATA%\Md2h\editor-settings.json.</summary>
sealed class EditorSettings {
   public List<string> RecentFiles { get; set; } = [];
   public bool SyncScroll { get; set; } = true;
   public bool WordWrap { get; set; } = true;
   public bool LineNumbers { get; set; } = true;
   public bool AutoSave { get; set; } = true;
   public bool ShowToolbar { get; set; } = true;
   public bool ShowOutline { get; set; } = false;
   public double FontSize { get; set; } = 15;
   /// <summary>Bumped when a default changes, so older settings files pick up the new default.</summary>
   public int Version { get; set; }
   /// <summary>"Split", "Editor" or "Preview".</summary>
   public string Layout { get; set; } = "Split";
   /// <summary>Where Today's note keeps its files; empty means Documents\MD2H Notes.</summary>
   public string NotesFolder { get; set; } = "";

   [System.Text.Json.Serialization.JsonIgnore]
   public string ResolvedNotesFolder => string.IsNullOrWhiteSpace (NotesFolder)
      ? Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.MyDocuments), "MD2H Notes") : NotesFolder;

   const int MaxRecent = 10;
   const int CurrentVersion = 1;

   static string FilePath => Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData), "Md2h", "editor-settings.json");

   public static EditorSettings Load () {
      try {
         if (File.Exists (FilePath)) {
            var s = JsonSerializer.Deserialize<EditorSettings> (File.ReadAllText (FilePath)) ?? new ();
            if (s.Version < 1 && s.FontSize == 14) s.FontSize = 15; // 14 was the old default text size
            s.Version = CurrentVersion;
            return s;
         }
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
