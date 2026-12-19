# Components & Libraries

What Neon Sidekick is built on. Back to the [README](../README.md).

`/about` › Components lists the versions in your copy.

## Core

| Component | What it does here | License |
| --- | --- | --- |
| `.NET 10` (NativeAOT) | The runtime, compiled into the app. | MIT |
| `ASP.NET Core` (Kestrel) | The Web UI's HTTP server, part of .NET. | MIT |
| `Spectre.Console` | Draws the terminal interface. | MIT |
| `Markdig` | Reads the Markdown in replies. | BSD-2-Clause |
| `Microsoft.Data.Sqlite` (with SQLite) | Saves sessions, and runs the SQLite tools. | MIT (SQLite: public domain; its SQLitePCLRaw bundle: Apache-2.0) |
| `LibGit2Sharp` (with its native `libgit2`) | The git tools, with no `git` install needed. | MIT (libgit2: GPL-2.0 with a linking exception) |
| `System.Security.Cryptography.Pkcs` | Signing for the SQL Server and Oracle clients, pinned to a patched version. | MIT |

## AI and models

| Component | What it does here | License |
| --- | --- | --- |
| `Microsoft.Extensions.AI` and `Microsoft.Extensions.AI.OpenAI` | The chat client, over the OpenAI .NET SDK. | MIT |
| `ModelContextProtocol.Core` | Connects to MCP servers. | Apache-2.0 |
| `llama.cpp` (`llama-server`) | Runs the embedded LLM. Downloaded on first use. | MIT |

Each embedded LLM has its own license; its page in `/hf` shows it.

## Voice

The speech models are downloaded on first use.

| Component | What it does here | License |
| --- | --- | --- |
| `KokoroSharp` (with `espeak-ng`) | Speaks replies; `espeak-ng` is for the voices' pronunciation. | MIT (espeak-ng: GPL-3.0) |
| Kokoro-82M | The voice model. | Apache-2.0 |
| `Microsoft.ML.OnnxRuntime` | Runs the voice model. | MIT |
| `Whisper.net` (with its native `whisper.cpp` runtimes) | Turns your speech into text. | MIT |
| Whisper models | OpenAI's speech-to-text models. | MIT |
| `Silero VAD` | The model that hears when you start and stop talking. | MIT |
| `Vosk` | Listens for the wake word. | Apache-2.0 |
| Vosk models | The wake-word models. | Apache-2.0 |

## Databases

| Component | What it does here | License |
| --- | --- | --- |
| `Microsoft.Data.SqlClient` | Connects to SQL Server. | MIT |
| `Microsoft.SqlServer.TransactSql.ScriptDom` | Reads each SQL Server query first, to keep read-only connections read-only. | MIT |
| `Oracle.ManagedDataAccess.Core` | Connects to Oracle. | Oracle Free Distribution, Hosting, and Use Terms |
| `MySqlConnector` | Connects to MySQL and MariaDB. | MIT |
| `Npgsql` | Connects to PostgreSQL. | PostgreSQL |
| `DuckDB.NET.Data.Full` (with DuckDB's native engine) | The DuckDB tools. | MIT |

The SQLite tools use `Microsoft.Data.Sqlite`, under [Core](#core).

## Web and documents

| Component | What it does here | License |
| --- | --- | --- |
| `SearXNG.Net` | The built-in metasearch: a .NET port of [SearXNG](https://github.com/searxng/searxng) at commit `3e95f6c`, whose copyright stays with the SearXNG authors. | AGPL-3.0-or-later |
| `HtmlAgilityPack` | Reads the metasearch's result pages. | MIT |
| `pdf.js` (Mozilla; `pdfjs-dist` 4.10.38, embedded) | Reads PDFs in the headless browser, for `read_pdf` and the shopping list. | Apache-2.0 |
| `pdf-lib` (`@cantoo/pdf-lib` 2.11.1, the maintained fork, embedded) | Edits PDFs in the headless browser, for `pdf_edit` and `/pdf`'s edits. | MIT |

What they carry:

* **`SearXNG.Net`:** tables generated from Babel 2.18.0's locale data (BSD-3-Clause) and Python's HTML5 entity list.
* **`pdf.js`:** its packed CMaps for Chinese, Japanese and Korean text (Adobe's cmap-resources, BSD-3-Clause).
* **`pdf-lib`:** culori, fflate, html-entities and node-html-better-parser (MIT), tslib (0BSD), and a stream decoder ported from pdf.js (Apache-2.0). `assets/pdflib/README.md` lists them.

## Pictures and windows

| Component | What it does here | License |
| --- | --- | --- |
| `PhotoSauce.MagicScaler` | Opens and resizes pictures. | MIT |
| `mermaid` (12.2.0, embedded) | Draws `render_picture`'s diagrams in the headless browser. | MIT |
| `Microsoft.Web.WebView2` (Windows: its loader DLL) | Opens the video and Browser windows. | BSD-3-Clause |
| Unicode's `emoji-test.txt` and CLDR's English annotations | The avatar picker's emoji, names and keywords. | [Unicode License v3](https://www.unicode.org/license.txt) |
| CLDR's `windowsZones.xml` | The clock tools' time zones. | [Unicode License v3](https://www.unicode.org/license.txt) |

`mermaid`'s build bundles d3, dagre, cytoscape, katex and others (MIT, ISC or BSD), elkjs (EPL-2.0) and dompurify (Apache-2.0 or MPL-2.0). `assets/mermaid/README.md` lists them.

## System libraries

* **Windows:** WinMM (sound), WIC (pictures), Media Foundation (camera), GDI and DWM (screen capture, the app's windows), the print spooler, NVML, PDH and DXGI (performance bar), NVAPI (a monitor off the desktop), DPAPI and Credential Manager (secrets), the WebView2 Runtime (YouTube and the Browser window).
* **Windows, too:** Microsoft's Visual C++ runtime (voice, the embedded model), the Event Log API (event logs), the Service Control Manager and Task Scheduler (services, tasks), LDAP (Active Directory), monitor configuration over DDC/CI (monitors), the Recycle bin (deletes), Windows sign-in (UNC shares and `runas`).
* **macOS:** AudioToolbox and Core Audio (sound), ImageIO (pictures), AVFoundation (camera), ScreenCaptureKit (screen capture), AppKit (the app's windows), WebKit (YouTube and the Browser window), IOKit and Metal (performance bar), Security (the Keychain).
* **macOS, too:** CUPS and PDFKit (printing), NetFS (network shares), Carbon (`/keycheck`), the unified log (event logs), Kerberos and GSS (Active Directory, SQL Server sign-in).
