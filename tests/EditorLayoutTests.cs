using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace Md2h.Tests;

/// <summary>Checks on the editor window's XAML that need no WPF.</summary>
public class EditorLayoutTests {
   static string Folder ([CallerFilePath] string path = "") => Path.GetDirectoryName (path)!;
   static readonly XDocument Window = XDocument.Load (Path.Combine (Folder (), "..", "editor", "MainWindow.xaml"));
   static XElement Named (string name) => Window.Descendants ().Single (e => (string?)e.Attribute (XName.Get ("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == name);

   // A merge once wrapped the divider and preview in an extra grid in the editor's column, so the preview covered the text.
   [Fact]
   public void WritingAreaDividerAndPreviewSitInTheirOwnColumns () {
      var xaml = XDocument.Load (Path.Combine (Folder (), "..", "editor", "MainWindow.xaml"));
      XName name = XName.Get ("Name", "http://schemas.microsoft.com/winfx/2006/xaml");
      XElement Find (string n) => xaml.Descendants ().Single (e => (string?)e.Attribute (name) == n);
      var (editor, divider, preview) = (Find ("EditorPanel"), Find ("PreviewSplitter"), Find ("PreviewPanel"));
      Assert.Same (editor.Parent, divider.Parent);
      Assert.Same (editor.Parent, preview.Parent);
      Assert.Equal (["2", "3", "4"], new[] { editor, divider, preview }.Select (e => (string?)e.Attribute ("Grid.Column")));
   }

   // The find and replace bar must not cover the text, nor the Ctrl+F box that shows inside the text editor.
   [Fact]
   public void FindBarHasItsOwnRowAboveTheText () {
      var panel = Named ("EditorPanel");
      Assert.Equal (["Auto", "*"], panel.Descendants ().Where (e => e.Name.LocalName == "RowDefinition").Take (2).Select (e => (string?)e.Attribute ("Height")));
      Assert.Same (panel, Named ("FindBar").Parent);
      Assert.Null (Named ("FindBar").Attribute ("Grid.Row"));
      Assert.Equal ("1", (string?)Named ("Editor").Attribute ("Grid.Row"));
   }

   [Fact]
   public void FindBarControlsHaveNames () {
      var controls = Named ("FindBar").Descendants ().Where (e => e.Name.LocalName is "TextBox" or "Button" or "CheckBox").ToList ();
      Assert.Equal (7, controls.Count);
      Assert.All (controls, c => Assert.Matches ("[A-Za-z]", (string?)c.Attribute ("AutomationProperties.Name") ?? (string?)c.Attribute ("Content")));
   }

   // A command that is used but not bound shows up as a menu entry that is always grey.
   [Fact]
   public void EveryCommandInTheWindowIsBound () {
      var bound = Window.Descendants ().Where (e => e.Name.LocalName == "CommandBinding").Select (e => (string?)e.Attribute ("Command")).ToHashSet ();
      string[] ofTheEditor = ["Undo", "Redo", "Cut", "Copy", "Paste", "SelectAll", "Find"];
      var used = Window.Descendants ().Where (e => e.Name.LocalName is "MenuItem" or "Button" or "KeyBinding").Select (e => (string?)e.Attribute ("Command")).OfType<string> ().ToHashSet ();
      Assert.Empty (used.Except (bound).Except (ofTheEditor));
      Assert.Contains ("Replace", used);
      Assert.Contains ("local:MainWindow.SavePdfCommand", used);
   }

   [Fact]
   public void RightClickMenuHasTheUsualCommands () {
      var menu = Named ("Editor").Descendants ().Single (e => e.Name.LocalName == "ContextMenu");
      var items = menu.Elements ().Where (e => e.Name.LocalName == "MenuItem").Select (e => ((string?)e.Attribute ("Command"))!.Replace ("local:MainWindow.", "") + (string?)e.Attribute ("CommandParameter"));
      Assert.Equal (["Cut", "Copy", "Paste", "SelectAll", "BoldCommand", "ItalicCommand", "LinkCommand", "HeadingCommand1", "HeadingCommand2", "HeadingCommand3"], items);
   }
}
