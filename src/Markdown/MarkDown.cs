namespace Md2h.Markdown;

// class which is used  to create mark down object from mark down string
public class MarkDown {
   public MarkDown () { }

   public void AddMarkDownObject (IMarkDown markDownObject) {
      MarkDownObjects.Add (markDownObject);
   }

   public string ConvertToText () {
      StringBuilder sb = new StringBuilder ();
      foreach (var mdObj in MarkDownObjects) {
         sb.AppendLine (mdObj.ToString ());
      }
      return sb.ToString ();
   }

   List<IMarkDown> MarkDownObjects { get; set; } = [];

}

#region Heading class -----------------------------------------------------------------------------
public class Heading : IMarkDown {
   // Constructor
   public Heading (string content, EHeadingLevel eHeadingLevel) {
      Content = content;
      HeadingLevel = eHeadingLevel;
   }

   // Overrides
   public override string ToString () {
      return $"{HeadingLevelConverter (HeadingLevel)} {Content}";
   }

   // Properties 
   public string Content { get; set; }
   public EHeadingLevel HeadingLevel { get; set; }

   // Helper ..............................................
   string HeadingLevelConverter (EHeadingLevel level) {
      return level switch {
         EHeadingLevel.H1 => "#",
         EHeadingLevel.H2 => "##",
         EHeadingLevel.H3 => "###",
         EHeadingLevel.H4 => "####",
         EHeadingLevel.H5 => "#####",
         EHeadingLevel.H6 => "######",
         _ => throw new ArgumentOutOfRangeException (nameof (level), $"Not expected heading level value: {level}"),
      };
   }
}
#endregion


public enum EHeadingLevel {
   H1 = 1,
   H2 = 2,
   H3 = 3,
   H4 = 4,
   H5 = 5,
   H6 = 6
}

public interface IMarkDown {
   public string Content { get; set; }
}