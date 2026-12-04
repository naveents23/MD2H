# MD2H
Convert Markdown files to HTML — from the command line, or in a desktop editor with live preview.

## Command line
- Download `md2h.exe`.
- Add the folder containing `md2h.exe` to the PATH.
- From the command line, run:
  ```
  md2h .
  ```
  This turns every `.md` file in the folder and its sub-folders into a website in `ZOut/`.
  Open `ZOut/index.html` (or `Index.html` next to your files, which points to it).

### The generated website
- **Same layout as your folders**: `guide/setup.md` becomes `ZOut/guide/setup.html`, so files with the same
  name in different folders never clash, and relative links and image paths keep working.
- **Home page**: `README.md` (or `index.md`) in the top folder, followed by a list of every page.
  Without one, the home page is just the list.
- **Links between pages**: `[Setup](guide/setup.md#install)` links to the `.html` page, section included.
  Images and other files a page links to (PDFs, downloads) are copied next to it.
- **Navigation**: the full folder tree in a sidebar, "On this page" section links, previous/next links,
  and search (press `/`) that also works when the site is opened straight from disk.
- **Light and dark**: follows your system setting; the button in the top bar switches and remembers it.
  Works on phones too.
- Pages are ordered by file name, with numbers in natural order (`2-…` before `10-…`).
  Hidden folders and `bin`, `obj`, `node_modules` are skipped.
- Rebuilding removes pages whose `.md` file was deleted.

## Editor (Windows)
**MD2H Editor** shows Markdown on the left and a live HTML preview on the right.
The preview uses the same engine as `md2h`, so it shows exactly what the command line produces.

- Markdown syntax colouring, line numbers, find (Ctrl+F).
- The preview scrolls to follow the editor (View → Sync preview scrolling).
- A formatting toolbar: headings, bold, italic, strikethrough, code, links, lists, quotes, images, tables, code blocks, date.
- Format shortcuts: **Ctrl+B** bold, **Ctrl+I** italic, **Ctrl+Shift+X** strikethrough, **Ctrl+Shift+D** inline code,
  **Ctrl+K** link, **Ctrl+1/2/3** headings, **Ctrl+Shift+8/7/9** bullets/numbers/tasks.
  Press again on a formatted selection to remove the formatting. Help → Keyboard shortcuts lists them all.
- Lists continue when you press Enter (Enter on an empty item ends the list); **Tab** / **Shift+Tab** nest and un-nest items.
- **Today's note** (Ctrl+T) opens or creates `yyyy-MM-dd.md` in your notes folder (Documents\MD2H Notes by default).
  File → New from template has daily notes, meeting notes, a document/report and a to-do list.
- Paste a screenshot, or drop or insert an image file: it is saved in an `images` folder next to the note and linked.
  Pasting a web address over selected text makes it a link.
- Auto-save (File menu, on by default) saves a named file shortly after you stop typing and when you switch away.
- View: editor only / editor and preview / preview only (Ctrl+Shift+1/2/3), a heading outline (Ctrl+Shift+O)
  to jump around long documents, and zoom (Ctrl + / − / 0 or Ctrl+mouse wheel).
- File → Open Recent remembers the last 10 files. Drag a `.md` file onto the window to open it.
- **Export as HTML page** (Ctrl+E) saves one self-contained `.html` file (styles, script and local images embedded).
- **Convert folder to website** does the same as running `md2h .` in that folder.
- Help → Markdown cheat sheet.

Requires the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (preinstalled on Windows 11).

```
dotnet run --project editor
```

## Supported Markdown
CommonMark basics plus GitHub extras:
headings (`#` and underlined), paragraphs and line breaks, **bold**, *italic*, ~~strikethrough~~, `inline code`,
links (inline, reference-style, `<autolinks>` and bare `https://` / `www.` links), images,
nested and ordered lists, task lists (`- [ ]`), block quotes, fenced and indented code,
tables with column alignment, horizontal rules, and raw HTML.
Code blocks tagged `cs`, `js`, `ts`, `html` or `css` are syntax-highlighted.

As in standard Markdown, lines without a blank line between them form one paragraph;
end a line with two spaces or `\` to force a line break.

## Project layout
| Folder    | What it is |
|-----------|------------|
| `core/`   | The engine (`Md2h.Core`): Markdown parser, HTML renderer, syntax highlighters, site builder, stylesheet and script. |
| `src/`    | `md2h` command line. |
| `editor/` | MD2H Editor (WPF). |
| `tests/`  | xUnit tests for the parser, renderer and site builder. |

The parser works in two stages: `core/Markdown/BlockParser.cs` splits the text into blocks (lists and quotes
parse their contents recursively), then `core/Markdown/InlineParser.cs` handles emphasis, links and code inside them.
`core/Html/HtmlRenderer.cs` turns the resulting tree (`core/Markdown/Syntax.cs`) into HTML.

```
dotnet test
```
