using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Document;

namespace Md2h.Editor;

// Never losing text: files changed by other programs, drafts of unsaved text, and the bar that asks about them.
// Also following links from the preview.
public partial class MainWindow {
   #region Changes made by other programs ---------------------------
   // Runs on a timer and when the window is activated. In the background, because a network drive can take long to answer.
   async void CheckDisk () {
      if (mFile is not { } file || mCheckingDisk) return;
      mCheckingDisk = true;
      try {
         var (state, disk) = await Task.Run (file.Check);
         if (mFile == file) OnDiskState (state, disk); // otherwise it was saved or another note was opened meanwhile
      } finally { mCheckingDisk = false; }
   }

   void Window_Activated (object? sender, EventArgs e) {
      CheckDisk ();
      if (mPictures.Changed ()) RenderPreview (keepPosition: true); // a picture was edited in another program
   }

   // Also runs while the window loses focus or closes, so it never opens a dialog: questions go in the message bar.
   void OnDiskState (DiskState state, NoteFile disk) {
      if (state == DiskState.Busy) return; // the next check tries again
      // An empty file can be what a failed save left behind. Then the text here is the last copy, and the user decides.
      bool emptied = string.IsNullOrWhiteSpace (disk.Text) && !string.IsNullOrWhiteSpace (Editor.Text);
      if (state == DiskState.Changed && (Editor.Text == disk.Text || Editor.Text == mFile!.Text && !emptied)) {
         Reload (disk);
         Editor.Document.UndoStack.ClearAll (); // Ctrl+Z would take back the other program's change, and auto-save would then overwrite it
         Editor.IsModified = false;
         SetStatus ("Updated, because another program changed this note  ·  " + disk.Path);
         return;
      }
      if (state == mDiskState) return;
      mDiskState = state;
      if (state != DiskState.Same) Editor.IsModified = true; // the text now exists only here
      else if (Editor.Text == mFile!.Text) Editor.IsModified = false; // the file is back
      mAutoSaveTimer.Start (); // keeps a draft while the question is open, saves once it is settled
      UpdateMessageBar ();
   }

   void Reload (NoteFile disk) {
      mFile = disk;
      mDiskState = DiskState.Same;
      ReplaceText (disk.Text);
      Editor.IsModified = false;
      DropDraft ();
      UpdateMessageBar ();
   }

   // Replaces only the part that differs, so the caret and the scroll position survive.
   void ReplaceText (string text) {
      var (start, length, replacement) = NoteFile.Difference (Editor.Text, text);
      if (length == 0 && replacement.Length == 0) return;
      var caret = Editor.TextArea.Caret.Location;
      bool inside = Editor.CaretOffset > start && Editor.CaretOffset < start + length;
      mLoading = true;
      Editor.Document.Replace (start, length, replacement);
      mLoading = false;
      if (inside) {
         var line = Editor.Document.GetLineByNumber (Math.Min (caret.Line, Editor.Document.LineCount));
         Editor.CaretOffset = line.Offset + Math.Min (caret.Column - 1, line.Length);
      }
      mRenderTimer.Stop ();
      RenderPreview (keepPosition: true);
   }

   void LoadOtherVersion () {
      try {
         Reload (NoteFile.Open (mFile!.Path));
         SetStatus ("Loaded the other version. Undo (Ctrl+Z) brings yours back.");
      } catch (Exception ex) { ShowError (ex.Message, "Could not open file"); }
   }

   // Your version goes on under a new name; the file keeps the other one.
   bool SaveMyVersion () {
      var other = Path.GetFileName (mFile!.Path);
      if (!Write (NoteFile.New (mFile.CopyPath (), mFile), overwrite: true)) return false;
      SetStatus ($"Your version is now in “{Path.GetFileName (mFile.Path)}”. “{other}” has the other one.");
      return true;
   }
   #endregion

   #region Drafts ---------------------------------------------------
   // Keeps a copy of text that isn't in the user's file yet. False when that failed.
   internal bool KeepDraft () {
      mDraftTime = DateTime.UtcNow;
      if (!Editor.IsModified || mFile is null && IsBlankDocument ()) { DropDraft (); return true; }
      try {
         mDraft ??= Draft.Create (DraftFolder);
         mDraft.Write (new (Editor.Text, mFile?.Path, mFile?.Hash, DateTime.Now));
         return true;
      } catch (Exception ex) {
         SetStatus ("Could not keep a safety copy of the unsaved text: " + ex.Message);
         return false;
      }
   }

   // Once the text is saved, or the user chose not to keep it.
   void DropDraft () {
      try { mDraft?.Delete (); } catch (Exception) { } // left behind, it is offered once more: better than losing one
   }

   void OpenDraft (Draft draft) {
      if (!ConfirmDiscard ()) return;
      var content = draft.Content!;
      SetText (content.Text, content.NotePath is null ? null : NoteFile.ForDraft (content.NotePath, content.NoteHash));
      Editor.IsModified = true;
      SetStatus ("Recovered text. Save it to keep it (Ctrl+S).");
      if (KeepDraft ()) RemoveFoundDraft (draft); // this window's own draft has the text now
      CheckDisk (); // the note may have changed since
   }

   void DiscardFoundDraft (Draft draft) {
      if (Ask ("Delete this unsaved text? It can't be brought back.", "MD2H Editor", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes) RemoveFoundDraft (draft);
   }

   void RemoveFoundDraft (Draft draft) {
      try { draft.Delete (); } catch (Exception ex) { SetStatus (ex.Message); }
      draft.Dispose ();
      mFoundDrafts.Remove (draft);
      UpdateMessageBar ();
   }

   // Windows is shutting down or restarting, which leaves no time for questions: whatever can't be saved is offered at the next start.
   internal void EndSession () {
      mSessionEnding = true;
      AutoSave ();
   }

   static string DraftFolder => Path.Combine (AppData.Folder, "drafts");
   #endregion

   #region Message bar ----------------------------------------------
   // Shows the most pressing question, or hides the bar when there is none. Outside a text box, the underlined letter works
   // without Alt, so buttons that give up a version of the text have none.
   void UpdateMessageBar () {
      var name = Path.GetFileName (mFile?.Path);
      if (mDiskState == DiskState.Changed)
         ShowMessage ($"Another program changed “{name}” while you were editing it. Nothing is saved until you choose.",
            ("_Load the other version", LoadOtherVersion), ("Keep mine", () => Write (mFile!, overwrite: true)), ("_Save mine as a copy", () => SaveMyVersion ()));
      else if (mDiskState == DiskState.Missing)
         ShowMessage ($"“{name}” is no longer in its folder. It was moved, renamed or deleted; your text is still here.",
            ("Save it _there again", () => Save ()), ("Save _as…", () => SaveAs ()));
      else if (mFoundDrafts is [var draft, ..])
         ShowMessage (draft.Content!.Title + (mFoundDrafts.Count > 1 ? $"  (and {mFoundDrafts.Count - 1} more)" : ""),
            ("Ope_n", () => OpenDraft (draft)), ("Discard…", () => DiscardFoundDraft (draft)));
      else MessageBar.Visibility = Visibility.Collapsed;
   }

   void ShowMessage (string text, params (string Label, Action Action)[] choices) {
      MessageText.Text = text;
      MessageButtons.Children.Clear ();
      foreach (var (label, action) in choices) {
         var button = new Button { Content = label, Padding = new Thickness (10, 3, 10, 3), Margin = new Thickness (8, 0, 0, 0) };
         button.Click += (_, _) => { action (); Editor.Focus (); };
         MessageButtons.Children.Add (button);
      }
      MessageBar.Visibility = Visibility.Visible;
   }

   void ShowError (string message, string title) => Ask (message, title, MessageBoxButton.OK, MessageBoxImage.Error);
   #endregion

   #region Links in the preview -------------------------------------
   // Notes can come from other people, so nothing a link points to is ever run: only harmless kinds of files are opened.
   void OpenLink (string url) {
      try {
         if (NoteLinks.Target (url) is not { } target) {
            if (NoteLinks.IsWeb (url)) Launch (new Uri (url).AbsoluteUri, "");
            else SetStatus ("The editor can't follow this link");
            return;
         }
         var link = NoteLinks.Resolve (target, DocFolder);
         var name = Path.GetFileName (link.Path.TrimEnd ('\\', '/'));
         switch (link.Kind) {
            case LinkKind.Note:
               if (string.Equals (link.Path, mFilePath, StringComparison.OrdinalIgnoreCase)) { ShowSection (link.Section); return; }
               AutoSave ();
               mSection = link.Section; // shown once the page has loaded
               if (!ConfirmDiscard () || !LoadFile (link.Path)) mSection = "";
               break;
            case LinkKind.Document:
               Launch (link.Path, "");
               SetStatus ("Opened " + link.Path);
               break;
            case LinkKind.Other:
               // The full path, because a note's folder could hold a program that is called explorer.exe as well.
               Launch (Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{link.Path}\"");
               SetStatus ($"“{name}” is shown in Explorer. For safety, links open only notes, pictures, PDF, text and Office files.");
               break;
            case LinkKind.Missing:
               SetStatus ($"“{name}” does not exist  ·  {link.Path}");
               break;
            default:
               SetStatus (DocFolder is null ? "Save this note first, so that links to other files can be found" : "The editor doesn't open this kind of link  " + target);
               break;
         }
      } catch (Exception ex) { SetStatus ("Could not open the link: " + ex.Message); }
   }

   // Scrolls to a heading in the preview, and to its line in the editor.
   async void ShowSection (string id) {
      if (id.Length == 0 || !mPreviewReady) return;
      try {
         var line = await Preview.CoreWebView2.ExecuteScriptAsync ($$"""
            (function () { var e = document.getElementById({{JsonSerializer.Serialize (id)}}); if (!e) return -1; e.scrollIntoView(); return +(e.dataset.line || -1); })()
            """);
         if (!int.TryParse (line, CultureInfo.InvariantCulture, out int n) || n < 0 || n >= Editor.Document.LineCount) return;
         Editor.TextArea.Caret.Location = new TextLocation (n + 1, 1);
         Editor.ScrollToVerticalOffset (Editor.TextArea.TextView.GetVisualTopByDocumentLine (n + 1));
      } catch (Exception) { } // the page was replaced meanwhile
   }
   #endregion

   #region Private fields -------------------------------------------
   // Questions, and links that open another program, go through these two, so the window can be tested without a user.
   internal Func<string, string, MessageBoxButton, MessageBoxImage, MessageBoxResult> Ask;
   internal Action<string, string> Launch = (file, arguments) => Process.Start (new ProcessStartInfo (file, arguments) { UseShellExecute = true });

   DiskState mDiskState;    // Changed and Missing stay until the user chose what to do; nothing is saved by itself meanwhile
   bool mCheckingDisk;
   Draft? mDraft;           // this window's own, once there is something to keep
   DateTime mDraftTime;     // when it was last brought up to date
   List<Draft> mFoundDrafts = [];
   bool mSessionEnding;
   string mSection = "";    // the heading to show when the preview has loaded, after following a link to it
   #endregion
}
