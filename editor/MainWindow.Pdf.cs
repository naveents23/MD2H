using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Md2h.Editor;

// File → Save as PDF.
public partial class MainWindow {
   #region Save as PDF ----------------------------------------------
   public static readonly RoutedUICommand SavePdfCommand = Cmd ("Save as PDF", nameof (SavePdfCommand));

   async void SavePdf_Executed (object sender, ExecutedRoutedEventArgs e) {
      var dlg = new SaveFileDialog { Filter = "PDF document (*.pdf)|*.pdf", FileName = DocTitle + ".pdf", InitialDirectory = DocFolder ?? "" };
      if (dlg.ShowDialog (this) != true) return;
      SetStatus ("Saving PDF…");
      try {
         bool complete = await SavePdfAsync (dlg.FileName);
         SetStatus ("Saved " + dlg.FileName + (complete ? "" : "  ·  Some pictures from the web did not load in time and are missing"));
      } catch (Exception ex) {
         SetStatus ("The PDF was not saved");
         MessageBox.Show (this, ex.Message, "Save as PDF failed", MessageBoxButton.OK, MessageBoxImage.Error);
      }
   }

   // Prints the page in a second, invisible browser, so that the preview stays as it is. The browser asks for the page
   // like for one on the web and the editor hands it over: NavigateToString refuses pages over about 1.5 MB, and a page
   // opened as a file could read other files. False when it was printed without waiting for everything.
   async Task<bool> SavePdfAsync (string path) {
      if (Preview.CoreWebView2?.Environment is not { } env)
         throw new InvalidOperationException ("The preview makes the PDF, and the preview is not running.");
      var pictures = new PreviewPictures ();
      var html = MdnToHtml.ToPreviewHtml (Editor.Text, DocFolder, DocTitle, theme: "light",
         imageUrl: location => pictures.Url (location, DocFolder), linkUrl: NoteLinks.PrintUrl);
      var page = NoteLinks.Host + "print";
      var messageOnly = new IntPtr (-3); // parent for a window that is never shown
      var browser = await env.CreateCoreWebView2ControllerAsync (messageOnly);
      try {
         var core = browser.CoreWebView2;
         core.Settings.IsScriptEnabled = false; // paper needs none
         core.AddWebResourceRequestedFilter (NoteLinks.Host + "*", CoreWebView2WebResourceContext.All);
         core.WebResourceRequested += (_, e) => {
            if (e.Request.Uri != page) { SendPicture (env, e, pictures); return; }
            e.Response = env.CreateWebResourceResponse (new MemoryStream (Encoding.UTF8.GetBytes (html)), 200, "OK", "Content-Type: text/html; charset=utf-8");
         };
         core.DownloadStarting += (_, e) => e.Cancel = true;
         core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
         ulong own = 0; // the note may try to go to another page
         core.NavigationStarting += (_, e) => { if (own == 0) own = e.NavigationId; else e.Cancel = true; };
         var loaded = new TaskCompletionSource<bool> ();
         core.NavigationCompleted += (_, e) => { if (e.NavigationId == own) loaded.TrySetResult (e.IsSuccess); };
         core.ProcessFailed += (_, e) => {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited) loaded.TrySetResult (false);
         };
         core.Navigate (page);
         // A web server may never answer; then the page is printed without its picture.
         bool complete = await Task.WhenAny (loaded.Task, Task.Delay (TimeSpan.FromSeconds (15))) == loaded.Task;
         if (complete && !await loaded.Task) throw new InvalidOperationException ("The page could not be prepared for printing.");
         if (!complete) core.Stop ();

         var settings = env.CreatePrintSettings ();
         settings.ShouldPrintBackgrounds = true; // code blocks, table stripes
         if (RegionInfo.CurrentRegion.IsMetric) (settings.PageWidth, settings.PageHeight) = (8.27, 11.69); // A4 instead of Letter, in inches
         if (!await core.PrintToPdfAsync (path, settings))
            throw new IOException ($"{path} could not be written. If the file is open in another program, close it there and try again.");
         return complete;
      } finally { browser.Close (); }
   }
   #endregion
}
