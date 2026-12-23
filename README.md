# MD2H
Convert Markdown files to HTML — from the command line, or in a desktop editor with live preview.

## Command line
- Download `md2h.exe`.
- Add the folder containing `md2h.exe` to the PATH.
- From the command line, run:
  ```
  md2h .
  ```
  This turns every `.md` and `.markdown` file in the folder and its sub-folders into a website in `ZOut/`.
  Open `ZOut/index.html` (or `Index.html` next to your files, which points to it).
- For a single file, run `md2h notes.md`. This makes one page, `notes.html`, with styles and pictures included.
  Pictures that are missing or over 50 MB are listed.

| Option | What it does |
|--------|--------------|
| `-o`, `--output <folder>` | Puts the result in another folder. Files there that md2h did not make are never replaced. |
| `--title <text>` | Sets the name of the website or page. |
| `--open` | Opens the result in the browser. |
| `--strict` | Ends with exit code 1 when a link in the website is broken. |
| `--help`, `--version` | Shows help or the version. |

Exit codes: 0 done, 1 failed or something could not be read or written, 2 wrong arguments.

### The generated website
- **Same layout as your folders**: `guide/setup.md` becomes `ZOut/guide/setup.html`, so files with the same
  name in different folders never clash, and relative links and image paths keep working.
- **Home page**: `README.md` (or `index.md`) in the top folder, followed by a list of every page.
  Without one, the home page is just the list. The website is named after the title of the home page, or else the folder.
- **Links between pages**: `[Setup](guide/setup.md#install)` links to the `.html` page, section included, and a link
  to a folder opens its `README.md`. Images and other files a page links to (PDFs, downloads) are copied next to it.
  This also works for links and images written as HTML, such as `<img src="logo.png" width="200">`.
- **Broken links**: links to missing pages, files or sections are listed at the end, and so are `file:` links, which only
  work on your computer.
- **Navigation**: the full folder tree in a sidebar, "On this page" section links and previous/next links.
- **Search** (press `/`): covers the whole text of every page, opens the section that matches, and ignores accents
  (`uber` finds `Über`). It also works when the site is opened straight from disk.
- **Light and dark**: follows your system setting; the button in the top bar switches and remembers it.
  Works on phones too, and prints in light colours.
- **Page settings**: lines at the very top of a file set the title, description and language of its page.
  They are not shown on the page.
  ```yaml
  ---
  title: Setting up
  description: How to install the program
  lang: en
  ---
  ```
- Pages are ordered by file name, with numbers in natural order (`2-…` before `10-…`).
  Hidden folders and `bin`, `obj`, `node_modules` are skipped.
- Rebuilding removes pages whose `.md` file was deleted, and leaves files alone that have not changed.
- Files that are not in UTF-8 are read correctly. A file or folder that can't be read is reported, and the rest is still made.

## Editor (Windows)
**MD2H Editor** shows Markdown on the left and a live HTML preview on the right.
The preview uses the same engine as `md2h`, so it shows exactly what the command line produces.

### Writing
- A formatting toolbar: headings, bold, italic, strikethrough, code, links, lists, quotes, images, tables, code blocks, date.
  The right-click menu has the most used ones, next to cut, copy and paste.
- Format shortcuts: **Ctrl+B** bold, **Ctrl+I** italic, **Ctrl+Shift+X** strikethrough, **Ctrl+Shift+D** inline code,
  **Ctrl+K** link, **Ctrl+1/2/3** headings, **Ctrl+Shift+8/7/9** bullets/numbers/tasks.
  They work on the selection or on the word at the caret; press again to remove the formatting. In a link, Ctrl+K selects
  its address. Text inside code blocks is left alone.
  Help → Keyboard shortcuts lists them all.
- Lists continue when you press Enter (Enter on an empty item ends the list); **Tab** / **Shift+Tab** nest and un-nest items.
- Find (**Ctrl+F**), and find and replace (**Ctrl+H**).
- **Today's note** (Ctrl+T) opens or creates `yyyy-MM-dd.md` in your notes folder (Documents\MD2H Notes by default).
  File → New from template has daily notes, meeting notes, a document/report and a to-do list.
- Paste a screenshot, or drop or insert an image file: it is saved in an `images` folder next to the note and linked.
  Pasting a web address over selected text makes it a link.

### Keeping your notes safe
- Auto-save (File menu, on by default) saves a named file shortly after you stop typing and when you switch away.
- Text that is not in a file yet is offered again after a crash, a power cut or a Windows restart.
- When another program changes the open note, the editor loads the new version. If you changed it too, it asks which
  version to keep and saves nothing until you choose.
- Older files keep their text format (encoding) and line endings.

### Reading and sharing
- The preview scrolls to follow the editor (View → Sync preview scrolling).
- Links between notes work in the preview: click one to open that note. Web links open in your browser. Programs and
  scripts are never started from a link; they are only shown in Explorer.
- View: editor only / editor and preview / preview only (Ctrl+Shift+1/2/3), a heading outline (Ctrl+Shift+O)
  to jump around long documents, and zoom (Ctrl + / − / 0 or Ctrl+mouse wheel).
- File → Open Recent remembers the last 10 files. Drag a `.md` file onto the window to open it.
- **Export as HTML page** (Ctrl+E) saves one self-contained `.html` file (styles, script and local images embedded). It tells
  you which pictures could not be included.
- **Save as PDF** makes a document to print or send.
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
nested and ordered lists, task lists (`- [ ]`), block quotes, alerts (`> [!NOTE]`, also `TIP`, `IMPORTANT`, `WARNING`
and `CAUTION`), fenced and indented code, tables with column alignment, horizontal rules, and raw HTML.
Footnotes are not supported.

Code blocks are coloured when you name the language: `cs`, `js`, `ts`, `html`, `xml`, `css`, `json`, `yaml`, `sql`,
`powershell`, `bash`, `python` or `diff`.

As in standard Markdown, lines without a blank line between them form one paragraph;
end a line with two spaces or `\` to force a line break.

## Project layout
| Folder    | What it is |
|-----------|------------|
| `core/`   | The engine (`Md2h.Core`): Markdown parser, HTML renderer, syntax highlighters, site builder, command line options, stylesheet and script. |
| `src/`    | `md2h` command line. |
| `editor/` | MD2H Editor (WPF). |
| `tests/`  | xUnit tests for the engine, the command line, the website's script and styles, and the parts of the editor that need no window. |

The parser works in two stages: `core/Markdown/BlockParser.cs` splits the text into blocks (lists and quotes
parse their contents recursively), then `core/Markdown/InlineParser.cs` handles emphasis, links and code inside them.
`core/Html/HtmlRenderer.cs` turns the resulting tree (`core/Markdown/Syntax.cs`) into HTML.

The version number is in `Directory.Build.props`.

```
dotnet test
```
A few tests open the generated website in Microsoft Edge, without a window. They are skipped where Edge is not installed.
