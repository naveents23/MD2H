using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Search;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Md2h.Editor;

/// <summary>
/// Markdown editor with a live HTML preview. The preview uses the same engine as the md2h command line
/// (MdnToHtml.ToPreviewHtml), so what you see is what the tool produces.
/// </summary>
public partial class MainWindow : Window {
   #region Commands -------------------------------------------------
   public static readonly RoutedUICommand ExportHtmlCommand = new ("Export as HTML page", nameof (ExportHtmlCommand), typeof (MainWindow),
      [new KeyGesture (Key.E, ModifierKeys.Control)]);
   public static readonly RoutedUICommand ConvertFolderCommand = new ("Convert folder to website", nameof (ConvertFolderCommand), typeof (MainWindow));
   public static readonly RoutedUICommand BoldCommand = new ("_Bold", nameof (BoldCommand), typeof (MainWindow),
      [new KeyGesture (Key.B, ModifierKeys.Control)]);
   public static readonly RoutedUICommand ItalicCommand = new ("_Italic", nameof (ItalicCommand), typeof (MainWindow),
      [new KeyGesture (Key.I, ModifierKeys.Control)]);
   public static readonly RoutedUICommand CodeCommand = new ("Inline _code", nameof (CodeCommand), typeof (MainWindow),
      [new KeyGesture (Key.D, ModifierKeys.Control | ModifierKeys.Shift)]);
   public static readonly RoutedUICommand LinkCommand = new ("_Link", nameof (LinkCommand), typeof (MainWindow),
      [new KeyGesture (Key.K, ModifierKeys.Control)]);
   #endregion

   #region Constructor ----------------------------------------------
   public MainWindow () {
      InitializeComponent ();
      SetupEditor ();
      SetupNoteFeatures ();
      ApplySettings ();
      RebuildRecentMenu ();
      mRenderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds (200) };
      mRenderTimer.Tick += (_, _) => { mRenderTimer.Stop (); RenderPreview (keepPosition: true); };
      Loaded += async (_, _) => {
         await InitPreviewAsync ();
         if (App.StartupFile is { } file) LoadFile (file);
         else NewDocument ();
         Editor.Focus ();
      };
   }

   void SetupEditor () {
      try {
         using var stream = typeof (MainWindow).Assembly.GetManifestResourceStream ("Md2h.Editor.Markdown.xshd")!;
         using var reader = XmlReader.Create (stream);
         Editor.SyntaxHighlighting = HighlightingLoader.Load (reader, HighlightingManager.Instance);
      } catch (Exception ex) {
         Debug.WriteLine ("Markdown highlighting disabled: " + ex.Message); // edit without colours rather than not start
      }

      var area = Editor.TextArea;
      area.SelectionBrush = new SolidColorBrush (Color.FromArgb (0x80, 0x26, 0x4F, 0x78));
      area.SelectionForeground = null;
      area.SelectionBorder = null;
      area.Caret.CaretBrush = Brushes.White;
      area.TextView.CurrentLineBackground = new SolidColorBrush (Color.FromArgb (0x18, 0xFF, 0xFF, 0xFF));
      area.TextView.CurrentLineBorder = new Pen (Brushes.Transparent, 0);
      area.TextView.LinkTextForegroundBrush = new SolidColorBrush (Color.FromRgb (0x6C, 0xB6, 0xFF));
      Editor.Options.HighlightCurrentLine = true;
      Editor.Options.ConvertTabsToSpaces = true;
      Editor.Options.IndentationSize = 2;
      Editor.Options.EnableEmailHyperlinks = false;
      Editor.Options.RequireControlModifierForHyperlinkClick = true;

      SearchPanel.Install (Editor); // Ctrl+F
      // IsModified changes after TextChanged has fired, so watch the property itself for the title's "unsaved" dot.
      System.ComponentModel.DependencyPropertyDescriptor.FromProperty (ICSharpCode.AvalonEdit.TextEditor.IsModifiedProperty, typeof (ICSharpCode.AvalonEdit.TextEditor))
         .AddValueChanged (Editor, (_, _) => UpdateTitle ());
      area.Caret.PositionChanged += (_, _) => UpdateCursor ();
      area.TextView.ScrollOffsetChanged += (_, _) => SyncPreviewScroll ();
   }
   #endregion

   #region Preview --------------------------------------------------
   async Task InitPreviewAsync () {
      try {
         // Keep WebView2's cache out of the program folder.
         var dataDir = Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.LocalApplicationData), "Md2h", "WebView2");
         var env = await CoreWebView2Environment.CreateAsync (null, dataDir);
         Preview.DefaultBackgroundColor = System.Drawing.Color.FromArgb (0x0F, 0x11, 0x17); // site dark theme --bg
         await Preview.EnsureCoreWebView2Async (env);
         var core = Preview.CoreWebView2;
         core.Settings.AreDevToolsEnabled = false;
         core.Settings.IsStatusBarEnabled = false;
         core.Settings.AreDefaultContextMenusEnabled = false;
         await core.AddScriptToExecuteOnDocumentCreatedAsync (ScrollSyncScript);
         core.NavigationStarting += Preview_NavigationStarting;
         core.NavigationCompleted += Preview_NavigationCompleted;
         core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal (e.Uri); };
         mPreviewReady = true;
         ApplyZoom ();
      } catch (WebView2RuntimeNotFoundException) {
         ShowPreviewError ("The preview needs the Microsoft Edge WebView2 Runtime.\nInstall it from https://developer.microsoft.com/microsoft-edge/webview2/ and restart the editor.");
      } catch (Exception ex) {
         ShowPreviewError ("The preview could not start:\n" + ex.Message);
      }
   }

   // keepPosition: true while typing (the preview stays where it was); false when a different document is loaded.
   async void RenderPreview (bool keepPosition) {
      UpdateWordCount ();
      UpdateOutline ();
      if (!mPreviewReady) return;
      string html;
      try {
         // Forced dark to sit beside the dark writing area; Export follows the reader's system theme instead.
         html = MdnToHtml.ToPreviewHtml (Editor.Text, DocFolder, DocTitle, sourceLines: true, theme: "dark");
      } catch (Exception ex) {
         SetStatus ("Preview error: " + ex.Message);
         return;
      }
      mRestoreScrollY = 0;
      if (keepPosition && !mSettings.SyncScroll) {
         try {
            var y = await Preview.CoreWebView2.ExecuteScriptAsync ("window.scrollY");
            mRestoreScrollY = double.TryParse (y, CultureInfo.InvariantCulture, out var v) ? v : 0;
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
      if (mSettings.SyncScroll) { SyncPreviewScroll (); return; }
      if (mRestoreScrollY > 0) {
         try { await Preview.CoreWebView2.ExecuteScriptAsync ($"window.scrollTo(0,{mRestoreScrollY.ToString (CultureInfo.InvariantCulture)})"); } catch (Exception) { }
      }
   }

   // Scrolls the preview so the block at the editor's top line is at the top of the preview.
   async void SyncPreviewScroll () {
      if (!mPreviewReady || !mSettings.SyncScroll) return;
      if (mSyncBusy) { mSyncPending = true; return; }
      mSyncBusy = true;
      try {
         do {
            mSyncPending = false;
            var line = TopVisibleLine ().ToString ("0.###", CultureInfo.InvariantCulture);
            await Preview.CoreWebView2.ExecuteScriptAsync ($"window.md2hScrollToLine && md2hScrollToLine({line})");
         } while (mSyncPending);
      } catch (Exception) {
      } finally { mSyncBusy = false; }
   }

   // Zero-based source line at the top of the editor, with a fraction for a partly scrolled line.
   double TopVisibleLine () {
      var view = Editor.TextArea.TextView;
      if (Editor.Document is null || Editor.Document.LineCount == 0) return 0;
      double y = view.ScrollOffset.Y;
      var line = view.GetDocumentLineByVisualTop (y);
      if (line is null) return 0;
      double top = view.GetVisualTopByDocumentLine (line.LineNumber);
      double bottom = line.NextLine is null ? top + view.DefaultLineHeight : view.GetVisualTopByDocumentLine (line.LineNumber + 1);
      double fraction = bottom > top ? Math.Clamp ((y - top) / (bottom - top), 0, 1) : 0;
      return line.LineNumber - 1 + fraction;
   }

   // Injected into every preview page. Finds the blocks around the given source line (from data-line
   // attributes written by the renderer) and scrolls proportionally between them.
   const string ScrollSyncScript = """
      window.md2hScrollToLine = function (line) {
         if (line <= 0) { window.scrollTo(0, 0); return; }
         let before = null, after = null;
         for (const el of document.querySelectorAll('[data-line]')) {
            const l = +el.dataset.line;
            if (l <= line) { if (!before || l >= +before.dataset.line) before = el; }
            else if (!after || l < +after.dataset.line) after = el;
         }
         if (!before) { window.scrollTo(0, 0); return; }
         const top = el => el.getBoundingClientRect().top + window.scrollY;
         let y = top(before);
         if (after) {
            const l0 = +before.dataset.line, l1 = +after.dataset.line, y1 = top(after);
            if (y1 > y) y += (y1 - y) * (line - l0) / (l1 - l0);
         }
         window.scrollTo(0, Math.max(0, y - 16));
      };
      """;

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
   void Exit_Click (object sender, RoutedEventArgs e) => Close ();

   void ExportHtml_Executed (object sender, ExecutedRoutedEventArgs e) {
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

   async void ConvertFolder_Executed (object sender, ExecutedRoutedEventArgs e) {
      var dlg = new OpenFolderDialog { Title = "Choose the folder with your Markdown files", InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) != true) return;
      var folder = dlg.FolderName;
      if (!Directory.EnumerateFiles (folder, "*.md", SearchOption.AllDirectories).Any ()) {
         MessageBox.Show (this, "There are no .md files in this folder or its subfolders.", "Convert folder", MessageBoxButton.OK, MessageBoxImage.Information);
         return;
      }
      if (Editor.IsModified && mFilePath is not null && mFilePath.StartsWith (folder, StringComparison.OrdinalIgnoreCase)
          && MessageBox.Show (this, "Save your changes first so they are included?", "Convert folder", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
         Save ();

      IsEnabled = false;
      SetStatus ("Converting " + folder + " …");
      try {
         var conv = await Task.Run (() => new MdnToHtml (folder));
         SetStatus ($"Converted {conv.ProcessedFiles.Count} file(s) into {Path.Combine (folder, "ZOut")}");
         if (conv.HomePage is { } home && File.Exists (home) && MessageBox.Show (this, $"Converted {conv.ProcessedFiles.Count} file(s).\n\nOpen the website in your browser?",
                "Convert folder", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            Process.Start (new ProcessStartInfo (home) { UseShellExecute = true });
      } catch (Exception ex) {
         SetStatus ("Conversion failed");
         MessageBox.Show (this, ex.Message, "Convert folder failed", MessageBoxButton.OK, MessageBoxImage.Error);
      } finally {
         IsEnabled = true;
      }
   }

   void CheatSheet_Click (object sender, RoutedEventArgs e) {
      if (!ConfirmDiscard ()) return;
      mFilePath = null;
      SetText (CheatSheet);
      Editor.IsModified = false;
      UpdateTitle ();
      SetStatus ("Markdown cheat sheet (not saved)");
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
         mSettings.AddRecent (mFilePath);
         RebuildRecentMenu ();
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Could not open file", MessageBoxButton.OK, MessageBoxImage.Error);
      }
   }

   bool Save () {
      if (mFilePath is null) return SaveAs ();
      try {
         File.WriteAllText (mFilePath, Editor.Text);
         Editor.IsModified = false;
         UpdateTitle ();
         SetStatus ("Saved " + mFilePath);
         mSettings.AddRecent (mFilePath);
         RebuildRecentMenu ();
         return true;
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Save failed", MessageBoxButton.OK, MessageBoxImage.Error);
         return false;
      }
   }

   bool SaveAs () {
      var dlg = new SaveFileDialog { Filter = MarkdownFilter, FileName = SuggestedFileName () + ".md", InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) != true) return false;
      mFilePath = dlg.FileName;
      return Save ();
   }

   // True when it's fine to replace the current text (nothing unsaved, or the user saved/discarded it).
   bool ConfirmDiscard () {
      if (!Editor.IsModified) return true;
      var answer = MessageBox.Show (this, $"Save changes to {DocTitle}?", "MD2H Editor", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
      return answer switch {
         MessageBoxResult.Yes => Save (),
         MessageBoxResult.No => true,
         _ => false
      };
   }

   void RebuildRecentMenu () {
      RecentMenu.Items.Clear ();
      if (mSettings.RecentFiles.Count == 0) {
         RecentMenu.Items.Add (new MenuItem { Header = "(no recent files)", IsEnabled = false });
         return;
      }
      int n = 1;
      foreach (var path in mSettings.RecentFiles) {
         // "_" marks an access key in WPF menus, so double any in the file name.
         var item = new MenuItem { Header = $"_{n++}  {Path.GetFileName (path).Replace ("_", "__")}", ToolTip = path };
         item.Click += (_, _) => OpenRecent (path);
         RecentMenu.Items.Add (item);
      }
      RecentMenu.Items.Add (new Separator ());
      var clear = new MenuItem { Header = "_Clear list" };
      clear.Click += (_, _) => { mSettings.RecentFiles.Clear (); mSettings.Save (); RebuildRecentMenu (); };
      RecentMenu.Items.Add (clear);
   }

   void OpenRecent (string path) {
      if (!File.Exists (path)) {
         MessageBox.Show (this, $"{path}\n\nThis file no longer exists. It has been removed from the list.", "Open recent", MessageBoxButton.OK, MessageBoxImage.Information);
         mSettings.RemoveRecent (path);
         RebuildRecentMenu ();
         return;
      }
      if (ConfirmDiscard ()) LoadFile (path);
   }
   #endregion

   #region Formatting -----------------------------------------------
   // Wraps the selection in Markdown markers, or inserts the markers with placeholder text selected.
   void Format_Executed (object sender, ExecutedRoutedEventArgs e) {
      if (e.Command == LinkCommand) { InsertLink (); return; }
      var (marker, placeholder) = e.Command == BoldCommand ? ("**", "bold text")
         : e.Command == ItalicCommand ? ("*", "italic text")
         : e.Command == StrikeCommand ? ("~~", "struck text") : ("`", "code");
      int start = Editor.SelectionStart, length = Editor.SelectionLength;
      var selected = Editor.SelectedText;
      // Toggle off when the selection is already wrapped in these markers.
      if (selected.Length >= 2 * marker.Length && selected.StartsWith (marker) && selected.EndsWith (marker)) {
         Editor.Document.Replace (start, length, selected[marker.Length..^marker.Length]);
         Editor.Select (start, length - 2 * marker.Length);
         return;
      }
      var text = length > 0 ? selected : placeholder;
      Editor.Document.Replace (start, length, marker + text + marker);
      Editor.Select (start + marker.Length, text.Length);
      Editor.Focus ();
   }

   void InsertLink () {
      int start = Editor.SelectionStart, length = Editor.SelectionLength;
      var text = length > 0 ? Editor.SelectedText : "link text";
      Editor.Document.Replace (start, length, $"[{text}](https://)");
      Editor.Select (start + text.Length + 3, "https://".Length); // select the URL to type over it
      Editor.Focus ();
   }
   #endregion

   #region View options ---------------------------------------------
   void ApplySettings () {
      SyncScrollItem.IsChecked = mSettings.SyncScroll;
      WordWrapItem.IsChecked = Editor.WordWrap = mSettings.WordWrap;
      LineNumbersItem.IsChecked = Editor.ShowLineNumbers = mSettings.LineNumbers;
      AutoSaveItem.IsChecked = mSettings.AutoSave;
      ToolbarItem.IsChecked = mSettings.ShowToolbar;
      ApplyLayout ();
      ApplyZoom ();
   }

   void ViewOption_Click (object sender, RoutedEventArgs e) {
      mSettings.SyncScroll = SyncScrollItem.IsChecked;
      mSettings.WordWrap = WordWrapItem.IsChecked;
      mSettings.LineNumbers = LineNumbersItem.IsChecked;
      mSettings.AutoSave = AutoSaveItem.IsChecked;
      mSettings.ShowToolbar = ToolbarItem.IsChecked;
      mSettings.Save ();
      ApplySettings ();
      SyncPreviewScroll ();
   }
   #endregion

   #region Window events --------------------------------------------
   void Editor_TextChanged (object? sender, EventArgs e) {
      UpdateTitle ();
      EmptyHint.Visibility = IsBlankDocument () ? Visibility.Visible : Visibility.Collapsed;
      if (mLoading) return;
      mRenderTimer.Stop ();
      mRenderTimer.Start ();
      mAutoSaveTimer.Stop ();
      mAutoSaveTimer.Start ();
   }

   // Handled in the Preview* (tunnelling) events so a dropped .md file opens instead of being pasted as text.
   void Window_PreviewDragOver (object sender, DragEventArgs e) {
      if (DroppedMarkdown (e) is null && DroppedImages (e).Count == 0) return;
      e.Effects = DragDropEffects.Copy;
      e.Handled = true;
   }

   void Window_PreviewDrop (object sender, DragEventArgs e) {
      if (DroppedImages (e) is { Count: > 0 } images) {
         e.Handled = true;
         // Put the picture where it was dropped.
         if (Editor.GetPositionFromPoint (e.GetPosition (Editor)) is { } pos) Editor.CaretOffset = Editor.Document.GetOffset (pos.Location);
         try { InsertImageFiles (images); } catch (Exception ex) { SetStatus ("Could not add picture: " + ex.Message); }
         return;
      }
      if (DroppedMarkdown (e) is not { } file) return;
      e.Handled = true;
      if (ConfirmDiscard ()) LoadFile (file);
   }

   static List<string> DroppedImages (DragEventArgs e) =>
      e.Data.GetData (DataFormats.FileDrop) is string[] files ? [.. files.Where (IsImageFile)] : [];

   void Window_Closing (object? sender, System.ComponentModel.CancelEventArgs e) {
      AutoSave ();
      if (!ConfirmDiscard ()) e.Cancel = true;
   }

   static string? DroppedMarkdown (DragEventArgs e) =>
      e.Data.GetData (DataFormats.FileDrop) is string[] { Length: > 0 } files
      && Path.GetExtension (files[0]).ToLowerInvariant () is ".md" or ".markdown" or ".txt" ? files[0] : null;
   #endregion

   #region Helpers --------------------------------------------------
   void SetText (string text) {
      mLoading = true;
      Editor.Document.Text = text;
      Editor.Document.UndoStack.ClearAll ();
      Editor.IsModified = false;
      Editor.CaretOffset = 0;
      Editor.ScrollToHome ();
      mLoading = false;
      LeaveReadLayoutIfEmpty ();
      UpdateTitle ();
      UpdateCursor ();
      mRenderTimer.Stop ();
      RenderPreview (keepPosition: false);
   }

   void UpdateTitle () => Title = $"{DocTitle}{(Editor.IsModified ? " •" : "")} — MD2H Editor";
   void SetStatus (string text) => StatusText.Text = text;
   void UpdateCursor () => CursorText.Text = $"Ln {Editor.TextArea.Caret.Line}, Col {Editor.TextArea.Caret.Column}";

   void UpdateWordCount () {
      int words = Editor.Text.Split ((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
      WordCountText.Text = words == 1 ? "1 word" : $"{words:N0} words";
   }

   string DocTitle => mFilePath is null ? "Untitled" : Path.GetFileNameWithoutExtension (mFilePath);
   string? DocFolder => mFilePath is null ? null : Path.GetDirectoryName (mFilePath);

   const string MarkdownFilter = "Markdown (*.md;*.markdown)|*.md;*.markdown|Text (*.txt)|*.txt|All files (*.*)|*.*";

   const string CheatSheet = """
      # Markdown cheat sheet

      Text can be **bold**, *italic*, ***both***, ~~struck through~~ or `inline code`.
      End a line with two spaces or a backslash\
      to break it without starting a new paragraph.

      ## Headings
      # H1 … ###### H6 — or underline a line with === (H1) or --- (H2).

      ## Lists
      - Bullets use -, + or *
        - indent two spaces to nest
      1. Numbered lists
      2. count up
      - [ ] a task
      - [x] a finished task

      ## Links and images
      [A link](https://example.com "with a title"), <https://example.com>, or just www.example.com.
      [A reference link][docs] uses a definition written anywhere in the file.
      ![Alt text](picture.png) — images next to this file show up in the preview.

      [docs]: https://example.com/docs

      ## Quotes, code and rules
      > A block quote.
      > > Quotes can nest.

      ```cs
      // Fenced code with a language is highlighted (cs, js, ts, html, css).
      Console.WriteLine ("Hello");
      ```

      ---

      ## Tables
      | Left | Center | Right |
      |:-----|:------:|------:|
      | a    |   b    |     c |

      Use \* or \_ to type a literal star or underscore.
      """;
   #endregion

   #region Private fields -------------------------------------------
   readonly EditorSettings mSettings = EditorSettings.Load ();
   readonly DispatcherTimer mRenderTimer;
   string? mFilePath;       // null for a new, unsaved document
   bool mLoading;           // true while SetText replaces the text, so that doesn't trigger a second render
   bool mPreviewReady;
   bool mInternalNavigation;
   bool mSyncBusy, mSyncPending;
   double mRestoreScrollY;
   #endregion
}
