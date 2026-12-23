using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Search;

namespace Md2h.Editor;

// Find and replace (Ctrl+H) in a bar above the text, and the editor's right-click menu.
// Ctrl+F stays AvalonEdit's own search box; opening one closes the other.
public partial class MainWindow {
   #region Find and replace -----------------------------------------
   void SetupFindBar () {
      CommandManager.AddPreviewExecutedHandler (Editor.TextArea, (_, e) => {
         if (e.Command == ApplicationCommands.Find) FindBar.Visibility = Visibility.Collapsed;
      });
      Editor.PreviewMouseRightButtonDown += Editor_PreviewMouseRightButtonDown;
   }

   void Replace_Executed (object sender, ExecutedRoutedEventArgs e) {
      SearchCommands.CloseSearchPanel.Execute (null, Editor.TextArea);
      FindBar.Visibility = Visibility.Visible;
      FindMessage.Text = "";
      bool selected = Editor.SelectionLength > 0 && !Editor.SelectedText.Contains ('\n');
      if (selected) FindBox.Text = Editor.SelectedText;
      FindBar.UpdateLayout (); // a box that isn't laid out yet can't take the focus
      var box = selected ? ReplaceBox : FindBox;
      box.Focus ();
      box.SelectAll ();
   }

   // Ctrl+F while typing in the bar.
   void FindInBar_Executed (object sender, ExecutedRoutedEventArgs e) {
      Editor.Focus ();
      ApplicationCommands.Find.Execute (null, Editor.TextArea);
   }

   void CloseFindBar () {
      FindBar.Visibility = Visibility.Collapsed;
      Editor.Focus ();
   }

   void CloseFindBar_Click (object sender, RoutedEventArgs e) => CloseFindBar ();
   void FindNext_Click (object sender, RoutedEventArgs e) => FindNext ("Not found.");
   void FindBox_Changed (object sender, RoutedEventArgs e) => FindMessage.Text = "";

   // Escape closes the bar from the text as well as from the bar itself.
   void EditorPanel_PreviewKeyDown (object sender, KeyEventArgs e) {
      if (FindBar.Visibility != Visibility.Visible) return;
      if (e.Key == Key.Escape) CloseFindBar ();
      else if (e.Key == Key.Enter && FindBox.IsKeyboardFocused) FindNext ("Not found.");
      else if (e.Key == Key.Enter && ReplaceBox.IsKeyboardFocused) Replace_Click (sender, e);
      else return;
      e.Handled = true;
   }

   // Selects the next match after the selection, starting again at the top when there are no more.
   void FindNext (string notFound) {
      int from = Editor.SelectionStart + Editor.SelectionLength;
      int at = MarkdownEditing.FindNext (Editor.Text, FindBox.Text, from, MatchCaseBox.IsChecked == true);
      if (at >= 0) {
         Editor.Select (at, FindBox.Text.Length);
         Editor.TextArea.Caret.BringCaretToView ();
      }
      ShowFindMessage (FindBox.Text.Length == 0 ? "Type the text to find first." : at < 0 ? notFound : at < from ? "Started again at the top." : "");
   }

   // Replaces the match that is selected and goes to the next one; when none is selected yet it only finds one.
   void Replace_Click (object sender, RoutedEventArgs e) {
      var find = FindBox.Text;
      if (find.Length == 0 || !Editor.SelectedText.Equals (find, MarkdownEditing.Comparison (MatchCaseBox.IsChecked == true))) { FindNext ("Not found."); return; }
      int at = Editor.SelectionStart;
      Editor.Document.Replace (at, find.Length, ReplaceBox.Text);
      Editor.Select (at + ReplaceBox.Text.Length, 0);
      FindNext ("Replaced. No more found.");
   }

   void ReplaceAll_Click (object sender, RoutedEventArgs e) {
      var find = FindBox.Text;
      var found = MarkdownEditing.FindAll (Editor.Text, find, MatchCaseBox.IsChecked == true);
      if (found.Count == 0) { FindNext ("Not found."); return; }
      using (Editor.Document.RunUpdate ()) // one undo step
         for (int i = found.Count - 1; i >= 0; i--) Editor.Document.Replace (found[i], find.Length, ReplaceBox.Text);
      ShowFindMessage (found.Count == 1 ? "Replaced 1 time." : $"Replaced {found.Count:N0} times.");
   }

   void ShowFindMessage (string text) {
      FindMessage.Text = text;
      UIElementAutomationPeer.FromElement (FindMessage)?.RaiseAutomationEvent (AutomationEvents.LiveRegionChanged); // screen readers say it
   }
   #endregion

   #region Right-click menu -----------------------------------------
   // Puts the caret where you right-click, so that Paste and Bold work there, unless you click on the selection.
   void Editor_PreviewMouseRightButtonDown (object sender, MouseButtonEventArgs e) {
      Editor.Focus ();
      if (Editor.GetPositionFromPoint (e.GetPosition (Editor)) is not { } pos) return;
      int at = Editor.Document.GetOffset (pos.Location);
      if (at < Editor.SelectionStart || at > Editor.SelectionStart + Editor.SelectionLength) Editor.Select (at, 0);
   }
   #endregion
}
