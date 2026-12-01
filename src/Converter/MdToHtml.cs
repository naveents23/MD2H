using Md2h.Html;
using System.Text.RegularExpressions;

namespace Md2h {
   #region Class MdnToHtml ------------------------------------------------------------------------
   public class MdnToHtml {
      #region Constuctor --------------------------------------------
      /// <summary>
      /// This constructor method is used  From the command prompt its Enumerate all .md files including sub folder and convert into html file.
      /// Excluding Readme file.
      /// </summary>
      /// <param name="filePath"></param>
      public MdnToHtml (string currentDir) {
         mCurDir = currentDir;
         GetDirTreeView (currentDir);
         OutDir (currentDir);
         var files = GetFileList (currentDir);
         foreach (var file in files) {
            var outPath = Path.Combine (mDestContentDir!, Path.GetFileNameWithoutExtension (file));
            MdParse (file).Save (outPath);
            Console.WriteLine (file + "..................................... Processed");
         }
         Html.Html.IsIndex = true;
         mHtml!.Save (Path.Combine (mCurDir, "Index"));
      }

      // Returns all markdown file path its enumerate all subfolder and ignore Readme.md file 
      private IEnumerable<string> GetFileList (string currentDir) {
         var fileList = Directory.EnumerateFileSystemEntries (currentDir, "*.md", SearchOption.AllDirectories);
         var files = fileList.Where (f => !Path.GetFileName (f).Equals ("Readme.md", StringComparison.OrdinalIgnoreCase)).ToList ();
         // This is text to display in the aside section.
         mAsideText = [.. files.Select (a => Path.GetFileNameWithoutExtension (a))];
         return files;
      }
      #endregion

      #region Methods -----------------------------------------------
      Html.Html MdParse (string mdPath) {
         string title = Path.GetFileNameWithoutExtension (mdPath);
         mHtml = new Html.Html () { Aside = new Aside (mAsideRoot), Title = title };
         mLines = File.ReadAllLines (mdPath);
         var enumerator = mLines.GetEnumerator ();
         while (enumerator.MoveNext ()) {
            Line = enumerator.Current.ToString ()!;
            // break
            if (string.IsNullOrEmpty (Line)) {
               mHtml.AddBody (new Break ()); continue;
            }

            if (!IsBreakLine && IsUnOrderedListItem (Line)) {
               while (IsUnOrderedListItem (Line)) {
                  sb.AppendLine (mL[1..]);
                  if (!enumerator.MoveNext ()) break;
                  Line = enumerator.Current.ToString ()!;
               }
               ProcessUnOrderedListItem (sb.ToString ());
            }

            if (IsBreakLine) {
               mHtml.AddBody (new HorizontalLine ());
               IsBreakLine = false;
               continue;
            }
            if (Line.StartsWith ('#') && ProcessHeading ()) {
               continue;
            } else if (IsCodeBlock (Line)) {
               if (Line.Length > 3) mCodeBlockLanguage = Line[3..]; // Capture code block language for syntax highlighter
               while (enumerator.MoveNext ()) {
                  var current = enumerator.Current.ToString ()?.TrimEnd ()!;
                  if (IsCodeBlock (current)) break;
                  sb.AppendLine (current);
               }
               ProcessCodeBlock (sb.ToString ()); continue;
            } else if (IsBlockQuote (Line)) {
               ProcessBlockQuote (); continue;
            } else if (Line.StartsWith ('|')) {
               var table = Line.Split ('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
               mTD = [.. table];
               while (enumerator.MoveNext ()) {
                  Line = enumerator.Current.ToString ()!;
                  if (!Line.SW ('|')) break;
                  if (Regex.Match (Line, @"^\|(-+)(\|(-+))*\|$").Success) { mTD.Clear (); mTH = table; continue; }
                  var data = Line.Split ('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                  mdata.Add ([.. data]);
               }
               mHtml.AddBody (new Table (mTH, mdata));
               mTH = []; mTD.Clear (); mdata = [];
            } else ProcessParagraph ();
         }
         return mHtml;
      }
      #endregion

      #region Implementation ----------------------------------------
      void ProcessParagraph () {
         if (Regex.IsMatch (Line, mImagePattern)) {
            ProcessImage ();
            return;
         } else if (Regex.IsMatch (Line, mLinkPattern)) {
            Line = Regex.Replace (Line, mLinkPattern, m => Util.Link (m.Groups[1].Value, m.Groups[2].Value));
         }
         mHtml.AddBody (new P (Line));
      }

      private void ProcessImage () {
         Line = Regex.Replace (Line, mImagePattern, m => Util.Image (m.Groups[1].Value, m.Groups[2].Value));
         mHtml.AddBody (new Div (Line));
      }

      private void ProcessCodeBlock (string v) {
         string[] csharp = ["cs", "csharp"];
         string[] angular = ["ts", "ng", "angular", "ang", "typescript"];
         string[] js = ["js", "javascript"];
         string[] html = ["html", "htm"];
         string[] css = ["css"];
         if (mCodeBlockLanguage.ContainsIc (csharp)) {
            string highLightedStr = new CSharpHighLight ().Highlight (v);
            mHtml.AddBody (new CODE (highLightedStr));
         } else if (mCodeBlockLanguage.ContainsIc (angular)) {
            string highLightedNg = new AngularTypeScriptHighlighter ().Highlight (v);
            mHtml.AddBody (new CODE (highLightedNg));
         } else if (mCodeBlockLanguage.ContainsIc (js)) {
            string highLightedJs = new JavaScriptHighLight ().Highlight (v);
            mHtml.AddBody (new CODE (highLightedJs));
         } else if (mCodeBlockLanguage.ContainsIc (html)) {
            string highLightedHtml = new HtmlHighLight ().Highlight (v);
            mHtml.AddBody (new CODE (highLightedHtml));
         } else if (mCodeBlockLanguage.ContainsIc (css)) {
            string highLightedCss = new CssHighLight ().Highlight (v);
            mHtml.AddBody (new CODE (highLightedCss));
         } else mHtml.AddBody (new CODE (Util.Escape (v)));
         sb.Clear ();
         mCodeBlockLanguage = "";
      }

      private void ProcessBlockQuote () => mHtml.AddBody (new BlockQuote (Line[1..]));

      private void ProcessUnOrderedListItem (string str) {
         var ul = new UnOrderedList () { };
         foreach (var lit in str.Split ("\r\n")[..^1]) {
            ul.AddListItem (lit);
         }
         sb.Clear ();
         mHtml.AddBody (ul);
      }

      // Adds a heading (# to ######) for the current line. Returns false when the line is not a valid heading.
      private bool ProcessHeading () {
         int level = 0;
         while (level < Line.Length && Line[level] == '#') level++;
         if (level > 6) return false;
         var text = Line[level..].Trim ();
         if (text.Length == 0) return false;
         mHtml.AddBody (new Heading (level, text));
         return true;
      }

      public static IEnumerable<string> GetFileName (IEnumerable<string> fileList) => fileList.Select (file => Path.GetFullPath (file));
      static bool IsCodeBlock (string line) => line.SW ("```") || line.SW ("~~~");
      static bool IsUnOrderedListItem (string line) => line.StartsWith ('*') || line.StartsWith ('-');
      static bool IsHorizontalRule (string line) => line.SW ("___") || line.SW ("***") || line.SW ("---");
      static bool IsBlockQuote (string line) => line.SW (">");


      // Prepare Output Directory and add resource to it like image,css,js files.
      void OutDir (string currentDir) {
         var imgDir = Directory.CreateDirectory (Path.Combine (currentDir, "ZOut", "Img"));
         var contentDir = Directory.CreateDirectory (Path.Combine (currentDir, "ZOut", "Content"));
         var resDir = Directory.CreateDirectory (Path.Combine (currentDir, "ZOut", "Res"));

         File.WriteAllText (Path.Combine (resDir.FullName, "Style.css"), Css.Build ());
         File.WriteAllText (Path.Combine (resDir.FullName, "JS.js"), JS.Build ());
         mDestContentDir = contentDir.FullName;

         string[] imgExt = [".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp", ".bmp", ".ico"];
         var imgList = Directory.EnumerateFiles (currentDir, "*", SearchOption.AllDirectories)
            .Where (f => imgExt.Contains (Path.GetExtension (f), StringComparer.OrdinalIgnoreCase)
                         && !f.StartsWith (imgDir.FullName, StringComparison.OrdinalIgnoreCase));
         foreach (var img in imgList) {
            var name = Path.GetFileName (img);
            var destPath = Path.Combine (imgDir.FullName, name);
            if (!File.Exists (destPath)) {
               File.Copy (Path.GetFullPath (img), destPath);
            }
         }
      }

      // Construct a tree view with given folder its enumerate all folder and files form a tree view later use we display it in aside only one level of tree
      void GetDirTreeView (string currentDir) {
         DirectoryInfo dirInfo = new (currentDir);
         var directories = dirInfo.EnumerateDirectories ();
         var root = new Node () { DName = "root", Child = [] };
         HashSet<string> outDir = [".git", "Content", "Res", "Img", "ZOut"];
         foreach (var dir in directories) {
            if (outDir.Contains (dir.Name)) continue;
            var node = new Node { DName = dir.Name, IsFolder = true, Child = [] };
            root.Child.Add (node);
            // Only markdown files become pages, so only they get a link in the aside.
            var dirFiles = dir.GetFiles ("*.md")
               .Where (f => !f.Name.Equals ("Readme.md", StringComparison.OrdinalIgnoreCase));
            foreach (var file in dirFiles) {
               node.Child!.Add (new Node { DName = Path.GetFileNameWithoutExtension (file.FullName), Child = [] });
            }
         }
         mAsideRoot = root;
      }
      #endregion

      #region Properties --------------------------------------------
      public string Line {
         get => mL;
         set {
            var rawTxt = value.TrimEnd ();
            if (Regex.IsMatch (rawTxt, mBreak)) {
               mL = "";
               IsBreakLine = true;
               return;
            }
            // Groups[n].Value is "" (never null) when that alternative did not match, so pick the group that succeeded.
            rawTxt = Regex.Replace (rawTxt, mBoldPattern, m => Util.Bold (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
            rawTxt = Regex.Replace (rawTxt, mItalicPattern, m => Util.Italic (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
            mL = rawTxt;
         }
      }
      readonly string mBreak = @"^(_+|-+|\*+)$";
      // Emphasis must hug its text (no space just inside the markers). Underscores must also not be inside a word,
      // so snake_case names, file paths and URLs are left alone.
      readonly string mBoldPattern = @"\*\*(?!\s)(.+?)(?<!\s)\*\*|(?<!\w)__(?!\s)(.+?)(?<!\s)__(?!\w)";
      readonly string mItalicPattern = @"\*(?![\s*])(.+?)(?<![\s*])\*|(?<!\w)_(?![\s_])(.+?)(?<![\s_])_(?!\w)";
      readonly string mLinkPattern = @"\[(.*?)\]\((.*?)\)";
      readonly string mImagePattern = @"!\[(.*?)\]\((.*?)\)";
      #endregion

      #region Private Variables -------------------------------------
      string[] mLines = [];
      string mL = "";
      bool IsBreakLine = false;
      readonly StringBuilder sb = new ();
      Html.Html mHtml;
      List<string> mTD;
      List<List<string>> mdata = [];
      string[] mTH;
      string mDestContentDir; // Destination Content Directory
      IEnumerable<string> mAsideText; // Aside Links
      string mCurDir; // Current Directory
      Node mAsideRoot;
      string mCodeBlockLanguage = "";
      #endregion
   }

   #region Class Node -----------------------------------------------------------------------------
   public class Node {
      public required string DName { get; set; } // Display name
      public bool IsFolder;
      public List<Node?>? Child;
   }
   #endregion

   #endregion
}
