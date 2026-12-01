# MD2H
Convert Markdown files to HTML.
## Steps
- Download `md2h.exe`.
- Add the folder containing `md2h.exe` to the PATH.
- From the command line, run:
  ```
  md2h .
  ```
  This searches all child directories for `.md` files and converts them to `.html`.

## Editor (Windows)
`editor/` contains **MD2H Editor**, a desktop app with Markdown on the left and a live HTML preview on the right.
The preview uses the same converter as `md2h`, so it shows exactly what the command line produces.

- Open, save, or drag a `.md` file onto the window. Ctrl+N / Ctrl+O / Ctrl+S / Ctrl+Shift+S.
- **Export HTML…** saves the current file as one self-contained `.html` page (styles, script and local images embedded).
- **Convert Folder…** converts a whole folder, like running `md2h .` in it.

Requires the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (preinstalled on Windows 11).

```
dotnet run --project editor
```
