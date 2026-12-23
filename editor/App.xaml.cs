using System.Windows;
using System.Windows.Threading;

namespace Md2h.Editor;

public partial class App : Application {
   // A markdown file path passed on the command line (e.g. "Open with") is opened at startup.
   public static string? StartupFile { get; private set; }

   protected override void OnStartup (StartupEventArgs e) {
      DispatcherUnhandledException += OnUnhandledException;
      if (e.Args.Length > 0 && File.Exists (e.Args[0])) StartupFile = e.Args[0];
      base.OnStartup (e);
   }

   protected override void OnSessionEnding (SessionEndingCancelEventArgs e) {
      foreach (var window in Windows.OfType<MainWindow> ()) window.EndSession ();
      base.OnSessionEnding (e);
   }

   // A mistake in one command must not take the notes with it: keep a copy of the text, say what happened and carry on.
   // An error that comes straight back would make the editor unusable, so then it closes.
   void OnUnhandledException (object sender, DispatcherUnhandledExceptionEventArgs e) {
      if (Current.Windows.OfType<MainWindow> ().FirstOrDefault (w => w.IsLoaded) is not { } window) return; // it could not even start
      bool again = DateTime.UtcNow - mLastError < TimeSpan.FromSeconds (10);
      mLastError = DateTime.UtcNow;
      bool kept = window.KeepDraft ();
      window.Ask ($"Something went wrong: {e.Exception.Message}\n\n" + (!again ? "Your text is still here and you can go on working. If the editor behaves oddly, save your note and restart it."
         : "It happened twice in a row, so the editor has to close. " + (kept ? "Text that was not saved yet is offered when you start it again." : "")), "MD2H Editor", MessageBoxButton.OK, MessageBoxImage.Error);
      mLastError = DateTime.UtcNow; // the message may have been open for a while
      e.Handled = !again;
   }

   DateTime mLastError;
}
