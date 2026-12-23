using System.ComponentModel;
using System.Diagnostics;
using Md2h.Markdown;

namespace Md2h.Site;

/// <summary>The md2h command line. In the engine rather than in src/, so that the tests can run it without starting a process.</summary>
public static class CommandLine {
   const int Done = 0, Failed = 1, BadUsage = 2;

   /// <summary>Does what the arguments say and returns the exit code: 0 for success, 1 for failure, 2 for wrong arguments.</summary>
   /// <param name="open">Shows the finished page; null for the default browser.</param>
   public static int Run (string[] args, TextWriter output, TextWriter error, Action<string>? open = null) {
      if (args.Any (a => a is "-h" or "--help" or "-?" or "/?")) { output.WriteLine (Help); return Done; }
      if (args.Contains ("--version")) { output.WriteLine ($"md2h {Version}"); return Done; }
      if (args.Length == 0) { output.WriteLine (Help); return BadUsage; }

      string? source = null, outputDir = null, title = null;
      bool show = false, strict = false;
      for (int i = 0; i < args.Length; i++) {
         var arg = args[i].Trim ('"'); // Windows leaves a quote behind when a quoted path ends in "\"
         if (arg is "-o" or "--output" or "--title") {
            var value = i + 1 < args.Length ? args[++i].Trim ('"').Trim () : "";
            if (value.Length == 0 || value.StartsWith ('-')) return Wrong ($"{arg} needs {(arg == "--title" ? "a text" : "a folder")} after it.");
            if (arg == "--title") title = value; else outputDir = value;
         } else if (arg == "--open") show = true;
         else if (arg == "--strict") strict = true;
         else if (arg.StartsWith ('-')) return Wrong ($"Unknown option {arg}.");
         else if (arg.Length == 0) return Wrong ("The folder or file name is empty.");
         else if (source is not null) return Wrong ($"Only one folder or file at a time, but there is also {arg}.");
         else source = arg;
      }
      if (source is null) return Wrong ("Which folder or file?");

      try {
         if (Directory.Exists (source)) return ConvertFolder ();
         if (!File.Exists (source)) return Fail ($"{source} does not exist.");
         if (!SiteBuilder.IsMarkdown (source)) return Wrong ($"{source} is not a Markdown file (.md or .markdown).");
         if (strict) return Wrong ("--strict works with a folder, not with a single file.");
         return ConvertFile ();
      } catch (ArgumentException ex) {
         return Wrong (ex.Message);
      } catch (Exception ex) when (SiteBuilder.IsFileError (ex) || ex is Win32Exception) {
         return Fail (ex.Message);
      }

      int ConvertFolder () {
         var site = SiteBuilder.Build (source, output.WriteLine, outputDir, title);
         foreach (var problem in site.Errors) error.WriteLine (problem);
         if (site.HomePage is null)
            return site.Errors.Count > 0 ? Failed : Fail ($"There are no Markdown files (.md or .markdown) in {Path.GetFullPath (source)}.");
         if (site.Warnings.Count > 0) {
            output.WriteLine ($"\nBroken links: {site.Warnings.Count}");
            foreach (var page in site.Warnings.GroupBy (w => w.Page)) {
               output.WriteLine ($"  {page.Key}");
               foreach (var w in page) output.WriteLine ($"    {w.Link} ({w.Reason})");
            }
            output.WriteLine ();
         }
         Finish (site.SourceFiles.Count, site.HomePage);
         return site.Errors.Count > 0 || strict && site.Warnings.Count > 0 ? Failed : Done;
      }

      // One page with everything in it, next to the .md file or in the output folder.
      int ConvertFile () {
         var file = Path.GetFullPath (source);
         var folder = Path.GetDirectoryName (file)!;
         var page = Path.Combine (outputDir is null ? folder : Path.GetFullPath (outputDir), Path.GetFileNameWithoutExtension (file) + ".html");
         if (!SiteBuilder.CanReplace (page)) return Fail ($"{page} already exists and was not made by md2h. Rename or move it first.");
         var text = TextFile.Read (file).Text;
         var missing = new List<string> ();
         var html = MdnToHtml.ToPreviewHtml (text, folder, title ?? SiteBuilder.PageTitle (MarkdownDocument.Parse (text), file), contents: true, missing: missing);
         Directory.CreateDirectory (Path.GetDirectoryName (page)!);
         File.WriteAllText (page, html);
         if (missing.Count > 0) output.WriteLine ("\nPictures not included (not found, not a picture, or over 50 MB):");
         foreach (var picture in missing.Distinct ()) output.WriteLine ("  " + picture);
         Finish (1, page);
         return Done;
      }

      void Finish (int count, string page) {
         output.WriteLine ($"{(count == 1 ? "Made 1 page. To read it" : $"Made {count} pages. To read them")}, open {page}");
         if (show) (open ?? OpenInBrowser) (page);
      }

      int Fail (string message) { error.WriteLine (message); return Failed; }

      int Wrong (string message) { error.WriteLine ($"{message} For help, run: md2h --help"); return BadUsage; }
   }

   static void OpenInBrowser (string page) => Process.Start (new ProcessStartInfo (page) { UseShellExecute = true });

   static string Version => typeof (CommandLine).Assembly.GetName ().Version!.ToString (3);

   static string Help => $"""
      md2h {Version} - turns Markdown files into web pages

        md2h <folder>      makes a website from all Markdown files in the folder and its sub-folders
        md2h <file.md>     makes one page next to the file, with styles and pictures included

      Options:
        -o, --output <folder>   where to put the result (normally ZOut in the folder, or next to the file)
        --title <text>          name of the website or page (normally its first heading)
        --open                  open the result in the browser
        --strict                fail when a link in the website is broken
        --version               show the version
        -h, --help              show this help

      Examples:
        md2h .
        md2h docs -o public --title "My project" --open

      Exit codes: 0 done, 1 failed, 2 wrong arguments.
      """;
}
