using Md2h.Editor;

namespace Md2h.Tests;

/// <summary>Text that was never saved comes back after a crash.</summary>
public sealed class DraftTests : IDisposable {
   readonly string mFolder = Path.Combine (Directory.CreateTempSubdirectory ("md2h-draft").FullName, "drafts");
   public void Dispose () => Directory.Delete (Path.GetDirectoryName (mFolder)!, true);

   static DraftContent Text (string text, DateTime? time = null) => new (text, null, null, time ?? DateTime.Now);
   string[] Files => Directory.GetFiles (mFolder, "*.json");

   [Fact]
   public void ALeftBehindDraftIsFoundWithAllItsText () {
      var text = "# Call\r\n\n“quotes” 日本 \t\0 end";
      using (var draft = Draft.Create (mFolder)) draft.Write (Text (text)); // letting go is all Windows does for a crashed window
      using var found = Assert.Single (Draft.FindLeftBehind (mFolder));
      Assert.Equal (text, found.Content!.Text);
      Assert.Contains ("“Call”", found.Content.Title);
   }

   [Fact]
   public void TheDraftOfARunningWindowIsLeftAlone () {
      using var running = Draft.Create (mFolder);
      running.Write (Text ("still typing"));
      Assert.Empty (Draft.FindLeftBehind (mFolder));
      Assert.Single (Files);
   }

   [Fact]
   public void ADraftOnOfferIsNotOfferedByAnotherWindow () {
      using (var draft = Draft.Create (mFolder)) draft.Write (Text ("a"));
      using (Assert.Single (Draft.FindLeftBehind (mFolder))) Assert.Empty (Draft.FindLeftBehind (mFolder));
      using var again = Assert.Single (Draft.FindLeftBehind (mFolder)); // closed without an answer: still there
   }

   [Fact]
   public void ADeletedDraftIsGoneAndCanBeWrittenAgain () {
      using var draft = Draft.Create (mFolder);
      draft.Write (Text ("one"));
      draft.Delete ();
      Assert.Empty (Files);
      draft.Write (Text ("one"));
      Assert.Single (Files);
   }

   [Fact]
   public void TheNewestTextCounts () {
      using (var draft = Draft.Create (mFolder)) { draft.Write (Text ("one")); draft.Write (Text ("one two")); }
      using var found = Assert.Single (Draft.FindLeftBehind (mFolder));
      Assert.Equal ("one two", found.Content!.Text);
   }

   [Fact]
   public void NewestDraftComesFirst () {
      foreach (var (text, day) in new[] { ("old", 1), ("new", 3), ("middle", 2) })
         using (var draft = Draft.Create (mFolder)) draft.Write (Text (text, new DateTime (2026, 1, day)));
      var found = Draft.FindLeftBehind (mFolder);
      Assert.Equal (["new", "middle", "old"], found.Select (d => d.Content!.Text));
      found.ForEach (d => d.Dispose ());
   }

   [Fact]
   public void NothingIsOfferedForANoteThatHoldsTheTextAlready () { // the editor ended between saving the note and deleting the draft
      var note = Path.Combine (Directory.CreateDirectory (mFolder).FullName, "n.md");
      File.WriteAllText (note, "saved");
      using (var draft = Draft.Create (mFolder)) draft.Write (new ("saved", note, null, DateTime.Now));
      Assert.Empty (Draft.FindLeftBehind (mFolder));
      Assert.Empty (Files);
   }

   [Fact]
   public void DamagedDraftsAreSkippedButKept () {
      Directory.CreateDirectory (mFolder);
      foreach (var (name, text) in new[] { ("a", "{\"Text\":\"cut o"), ("b", ""), ("c", "{}"), ("d", "null") }) File.WriteAllText (Path.Combine (mFolder, name + ".json"), text);
      Assert.Empty (Draft.FindLeftBehind (mFolder));
      Assert.Equal (4, Files.Length);
   }

   [Fact]
   public void ARecoveredDraftKnowsWhetherItsNoteHasChanged () {
      var note = Path.Combine (Directory.CreateDirectory (mFolder).FullName, "n.md");
      File.WriteAllText (note, "one");
      var hash = NoteFile.Open (note).Hash;
      Assert.Equal (DiskState.Same, NoteFile.ForDraft (note, hash).Check ().State);
      Assert.Equal (DiskState.Same, NoteFile.ForDraft (note, hash).Save ("one two").State);
      Assert.Equal (DiskState.Changed, NoteFile.ForDraft (note, hash).Save ("mine").State);
      File.Delete (note);
      Assert.Equal (DiskState.Missing, NoteFile.ForDraft (note, hash).Check ().State);
   }

   [Fact]
   public void NoFolderMeansNoDrafts () => Assert.Empty (Draft.FindLeftBehind (mFolder));
}
