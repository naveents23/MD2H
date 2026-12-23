using System.Globalization;
using System.Text.RegularExpressions;
using Md2h.Html;

namespace Md2h.Tests;

/// <summary>Colours in the stylesheet: easy to read in the light and the dark theme.</summary>
public class StyleTests {
   static readonly string Style = Css.Build ();
   static readonly Dictionary<string, string> Light = Palette (":root {");
   static readonly Dictionary<string, string> AutoDark = Palette (":root:not([data-theme=\"light\"]) {");
   static readonly Dictionary<string, string> Dark = Palette (":root[data-theme=\"dark\"] {");

   [Fact]
   public void BothDarkPalettesAreTheSame () => Assert.Equal (AutoDark, Dark);

   [Fact]
   public void PrintingUsesTheLightColours () { // a page set to dark used to print black
      Assert.Matches (@"@media screen and \(prefers-color-scheme: dark\) \{\s+:root:not", Style);
      Assert.Matches (@"@media screen \{\s+:root\[data-theme=""dark""\]", Style);
   }

   [Fact]
   public void PrintingWrapsWhatWouldBeCutOff () {
      var print = Style[Style.IndexOf ("@media print")..];
      Assert.Contains (".code-block code { white-space: pre-wrap; overflow-wrap: anywhere; }", print);
      Assert.Contains (".table-wrap { overflow: visible; }", print);
   }

   [Theory] // text colour, its background, and what is under a see-through background
   [InlineData ("text", "bg")]
   [InlineData ("muted", "bg")]
   [InlineData ("muted", "bg-soft")]
   [InlineData ("muted", "bg-hover")]
   [InlineData ("muted", "accent-soft")]
   [InlineData ("muted", "inline-code-bg")]
   [InlineData ("text-strong", "mark")]
   [InlineData ("accent", "bg")]
   [InlineData ("accent", "accent-soft")]
   [InlineData ("code-text", "code-bg")]
   [InlineData ("tok-kw", "code-bg")]
   [InlineData ("tok-type", "code-bg")]
   [InlineData ("tok-str", "code-bg")]
   [InlineData ("tok-num", "code-bg")]
   [InlineData ("tok-cm", "code-bg")]
   [InlineData ("tok-pun", "code-bg")]
   [InlineData ("tok-tmpl", "code-bg")]
   [InlineData ("tok-dec", "code-bg")]
   [InlineData ("tok-ins", "code-bg")]
   public void TextIsEasyToRead (string text, string background) {
      foreach (var colours in new[] { Light, Dark }) {
         var under = Colour (colours["bg"]);
         Assert.InRange (Contrast (Colour (colours[text], under), Colour (colours[background], under)), 4.5, 21);
      }
   }

   [Theory]
   [InlineData ("note")]
   [InlineData ("tip")]
   [InlineData ("important")]
   [InlineData ("warning")]
   [InlineData ("caution")]
   public void AlertsAreEasyToRead (string kind) {
      var name = Regex.Match (Style, $@"\.alert-{kind} \{{ --alert: var\(--([a-z-]+)\); \}}").Groups[1].Value;
      foreach (var colours in new[] { Light, Dark }) {
         var colour = Colour (colours[name]);
         var background = Mix (colour, 0.08, Colour (colours["bg"])); // as in the .alert rule
         Assert.InRange (Contrast (colour, background), 4.5, 21);                            // title
         Assert.InRange (Contrast (Colour (colours["accent"]), background), 4.5, 21);        // links
      }
   }

   static Dictionary<string, string> Palette (string selector) {
      var start = Style.IndexOf (selector, StringComparison.Ordinal);
      var block = Style[start..Style.IndexOf ('}', start)];
      return Regex.Matches (block, @"--([a-z-]+): ([^;]+);").ToDictionary (m => m.Groups[1].Value, m => m.Groups[2].Value);
   }

   // "#rrggbb", or "rgba(r, g, b, a)" laid over the colour under it.
   static double[] Colour (string css, double[]? under = null) {
      if (css.StartsWith ('#')) return [.. new[] { 1, 3, 5 }.Select (i => (double)Convert.ToInt32 (css.Substring (i, 2), 16))];
      var parts = css[5..^1].Split (',').Select (p => double.Parse (p, CultureInfo.InvariantCulture)).ToArray ();
      return Mix (parts[..3], parts[3], under!);
   }

   static double[] Mix (double[] top, double alpha, double[] under) => [.. top.Zip (under, (t, u) => t * alpha + u * (1 - alpha))];

   // Contrast as defined by the Web Content Accessibility Guidelines: 1 (none) to 21 (black on white).
   static double Contrast (double[] a, double[] b) {
      static double Brightness (double[] c) {
         var v = c.Select (x => x / 255 <= 0.03928 ? x / 255 / 12.92 : Math.Pow ((x / 255 + 0.055) / 1.055, 2.4)).ToArray ();
         return 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2];
      }
      double x = Brightness (a) + 0.05, y = Brightness (b) + 0.05;
      return Math.Max (x, y) / Math.Min (x, y);
   }
}
