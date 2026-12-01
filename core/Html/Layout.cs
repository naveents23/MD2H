namespace Md2h.Html;

/// <summary>A complete HTML page: head, optional sidebar, the rendered Markdown in &lt;main&gt;, and the page script.</summary>
public class HtmlPage {
   #region Properties -----------------------------------------------
   public string? Title { get; set; }

   /// <summary>The rendered Markdown (from <see cref="HtmlRenderer"/>).</summary>
   public string Content { get; set; } = "";

   /// <summary>Sidebar listing the site's pages; null for no sidebar.</summary>
   public Aside? Aside { get; set; }

   /// <summary>True for Index.html in the site root: links to styles, scripts and pages then start with ZOut/.</summary>
   public bool IsIndex { get; set; }

   /// <summary>When true, CSS and JS are inlined and the sidebar is omitted, producing one self-contained page.</summary>
   public bool Standalone { get; set; }
   #endregion

   #region Methods --------------------------------------------------
   public string Build () {
      var sb = new StringBuilder ();
      sb.AppendLine ("<!DOCTYPE html>");
      sb.AppendLine ("<html lang=\"en\">");
      sb.AppendLine ("<head>");
      sb.AppendLine ("<meta charset=\"UTF-8\">");
      sb.AppendLine ("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
      sb.AppendLine ($"<title>{HtmlRenderer.Escape (Title ?? "")}</title>");
      sb.AppendLine (Standalone ? $"<style>{Css.Build ()}\n{StandaloneCss}</style>" : $"<link href=\"{ResPath}Style.css\" rel=\"stylesheet\">");
      sb.AppendLine ("</head>");
      sb.AppendLine ("<body>");
      if (!Standalone && Aside is not null) sb.AppendLine (Aside.Build (IsIndex));
      sb.AppendLine ("<main>");
      sb.Append (Content);
      sb.AppendLine ("</main>");
      sb.AppendLine (Standalone ? $"<script>{JS.Build ()}</script>" : $"<script src=\"{ResPath}JS.js\"></script>");
      sb.AppendLine ("</body>");
      sb.AppendLine ("</html>");
      return sb.ToString ();
   }

   public void Save (string pathWithoutExtension) => File.WriteAllText (pathWithoutExtension + ".html", Build ());
   #endregion

   #region Implementation -------------------------------------------
   string ResPath => IsIndex ? "ZOut/Res/" : "../Res/";

   // The site layout uses a fixed-width body and a wide left padding to leave room for the sidebar;
   // a standalone page has no sidebar, so let the content fill the window.
   // Style.css nests every rule inside ":root { }", so these need ":root" too to win on specificity.
   const string StandaloneCss = ":root body{width:auto;display:block;} :root main{padding:1.5rem 2rem;}";
   #endregion
}
