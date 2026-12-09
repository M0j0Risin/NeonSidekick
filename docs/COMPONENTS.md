# Components & Libraries

What Neon Sidekick is built on. Back to the [README](../README.md).

* `.NET 10 (NativeAOT)`
* `ASP.NET Core` (Kestrel, part of .NET: the Web UI's HTTP server)
* `DuckDB.NET.Data.Full` (with DuckDB's native engine, MIT: the DuckDB tools)
* `HtmlAgilityPack` (MIT: the metasearch's HTML parser)
* `KokoroSharp` (with `espeak-ng`, for the voices' pronunciation)
* `LibGit2Sharp` (with its native `libgit2`)
* `llama.cpp` (`llama-server`, downloaded on first use of the embedded LLM)
* `Markdig`
* `mermaid` (MIT; 12.2.0, embedded: draws `render_picture`'s diagrams in the headless browser)
  * Its build bundles d3, dagre, cytoscape, katex and others (MIT, ISC or BSD), elkjs (EPL-2.0) and dompurify (Apache-2.0 or MPL-2.0); `assets/mermaid/README.md` lists them
* `Microsoft.Data.SqlClient`
* `Microsoft.Data.Sqlite`
* `Microsoft.Extensions.AI`
* `Microsoft.Extensions.AI.OpenAI`
* `Microsoft.ML.OnnxRuntime`
* `Microsoft.SqlServer.TransactSql.ScriptDom`
* `Microsoft.Web.WebView2` (Windows: its loader DLL, for the video and Browser windows)
* `ModelContextProtocol.Core`
* `MySqlConnector`
* `Npgsql`
* `Oracle.ManagedDataAccess.Core`
* `pdf-lib` (MIT; `@cantoo/pdf-lib` 2.11.1, the maintained fork, embedded: edits PDFs in the headless browser for `pdf_edit` and `/pdf`'s edits)
  * Its build bundles culori, fflate, html-entities and node-html-better-parser (MIT), tslib (0BSD), and a stream decoder ported from pdf.js (Apache-2.0); `assets/pdflib/README.md` lists them
* `pdf.js` (Mozilla, Apache-2.0; `pdfjs-dist` 4.10.38, embedded: reads PDFs in the headless browser for `read_pdf` and the shopping list)
  * With its packed CMaps (Adobe's cmap-resources, BSD-3-Clause) for Chinese, Japanese and Korean text
* `PhotoSauce.MagicScaler`
* `SearXNG.Net` (AGPL-3.0-or-later: the built-in metasearch, a .Net port of [SearXNG](https://github.com/searxng/searxng) at commit `3e95f6c`, whose copyright stays with the SearXNG authors)
  * Its generated tables come from Babel 2.18.0's locale data (BSD-3-Clause) and Python's HTML5 entity list
* `Silero VAD`
* `Spectre.Console`
* `System.Security.Cryptography.Pkcs` (pinned to a patched version for the SQL Server and Oracle clients)
* `Vosk`
* `Whisper.net` (with its native `whisper.cpp` runtimes)
* Unicode's `emoji-test.txt` and CLDR's English annotations (the avatar picker's emoji, names and keywords), and CLDR's `windowsZones.xml` (the clock tools' time zones), under the [Unicode License v3](https://www.unicode.org/license.txt)

## System libraries

* **Windows:** WinMM (sound), WIC (pictures), Media Foundation (camera), GDI and DWM (screen capture, the app's windows), the print spooler, NVML, PDH and DXGI (performance bar), NVAPI (a monitor off the desktop), DPAPI and Credential Manager (secrets), the WebView2 Runtime (YouTube and the Browser window).
* **Windows, too:** Microsoft's Visual C++ runtime (voice, the embedded model), the Event Log API (event logs), the Service Control Manager and Task Scheduler (services, tasks), LDAP (Active Directory), monitor configuration over DDC/CI (monitors), the Recycle Bin (deletes), Windows sign-in (UNC shares and `runas`).
* **macOS:** AudioToolbox and Core Audio (sound), ImageIO (pictures), AVFoundation (camera), ScreenCaptureKit (screen capture), AppKit (the app's windows), WebKit (YouTube and the Browser window), IOKit and Metal (performance bar), Security (the Keychain).
* **macOS, too:** CUPS and PDFKit (printing), NetFS (network shares), Carbon (`/keycheck`), the unified log (event logs), Kerberos and GSS (Active Directory, SQL Server sign-in).
