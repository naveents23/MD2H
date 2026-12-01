namespace Md2h.Html;

/// <summary>The sidebar: one collapsible group per sub-folder, listing that folder's pages.</summary>
public class Aside (Node root) {
   public string Build (bool isIndex) {
      var sb = new StringBuilder ();
      foreach (var folder in root.Child ?? []) {
         if (folder is null) continue;
         sb.AppendLine ($"<details>\n<summary>{HtmlRenderer.Escape (folder.DName)}</summary>");
         sb.AppendLine ("<ul>");
         foreach (var page in folder.Child ?? []) {
            if (page is null) continue;
            // Index.html sits in the site root; content pages sit next to each other in ZOut/Content.
            var href = (isIndex ? "ZOut/Content/" : "") + page.DName + ".html";
            sb.AppendLine ($"<li><a href=\"{HtmlRenderer.Escape (href)}\">{HtmlRenderer.Escape (page.DName)}</a></li>");
         }
         sb.AppendLine ("</ul>\n</details>");
      }
      return $"<aside>\n<nav aria-label=\"Contents\">\n{sb}</nav>\n</aside>";
   }
}
