using System.Runtime.Intrinsics.Arm;

namespace Md2h.Html;

public class Html {
   public Html () { }
   #region Properities ----------------------------------------------
   public string? Title { get; set; }

   public Aside Aside { get => mAside; set => mAside = value; }

   /// <summary>When true, Build() inlines CSS and JS and omits the sidebar, producing one self-contained page.</summary>
   public bool Standalone { get; set; }

   // The site layout uses a fixed 120rem body and a wide left padding to leave room for the sidebar;
   // in a standalone page there is no sidebar, so let the content fill the window.
   // Style.css nests every rule inside ":root { }", so these need ":root" too to win on specificity.
   const string PreviewCss = ":root body{width:auto;display:block;} :root main{padding:1.5rem 2rem;}";

   #endregion

   #region Methods --------------------------------------------------
   public string Build () {
      StringBuilder sb = new ();
      sb.AppendLine (
        $"""
             <!DOCTYPE html>
               <html lang="en">
                 <head>
                   <meta charset="UTF-8">
                   <meta name="viewport" content="width=device-width, initial-scale=1">
            <div>
               {(Standalone ? $"<style>{Css.Build ()}\n{PreviewCss}</style>" : OutStyle ())}
            </div>
        """
         );

      sb.AppendLine ($"<title>{Title}</title>");
      sb.AppendLine ($"</head>");
      sb.AppendLine ("<body>");
      if (!Standalone) sb.AppendLine (Aside.Build ());
      sb.AppendLine ("<main>");
      foreach (var body in Bodies) {
         if (body != null) {
            sb.AppendLine (body.Build ());
         }
      }
      sb.AppendLine ("</main>");
      sb.AppendLine (Standalone ? $"<script>{JS.Build ()}</script>" : JavaScriptLink ());
      sb.AppendLine ("</body>");
      sb.AppendLine ("</html>");
      return sb.ToString ();
   }

    string OutStyle () {
      return IsIndex
         ? " <link href=\"ZOut/Res/Style.css\" rel=\"stylesheet\" />"
         : " <link href=\"../Res/Style.css\" rel=\"stylesheet\" />";
   }
   public void AddBody (IBody body) {
      Bodies.Add (body);
   }

   public void AddBody (params IBody[] body) {
      foreach (var b in body) {
         AddBody (b);
      }
   }

   public void Save (string path) {
      File.WriteAllText (path + ".html", Build ());
   }
   #endregion

   #region Implementations ----------------------------------------
   string JavaScriptLink () {
      string codeLink = "https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/prism.min.js";
      string csharpLink = "https://cdnjs.cloudflare.com/ajax/libs/prism/1.29.0/components/prism-csharp.min.js";

      string script = "";
      // script += new Script (codeLink).Build () + "\n";
      // script += new Script (csharpLink).Build ();
      if (IsIndex) script += new Script ("ZOut/Res/JS.js").Build ();
      else script += new Script ("../Res/JS.js").Build ();
      return new Div (script).Build ();
   }
   #endregion

   #region Private fields -------------------------------------------
   List<IBody> Bodies { get; } = [];
   Aside mAside = new (null!);
   public static bool IsIndex;
   #endregion
}

#region Interface ---------------------------------------------------------------------------------
public interface IBody {
   string Build ();

}
#endregion
