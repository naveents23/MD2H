using System.Windows;

namespace Md2h.Editor;

public partial class App : Application {
   // A markdown file path passed on the command line (e.g. "Open with") is opened at startup.
   public static string? StartupFile { get; private set; }

   protected override void OnStartup (StartupEventArgs e) {
      if (e.Args.Length > 0 && File.Exists (e.Args[0])) StartupFile = e.Args[0];
      base.OnStartup (e);
   }
}
