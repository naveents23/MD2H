using System.Text.RegularExpressions;

namespace Md2h;

/// <summary>
/// Colours the languages that need no more than one pattern each: JSON, PowerShell, shell, SQL, YAML, Python and diffs.
/// In a pattern, the group name is the <see cref="EToken"/> to use; what it matches outside a group is skipped as plain text.
/// Strings end at the end of their line, so a stray quote cannot colour the rest of the code. Where text with
/// apostrophes is likely, a string also has to be closed, and an escaped character is skipped when it is not in a string.
/// </summary>
public static partial class TableHighLight {
   /// <summary>The code as HTML with coloured spans; null when the language is not one of these.</summary>
   public static string? Highlight (string code, string? language) {
      var tokens = language switch {
         "json" or "jsonc" => JsonRx (),
         "powershell" or "ps1" or "pwsh" => PowerShellRx (),
         "bash" or "sh" or "shell" or "console" => ShellRx (),
         "sql" => SqlRx (),
         "yaml" or "yml" => YamlRx (),
         "python" or "py" => PythonRx (),
         "diff" or "patch" => DiffRx (),
         _ => null
      };
      return tokens is null ? null : UtilsSynHL.WrapGroups (tokens, code);
   }

   #region Patterns -------------------------------------------------
   const string BlockComment = @"/\*[\s\S]*?(?:\*/|\z)";
   const string Number = @"\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?";

   // Property names get their own colour; comments are for jsonc.
   [GeneratedRegex (
      @"(?<cm>//[^\r\n]*|" + BlockComment + ")" +
      @"|(?<type>""(?>(?:\\.|[^""\\\r\n])*)""(?=\s*:))|(?<str>""(?:\\.|[^""\\\r\n])*""?)" +
      @"|(?<num>-?\b" + Number + @"\b)|(?<kw>\b(?:true|false|null)\b)")]
   private static partial Regex JsonRx ();

   // Variables and [types], Verb-Noun commands, here-strings @" "@, and ` as the escape character.
   [GeneratedRegex (
      @"(?<cm><#[\s\S]*?(?:#>|\z)|(?<![^\s;|&(){}])#[^\r\n]*)" +
      @"|(?<str>@""[ \t]*\r?\n[\s\S]*?(?:\n""@|\z)|@'[ \t]*\r?\n[\s\S]*?(?:\n'@|\z)|""(?:`.|""""|[^""`\r\n])*""|'(?:''|[^'\r\n])*')|`." +
      @"|(?<kw>\$(?:true|false|null)\b|(?<![\w-])-(?:[ic]?(?:eq|ne|gt|ge|lt|le|(?:not)?(?:like|match|contains|in)|replace|split)|join|is|isnot|as|and|or|not|xor|f)\b(?!-)" +
      @"|(?<![\w.$-])(?:if|else|elseif|switch|foreach|for|while|do|until|in|break|continue|return|function|filter|param|begin|process|end|try|catch|finally|throw|trap|class|enum|using)\b(?!-))" +
      @"|(?<type>\$(?:\{[^}\r\n]*\}|[\w:]+|[?^$])|\[[a-z_][\w.]*(?:\[\])?\])" +
      @"|(?<dec>(?-i:\b[A-Z][a-zA-Z]+-[A-Z]\w+))" +
      @"|(?<num>\b" + Number + @"(?:[kmgtp]b)?\b)", RegexOptions.IgnoreCase)]
   private static partial Regex PowerShellRx ();

   // Keywords and built-in commands only count where a command can start, so "echo wait for it" stays plain.
   [GeneratedRegex (
      @"(?<cm>(?<![^\s;])#[^\r\n]*)" +
      @"|(?<str>""(?:\\.|[^""\\\r\n])*""|'[^'\r\n]*')|\\." +
      @"|(?<type>\$(?:\{[^}\r\n]*\}|\w+|[@#?$!*]))" +
      @"|\b(?<=(?:^|^[$#>]|[;&|(){`]|\b(?:then|do|else))[ \t]*)(?:(?<kw>if|then|elif|else|fi|for|while|until|do|done|case|esac|function|return|exit|export|local)|(?<dec>cd|echo|printf|source|alias|unset))(?![^\s;&|()])" +
      @"|(?<kw>\bin\b(?<=\b(?:for|case)[ \t]+\S+[ \t]+in))" +
      @"|(?<num>(?<![^\s=])\d+(?![^\s;)]))", RegexOptions.Multiline)]
   private static partial Regex ShellRx ();

   // Quoted names, @variables and the part after a dot (t.Date) are never keywords.
   [GeneratedRegex (
      @"(?<cm>--[^\r\n]*|" + BlockComment + ")" +
      @"|(?<str>\bN'(?:''|[^'\r\n])*'|'(?:''|[^'\r\n])*')" +
      @"|""[^""\r\n]*""?|\[[^\]\r\n]*\]?|`[^`\r\n]*`?|[@.]\w+" +
      @"|(?<num>\b" + Number + @"\b)" +
      @"|(?<type>\b(?:bigint|int|integer|smallint|tinyint|bit|boolean|decimal|numeric|float|real|money|n?char|n?varchar2?|n?text|date|datetime2?|time|timestamp|uniqueidentifier|varbinary|binary|blob|serial|json|xml)\b)" +
      @"|(?<kw>\b(?:select|from|where|and|or|not|in|is|null|like|between|exists|as|distinct|top|limit|offset|fetch|join|inner|outer|left|right|full|cross|on|union|all|intersect|except|group|by|order|having|asc|desc|over|partition" +
      @"|case|when|then|else|end|insert|into|values|update|set|delete|truncate|merge|using|create|alter|drop|table|view|index|procedure|proc|function|trigger|database|schema|column|constraint|primary|foreign|key|references|unique|check|default|identity" +
      @"|if|begin|commit|rollback|transaction|declare|exec|execute|return|returns|while|with|go|use|grant|revoke|cast|convert|count|sum|avg|min|max|coalesce)\b)", RegexOptions.IgnoreCase)]
   private static partial Regex SqlRx ();

   // Keys at the start of a line. Numbers, true, null and so on only when they are the whole value.
   [GeneratedRegex (
      @"(?<cm>(?<!\S)#[^\r\n]*)" +
      @"|^[ \t]*(?:-[ \t]+)*(?<type>""[^""\r\n]*""|'[^'\r\n]*'|[^\s#""'\[\]{},&*!|>%@`-][^#""'\r\n]*?)(?=:(?:\s|\z))" +
      @"|(?<str>(?<![^\s\[{,])(?:""(?:\\.|[^""\\\r\n])*""|'(?:''|[^'\r\n])*'))|\\." +
      @"|(?<=[:,-][ ]|\[)(?:(?<num>-?\d[\d_]*(?:\.\d+)?)|(?<kw>true|false|null|yes|no|on|off|~))(?=[ \t]*(?:[\r\n,\]}#]|\z))" +
      @"|(?<dec>(?<=[:-][ ])[&*!][\w-]+)", RegexOptions.Multiline)]
   private static partial Regex YamlRx ();

   // Strings with their prefix (f"..", rb'..') and """ blocks; names after a dot (x.set) stay plain.
   [GeneratedRegex (
      @"(?<cm>#[^\r\n]*)" +
      @"|(?<str>(?:\b[rbfuRBFU]{1,2})?(?:""""""(?:\\[\s\S]|[^\\])*?(?:""""""|\z)|'''(?:\\[\s\S]|[^\\])*?(?:'''|\z)|""(?:\\.|[^""\\\r\n])*""?|'(?:\\.|[^'\\\r\n])*'?))" +
      @"|^[ \t]*(?<dec>@[\w.]+)|\.\w+" +
      @"|(?<num>\b(?:0[xX][\da-fA-F_]+|0[bB][01_]+|" + Number + @")\b)" +
      @"|(?<kw>\b(?:False|None|True|and|as|assert|async|await|break|class|continue|def|del|elif|else|except|finally|for|from|global|if|import|in|is|lambda|nonlocal|not|or|pass|raise|return|try|while|with|yield)\b)" +
      @"|(?<type>\b(?:int|float|complex|str|bytes|bool|list|dict|set|tuple|object|print|len|range|open|enumerate|zip|isinstance|super)\b)", RegexOptions.Multiline)]
   private static partial Regex PythonRx ();

   // Whole lines. The "---" and "+++" file names are only a header when they come together.
   [GeneratedRegex (
      @"^(?:(?<cm>--- [^\r\n]*\r?\n\+\+\+ [^\r\n]*|(?:diff|index) [^\r\n]*)|(?<dec>@@[^\r\n]*)|(?<ins>\+[^\r\n]*)|(?<del>-[^\r\n]*))", RegexOptions.Multiline)]
   private static partial Regex DiffRx ();
   #endregion
}
