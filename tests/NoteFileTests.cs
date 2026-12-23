using System.Text;
using Md2h.Editor;

namespace Md2h.Tests;

/// <summary>Saving a note without overwriting what another program wrote to it.</summary>
public sealed class NoteFileTests : IDisposable {
   readonly string mFolder = Directory.CreateTempSubdirectory ("md2h-note").FullName;
   public void Dispose () => Directory.Delete (mFolder, true);

   string Note (string text = "# Plan\nline A\n") {
      var path = Path.Combine (mFolder, "plan.md");
      File.WriteAllText (path, text);
      return path;
   }

   // Another program's change, with a date that is certain to differ.
   static void ChangeOutside (string path, string text) {
      File.WriteAllText (path, text);
      File.SetLastWriteTimeUtc (path, DateTime.UtcNow.AddMinutes (5));
   }

   #region Saving ---------------------------------------------------
   [Fact]
   public void SavesAndGoesOnFromTheNewText () {
      var path = Note ();
      var (state, saved) = NoteFile.Open (path).Save ("one");
      Assert.Equal (DiskState.Same, state);
      Assert.Equal ("one", File.ReadAllText (path));
      Assert.Equal (DiskState.Same, saved.Check ().State);
      (state, _) = saved.Save ("a longer text than before");
      Assert.Equal (DiskState.Same, state);
      Assert.Equal ("a longer text than before", File.ReadAllText (path));
   }

   [Fact]
   public void DoesNotOverwriteAChangeFromOutside () { // used to replace a colleague's paragraph 1.5 seconds after the next key
      var path = Note ();
      var file = NoteFile.Open (path);
      ChangeOutside (path, "# Plan\nline A\nCOLLEAGUE'S PARAGRAPH\n");
      var (state, disk) = file.Save ("# Plan\nline A\nx");
      Assert.Equal (DiskState.Changed, state);
      Assert.Equal ("# Plan\nline A\nCOLLEAGUE'S PARAGRAPH\n", disk.Text);
      Assert.Equal (disk.Text, File.ReadAllText (path));
   }

   [Fact]
   public void ComparesTheContentAndNotOnlyDateAndSize () {
      var path = Note ("aaaa");
      var time = File.GetLastWriteTimeUtc (path);
      var file = NoteFile.Open (path);
      File.WriteAllText (path, "bbbb");
      File.SetLastWriteTimeUtc (path, time);
      Assert.Equal (DiskState.Changed, file.Save ("mine").State);
      Assert.Equal ("bbbb", File.ReadAllText (path));
   }

   [Fact]
   public void OverwritesWhenAskedTo () {
      var path = Note ();
      var file = NoteFile.Open (path);
      ChangeOutside (path, "theirs, and a good deal longer than mine");
      Assert.Equal (DiskState.Same, file.Save ("mine", overwrite: true).State);
      Assert.Equal ("mine", File.ReadAllText (path));
   }

   [Fact]
   public void SameChangeOnBothSidesIsNoConflict () {
      var path = Note ();
      var file = NoteFile.Open (path);
      ChangeOutside (path, "both");
      Assert.Equal (DiskState.Same, file.Save ("both").State);
   }

   [Fact]
   public void DoesNotBringBackADeletedFileByItself () {
      var path = Note ();
      var file = NoteFile.Open (path);
      File.Move (path, path + ".renamed");
      Assert.Equal (DiskState.Missing, file.Save ("mine").State);
      Assert.False (File.Exists (path));
      Assert.Equal (DiskState.Same, file.Save ("mine", overwrite: true).State);
      Assert.Equal ("mine", File.ReadAllText (path));
   }

   [Fact]
   public void AMissingFolderIsAnErrorOnlyWhenTheFileHasToBeMade () {
      var folder = Directory.CreateDirectory (Path.Combine (mFolder, "sub")).FullName;
      var path = Path.Combine (folder, "n.md");
      File.WriteAllText (path, "x");
      var file = NoteFile.Open (path);
      Directory.Delete (folder, true);
      Assert.Equal (DiskState.Missing, file.Save ("mine").State);
      Assert.Throws<DirectoryNotFoundException> (() => file.Save ("mine", overwrite: true));
   }

   [Fact]
   public void ALockedFileIsTriedAgainLater () {
      var path = Note ();
      var file = NoteFile.Open (path);
      using (new FileStream (path, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Equal (DiskState.Busy, file.Save ("mine").State);
      Assert.Equal ("# Plan\nline A\n", File.ReadAllText (path));
      Assert.Equal (DiskState.Same, file.Save ("mine").State);
   }

   [Fact]
   public void AReadOnlyFileIsAnError () {
      var path = Note ();
      var file = NoteFile.Open (path);
      File.SetAttributes (path, FileAttributes.ReadOnly);
      try { Assert.Throws<UnauthorizedAccessException> (() => file.Save ("mine")); } finally { File.SetAttributes (path, FileAttributes.Normal); }
   }
   #endregion

   #region Checking -------------------------------------------------
   [Fact]
   public void NoticesAChange () {
      var path = Note ();
      var file = NoteFile.Open (path);
      Assert.Equal (DiskState.Same, file.Check ().State);
      ChangeOutside (path, "theirs");
      var (state, disk) = file.Check ();
      Assert.Equal (DiskState.Changed, state);
      Assert.Equal ("theirs", disk.Text);
      Assert.Equal (DiskState.Same, disk.Check ().State);
   }

   [Fact]
   public void ANewDateAloneIsNoChange () { // sync tools touch files without changing them
      var path = Note ();
      var file = NoteFile.Open (path);
      File.SetLastWriteTimeUtc (path, DateTime.UtcNow.AddHours (1));
      Assert.Equal (DiskState.Same, file.Check ().State);
   }

   [Fact]
   public void NoticesADeletedFileAndItsReturn () {
      var path = Note ();
      var file = NoteFile.Open (path);
      File.Move (path, path + ".x");
      Assert.Equal (DiskState.Missing, file.Check ().State);
      File.Move (path + ".x", path);
      Assert.Equal (DiskState.Same, file.Check ().State);
   }

   [Fact]
   public async Task AFileThatIsReplacedInAMomentIsNotMissing () { // many programs save by deleting the old file and renaming a new one
      var path = Note ();
      var file = NoteFile.Open (path);
      File.Delete (path);
      var other = Task.Run (async () => { await Task.Delay (50); ChangeOutside (path, "theirs"); });
      Assert.Equal (DiskState.Changed, file.Check ().State);
      await other;
   }

   [Fact]
   public void DoesNotReadAFileThatIsStillBeingWritten () {
      var path = Note ();
      var file = NoteFile.Open (path);
      using (var other = new FileStream (path, FileMode.Create, FileAccess.Write, FileShare.Read)) {
         other.Write ("half"u8);
         other.Flush ();
         Assert.Equal (DiskState.Busy, file.Check ().State);
      }
      Assert.Equal (DiskState.Changed, file.Check ().State);
   }
   #endregion

   #region Text format ----------------------------------------------
   public static TheoryData<string, string> StoredBytes => new () { // before and after adding an "x" in front
      { "EFBBBF" + "C3A90D0A" + "620A", "EFBBBF" + "78C3A90D0A" + "620A" }, // UTF-8 with a byte order mark, both kinds of line ending
      { "C3A90D0A", "78C3A90D0A" },                                         // UTF-8
      { "FFFE" + "E9000A00", "FFFE" + "7800E9000A00" },                     // UTF-16
   };

   [Theory]
   [MemberData (nameof (StoredBytes))]
   public void KeepsEncodingByteOrderMarkAndLineEndings (string before, string after) {
      var path = Path.Combine (mFolder, "n.md");
      File.WriteAllBytes (path, Convert.FromHexString (before));
      var file = NoteFile.Open (path);
      file.Save ("x" + file.Text);
      Assert.Equal (after, Convert.ToHexString (File.ReadAllBytes (path)));
   }

   [Fact]
   public void KeepsTheWindowsCodePageUntilTheTextNoLongerFits () {
      var path = Path.Combine (mFolder, "old.txt");
      File.WriteAllBytes (path, [(byte)'C', (byte)'a', (byte)'f', 0xE9]); // used to come back as "Caf�", for good
      var file = NoteFile.Open (path);
      var (_, saved) = file.Save (file.Text + "!");
      Assert.Equal ([(byte)'C', (byte)'a', (byte)'f', 0xE9, (byte)'!'], File.ReadAllBytes (path));
      Assert.Equal (file.CodePage, saved.CodePage);
      (_, var wider) = saved.Save (saved.Text + " \u65E5\u672C");
      Assert.Equal (65001, wider.CodePage);
      Assert.Equal (saved.Text + " \u65E5\u672C", File.ReadAllText (path));
   }

   [Fact]
   public void SaveAsKeepsTheFormatOfTheOldFile () {
      var path = Path.Combine (mFolder, "u.md");
      File.WriteAllText (path, "a", Encoding.Unicode);
      var copy = NoteFile.New (Path.Combine (mFolder, "copy.md"), NoteFile.Open (path));
      copy.Save ("b", overwrite: true);
      Assert.Equal (Encoding.Unicode.GetPreamble ().Concat (Encoding.Unicode.GetBytes ("b")), File.ReadAllBytes (copy.Path));
   }
   #endregion

   #region Helpers --------------------------------------------------
   [Fact]
   public void CopiesGetAFreeName () {
      var file = NoteFile.Open (Note ());
      Assert.Equal (Path.Combine (mFolder, "plan (my version).md"), file.CopyPath ());
      File.WriteAllText (file.CopyPath (), "");
      Assert.Equal (Path.Combine (mFolder, "plan (my version 2).md"), file.CopyPath ());
   }

   [Theory]
   [InlineData ("abc", "abc", 3, 0, "")]
   [InlineData ("one two three", "one 2 three", 4, 3, "2")]
   [InlineData ("aa", "aaa", 2, 0, "a")]
   [InlineData ("aaa", "aa", 2, 1, "")]
   [InlineData ("", "new", 0, 0, "new")]
   [InlineData ("a\r\nb", "a\nb", 1, 1, "")]
   public void FindsTheDifference (string from, string to, int start, int length, string text) {
      Assert.Equal ((start, length, text), NoteFile.Difference (from, to));
      Assert.Equal (to, from.Remove (start, length).Insert (start, text));
   }
   #endregion
}
