using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Md2h.Site;

namespace Md2h.Tests;

/// <summary>
/// The script and layout of generated pages, tried out in Microsoft Edge running without a window. The pages are
/// opened from disk, like most readers do. Skipped on machines without Edge.
/// </summary>
public sealed class PageScriptTests : IDisposable {
   readonly string mDir = Directory.CreateDirectory (Path.Combine (Path.GetTempPath (), "md2h-tests-" + Guid.NewGuid ().ToString ("N"))).FullName;

   public void Dispose () { try { Directory.Delete (mDir, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

   void Write (string relative, string text) {
      var path = Path.Combine (mDir, "docs", relative);
      Directory.CreateDirectory (Path.GetDirectoryName (path)!);
      File.WriteAllText (path, text);
   }

   [EdgeFact]
   public void Search () {
      Write ("README.md", "# Docs");
      Write ("guide/long.md", $"# Long page\nIntro\n## First\n{string.Concat (Enumerable.Repeat ("Lorem ipsum. ", 1000))}\n## Limits\nA zebrafish swims.\n## POST /runs\nStarts it.");
      Write ("install.md", "# Install on Linux\nRun the installer & wait.");
      Write ("de/ueber.md", "# Über uns\n## Prüfung\nDie Größe der Straße in Mu\u0308nchen.");
      for (int i = 1; i <= 14; i++) Write ($"api/{i}.md", $"# Group {i}\nAn endpoint.");
      SiteBuilder.Build (Path.Combine (mDir, "docs"));

      var answers = InBrowser ("guide/long.html", """
         const input = document.getElementById('md2h-search'), list = document.getElementById('md2h-search-list');
         const seen = [String(window.MD2H_SEARCH)]; // not fetched before someone searches
         input.focus();
         for (const text of ['zebrafish', 'long zebrafish', 'post /runs', 'long', 'install a', 'er & a', 'uber', 'prufung grosse', 'strasse munchen', 'endpoint', 'xyz']) {
            input.value = text;
            input.dispatchEvent(new Event('input'));
            while (!window.MD2H_SEARCH) await new Promise(r => setTimeout(r, 20));
            await new Promise(r => setTimeout(r, 20));
            const first = list.querySelector('a');
            seen.push(first ? first.getAttribute('href') + ' ' + first.querySelector('.r-title').innerHTML + ' | ' + first.querySelector('.r-snippet').innerHTML.slice(-100) : 'nothing');
         }
         input.value = 'endpoint';
         input.dispatchEvent(new Event('input'));
         seen.push(list.children.length + ' ' + document.querySelector('.search-note').textContent);
         seen.push(document.querySelector('.search [role=status]').textContent);
         input.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown' }));
         seen.push([input.getAttribute('aria-expanded'), input.getAttribute('aria-activedescendant') === list.children[0].id, list.children[0].getAttribute('aria-selected')].join());
         document.body.click();
         seen.push([input.getAttribute('aria-expanded'), input.getAttribute('aria-activedescendant')].join());
         return seen;
         """);
      Assert.Equal ("undefined", answers[0]);
      Assert.Equal ("../guide/long.html#limits Long page › Limits | A <mark>zebrafish</mark> swims.", answers[1]);
      Assert.Equal ("../guide/long.html#limits <mark>Long</mark> page › Limits | A <mark>zebrafish</mark> swims.", answers[2]); // words may be in different places
      Assert.StartsWith ("../guide/long.html#post-runs Long page › <mark>POST</mark> <mark>/runs</mark> |", answers[3]);
      Assert.StartsWith ("../guide/long.html <mark>Long</mark> page |", answers[4]);                       // the page itself, not a section
      Assert.Equal ("../install.html <mark>Install</mark> on Linux | Run the <mark>install</mark>er &amp; w<mark>a</mark>it.", answers[5]);
      Assert.Equal ("../install.html Inst<mark>a</mark>ll on Linux | Run the inst<mark>a</mark>ll<mark>er</mark> <mark>&amp;</mark> w<mark>a</mark>it.", answers[6]);
      Assert.StartsWith ("../de/ueber.html <mark>Über</mark> uns |", answers[7]);
      Assert.Equal ("../de/ueber.html#pr%C3%BCfung Über uns › <mark>Prüfung</mark> | Die <mark>Größe</mark> der Straße in Mu\u0308nchen.", answers[8]);
      Assert.EndsWith ("Die Größe der <mark>Straße</mark> in <mark>Mu\u0308nchen</mark>.", answers[9]);
      Assert.Equal ("nothing", answers[11]);
      Assert.Equal ("12 2 more pages match. Add another word to narrow it down.", answers[12]);
      Assert.Equal ("14 pages match", answers[13]);
      Assert.Equal ("true,true,true", answers[14]);
      Assert.Equal ("false,", answers[15]);
   }

   [EdgeFact]
   public void ContentsListFollowsTheReader () {
      Write ("long.md", "# Long\n" + string.Concat (Enumerable.Range (1, 60).Select (i => $"## Part {i}\nText\n\nText\n\nText\n\n")));
      SiteBuilder.Build (Path.Combine (mDir, "docs"));
      var answers = InBrowser ("long.html", """
         const toc = document.querySelector('.toc'), seen = [];
         for (const id of ['#part-30', '#part-59', '#part-2']) {
            location.hash = id;
            await new Promise(r => setTimeout(r, 100));
            const link = toc.querySelector('.active'), y = link.getBoundingClientRect().top;
            seen.push(link.textContent + (y > toc.getBoundingClientRect().top && y < innerHeight ? ' in view' : ' out of view'));
         }
         return seen;
         """);
      Assert.Equal (["Part 30 in view", "Part 59 in view", "Part 2 in view"], answers);
   }

   [EdgeFact]
   public void NarrowWindow () {
      Write ("README.md", "# Docs\n## One\n## Two");
      Write ("install.md", "# Install");
      SiteBuilder.Build (Path.Combine (mDir, "docs"));
      var answers = InBrowser ("index.html", """
         const button = document.querySelector('.menu-btn'), sidebar = document.getElementById('md2h-sidebar'), input = document.getElementById('md2h-search');
         const seen = [], pause = () => new Promise(r => setTimeout(r, 400));
         const escape = () => document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
         sidebar.querySelector('a').focus();
         seen.push('closed menu takes focus: ' + sidebar.contains(document.activeElement));
         button.click();
         seen.push('open menu has focus: ' + sidebar.contains(document.activeElement));
         escape(); await pause();
         seen.push('button has focus: ' + (document.activeElement === button));
         input.focus();
         escape();
         seen.push('search keeps focus: ' + (document.activeElement === input));
         input.value = 'install';
         input.dispatchEvent(new Event('input'));
         await pause();
         const box = document.querySelector('.search-results').getBoundingClientRect();
         seen.push('results fit: ' + (box.width > 300 && box.left >= 0 && box.right <= innerWidth));
         seen.push('contents: ' + getComputedStyle(document.querySelector('.toc-inline')).display + ', ' + getComputedStyle(document.querySelector('.toc')).display);
         return seen;
         """, width: 500);
      Assert.Equal (["closed menu takes focus: false", "open menu has focus: true", "button has focus: true", "search keeps focus: true", "results fit: true", "contents: block, none"], answers);
   }

   [EdgeFact]
   public void WideTablesKeepReadableColumnsAndScroll () {
      string cells = string.Concat (Enumerable.Repeat ("<td>CONTOSO_AGENT_PORT</td>", 5));
      Write ("t.md", $"<div class=\"table-wrap\" tabindex=\"0\">\n<table><tr>{cells}<td id=\"text\">{string.Concat (Enumerable.Repeat ("some words ", 20))}</td></tr></table>\n</div>");
      SiteBuilder.Build (Path.Combine (mDir, "docs"));
      Assert.Equal (["true", "true", "true"], InBrowser ("t.html", """
         const wrap = document.querySelector('.table-wrap');
         return [wrap.scrollWidth > wrap.clientWidth, document.getElementById('text').offsetWidth > 300, document.documentElement.scrollWidth <= innerWidth].map(String);
         """));
   }

   // Opens a page of the site, runs the script in it and returns the list of strings that the script returns.
   string[] InBrowser (string page, string script, int width = 1400) {
      var original = Path.Combine (mDir, "docs", "ZOut", page);
      var copy = Path.Combine (Path.GetDirectoryName (original)!, "test-page.html");
      File.WriteAllText (copy, File.ReadAllText (original).Replace ("</body>", $$"""
         <script>
         addEventListener('load', async function () {
            let result;
            try { result = await (async function () { {{script}} })(); } catch (e) { result = [String(e.stack)]; }
            document.body.innerHTML = '<pre id="result"></pre>';
            document.getElementById('result').textContent = JSON.stringify(result);
         });
         </script></body>
         """));
      var start = new ProcessStartInfo (EdgeFactAttribute.Edge) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
      foreach (var arg in (string[])["--headless=new", "--disable-gpu", "--no-first-run", "--disable-extensions", "--disable-sync", "--host-resolver-rules=MAP * ~NOTFOUND", // no network
                                     $"--user-data-dir={Path.Combine (mDir, "edge")}",
                                     $"--window-size={width},700", "--virtual-time-budget=20000", "--dump-dom", new Uri (copy).AbsoluteUri]) start.ArgumentList.Add (arg);
      using var edge = Process.Start (start)!;
      edge.ErrorDataReceived += (_, _) => { };
      edge.BeginErrorReadLine ();
      var html = edge.StandardOutput.ReadToEndAsync ();
      if (!html.Wait (TimeSpan.FromSeconds (60))) { edge.Kill (entireProcessTree: true); Assert.Fail ("Edge did not finish."); }
      var result = Regex.Match (html.Result, "<pre id=\"result\">(.*?)</pre>", RegexOptions.Singleline).Groups[1].Value;
      return System.Text.Json.JsonSerializer.Deserialize<string[]> (WebUtility.HtmlDecode (result))!;
   }
}

/// <summary>A test that needs Microsoft Edge.</summary>
public sealed class EdgeFactAttribute : FactAttribute {
   public static string Edge { get; } = Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe");

   public EdgeFactAttribute () { if (!File.Exists (Edge)) Skip = "Microsoft Edge is not installed."; }
}
