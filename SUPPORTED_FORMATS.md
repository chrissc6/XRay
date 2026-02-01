# XRay Supported File Formats 📁

XRay supports **70+ file formats** across **25 specialized extractors**. This document provides a complete reference of all supported file types and what data XRay can extract from each.

---

## Table of Contents

- [Documents](#-documents)
- [Spreadsheets & Data](#-spreadsheets--data)
- [Databases & Storage](#-databases--storage)
- [Communication](#-communication)
- [Media](#-media)
- [eBooks](#-ebooks)
- [Source Code](#-source-code)
- [Configuration Files](#-configuration-files)
- [Logs & Text](#-logs--text)
- [Forensic & Fallback](#-forensic--fallback)
- [Format Detection](#-format-detection)

---

## 📑 Documents

### Word Documents (.docx)
**Extractor:** `WordExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.docx` | `application/vnd.openxmlformats-officedocument.wordprocessingml.document` |

**Extracted Data:**
- Full document text with paragraph structure
- Headers and footers
- Tables with cell data
- Document metadata (author, title, created date, etc.)
- Comments and revisions
- Style information
- Word count statistics

---

### PowerPoint Presentations (.pptx)
**Extractor:** `PowerPointExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.pptx` | `application/vnd.openxmlformats-officedocument.presentationml.presentation` |

**Extracted Data:**
- Slide content and text
- Speaker notes
- Tables within slides
- Shape text content
- Slide titles and subtitles
- Presentation metadata (author, title, slide count)
- Slide order and structure

---

### PDF Documents (.pdf)
**Extractor:** `PdfExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.pdf` | `application/pdf` |

**Extracted Data:**
- Text content per page
- Document metadata (author, title, subject, creator)
- Page count
- Creation and modification dates
- Annotations (when available)
- Document structure

---

### Rich Text Format (.rtf)
**Extractor:** `RtfExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.rtf` | `application/rtf` |

**Extracted Data:**
- Plain text content (formatting stripped)
- Document metadata
- Character count
- Paragraph structure

---

### Markdown (.md)
**Extractor:** `MarkdownExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.md` | `text/markdown` |
| `.markdown` | `text/markdown` |
| `.mdown` | `text/markdown` |
| `.mkd` | `text/markdown` |

**Extracted Data:**
- Heading structure (H1-H6)
- Links (internal and external)
- Images with alt text
- Code blocks with language detection
- YAML frontmatter metadata
- Task lists / checkboxes
- Tables
- Blockquotes

---

### HTML Documents (.html)
**Extractor:** `HtmlExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.html` | `text/html` |
| `.htm` | `text/html` |
| `.xhtml` | `application/xhtml+xml` |

**Extracted Data:**
- Page title
- Meta tags (description, keywords, Open Graph, Twitter Cards)
- Headings structure
- Links (internal, external, anchor)
- Images with src and alt
- Scripts and stylesheets
- Text content
- Framework detection (React, Vue, Angular, etc.)
- Semantic structure (header, nav, main, footer)

---

## 📊 Spreadsheets & Data

### Excel Spreadsheets (.xlsx, .xls)
**Extractor:** `ExcelExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.xlsx` | `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` |
| `.xls` | `application/vnd.ms-excel` |
| `.xlsm` | `application/vnd.ms-excel.sheet.macroEnabled.12` |
| `.xlsb` | `application/vnd.ms-excel.sheet.binary.macroEnabled.12` |

**Extracted Data:**
- All sheets with names
- Cell data with headers
- Formulas (as text)
- Named ranges
- Cell styles and formatting
- Row and column counts
- Workbook metadata

---

### CSV / TSV Files (.csv, .tsv)
**Extractor:** `CsvExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.csv` | `text/csv` |
| `.tsv` | `text/tab-separated-values` |

**Extracted Data:**
- Headers (first row)
- All data rows
- Column statistics (empty count, unique values)
- Delimiter detection (comma, tab, semicolon, pipe)
- Row and column counts
- Data type inference per column

---

### JSON Files (.json)
**Extractor:** `JsonExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.json` | `application/json` |
| `.jsonc` | `application/json` |
| `.json5` | `application/json` |

**Extracted Data:**
- Full parsed structure
- Schema inference (object shape, array types)
- Nested object depth
- Array element counts
- Key listing at each level
- Data type analysis
- Comments (in jsonc/json5)

---

### XML Documents (.xml)
**Extractor:** `XmlExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.xml` | `application/xml` |
| `.xsl` | `application/xslt+xml` |
| `.xslt` | `application/xslt+xml` |
| `.xsd` | `application/xml` |
| `.svg` | `image/svg+xml` |

**Extracted Data:**
- Root element and structure
- All elements with attributes
- Namespace declarations
- Text content
- Element hierarchy
- Attribute key-value pairs
- XPath-ready structure

---

### YAML Files (.yaml, .yml)
**Extractor:** `YamlExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.yaml` | `application/x-yaml` |
| `.yml` | `application/x-yaml` |

**Extracted Data:**
- Full parsed structure
- Multi-document support
- Anchors and aliases
- Nested objects and arrays
- Key listing
- Data type inference
- Comments (preserved as metadata)

---

## 🗄️ Databases & Storage

### SQLite Databases (.db, .sqlite)
**Extractor:** `DatabaseExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.db` | `application/x-sqlite3` |
| `.sqlite` | `application/x-sqlite3` |
| `.sqlite3` | `application/x-sqlite3` |

**Extracted Data:**
- Table names and schemas
- Column definitions (name, type, nullable, primary key)
- Row counts per table
- Index information
- Foreign key relationships
- Sample data (configurable rows)
- Database metadata

---

### Archive Files (.zip, .rar, .7z)
**Extractor:** `ArchiveExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.zip` | `application/zip` |
| `.rar` | `application/vnd.rar` |
| `.7z` | `application/x-7z-compressed` |
| `.tar` | `application/x-tar` |
| `.gz` | `application/gzip` |
| `.bz2` | `application/x-bzip2` |
| `.xz` | `application/x-xz` |
| `.tar.gz` | `application/gzip` |
| `.tgz` | `application/gzip` |

**Extracted Data:**
- File listing with paths
- Compressed and uncompressed sizes
- Compression ratios
- File count
- Directory structure
- Nested archive detection
- Zip-bomb protection metrics

---

## 📧 Communication

### Email Messages (.eml, .msg)
**Extractor:** `EmailExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.eml` | `message/rfc822` |
| `.msg` | `application/vnd.ms-outlook` |

**Extracted Data:**
- From, To, CC, BCC addresses
- Subject line
- Date sent/received
- Body content (plain text and HTML)
- Attachments (names, sizes, types)
- Message headers
- Reply-to and threading info
- Priority flags

---

### Calendar Files (.ics, .vcs)
**Extractor:** `CalendarExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.ics` | `text/calendar` |
| `.ical` | `text/calendar` |
| `.vcs` | `text/x-vcalendar` |

**Extracted Data:**
- Events (summary, description, location)
- Start and end times
- Recurrence rules
- Attendees and organizer
- Alarms/reminders
- Todo items
- Calendar metadata (name, timezone)
- Status (confirmed, tentative, cancelled)

---

## 🖼️ Media

### Images (.jpg, .png, .gif, etc.)
**Extractor:** `ImageExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.jpg` / `.jpeg` | `image/jpeg` |
| `.png` | `image/png` |
| `.gif` | `image/gif` |
| `.bmp` | `image/bmp` |
| `.tiff` / `.tif` | `image/tiff` |
| `.webp` | `image/webp` |
| `.ico` | `image/x-icon` |
| `.heic` | `image/heic` |

**Extracted Data:**
- Dimensions (width, height)
- Color depth and format
- EXIF metadata:
  - Camera make and model
  - Exposure settings
  - GPS coordinates
  - Date taken
  - Orientation
- File size and compression

---

### Audio Files (.mp3, .flac, .wav, etc.)
**Extractor:** `AudioExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.mp3` | `audio/mpeg` |
| `.flac` | `audio/flac` |
| `.wav` | `audio/wav` |
| `.m4a` | `audio/mp4` |
| `.aac` | `audio/aac` |
| `.ogg` | `audio/ogg` |
| `.wma` | `audio/x-ms-wma` |
| `.aiff` | `audio/aiff` |
| `.opus` | `audio/opus` |

**Extracted Data:**
- Duration
- Bitrate and sample rate
- Channels (mono/stereo)
- ID3 tags:
  - Title, artist, album
  - Track number
  - Year
  - Genre
  - Album art (presence)
- Codec information

---

### Video Files (.mp4, .avi, .mkv, etc.)
**Extractor:** `VideoExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.mp4` | `video/mp4` |
| `.avi` | `video/x-msvideo` |
| `.mkv` | `video/x-matroska` |
| `.mov` | `video/quicktime` |
| `.wmv` | `video/x-ms-wmv` |
| `.webm` | `video/webm` |
| `.flv` | `video/x-flv` |
| `.m4v` | `video/x-m4v` |
| `.mpeg` / `.mpg` | `video/mpeg` |

**Extracted Data:**
- Duration
- Resolution (width x height)
- Frame rate
- Video codec
- Audio codec
- Bitrate
- Container format
- Creation date
- Embedded metadata

---

## 📚 eBooks

### EPUB (.epub)
**Extractor:** `EBookExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.epub` | `application/epub+zip` |

**Extracted Data:**
- Book metadata (title, author, publisher, ISBN)
- Table of contents
- Chapter content
- Cover image info
- Language
- Publication date
- Description/synopsis

---

### FictionBook (.fb2)
**Extractor:** `EBookExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.fb2` | `application/x-fictionbook` |

**Extracted Data:**
- Book metadata
- Full text content
- Author information
- Genre classification
- Annotations

---

### Kindle/Mobipocket (.mobi, .azw)
**Extractor:** `EBookExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.mobi` | `application/x-mobipocket-ebook` |
| `.azw` | `application/vnd.amazon.ebook` |
| `.azw3` | `application/vnd.amazon.ebook` |

**Extracted Data:**
- Book metadata
- Title and author
- ASIN (Amazon identifier)
- Basic content structure

---

### Comic Book Archives (.cbz, .cbr)
**Extractor:** `EBookExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.cbz` | `application/vnd.comicbook+zip` |
| `.cbr` | `application/vnd.comicbook-rar` |

**Extracted Data:**
- Page count
- Page list with filenames
- Cover image info
- Archive structure
- Image dimensions (first page)

---

## 💻 Source Code

**Extractor:** `SourceCodeExtractor`

Supports **30+ programming languages** with intelligent parsing for each.

### Languages Supported

| Language | Extensions |
|----------|------------|
| **C#** | `.cs` |
| **JavaScript** | `.js`, `.jsx`, `.mjs`, `.cjs` |
| **TypeScript** | `.ts`, `.tsx`, `.mts`, `.cts` |
| **Python** | `.py`, `.pyw`, `.pyi` |
| **Java** | `.java` |
| **Kotlin** | `.kt`, `.kts` |
| **Go** | `.go` |
| **Rust** | `.rs` |
| **C** | `.c`, `.h` |
| **C++** | `.cpp`, `.hpp`, `.cc`, `.cxx`, `.hxx` |
| **Ruby** | `.rb`, `.rake`, `.gemspec` |
| **PHP** | `.php`, `.phtml` |
| **Swift** | `.swift` |
| **Scala** | `.scala`, `.sc` |
| **Objective-C** | `.m`, `.mm` |
| **Shell** | `.sh`, `.bash`, `.zsh`, `.fish` |
| **PowerShell** | `.ps1`, `.psm1`, `.psd1` |
| **Perl** | `.pl`, `.pm` |
| **Lua** | `.lua` |
| **R** | `.r`, `.R` |
| **Dart** | `.dart` |
| **Elixir** | `.ex`, `.exs` |
| **Erlang** | `.erl`, `.hrl` |
| **Haskell** | `.hs`, `.lhs` |
| **F#** | `.fs`, `.fsx`, `.fsi` |
| **Clojure** | `.clj`, `.cljs`, `.cljc`, `.edn` |
| **Vue** | `.vue` |
| **Svelte** | `.svelte` |
| **SQL** | `.sql` |
| **GraphQL** | `.graphql`, `.gql` |

**Extracted Data:**
- Classes and interfaces
- Functions and methods
- Import/require statements
- Export declarations
- TODO/FIXME/HACK comments
- Docstrings and documentation comments
- Decorators/attributes
- Complexity metrics
- Line counts (code, comments, blank)

---

## ⚙️ Configuration Files

**Extractor:** `ConfigExtractor`

### INI Files
| Extension | Description |
|-----------|-------------|
| `.ini` | Windows INI format |
| `.cfg` | Generic config |
| `.conf` | Unix-style config |

**Extracted Data:**
- Sections
- Key-value pairs per section
- Comments

### Environment Files
| Extension | Description |
|-----------|-------------|
| `.env` | Environment variables |
| `.env.local` | Local overrides |
| `.env.development` | Development settings |
| `.env.production` | Production settings |
| `.env.*` | Any env variant |

**Extracted Data:**
- Variable names and values
- Variable references (${VAR})
- Comments

### TOML Files
| Extension | Description |
|-----------|-------------|
| `.toml` | TOML format |
| `Cargo.toml` | Rust packages |
| `pyproject.toml` | Python projects |

**Extracted Data:**
- Tables and sections
- Key-value pairs
- Arrays and inline tables
- Nested structures

### Properties Files
| Extension | Description |
|-----------|-------------|
| `.properties` | Java properties |

**Extracted Data:**
- Key-value pairs
- Multiline values
- Comments

---

## 📋 Logs & Text

### Log Files (.log)
**Extractor:** `LogExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.log` | `text/plain` |

**Extracted Data:**
- Log entries with timestamps
- Log levels (ERROR, WARN, INFO, DEBUG, TRACE)
- Error and warning counts
- Timestamp patterns detected
- Log format detection
- First and last entry timestamps
- Exception stack traces
- Message patterns

---

### Plain Text (.txt)
**Extractor:** `TextExtractor`

| Extension | MIME Type |
|-----------|-----------|
| `.txt` | `text/plain` |
| Any unknown text | Auto-detected |

**Extracted Data:**
- Full text content
- Encoding detection (UTF-8, UTF-16, ASCII, etc.)
- Line count
- Character count
- Line ending style (CRLF, LF)

---

## 🔬 Forensic & Fallback

### Unknown/Binary Files
**Extractor:** `ForensicExtractor`

Handles any file that doesn't match a specific extractor.

**Extracted Data:**
- Magic bytes (first 16 bytes in hex)
- File signature identification
- Entropy analysis (randomness score)
- Printable strings extraction
- Hex dump preview
- File size
- Binary vs text detection

---

### OCR (Optical Character Recognition)
**Extractor:** `OcrExtractor`

Enables text extraction from images when `--ocr` flag is used.

**Requirements:**
- Tesseract OCR installed
- `tessdata` folder with language data

**Supported Image Formats:**
- All formats supported by ImageExtractor
- Scanned PDFs (when combined with PdfExtractor)

**Extracted Data:**
- Recognized text content
- Confidence scores
- Text regions/blocks

---

## 🔍 Format Detection

XRay uses multiple methods to identify file types:

### 1. Magic Bytes
Examines the first bytes of a file to identify format:

| Bytes (Hex) | Format |
|-------------|--------|
| `50 4B 03 04` | ZIP/DOCX/XLSX/PPTX |
| `25 50 44 46` | PDF |
| `FF D8 FF` | JPEG |
| `89 50 4E 47` | PNG |
| `47 49 46 38` | GIF |
| `52 61 72 21` | RAR |
| `37 7A BC AF` | 7-Zip |
| `1F 8B 08` | GZIP |
| `42 5A 68` | BZIP2 |
| `53 51 4C 69 74 65` | SQLite |
| `49 44 33` | MP3 (ID3) |
| `66 74 79 70` | MP4/M4A |

### 2. Extension Mapping
Falls back to extension-based detection when magic bytes are inconclusive.

### 3. Content Analysis
For text-based formats, analyzes content patterns:
- XML declaration: `<?xml`
- JSON structure: `{` or `[`
- YAML indicators: `---` or key-value patterns
- HTML tags: `<!DOCTYPE html>` or `<html>`

---

## 📈 Extractor Priority

When multiple extractors can handle a file, XRay uses priority ordering:

1. **Format-Specific** (Word, Excel, PDF, etc.) - Highest priority
2. **Structured Data** (JSON, XML, YAML, CSV)
3. **Code/Config** (SourceCode, Config, Log)
4. **Media** (Image, Audio, Video)
5. **Generic Text** (TextExtractor)
6. **Forensic** (ForensicExtractor) - Lowest priority, always succeeds

---

## 🚀 Usage Examples

```bash
# Inspect a Word document
xray report.docx -o json --pretty

# Extract code structure from Python files
xray ./src -i "*.py" --recursive

# Analyze a database
xray data.sqlite -o md

# Parse configuration files
xray config.yaml
xray settings.json
xray app.env

# Extract email content
xray message.eml -o json

# Get video metadata
xray video.mp4

# Scan log files for errors
xray application.log -o json
```

---

## 📝 Notes

- **Encoding:** Text-based formats auto-detect encoding (UTF-8, UTF-16, ISO-8859-1, etc.)
- **Large Files:** Extractors stream content when possible to handle large files efficiently
- **Nested Archives:** Archive extraction supports configurable recursion depth
- **Binary Safety:** All extractors handle binary data safely without corruption
- **Error Handling:** Partial extraction is attempted even when errors occur

---

*Last updated: February 2026*
*XRay Version: 1.0.0*
