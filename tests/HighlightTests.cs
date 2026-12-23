using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Md2h.Html;

namespace Md2h.Tests;

/// <summary>Colours in code blocks. Tokens are written as «class:text»; plain text and punctuation are left bare.</summary>
public class HighlightTests {
   #region Helpers --------------------------------------------------
   // The content of <code> for a block of code in the given language.
   static string Highlight (string language, string code) {
      var html = HtmlRenderer.Render ($"~~~~~~~~{language}\n{code}\n~~~~~~~~");
      int start = html.IndexOf ('>', html.IndexOf ("<code")) + 1;
      return html[start..html.LastIndexOf ("</code>")];
   }

   static string Tokens (string language, string code) {
      var html = Regex.Replace (Highlight (language, code), "<span class=\"(?:pln|pun)\">([^<]*)</span>", "$1");
      return WebUtility.HtmlDecode (Regex.Replace (html, "<span class=\"(\\w+)\">([^<]*)</span>", "\u00AB$1:$2\u00BB"));
   }

   static string WithoutSpans (string html) => WebUtility.HtmlDecode (Regex.Replace (html, "<span class=\"\\w+\">|</span>", ""));

   static readonly string[] Languages = ["cs", "js", "ts", "css", "html", "json", "powershell", "bash", "sql", "yaml", "python", "diff"];
   #endregion

   #region C#, JavaScript, TypeScript -------------------------------
   [Theory]
   [InlineData ("s.Replace (\"\\\"\", \"'\");\nint n;", "s.Replace («str:\"\\\"\"», «str:\"'\"»);\n«type:int» n;")] // used to colour the next lines
   [InlineData ("x = \"open;\nint n;", "x = «str:\"open;»\n«type:int» n;")]
   [InlineData ("@\"C:\\\" + @\"a \"\"b\"\"\" + $@\"{x}\\\"", "«str:@\"C:\\\"» + «str:@\"a \"\"b\"\"\"» + «str:$@\"{x}\\\"»")]
   [InlineData ("\"\"\"{\"a\": \"b\"}\"\"\"; int n;", "«str:\"\"\"{\"a\": \"b\"}\"\"\"»; «type:int» n;")]
   [InlineData ("$\"{Join (\", \", xs)} {{x}}\" + 1", "«str:$\"{Join (\", \", xs)} {{x}}\"» + «num:1»")]
   [InlineData ("'\"' + '\\'' + '\\u00e4'", "«str:'\"'» + «str:'\\''» + «str:'\\u00e4'»")]
   [InlineData ("0xFF 1_000L 2.0f 0b1010 1e-5", "«num:0xFF» «num:1_000L» «num:2.0f» «num:0b1010» «num:1e-5»")]
   [InlineData ("public override string Name { get; init; }", "«kw:public» «kw:override» «type:string» Name { «kw:get»; «kw:init»; }")]
   [InlineData ("x is not null", "x «kw:is» «kw:not» «kw:null»")]
   public void CSharp (string code, string tokens) => Assert.Equal (tokens, Tokens ("cs", code));

   [Theory]
   [InlineData ("s.replace(/\"/g, '');\nlet n;", "s.replace(/\"/g, «str:''»);\n«kw:let» n;")] // used to colour the next lines
   [InlineData ("/^https?:\\/\\//.test(s); return x;", "/^https?:\\/\\//.test(s); «kw:return» x;")]
   [InlineData ("return /[/'\"]/.test(s) ? 'a' : 1;", "«kw:return» /[/'\"]/.test(s) ? «str:'a'» : «num:1»;")]
   [InlineData ("a / b / c; // d / e", "a / b / c; «cm:// d / e»")]
   [InlineData ("<p>Don't panic</p>;\nlet n;", "<p>Don't panic</p>;\n«kw:let» n;")]
   [InlineData ("'it\\'s' + \"a\\\"b\"", "«str:'it\\'s'» + «str:\"a\\\"b\"»")]
   [InlineData ("`a\n${b}`; let n;", "«tmpl:`a\n${b}`»; «kw:let» n;")]
   [InlineData ("let a = 1; // c   ", "«kw:let» a = «num:1»; «cm:// c   »")] // TypeScript used to drop the last spaces
   public void JavaScriptAndTypeScript (string code, string tokens) {
      foreach (var language in new[] { "js", "cjs", "ts", "tsx" }) Assert.Equal (tokens, Tokens (language, code));
   }
   #endregion

   #region Markup ---------------------------------------------------
   [Theory]
   [InlineData ("<a class=\"btn\" href='x' hidden>Don't</a>", "<«kw:a» «type:class»=«str:\"btn\"» «type:href»=«str:'x'» «type:hidden»>Don't</«kw:a»>")]
   [InlineData ("<?xml version=\"1.0\"?>\n<x:Grid Row=\"0\" />", "<?«kw:xml» «type:version»=«str:\"1.0\"»?>\n<«kw:x:Grid» «type:Row»=«str:\"0\"» />")]
   [InlineData ("<img src=a/b.png><br/>&amp;", "<«kw:img» «type:src»=«str:a/b.png»><«kw:br»/>«num:&amp;»")]
   [InlineData ("<!-- <b> \"x\" --> a < b", "«cm:<!-- <b> \"x\" -->» a < b")]
   [InlineData ("<![CDATA[<a b=\"c\">]]>", "<![CDATA[<a b=\"c\">]]>")]
   public void Html (string code, string tokens) {
      foreach (var language in new[] { "html", "xml", "xaml", "svg", "csproj", "cshtml" }) Assert.Equal (tokens, Tokens (language, code));
   }

   [Fact]
   public void ScriptAndStyleInHtml () => Assert.Equal (
      "<«kw:script»>«kw:if» (a<b) x = «str:'y'»;</«kw:script»><«kw:style»>a { «kw:color»: red }</«kw:style»>",
      Tokens ("html", "<script>if (a<b) x = 'y';</script><style>a { color: red }</style>"));

   [Fact]
   public void AnEmptyScriptEndsWhereItEnds () => Assert.Equal ( // everything up to the next script used to get the colours of JavaScript
      "<«kw:script» «type:src»=«str:\"a.js\"»></«kw:script»><«kw:p»>it's if</«kw:p»><«kw:script»>«kw:if» (a) b;</«kw:script»>",
      Tokens ("html", "<script src=\"a.js\"></script><p>it's if</p><script>if (a) b;</script>"));

   [Fact]
   public void AStyleInXamlIsNotCss () => Assert.Equal (
      "<«kw:Style»><«kw:Setter» «type:Property»=«str:\"Margin\"» «type:Value»=«str:\"4\"» /></«kw:Style»>",
      Tokens ("xaml", "<Style><Setter Property=\"Margin\" Value=\"4\" /></Style>"));
   #endregion

   #region Other languages ------------------------------------------
   [Theory]
   [InlineData ("json", "{ \"a\": \"b\\\"c\", \"n\": [-1.5e3, true, null] }", "{ «type:\"a\"»: «str:\"b\\\"c\"», «type:\"n\"»: [«num:-1.5e3», «kw:true», «kw:null»] }")]
   [InlineData ("jsonc", "// it's\n{ \"u\": \"http://x\" } /* c */", "«cm:// it's»\n{ «type:\"u\"»: «str:\"http://x\"» } «cm:/* c */»")]
   [InlineData ("powershell", "Get-Item $env:X -Force # it's", "«dec:Get-Item» «type:$env:X» -Force «cm:# it's»")]
   [InlineData ("ps1", "if ($a -eq 10MB) { \"x `\"$b`\" y\" + 'it''s' }", "«kw:if» («type:$a» «kw:-eq» «num:10MB») { «str:\"x `\"$b`\" y\"» + «str:'it''s'» }")]
   [InlineData ("pwsh", "$s = @\"\ndon't \"x\"\n\"@; return $true", "«type:$s» = «str:@\"\ndon't \"x\"\n\"@»; «kw:return» «kw:$true»")]
   [InlineData ("powershell", "irm https://x.com/a#b --if", "irm https://x.com/a#b --if")]
   [InlineData ("bash", "cd /tmp && echo \"$X\" # it's", "«dec:cd» /tmp && «dec:echo» «str:\"$X\"» «cm:# it's»")]
   [InlineData ("sh", "for f in *; do curl http://x/#a ${f#b} $#; done", "«kw:for» f «kw:in» *; «kw:do» curl http://x/#a «type:${f#b}» «type:$#»; «kw:done»")]
   [InlineData ("shell", "echo wait for it if 'a' don't\nexit 1", "«dec:echo» wait for it if «str:'a'» don't\n«kw:exit» «num:1»")]
   [InlineData ("console", "$ cd app\ncan't find it\n$ npm i", "$ «dec:cd» app\ncan't find it\n$ npm i")]
   [InlineData ("sql", "select t.Date, [Order] from x where n = N'it''s' -- it's", "«kw:select» t.Date, [Order] «kw:from» x «kw:where» n = «str:N'it''s'» «cm:-- it's»")]
   [InlineData ("sql", "CREATE TABLE x (id INT, n DECIMAL(9))", "«kw:CREATE» «kw:TABLE» x (id «type:INT», n «type:DECIMAL»(«num:9»))")]
   [InlineData ("yaml", "a: don't\nb: true # it's\n- c: \"x: \\\"y\\\"\"", "«type:a»: don't\n«type:b»: «kw:true» «cm:# it's»\n- «type:c»: «str:\"x: \\\"y\\\"\"»")]
   [InlineData ("yml", "u: http://x/#a\nv: [1, 'z']\nd: 2024-01-01", "«type:u»: http://x/#a\n«type:v»: [«num:1», «str:'z'»]\n«type:d»: 2024-01-01")]
   [InlineData ("python", "@app.get\ndef f(x: int = 0xFF): # it's", "«dec:@app.get»\n«kw:def» f(x: «type:int» = «num:0xFF»): «cm:# it's»")]
   [InlineData ("py", "s = f\"a\\\"b\" + '''it's\n''' + x.set(None)", "s = «str:f\"a\\\"b\"» + «str:'''it's\n'''» + x.set(«kw:None»)")]
   [InlineData ("diff", "--- a/x\n+++ b/x\n@@ -1 +1 @@\n same\n-old\n+new\n--- comment", "«cm:--- a/x\n+++ b/x»\n«dec:@@ -1 +1 @@»\n same\n«del:-old»\n«ins:+new»\n«del:--- comment»")]
   [InlineData ("patch", "+<b>", "«ins:+<b>»")]
   [InlineData ("java", "int n = 1;", "int n = 1;")]
   public void OtherLanguages (string language, string code, string tokens) => Assert.Equal (tokens, Tokens (language, code));
   #endregion

   #region Every language -------------------------------------------
   // Without the colours, the code must be exactly what was written, however broken it is.
   [Fact]
   public void ColoursNeverChangeTheCode () {
      string[] parts = ["\"", "'", "`", "\\", "<", ">", "/", "*", "#", "$", "{", "}", "[", "]", "(", ")", "@", "-", "+", "=", ":", ";", "&", "&amp;", ",", ".",
         " ", "  ", "\n", "\n", "a\tb", "a", "if", "in", "int", "x1", "0", "1.5", "true", "\"\"\"", "'''", "<!--", "-->", "<a ", "</a>", "<script>", "</script>", "/*", "*/", "//", "--", "<#", "#>", "@\"\n", "\n\"@", "${", "$\"", "\u00E9", "\u20AC"];
      var rnd = new Random (4711);
      foreach (var language in Languages) {
         for (int n = 0; n < 1500; n++) {
            var code = string.Concat (Enumerable.Range (0, rnd.Next (1, 25)).Select (_ => parts[rnd.Next (parts.Length)])) + ".";
            Assert.Equal (code, WithoutSpans (Highlight (language, code)));
         }
      }
   }

   [Theory]
   [InlineData ("\"")]
   [InlineData ("'\\")]
   [InlineData ("<")]
   [InlineData ("/[")]
   [InlineData ("<!--/*<#")]
   [InlineData ("a-", "css")]
   public void AwkwardCodeIsFast (string s, params string[] languages) {
      var code = string.Concat (Enumerable.Repeat (s, 100_000 / s.Length));
      foreach (var language in languages.Length > 0 ? languages : Languages) {
         var watch = Stopwatch.StartNew ();
         var html = Highlight (language, code);
         Assert.True (watch.ElapsedMilliseconds < 3000, $"{language} took {watch.ElapsedMilliseconds} ms for {s}");
         Assert.Equal (code, WithoutSpans (html));
      }
   }
   #endregion
}
