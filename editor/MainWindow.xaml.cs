using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Md2h.Editor;

/// <summary>
/// Markdown editor with a live HTML preview. The preview uses the same converter as the md2h command line
/// (MdnToHtml.ToPreviewHtml), so what you see is what the tool produces.
/// </summary>
public partial class MainWindow : Window {
   #region Constructor ----------------------------------------------
   public MainWindow () {
      InitializeComponent ();
      mRenderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds (250) };
      mRenderTimer.Tick += (_, _) => { mRenderTimer.Stop (); RenderPreview (); };
      Loaded += async (_, _) => {
         await InitPreviewAsync ();
         if (App.StartupFile is { } file) LoadFile (file);
         else NewDocument ();
         Editor.Focus ();
      };
   }
   #endregion

   #region Preview --------------------------------------------------
   async Task InitPreviewAsync () {
      try {
         // Keep WebView2's cache out of the program folder.
         var dataDir = Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData), "Md2h", "WebView2");
         var env = await CoreWebView2Environment.CreateAsync (null, dataDir);
         await Preview.EnsureCoreWebView2Async (env);
         var core = Preview.CoreWebView2;
         core.Settings.AreDevToolsEnabled = false;
         core.Settings.IsStatusBarEnabled = false;
         core.NavigationStarting += Preview_NavigationStarting;
         core.NavigationCompleted += Preview_NavigationCompleted;
         core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal (e.Uri); };
         mPreviewReady = true;
      } catch (WebView2RuntimeNotFoundException) {
         ShowPreviewError ("The preview needs the Microsoft Edge WebView2 Runtime.\nInstall it from https://developer.microsoft.com/microsoft-edge/webview2/ and restart the editor.");
      } catch (Exception ex) {
         ShowPreviewError ("The preview could not start:\n" + ex.Message);
      }
   }

   // keepScroll: true while typing, so the page doesn't jump to the top on every keystroke;
   // false when a different document is loaded.
   async void RenderPreview (bool keepScroll = true) {
      if (!mPreviewReady) return;
      string html;
      try {
         html = MdnToHtml.ToPreviewHtml (Editor.Text, DocFolder, DocTitle);
      } catch (Exception ex) {
         SetStatus ("Preview error: " + ex.Message);
         return;
      }
      mScrollY = 0;
      if (keepScroll) {
         try {
            var y = await Preview.CoreWebView2.ExecuteScriptAsync ("window.scrollY");
            mScrollY = double.TryParse (y, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
         } catch (Exception) { }
      }
      mInternalNavigation = true;
      Preview.CoreWebView2.NavigateToString (html);
   }

   // Only our own NavigateToString loads in the preview; clicked links open in the default browser instead.
   void Preview_NavigationStarting (object? sender, CoreWebView2NavigationStartingEventArgs e) {
      if (mInternalNavigation) { mInternalNavigation = false; return; }
      e.Cancel = true;
      OpenExternal (e.Uri);
   }

   async void Preview_NavigationCompleted (object? sender, CoreWebView2NavigationCompletedEventArgs e) {
      if (mScrollY > 0) {
         try { await Preview.CoreWebView2.ExecuteScriptAsync ($"window.scrollTo(0,{mScrollY.ToString (System.Globalization.CultureInfo.InvariantCulture)})"); } catch (Exception) { }
      }
   }

   void ShowPreviewError (string message) {
      Preview.Visibility = Visibility.Collapsed;
      PreviewError.Text = message;
      PreviewError.Visibility = Visibility.Visible;
   }

   static void OpenExternal (string uri) {
      if (Uri.TryCreate (uri, UriKind.Absolute, out var u) && (u.Scheme is "http" or "https" or "mailto"))
         Process.Start (new ProcessStartInfo (u.AbsoluteUri) { UseShellExecute = true });
   }
   #endregion

   #region File commands --------------------------------------------
   void New_Executed (object sender, ExecutedRoutedEventArgs e) { if (ConfirmDiscard ()) NewDocument (); }

   void Open_Executed (object sender, ExecutedRoutedEventArgs e) {
      if (!ConfirmDiscard ()) return;
      var dlg = new OpenFileDialog { Filter = MarkdownFilter, InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) == true) LoadFile (dlg.FileName);
   }

   void Save_Executed (object sender, ExecutedRoutedEventArgs e) => Save ();
   void SaveAs_Executed (object sender, ExecutedRoutedEventArgs e) => SaveAs ();

   void ExportHtml_Click (object sender, RoutedEventArgs e) {
      var dlg = new SaveFileDialog {
         Filter = "HTML page (*.html)|*.html", FileName = DocTitle + ".html", InitialDirectory = DocFolder ?? ""
      };
      if (dlg.ShowDialog (this) != true) return;
      try {
         File.WriteAllText (dlg.FileName, MdnToHtml.ToPreviewHtml (Editor.Text, DocFolder, DocTitle));
         SetStatus ("Exported " + dlg.FileName);
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
      }
   }

   async void ConvertFolder_Click (object sender, RoutedEventArgs e) {
      var dlg = new OpenFolderDialog { Title = "Choose the folder with your markdown files", InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) != true) return;
      var folder = dlg.FolderName;
      if (!Directory.EnumerateFiles (folder, "*.md", SearchOption.AllDirectories).Any ()) {
         MessageBox.Show (this, "There are no .md files in this folder or its subfolders.", "Convert folder", MessageBoxButton.OK, MessageBoxImage.Information);
         return;
      }
      if (mModified && mFilePath is not null && mFilePath.StartsWith (folder, StringComparison.OrdinalIgnoreCase)
          && MessageBox.Show (this, "Save your changes first so they are included?", "Convert folder", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
         Save ();

      IsEnabled = false;
      SetStatus ("Converting " + folder + " …");
      try {
         var conv = await Task.Run (() => new MdnToHtml (folder));
         SetStatus ($"Converted {conv.ProcessedFiles.Count} file(s) into {Path.Combine (folder, "ZOut")}");
         var index = Path.Combine (folder, "Index.html");
         if (File.Exists (index) && MessageBox.Show (this, $"Converted {conv.ProcessedFiles.Count} file(s).\n\nOpen Index.html in your browser?",
                "Convert folder", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            Process.Start (new ProcessStartInfo (index) { UseShellExecute = true });
      } catch (Exception ex) {
         SetStatus ("Conversion failed");
         MessageBox.Show (this, ex.Message, "Convert folder failed", MessageBoxButton.OK, MessageBoxImage.Error);
      } finally {
         IsEnabled = true;
      }
   }

   void NewDocument () {
      mFilePath = null;
      SetText ("");
      SetStatus ("New file");
   }

   void LoadFile (string path) {
      try {
         var text = File.ReadAllText (path);
         mFilePath = Path.GetFullPath (path);
         SetText (text);
         SetStatus (mFilePath);
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Could not open file", MessageBoxButton.OK, MessageBoxImage.Error);
      }
   }

   bool Save () {
      if (mFilePath is null) return SaveAs ();
      try {
         File.WriteAllText (mFilePath, Editor.Text);
         mModified = false;
         UpdateTitle ();
         SetStatus ("Saved " + mFilePath);
         return true;
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Save failed", MessageBoxButton.OK, MessageBoxImage.Error);
         return false;
      }
   }

   bool SaveAs () {
      var dlg = new SaveFileDialog { Filter = MarkdownFilter, FileName = DocTitle + ".md", InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) != true) return false;
      mFilePath = dlg.FileName;
      return Save ();
   }

   // True when it's fine to replace the current text (nothing unsaved, or the user saved/discarded it).
   bool ConfirmDiscard () {
      if (!mModified) return true;
      var answer = MessageBox.Show (this, $"Save changes to {DocTitle}?", "MD2H Editor", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
      return answer switch {
         MessageBoxResult.Yes => Save (),
         MessageBoxResult.No => true,
         _ => false
      };
   }
   #endregion

   #region Window events --------------------------------------------
   void Editor_TextChanged (object sender, System.Windows.Controls.TextChangedEventArgs e) {
      if (!mLoading && !mModified) { mModified = true; UpdateTitle (); }
      mRenderTimer.Stop ();
      mRenderTimer.Start ();
   }

   void Editor_SelectionChanged (object sender, RoutedEventArgs e) {
      int caret = Editor.CaretIndex;
      int line = Editor.GetLineIndexFromCharacterIndex (caret);
      int col = line < 0 ? 0 : caret - Editor.GetCharacterIndexFromLineIndex (line);
      CursorText.Text = $"Ln {line + 1}, Col {col + 1}";
   }

   void Window_DragOver (object sender, DragEventArgs e) {
      e.Effects = DroppedMarkdown (e) is null ? DragDropEffects.None : DragDropEffects.Copy;
      e.Handled = true;
   }

   void Window_Drop (object sender, DragEventArgs e) {
      if (DroppedMarkdown (e) is { } file && ConfirmDiscard ()) LoadFile (file);
   }

   void Window_Closing (object? sender, System.ComponentModel.CancelEventArgs e) {
      if (!ConfirmDiscard ()) e.Cancel = true;
   }

   static string? DroppedMarkdown (DragEventArgs e) =>
      e.Data.GetData (DataFormats.FileDrop) is string[] { Length: > 0 } files
      && Path.GetExtension (files[0]).ToLowerInvariant () is ".md" or ".markdown" or ".txt" ? files[0] : null;
   #endregion

   #region Helpers --------------------------------------------------
   void SetText (string text) {
      mLoading = true;
      Editor.Text = text;
      Editor.CaretIndex = 0;
      mLoading = false;
      mModified = false;
      UpdateTitle ();
      mRenderTimer.Stop (); // Editor.Text above queued a debounced render; this one replaces it
      RenderPreview (keepScroll: false);
   }

   void UpdateTitle () => Title = $"{DocTitle}{(mModified ? "*" : "")} - MD2H Editor";
   void SetStatus (string text) => StatusText.Text = text;

   string DocTitle => mFilePath is null ? "Untitled" : Path.GetFileNameWithoutExtension (mFilePath);
   string? DocFolder => mFilePath is null ? null : Path.GetDirectoryName (mFilePath);
   #endregion

   #region Private fields -------------------------------------------
   const string MarkdownFilter = "Markdown (*.md;*.markdown)|*.md;*.markdown|Text (*.txt)|*.txt|All files (*.*)|*.*";
   readonly DispatcherTimer mRenderTimer;
   string? mFilePath;       // null for a new, unsaved document
   bool mModified;
   bool mLoading;           // true while SetText changes the editor, so that doesn't count as an edit
   bool mPreviewReady;
   bool mInternalNavigation;
   double mScrollY;
   #endregion
}
