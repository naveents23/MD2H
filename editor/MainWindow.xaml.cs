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
      mDiskTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds (2) };
      mDiskTimer.Tick += (_, _) => CheckDisk ();
      Ask = (text, title, buttons, image) => MessageBox.Show (this, text, title, buttons, image);
      Loaded += async (_, _) => {
         // The note comes first: the preview takes a moment to start, and anything typed meanwhile has to stay.
         if (App.StartupFile is not { } file || !LoadFile (file)) NewDocument ();
         Editor.Focus ();
         mFoundDrafts = Draft.FindLeftBehind (DraftFolder);
         UpdateMessageBar ();
         mDiskTimer.Start ();
         await InitPreviewAsync ();
         RenderPreview (keepPosition: false);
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
      area.SelectionBrush = new SolidColorBrush (Color.FromRgb (0x2A, 0x56, 0x85));
      area.SelectionForeground = null;
      area.SelectionBorder = null;
      area.Caret.CaretBrush = Brushes.White;
      area.TextView.CurrentLineBackground = new SolidColorBrush (Color.FromArgb (0x18, 0xFF, 0xFF, 0xFF));
      area.TextView.CurrentLineBorder = new Pen (Brushes.Transparent, 0);
      area.TextView.LinkTextForegroundBrush = new SolidColorBrush (Color.FromRgb (0x6C, 0xB6, 0xFF));
      System.Windows.Automation.AutomationProperties.SetName (area, "Text"); // for screen readers
      Editor.Options.HighlightCurrentLine = true;
      Editor.Options.ConvertTabsToSpaces = true;
      Editor.Options.IndentationSize = 2;
      Editor.Options.EnableEmailHyperlinks = false;
      Editor.Options.RequireControlModifierForHyperlinkClick = true;

      SearchPanel.Install (Editor).MarkerBrush = new SolidColorBrush (Color.FromRgb (0x5C, 0x4A, 0x00)); // Ctrl+F; its own light green hides the text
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
         var dataDir = Path.Combine (AppData.Folder, "WebView2");
         var env = await CoreWebView2Environment.CreateAsync (null, dataDir);
         Preview.DefaultBackgroundColor = System.Drawing.Color.FromArgb (0x0F, 0x11, 0x17); // site dark theme --bg
         await Preview.EnsureCoreWebView2Async (env);
         var core = Preview.CoreWebView2;
         core.Settings.AreDevToolsEnabled = false;
         core.Settings.IsStatusBarEnabled = false;
         core.Settings.AreDefaultContextMenusEnabled = false;
         await core.AddScriptToExecuteOnDocumentCreatedAsync (ScrollSyncScript);
         await core.AddScriptToExecuteOnDocumentCreatedAsync (LinkClickScript.Replace ("KEY", mClickKey));
         core.WebMessageReceived += (_, e) => {
            if (e.WebMessageAsJson.StartsWith ('"' + mClickKey)) FollowClick (e.TryGetWebMessageAsString ()[mClickKey.Length..]);
         };
         // Only our own page loads in the preview, and that always comes as a "data:" address, which a page can't go to by itself.
         core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith ("data:", StringComparison.Ordinal);
         core.DOMContentLoaded += (_, _) => RestorePreviewScroll (); // before the pictures are in, so the page doesn't jump
         core.NavigationCompleted += Preview_NavigationCompleted;
         core.NewWindowRequested += (_, e) => e.Handled = true;
         core.DownloadStarting += (_, e) => e.Cancel = true;
         core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true; // a note must not start other programs
         core.AddWebResourceRequestedFilter (NoteLinks.Host + "*", CoreWebView2WebResourceContext.Image);
         core.AddWebResourceRequestedFilter (NoteLinks.Host + "*", CoreWebView2WebResourceContext.Media); // video and sound
         core.WebResourceRequested += (_, e) => SendPicture (env, e, mPictures);
         core.ProcessFailed += Preview_ProcessFailed;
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
      int render = ++mRenderCount;
      string html;
      try {
         // Forced dark to sit beside the dark writing area; Export follows the reader's system theme instead.
         // Pictures get an address (see SendPicture); Export embeds them, so its page can be sent around.
         mPictures.Clear ();
         html = MdnToHtml.ToPreviewHtml (Editor.Text, DocFolder, DocTitle, sourceLines: true, theme: "dark",
            imageUrl: location => mPictures.Url (location, DocFolder), linkUrl: NoteLinks.Url);
      } catch (Exception ex) {
         ShowPreviewError ("The preview can't show this note:\n" + ex.Message);
         return;
      }
      double scrollY = 0;
      if (keepPosition && !mSettings.SyncScroll) {
         try {
            var y = await Preview.CoreWebView2.ExecuteScriptAsync ("window.scrollY");
            scrollY = double.TryParse (y, CultureInfo.InvariantCulture, out var v) ? v : 0;
         } catch (Exception) { }
         if (render != mRenderCount) return; // a newer text, or another note, was shown meanwhile
      }
      mRestoreScrollY = scrollY;
      try {
         Preview.CoreWebView2.NavigateToString (html);
         PreviewError.Visibility = Visibility.Collapsed;
         Preview.Visibility = Visibility.Visible;
      } catch (ArgumentException) { // it takes at most 1.5 MB
         ShowPreviewError ("This note is too long for the preview.\nYou can go on writing and saving it. To read it, use File → Export as HTML page.");
      } catch (Exception ex) {
         ShowPreviewError ("The preview stopped working. Your text is not affected.\n" + ex.Message);
      }
   }


   // Later, because WebView2 can't wait inside its events for an answer to "Save changes?".
   void FollowClick (string url) => Dispatcher.BeginInvoke (() => OpenLink (url));

   // Hands the page the pictures it shows. Read into memory, so the files stay free for other programs.
   static async void SendPicture (CoreWebView2Environment environment, CoreWebView2WebResourceRequestedEventArgs e, PreviewPictures pictures) {
      using var later = e.GetDeferral ();
      try {
         var path = pictures.File (e.Request.Uri) ?? throw new FileNotFoundException ();
         var bytes = await Task.Run (() => TextFile.ReadBytes (path));
         var type = Path.GetExtension (path).Equals (".svg", StringComparison.OrdinalIgnoreCase) ? "Content-Type: image/svg+xml" : ""; // others are recognised by their content
         e.Response = environment.CreateWebResourceResponse (new MemoryStream (bytes), 200, "OK", type);
      } catch (Exception) {
         e.Response = environment.CreateWebResourceResponse (null, 404, "Not found", "");
      }
   }

   void Preview_ProcessFailed (object? sender, CoreWebView2ProcessFailedEventArgs e) {
      if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
         ShowPreviewError ("The preview stopped working. It comes back when you go on typing.");
      else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) {
         mPreviewReady = false;
         ShowPreviewError ("The preview stopped working. Your text is not affected.\nTo get the preview back, save your note and restart the editor.");
      }
   }

   void Preview_NavigationCompleted (object? sender, CoreWebView2NavigationCompletedEventArgs e) {
      if (!e.IsSuccess) return; // a clicked link, or a page that was replaced before it had loaded
      RestorePreviewScroll ();
      if (mSection.Length == 0) return;
      ShowSection (mSection);
      mSection = "";
   }

   async void RestorePreviewScroll () {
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

   // Tells the editor which link was clicked. A note can hold scripts and pages that move on by themselves, and WebView2 calls
   // some of that "user initiated", so only this script counts: the page can't fake a trusted click and doesn't know the key.
   const string LinkClickScript = """
      (function () {
         'use strict';
         const post = chrome.webview.postMessage.bind(chrome.webview);
         function follow(e) {
            const link = e.isTrusted && e.button < 2 && e.target.closest && e.target.closest('a[href],area[href]');
            if (!link || link.getAttribute('href')[0] === '#') return;
            e.preventDefault();
            post('KEY' + (link.href.baseVal ?? link.href));
         }
         document.addEventListener('click', follow, true);
         document.addEventListener('auxclick', follow, true); // middle button
      })();
      """;
   readonly string mClickKey = Guid.NewGuid ().ToString ("N");

   void ShowPreviewError (string message) {
      Preview.Visibility = Visibility.Collapsed;
      PreviewError.Text = message;
      PreviewError.Visibility = Visibility.Visible;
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
         var missing = new List<string> ();
         File.WriteAllText (dlg.FileName, MdnToHtml.ToPreviewHtml (Editor.Text, DocFolder, DocTitle, contents: true, missing: missing));
         SetStatus ("Exported " + dlg.FileName + (missing.Count > 0 ? "  ·  Pictures not included: " + string.Join (", ", missing.Distinct ()) : ""));
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
      }
   }

   async void ConvertFolder_Executed (object sender, ExecutedRoutedEventArgs e) {
      var dlg = new OpenFolderDialog { Title = "Choose the folder with your Markdown files", InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) != true) return;
      await ConvertFolder (dlg.FolderName);
   }

   async Task ConvertFolder (string folder) {
      if (Editor.IsModified && mFilePath is not null && mFilePath.StartsWith (folder.TrimEnd ('\\') + "\\", StringComparison.OrdinalIgnoreCase)
          && Ask ("Save your changes first so they are included?", "Convert folder", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes
          && !Save ()) return;

      IsEnabled = false;
      SetStatus ("Converting " + folder + " …");
      try {
         var conv = await Task.Run (() => new MdnToHtml (folder));
         var problems = Shorten ("Could not be read or written:", conv.Errors)
            + Shorten ("Links that lead nowhere:", [.. conv.Warnings.Select (w => $"{w.Page}: {w.Link} ({w.Reason})")]);
         if (conv.HomePage is not { } home) {
            SetStatus ("Nothing to convert in " + folder);
            Ask ("There are no Markdown files (.md or .markdown) in this folder or its subfolders." + problems, "Convert folder", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
         }
         SetStatus ($"Converted {conv.ProcessedFiles.Count} file(s) into {Path.Combine (folder, "ZOut")}");
         if (Ask ($"Converted {conv.ProcessedFiles.Count} file(s).{problems}\n\nOpen the website in your browser?", "Convert folder", MessageBoxButton.YesNo,
                problems.Length > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information) == MessageBoxResult.Yes)
            Launch (home, "");
      } catch (Exception ex) {
         SetStatus ("Conversion failed");
         ShowError (ex.Message, "Convert folder failed");
      } finally {
         IsEnabled = true;
         if (Layout != "Preview") Editor.Focus (); // it can't take the focus back while the window is off
      }
   }

   // The first few lines of a list for a message box; nothing when it is empty.
   static string Shorten (string title, IReadOnlyList<string> lines) => lines.Count == 0 ? ""
      : $"\n\n{title}\n" + string.Join ("\n", lines.Take (8).Select (l => "   " + l)) + (lines.Count > 8 ? $"\n   … and {lines.Count - 8} more" : "");

   void CheatSheet_Click (object sender, RoutedEventArgs e) {
      if (!ConfirmDiscard ()) return;
      SetText (CheatSheet);
      SetStatus ("Markdown cheat sheet (not saved)");
   }

   void NewDocument () {
      SetText ("");
      SetStatus ("New file");
   }

   // When the file can't be read, the current text stays.
   bool LoadFile (string path) {
      try {
         var file = NoteFile.Open (path);
         SetText (file.Text, file);
         SetStatus (file.Path);
         mSettings.AddRecent (file.Path);
         RebuildRecentMenu ();
         return true;
      } catch (Exception ex) {
         ShowError (ex.Message, "Could not open file");
         return false;
      }
   }

   // A file that is known to be gone is made again: the message bar has said so, and this is the user's answer.
   // If it has come back meanwhile, it is compared like any other.
   bool Save () => mFile is null ? SaveAs () : Write (mFile, overwrite: mDiskState == DiskState.Missing && !File.Exists (mFile.Path));

   // Writes the text to a file, which becomes the open one. False when it was not saved; the user then knows why.
   bool Write (NoteFile file, bool overwrite) {
      KeepDraft (); // see AutoSave
      try {
         var (state, saved) = file.Save (Editor.Text, overwrite);
         for (int i = 0; i < 5 && state == DiskState.Busy; i++) { // sync tools and virus scanners hold a file for a moment
            Thread.Sleep (100);
            (state, saved) = file.Save (Editor.Text, overwrite);
         }
         if (state == DiskState.Busy) {
            ShowError ($"Another program is using “{Path.GetFileName (file.Path)}”. Try again in a moment.", "Save failed");
            return false;
         }
         if (state != DiskState.Same) {
            SetStatus ("Not saved: choose what to do in the bar above the text");
            OnDiskState (state, saved);
            return !Editor.IsModified; // there was nothing of the user's to save, so the other version was loaded
         }
         SetSaved (saved, "Saved");
         mSettings.AddRecent (saved.Path);
         RebuildRecentMenu ();
         return true;
      } catch (Exception ex) {
         ShowError (ex.Message, "Save failed");
         return false;
      }
   }

   void SetSaved (NoteFile saved, string how) {
      bool switched = mFile is not null && saved.CodePage != mFile.CodePage;
      bool renamed = mFile?.Path != saved.Path;
      mFile = saved;
      mDiskState = DiskState.Same;
      Editor.IsModified = false;
      DropDraft ();
      UpdateTitle ();
      UpdateMessageBar ();
      SetStatus ((switched ? how + " as UTF-8, because the old text format of this file can't hold all of its characters" : how) + "  ·  " + saved.Path);
      if (renamed) RenderPreview (keepPosition: true); // pictures and links start from the new folder
   }

   bool SaveAs () {
      var dlg = new SaveFileDialog { Filter = MarkdownFilter, FileName = SuggestedFileName () + ".md", InitialDirectory = DocFolder ?? "" };
      return dlg.ShowDialog (this) == true && Write (NoteFile.New (dlg.FileName, mFile), overwrite: true); // the dialog has asked about replacing a file
   }

   // True when it's fine to replace the current text (nothing unsaved, or the user saved/discarded it).
   bool ConfirmDiscard () {
      if (!Editor.IsModified) return true;
      bool changed = mDiskState == DiskState.Changed;
      var answer = Ask (changed ? $"Another program changed “{DocTitle}” while you were editing it.\n\nSave your version as a copy next to it? If you choose No, your changes are lost." : $"Save changes to {DocTitle}?",
         "MD2H Editor", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
      return answer switch {
         MessageBoxResult.Yes => changed ? SaveMyVersion () : Save (),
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
   void Format_Executed (object sender, ExecutedRoutedEventArgs e) {
      int start = Editor.SelectionStart, length = Editor.SelectionLength;
      if (e.Command == LinkCommand) { Apply (MarkdownEditing.Link (Editor.Text, start, length)); return; }
      var (marker, placeholder) = e.Command == BoldCommand ? ("**", "bold text")
         : e.Command == ItalicCommand ? ("*", "italic text")
         : e.Command == StrikeCommand ? ("~~", "struck text") : ("`", "code");
      if (MarkdownEditing.ToggleInline (Editor.Text, start, length, marker, placeholder) is { } edit) Apply (edit);
   }

   // Makes the change as one undo step.
   void Apply (MarkdownEditing.TextEdit edit) {
      Editor.Document.Replace (edit.Start, edit.Length, edit.Text);
      Editor.Select (edit.SelectionStart, edit.SelectionLength);
      Editor.TextArea.Caret.BringCaretToView ();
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
      if (DateTime.UtcNow - mDraftTime > TimeSpan.FromSeconds (10)) KeepDraft (); // someone who never stops typing also needs a safety copy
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
      if (!mSessionEnding || !KeepDraft ()) {
         if (!ConfirmDiscard ()) { e.Cancel = true; return; }
         Editor.IsModified = false; // the window still loses the focus, and that must not save or keep what was discarded
         DropDraft ();
      }
      mDraft?.Dispose ();
      foreach (var draft in mFoundDrafts) draft.Dispose (); // offered again at the next start
   }

   static string? DroppedMarkdown (DragEventArgs e) =>
      e.Data.GetData (DataFormats.FileDrop) is string[] { Length: > 0 } files
      && Path.GetExtension (files[0]).ToLowerInvariant () is ".md" or ".markdown" or ".txt" ? files[0] : null;
   #endregion

   #region Helpers --------------------------------------------------
   // Every way to another note ends here: file null for a new one. What belonged to the old note is reset with it.
   void SetText (string text, NoteFile? file = null) {
      mFile = file;
      mDiskState = DiskState.Same;
      DropDraft ();
      UpdateMessageBar ();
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

      > [!NOTE]
      > A box that stands out. Also TIP, IMPORTANT, WARNING and CAUTION.

      ```cs
      // Fenced code gets colours when you name the language: cs, js, ts, html, xml, css,
      // json, yaml, sql, powershell, bash, python or diff.
      Console.WriteLine ("Hello");
      ```

      ---

      ## Tables
      | Left | Center | Right |
      |:-----|:------:|------:|
      | a    |   b    |     c |

      Use \* or \_ to type a literal star or underscore.

      ## Page settings
      Lines like these at the very top of a file are not shown. They set the title, description and language of the web page.

      ```yaml
      ---
      title: My page
      description: One sentence for search engines
      lang: en
      ---
      ```
      """;
   #endregion

   #region Private fields -------------------------------------------
   readonly EditorSettings mSettings = EditorSettings.Load ();
   readonly DispatcherTimer mRenderTimer;
   readonly DispatcherTimer mDiskTimer;   // looks for changes made by other programs
   readonly PreviewPictures mPictures = new ();
   NoteFile? mFile;         // null for a new, unsaved document
   string? mFilePath => mFile?.Path;
   bool mLoading;           // true while SetText replaces the text, so that doesn't trigger a second render
   bool mPreviewReady;
   int mRenderCount;
   bool mSyncBusy, mSyncPending;
   double mRestoreScrollY;
   #endregion
}
