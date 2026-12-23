namespace Md2h.Editor;

/// <summary>Where the editor keeps its own files: settings, unsaved drafts and the preview's cache.</summary>
static class AppData {
   /// <summary>%LOCALAPPDATA%\Md2h, or the folder named in the MD2H_DATA environment variable (used for testing).</summary>
   public static string Folder => Environment.GetEnvironmentVariable ("MD2H_DATA") is { Length: > 0 } folder ? folder
      : Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData), "Md2h");
}
