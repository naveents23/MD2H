using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Microsoft.Win32;

namespace Md2h.Editor;

/// <summary>A heading in the outline panel.</summary>
public sealed record OutlineItem (int Line, int Level, string Text) {
   public Thickness Indent => new ((Level - 1) * 14, 1, 0, 1);
   public FontWeight Weight => Level == 1 ? FontWeights.SemiBold : FontWeights.Normal;
   public override string ToString () => Text; // what screen readers say
}

// Note-taking features: toolbar commands, list editing keys, images, auto-save, templates, outline, layout and zoom.
public partial class MainWindow {
   #region Commands -------------------------------------------------
   public static readonly RoutedUICommand TodayNoteCommand = Cmd ("_Today's note", nameof (TodayNoteCommand), new KeyGesture (Key.T, ModifierKeys.Control));
   public static readonly RoutedUICommand StrikeCommand = Cmd ("_Strikethrough", nameof (StrikeCommand), new KeyGesture (Key.X, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand HeadingCommand = Cmd ("Heading", nameof (HeadingCommand));
   public static readonly RoutedUICommand BulletListCommand = Cmd ("B_ulleted list", nameof (BulletListCommand), new KeyGesture (Key.D8, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand NumberedListCommand = Cmd ("_Numbered list", nameof (NumberedListCommand), new KeyGesture (Key.D7, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand TaskListCommand = Cmd ("_Task list", nameof (TaskListCommand), new KeyGesture (Key.D9, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand QuoteCommand = Cmd ("_Quote", nameof (QuoteCommand), new KeyGesture (Key.Q, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand ImageCommand = Cmd ("Image", nameof (ImageCommand), new KeyGesture (Key.I, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand TableCommand = Cmd ("_Table", nameof (TableCommand));
   public static readonly RoutedUICommand CodeBlockCommand = Cmd ("_Code block", nameof (CodeBlockCommand));
   public static readonly RoutedUICommand RuleCommand = Cmd ("_Horizontal line", nameof (RuleCommand));
   public static readonly RoutedUICommand DateCommand = Cmd ("_Date and time", nameof (DateCommand), new KeyGesture (Key.F5));
   public static readonly RoutedUICommand OutlineCommand = Cmd ("_Outline", nameof (OutlineCommand), new KeyGesture (Key.O, ModifierKeys.Control | ModifierKeys.Shift));
   public static readonly RoutedUICommand LayoutCommand = Cmd ("Layout", nameof (LayoutCommand));
   public static readonly RoutedUICommand ZoomCommand = Cmd ("Zoom", nameof (ZoomCommand));

   static RoutedUICommand Cmd (string text, string name, params KeyGesture[] keys) => new (text, name, typeof (MainWindow), [.. keys]);
   #endregion

   #region Setup ----------------------------------------------------
   void SetupNoteFeatures () {
      foreach (var t in NoteTemplates.All) {
         var item = new MenuItem { Header = t.Name };
         item.Click += (_, _) => NewFromTemplate (t);
         TemplateMenu.Items.Add (item);
      }
      mAutoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds (1.5) };
      mAutoSaveTimer.Tick += (_, _) => { mAutoSaveTimer.Stop (); AutoSave (); };

      AvalonEditCommands.IndentSelection.InputGestures.Clear (); // it takes Ctrl+I before Italic sees it
      SetupFindBar ();
      Editor.TextArea.PreviewKeyDown += Editor_PreviewKeyDown;
      Editor.PreviewMouseWheel += (_, e) => {
         if (Keyboard.Modifiers != ModifierKeys.Control) return;
         Zoom (Math.Sign (e.Delta));
         e.Handled = true;
      };
      CommandManager.AddPreviewExecutedHandler (Editor.TextArea, (_, e) => {
         // Without text there is nothing left for the editor to paste.
         if (e.Command == ApplicationCommands.Paste && (TryPasteSpecial () || !Clipboard.ContainsText ())) e.Handled = true;
      });
      // The editor itself only takes text and turns Paste off when a picture or a file was copied.
      CommandManager.AddPreviewCanExecuteHandler (Editor.TextArea, (_, e) => {
         if (e.Command == ApplicationCommands.Paste && (Clipboard.ContainsImage () || Clipboard.ContainsFileDropList ())) e.CanExecute = e.Handled = true;
      });
   }
   #endregion

   #region Formatting -----------------------------------------------
   void Heading_Executed (object sender, ExecutedRoutedEventArgs e) {
      if (!int.TryParse (e.Parameter?.ToString (), out int level)) return;
      var lines = SelectedLines ();
      if (lines.Count == 1) ReplaceLine (lines[0], MarkdownEditing.SetHeading (Editor.Document.GetText (lines[0]), level));
      else {
         lines.RemoveAll (l => string.IsNullOrWhiteSpace (Editor.Document.GetText (l)));
         var already = lines.FindAll (l => MarkdownEditing.IsHeading (Editor.Document.GetText (l), level));
         if (already.Count < lines.Count) lines.RemoveAll (already.Contains); // only when all have it, it comes off
         lines.Reverse ();
         Editor.Document.BeginUpdate (); // one undo step
         try {
            foreach (var l in lines) Editor.Document.Replace (l.Offset, l.Length, MarkdownEditing.SetHeading (Editor.Document.GetText (l), level));
         } finally { Editor.Document.EndUpdate (); }
      }
      Editor.Focus ();
   }

   List<DocumentLine> SelectedLines () {
      var doc = Editor.Document;
      var first = doc.GetLineByOffset (Editor.SelectionStart);
      var last = doc.GetLineByOffset (Editor.SelectionStart + Editor.SelectionLength);
      if (last.LineNumber > first.LineNumber && Editor.SelectionStart + Editor.SelectionLength == last.Offset) last = last.PreviousLine;
      var lines = new List<DocumentLine> ();
      for (var l = first; l is not null && l.LineNumber <= last.LineNumber; l = l.NextLine) lines.Add (l);
      return lines;
   }

   // Changes one line and leaves the caret where it was in the text.
   void ReplaceLine (DocumentLine line, string updated) {
      int column = MarkdownEditing.KeepColumn (Editor.Document.GetText (line), updated, Editor.CaretOffset - line.Offset);
      Editor.Document.Replace (line.Offset, line.Length, updated);
      Editor.Select (line.Offset + column, 0);
   }

   // Bullets, numbers, tasks and quotes apply to every selected line; when all of them already have it, it comes off.
   void LinePrefix_Executed (object sender, ExecutedRoutedEventArgs e) {
      var doc = Editor.Document;
      var lines = SelectedLines ();

      bool Has (string text) {
         var p = MarkdownEditing.ParsePrefix (text);
         return e.Command == QuoteCommand ? p is { IsQuote: true }
            : e.Command == NumberedListCommand ? p is { IsOrdered: true }
            : e.Command == TaskListCommand ? p is { Task.Length: > 0 }
            : p is { IsQuote: false, IsOrdered: false, Task.Length: 0 };
      }
      var texts = lines.Select (l => doc.GetText (l)).ToList ();
      bool remove = texts.Where (t => t.Trim ().Length > 0 || lines.Count == 1).All (Has);

      doc.BeginUpdate (); // one undo step
      try {
         for (int i = lines.Count - 1; i >= 0; i--) {
            var text = texts[i];
            if (lines.Count > 1 && text.Trim ().Length == 0) continue;
            string updated;
            if (remove) {
               var p = MarkdownEditing.ParsePrefix (text)!;
               updated = p.Indent + (e.Command == TaskListCommand ? p.Marker + p.Gap : "") + p.Content;
            } else {
               var prefix = e.Command == TaskListCommand ? "- [ ] " : e.Command == BulletListCommand ? "- " : $"{CountNonBlank (texts, i)}. ";
               var trimmed = text.TrimStart (' ');
               if (e.Command == QuoteCommand) updated = "> " + text;
               // An existing list marker is swapped for the new one rather than stacked ("- 1. item").
               else if (MarkdownEditing.ParsePrefix (text) is { IsQuote: false } p) updated = p.Indent + prefix + p.Content;
               else updated = text[..(text.Length - trimmed.Length)] + prefix + trimmed;
            }
            if (lines.Count == 1) ReplaceLine (lines[i], updated);
            else doc.Replace (lines[i].Offset, lines[i].Length, updated);
         }
      } finally { doc.EndUpdate (); }
      Editor.Focus ();
   }

   // 1-based position of line i among the non-blank lines, so a numbered list counts 1, 2, 3 …
   static int CountNonBlank (List<string> texts, int i) => texts.Take (i + 1).Count (t => t.Trim ().Length > 0 || texts.Count == 1);

   void Insert_Executed (object sender, ExecutedRoutedEventArgs e) {
      if (e.Command == DateCommand) {
         var stamp = DateTime.Now.ToString ("yyyy-MM-dd HH:mm");
         Editor.Document.Replace (Editor.SelectionStart, Editor.SelectionLength, stamp);
         Editor.Focus ();
         return;
      }
      if (e.Command == CodeBlockCommand) Apply (MarkdownEditing.CodeBlock (Editor.Text, Editor.SelectionStart, Editor.SelectionLength));
      else if (e.Command == TableCommand)
         Apply (MarkdownEditing.InsertBlock (Editor.Text, Editor.CaretOffset, MarkdownEditing.Table (3, 2), caret: 2, selected: "Column 1".Length));
      else if (e.Command == RuleCommand) Apply (MarkdownEditing.InsertBlock (Editor.Text, Editor.CaretOffset, "---", caret: 4)); // on the next line
   }

   string NewLine (DocumentLine line) => TextUtilities.GetNewLineFromDocument (Editor.Document, line.LineNumber);
   #endregion

   #region List keys ------------------------------------------------
   // Enter continues a list or quote, Tab / Shift+Tab nest and un-nest list items.
   void Editor_PreviewKeyDown (object sender, KeyEventArgs e) {
      if (Editor.SelectionLength > 0 || !Editor.TextArea.IsKeyboardFocused) return;
      var doc = Editor.Document;
      var line = doc.GetLineByOffset (Editor.CaretOffset);
      var text = doc.GetText (line);
      if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) {
         if (MarkdownEditing.OnEnter (text, Editor.CaretOffset - line.Offset) is not { } insert) return;
         if (insert.Length == 0) doc.Replace (line.Offset, line.Length, ""); // empty item: end the list
         else doc.Insert (Editor.CaretOffset, insert.Replace ("\n", NewLine (line)));
         Editor.TextArea.Caret.BringCaretToView ();
         e.Handled = true;
      } else if (e.Key == Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift) {
         var above = new List<string> ();
         for (var l = line.PreviousLine; l is not null && above.Count < 200; l = l.PreviousLine) above.Insert (0, doc.GetText (l));
         var updated = Keyboard.Modifiers == ModifierKeys.Shift ? MarkdownEditing.OutdentListItem (above, text) : MarkdownEditing.IndentListItem (above, text);
         if (updated is null) return;
         int column = Editor.CaretOffset - line.Offset;
         doc.Replace (line.Offset, line.Length, updated);
         Editor.CaretOffset = line.Offset + Math.Clamp (column + updated.Length - text.Length, 0, updated.Length);
         e.Handled = true;
      }
   }
   #endregion

   #region Images ---------------------------------------------------
   // Paste: a screenshot is saved next to the note, image files are copied, and a web address pasted over
   // selected text turns it into a link. Returns false to let the editor paste normally.
   bool TryPasteSpecial () {
      try {
         if (Clipboard.ContainsText ()) {
            var clip = Clipboard.GetText ().Trim ();
            if (Editor.SelectionLength > 0 && !Editor.SelectedText.Contains ('\n') && IsWebAddress (clip)) {
               int start = Editor.SelectionStart;
               var link = $"[{Editor.SelectedText}]({clip})";
               Editor.Document.Replace (start, Editor.SelectionLength, link);
               Editor.CaretOffset = start + link.Length;
               return true;
            }
            return false;
         }
         if (Clipboard.ContainsFileDropList ()) {
            var images = Clipboard.GetFileDropList ().Cast<string> ().Where (IsImageFile).ToList ();
            if (images.Count == 0) return false;
            InsertImageFiles (images);
            return true;
         }
         if (Clipboard.ContainsImage () && Clipboard.GetImage () is { } bitmap) {
            if (!EnsureSaved ("pasted picture")) return true;
            var path = UniqueImagePath (".png");
            using (var fs = File.Create (path)) {
               var enc = new PngBitmapEncoder ();
               enc.Frames.Add (BitmapFrame.Create (bitmap));
               enc.Save (fs);
            }
            InsertImageLinks ([path]);
            SetStatus ("Saved picture as " + path);
            return true;
         }
      } catch (Exception ex) {
         SetStatus ("Paste failed: " + ex.Message);
      }
      return false;
   }

   void InsertImage_Executed (object sender, ExecutedRoutedEventArgs e) {
      var dlg = new OpenFileDialog {
         Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.svg;*.webp;*.bmp|All files (*.*)|*.*", Multiselect = true, InitialDirectory = DocFolder ?? ""
      };
      if (dlg.ShowDialog (this) == true) InsertImageFiles (dlg.FileNames);
   }

   // Images inside the note's folder are linked where they are; others are copied into its images folder first.
   void InsertImageFiles (IEnumerable<string> files) {
      if (!EnsureSaved ("picture")) return;
      var links = new List<string> ();
      foreach (var file in files) {
         var full = Path.GetFullPath (file);
         if (full.StartsWith (DocFolder! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { links.Add (full); continue; }
         var dest = UniqueImagePath (Path.GetExtension (full), Path.GetFileNameWithoutExtension (full));
         File.Copy (full, dest);
         links.Add (dest);
      }
      InsertImageLinks (links);
   }

   void InsertImageLinks (IEnumerable<string> paths) {
      var nl = NewLine (Editor.Document.GetLineByOffset (Editor.CaretOffset));
      var md = string.Join (nl, paths.Select (p => {
         var rel = Path.GetRelativePath (DocFolder!, p).Replace ('\\', '/').Replace (" ", "%20");
         return $"![{Path.GetFileNameWithoutExtension (p)}]({rel})";
      }));
      Editor.Document.Replace (Editor.SelectionStart, Editor.SelectionLength, md);
      Editor.Focus ();
   }

   // images/<note>-<name or time>.png next to the note. The note's name keeps file names unique across a
   // folder, because the website conversion copies all images into one folder.
   string UniqueImagePath (string extension, string? name = null) {
      var dir = Directory.CreateDirectory (Path.Combine (DocFolder!, "images")).FullName;
      var stem = (DocTitle + "-" + (name ?? DateTime.Now.ToString ("yyyyMMdd-HHmmss"))).Replace (' ', '-');
      foreach (var c in Path.GetInvalidFileNameChars ()) stem = stem.Replace (c, '-');
      var path = Path.Combine (dir, stem + extension);
      for (int i = 2; File.Exists (path); i++) path = Path.Combine (dir, $"{stem}-{i}{extension}");
      return path;
   }

   // Pictures are stored next to the note, so an untitled note has to be saved first.
   bool EnsureSaved (string what) {
      if (mFilePath is not null) return true;
      if (MessageBox.Show (this, $"Save this note first, so the {what} can be stored next to it.", "Add picture",
             MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return false;
      return SaveAs ();
   }

   static bool IsImageFile (string path) =>
      Path.GetExtension (path).ToLowerInvariant () is ".png" or ".jpg" or ".jpeg" or ".gif" or ".svg" or ".webp" or ".bmp";

   static bool IsWebAddress (string s) =>
      !s.Contains (' ') && !s.Contains ('\n') && Uri.TryCreate (s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
   #endregion

   #region Auto-save, templates, today's note -----------------------
   // Runs a moment after typing stops. What it may not save itself is kept as a draft: an untitled note, a file that
   // changed or disappeared, or everything when auto-save is off.
   void AutoSave () {
      KeepDraft (); // first, so not even a power cut during the save can lose the text
      if (!Editor.IsModified || !mSettings.AutoSave || mFile is null || mDiskState != DiskState.Same) return;
      try {
         var (state, saved) = mFile.Save (Editor.Text);
         if (state == DiskState.Same) SetSaved (saved, $"Auto-saved {DateTime.Now:HH:mm}");
         else if (state != DiskState.Busy) OnDiskState (state, saved);
         else {
            SetStatus ("Not saved yet: another program is using this file");
            mAutoSaveTimer.Start (); // try again
         }
      } catch (Exception ex) {
         SetStatus ("Auto-save failed: " + ex.Message);
      }
   }

   void Window_Deactivated (object? sender, EventArgs e) { mAutoSaveTimer.Stop (); AutoSave (); }

   void NewFromTemplate (NoteTemplates.Template template) {
      if (!ConfirmDiscard ()) return;
      var (text, caret) = NoteTemplates.Fill (template.Text, DateTime.Now);
      SetText (text);
      ShowEditor ();
      Editor.CaretOffset = caret;
      Editor.TextArea.Caret.BringCaretToView ();
      SetStatus ($"New {template.Name.Replace ("_", "").ToLowerInvariant ()}");
      Editor.Focus ();
   }

   // Opens (or creates) <notes folder>\yyyy-MM-dd.md.
   void TodayNote_Executed (object sender, ExecutedRoutedEventArgs e) {
      var path = Path.Combine (mSettings.ResolvedNotesFolder, DateTime.Now.ToString ("yyyy-MM-dd") + ".md");
      if (string.Equals (path, mFilePath, StringComparison.OrdinalIgnoreCase)) { Editor.Focus (); return; }
      if (!ConfirmDiscard ()) return;
      int caret = -1;
      try {
         if (!File.Exists (path)) {
            Directory.CreateDirectory (mSettings.ResolvedNotesFolder);
            (var text, caret) = NoteTemplates.Fill (NoteTemplates.Daily.Text, DateTime.Now);
            File.WriteAllText (path, text);
         }
      } catch (Exception ex) {
         MessageBox.Show (this, ex.Message, "Today's note", MessageBoxButton.OK, MessageBoxImage.Error);
         return;
      }
      if (!LoadFile (path)) return;
      ShowEditor ();
      Editor.CaretOffset = caret >= 0 ? caret : Editor.Document.TextLength;
      Editor.TextArea.Caret.BringCaretToView ();
      Editor.Focus ();
   }

   void ChooseNotesFolder_Click (object sender, RoutedEventArgs e) {
      var dlg = new OpenFolderDialog { Title = "Folder for Today's notes", InitialDirectory = mSettings.ResolvedNotesFolder };
      if (dlg.ShowDialog (this) != true) return;
      mSettings.NotesFolder = dlg.FolderName;
      mSettings.Save ();
      SetStatus ("Notes folder: " + dlg.FolderName);
   }

   void OpenNotesFolder_Click (object sender, RoutedEventArgs e) {
      try {
         Directory.CreateDirectory (mSettings.ResolvedNotesFolder);
         Process.Start (new ProcessStartInfo (mSettings.ResolvedNotesFolder) { UseShellExecute = true });
      } catch (Exception ex) { SetStatus (ex.Message); }
   }

   // Save As suggests the first heading as the file name for a new note.
   string SuggestedFileName () {
      if (mFilePath is not null) return DocTitle;
      var heading = MarkdownEditing.Outline (Editor.Text.Split ('\n')).FirstOrDefault ().Text;
      if (string.IsNullOrWhiteSpace (heading)) return DocTitle;
      foreach (var c in Path.GetInvalidFileNameChars ()) heading = heading.Replace (c, '-');
      return heading.Length > 80 ? heading[..80] : heading;
   }
   #endregion

   #region Outline --------------------------------------------------
   void UpdateOutline () {
      if (!mSettings.ShowOutline) return;
      var items = MarkdownEditing.Outline (Editor.Text.Split ('\n')).Select (h => new OutlineItem (h.Line, h.Level, h.Text)).ToList ();
      if (OutlineList.ItemsSource is List<OutlineItem> old && old.SequenceEqual (items)) return;
      mUpdatingOutline = true;
      OutlineList.ItemsSource = items;
      mUpdatingOutline = false;
      OutlineEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
   }

   void OutlineList_SelectionChanged (object sender, SelectionChangedEventArgs e) {
      if (mUpdatingOutline || OutlineList.SelectedItem is not OutlineItem item) return;
      int line = Math.Min (item.Line + 1, Editor.Document.LineCount);
      // In Read layout the editor is hidden, so scroll the preview to the heading directly.
      if (Layout == "Preview" && mPreviewReady)
         _ = Preview.CoreWebView2.ExecuteScriptAsync ($"window.md2hScrollToLine && md2hScrollToLine({item.Line})");
      Editor.TextArea.Caret.Location = new TextLocation (line, 1);
      Editor.ScrollTo (line, 1);
      // Put the heading at the top of the editor rather than the middle.
      Editor.ScrollToVerticalOffset (Editor.TextArea.TextView.GetVisualTopByDocumentLine (line));
      mUpdatingOutline = true;
      OutlineList.SelectedIndex = -1; // so clicking the same heading again works
      mUpdatingOutline = false;
      if (Layout != "Preview") Editor.Focus ();
   }

   void Outline_Executed (object sender, ExecutedRoutedEventArgs e) {
      mSettings.ShowOutline = !mSettings.ShowOutline;
      mSettings.Save ();
      ApplyLayout ();
      UpdateOutline ();
   }
   #endregion

   #region Layout and zoom ------------------------------------------
   void Layout_Executed (object sender, ExecutedRoutedEventArgs e) {
      mSettings.Layout = e.Parameter as string ?? "Split";
      mTempLayout = null;
      mSettings.Save ();
      ApplyLayout ();
      if (Layout != "Preview") Editor.Focus ();
   }

   void ApplyLayout () {
      string layout = Layout;
      bool editor = layout != "Preview", preview = layout != "Editor";
      EditorColumn.Width = editor ? new GridLength (1, GridUnitType.Star) : new GridLength (0);
      EditorColumn.MinWidth = editor ? 220 : 0;
      PreviewColumn.Width = preview ? new GridLength (1, GridUnitType.Star) : new GridLength (0);
      PreviewColumn.MinWidth = preview ? 220 : 0;
      PreviewSplitterColumn.Width = new GridLength (editor && preview ? 4 : 0);
      EditorPanel.Visibility = editor ? Visibility.Visible : Visibility.Collapsed;
      PreviewPanel.Visibility = preview ? Visibility.Visible : Visibility.Collapsed;
      PreviewSplitter.Visibility = editor && preview ? Visibility.Visible : Visibility.Collapsed;

      bool outline = mSettings.ShowOutline;
      OutlineColumn.Width = new GridLength (outline ? 220 : 0);
      OutlineColumn.MinWidth = outline ? 120 : 0;
      OutlineSplitterColumn.Width = new GridLength (outline ? 1 : 0);
      OutlinePanel.Visibility = OutlineSplitter.Visibility = outline ? Visibility.Visible : Visibility.Collapsed;

      LayoutEditorItem.IsChecked = layout == "Editor";
      LayoutSplitItem.IsChecked = layout == "Split";
      LayoutPreviewItem.IsChecked = layout == "Preview";
      OutlineItem.IsChecked = outline;
      // Highlight the active layout and the outline button while it shows.
      WriteButton.Tag = layout == "Editor" ? "On" : null;
      SplitButton.Tag = layout == "Split" ? "On" : null;
      ReadButton.Tag = layout == "Preview" ? "On" : null;
      OutlineButton.Tag = outline ? "On" : null;
      Toolbar.Visibility = mSettings.ShowToolbar ? Visibility.Visible : Visibility.Collapsed;
      CommandManager.InvalidateRequerySuggested (); // formatting buttons follow the editor's visibility
   }

   // Formatting and insert commands only make sense while the editor is showing.
   void EditorVisible_CanExecute (object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = Layout != "Preview";

   // An empty note can't be read, so it opens where you can type even if the last layout was Read.
   void LeaveReadLayoutIfEmpty () {
      if (IsBlankDocument ()) ShowEditor ();
   }

   // Empty or only blank lines; long documents are never blank, so this stays cheap while typing.
   bool IsBlankDocument () {
      var doc = Editor.Document;
      return doc.TextLength < 256 && string.IsNullOrWhiteSpace (doc.Text);
   }

   // Switches Read layout to Split, for when you are about to type (today's note, a template).
   void ShowEditor () {
      if (Layout != "Preview") return;
      mTempLayout = "Split"; // for this window only: your saved choice of Read stays
      ApplyLayout ();
   }

   void Zoom_Executed (object sender, ExecutedRoutedEventArgs e) =>
      Zoom (int.TryParse (e.Parameter?.ToString (), out int step) ? step : 0);

   // step: +1 / -1 changes the size, 0 resets it. The preview zooms along.
   void Zoom (int step) {
      mSettings.FontSize = step == 0 ? DefaultFontSize : Math.Clamp (mSettings.FontSize + step, 9, 36);
      mSettings.Save ();
      ApplyZoom ();
   }

   void ApplyZoom () {
      Editor.FontSize = mSettings.FontSize;
      double factor = mSettings.FontSize / DefaultFontSize;
      if (mPreviewReady) Preview.ZoomFactor = factor;
      ZoomText.Text = Math.Abs (factor - 1) < 0.01 ? "" : $"{factor:P0}";
   }

   const double DefaultFontSize = 15;
   #endregion

   #region Shortcuts ------------------------------------------------
   void Shortcuts_Click (object sender, RoutedEventArgs e) => MessageBox.Show (this, """
      Notes
         Ctrl+T                     Today's note
         Ctrl+N / Ctrl+O            New / Open
         Ctrl+S / Ctrl+Shift+S      Save / Save as
         Ctrl+F / Ctrl+H            Find / Find and replace (Enter: next one, Escape: close)
         F5                         Insert date and time
         Ctrl+E                     Export as HTML page

      Formatting
         Ctrl+B / Ctrl+I            Bold / Italic (the selection, or the word at the caret)
         Ctrl+Shift+X               Strikethrough
         Ctrl+Shift+D               Inline code
         Ctrl+K                     Link (or paste a web address over selected text); in a link: select its address
         Ctrl+1 / 2 / 3             Heading 1 / 2 / 3
         Same key again             Take the formatting off (not for links)
         Right-click                Cut, copy, paste, bold, italic, link and headings

      Lists
         Ctrl+Shift+8 / 7 / 9       Bullets / Numbers / Tasks
         Ctrl+Shift+Q               Quote
         Enter                      Next item (on an empty item: end the list)
         Tab / Shift+Tab            Nest / un-nest an item

      Pictures
         Ctrl+V                     Paste a screenshot (saved in an images folder next to the note)
         Ctrl+Shift+I               Insert an image file (or drop one onto the editor)

      View
         Ctrl+Shift+1 / 2 / 3       Editor only / Editor and preview / Preview only
         Ctrl+Shift+O               Outline
         Ctrl+ + / - / 0            Zoom in / out / reset (or Ctrl+mouse wheel)
      """, "Keyboard shortcuts", MessageBoxButton.OK, MessageBoxImage.None);
   #endregion

   #region Private fields -------------------------------------------
   DispatcherTimer mAutoSaveTimer = null!;
   bool mUpdatingOutline;
   string? mTempLayout;     // overrides the saved layout until you pick one (see ShowEditor)

   // The layout showing now: "Editor", "Split" or "Preview".
   string Layout => (mTempLayout ?? mSettings.Layout) switch { "Editor" => "Editor", "Preview" => "Preview", _ => "Split" };
   #endregion
}
