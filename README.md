# XRay 🔬

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

> **Universal File Reader CLI** — Extract, inspect, and normalize data from any file type into structured "Evidence Packs" for agent-assisted workflows, automation, and analysis.

XRay is a command-line tool that reads virtually any file format and outputs a normalized JSON structure. It's designed for developers, data engineers, and AI/ML pipelines that need consistent file introspection without format-specific handling.

---

## 🚀 Quick Start

### Run from Source

```bash
git clone https://github.com/chrissc6/XRay.git
cd XRay
dotnet build

# Inspect a file
dotnet run --project src/XRay.Cli -- report.xlsx
dotnet run --project src/XRay.Cli -- document.pdf -o json
```

### After Installing as Global Tool

See [Installation](#-installation) to set up the `xray` command, then:

```bash
xray report.xlsx
xray diff old.xlsx new.xlsx
xray validate data.xlsx --ruleset excel
```

📖 **See [QUICKSTART.md](QUICKSTART.md) for a complete tutorial.**

---

## ✨ Features

| Feature                     | Description                                                |
| --------------------------- | ---------------------------------------------------------- |
| **🔍 Magic-Byte Detection** | Identifies file types by content, not just extension       |
| **📦 Normalized Output**    | Every file produces the same EvidencePack JSON schema      |
| **🔌 Plugin Architecture**  | Modular extractors for different file types                |
| **🤖 Agent-Friendly**       | Structured JSON, meaningful exit codes, RAG-ready exports  |
| **👁️ Folder Watch**         | Monitor directories for new/changed files in real-time     |
| **✅ Validation Engine**    | Rule-based validation with 18+ built-in rule types         |
| **📊 File Comparison**      | Diff command with metadata, text, and structure comparison |
| **📁 Archive Support**      | Extract from ZIP, RAR, 7z, TAR with zip-bomb protection    |
| **🔤 OCR Integration**      | Optional Tesseract OCR for image text extraction           |
| **🔗 MCP Server**           | Model Context Protocol server for direct AI agent integration |

---

## 📥 Installation

### Option 1: Build from Source (Recommended)

```bash
git clone https://github.com/chrissc6/XRay.git
cd XRay
dotnet build
dotnet run --project src/XRay.Cli -- myfile.pdf
```

### Option 2: Install as Global Tool (Local Package)

```bash
# Clone and build
git clone https://github.com/chrissc6/XRay.git
cd XRay

# Build the NuGet package
dotnet pack src/XRay.Cli -c Release -o ./nupkg

# Install as global tool from local package
dotnet tool install --global --add-source ./nupkg XRay.Cli

# Now run from anywhere
xray myfile.pdf
```

To uninstall: `dotnet tool uninstall --global XRay.Cli`

---

## 📖 Commands Reference

### `xray <path>` — Inspect File or Folder

```bash
# Single file
xray report.xlsx
xray report.xlsx -o json --pretty
xray report.xlsx -o md --out report.md

# Folder scan
xray ./documents
xray ./documents -i "*.pdf" --recursive
```

### `xray scan <folder>` — Batch Scan

```bash
xray scan ./data -i "*.xlsx" -o json --out results.json
xray scan ./logs -i "*.log" --mode text
```

### `xray watch <folder>` — Monitor Directory

```bash
# Watch for new files
xray watch ./inbox --out ./processed

# Watch with filter
xray watch ./uploads -i "*.pdf" -o json
```

### `xray diff <file1> <file2>` — Compare Files

```bash
xray diff old.xlsx new.xlsx
xray diff v1.pdf v2.pdf -o json
xray diff config1.json config2.json -o md
```

### `xray validate <file>` — Validate with Rules

```bash
# Use built-in ruleset
xray validate data.xlsx --ruleset excel
xray validate report.csv --ruleset csv

# Use custom ruleset
xray validate data.xlsx --ruleset ./my-rules.json
```

---

## ⚙️ Options

### Global Options

| Option              | Short | Description                                               |
| ------------------- | ----- | --------------------------------------------------------- |
| `--output <format>` | `-o`  | Output format: `text`, `json`, `md`, `qa`, `rag`, `jsonl` |
| `--mode <mode>`     | `-m`  | Extraction mode (see below)                               |
| `--pretty`          |       | Pretty-print JSON output                                  |
| `--quiet`           | `-q`  | Suppress non-critical console output                      |
| `--out <path>`      |       | Write output to file instead of stdout                    |
| `--recursive`       | `-r`  | Recurse into archives and nested containers               |
| `--ocr`             |       | Enable Tesseract OCR for images                           |
| `--include <glob>`  | `-i`  | Filter files by glob pattern                              |
| `--version`         |       | Show version information                                  |
| `--help`            | `-h`  | Show help                                                 |

### Extraction Modes (`-m, --mode`)

| Mode       | Description                                            |
| ---------- | ------------------------------------------------------ |
| `summary`  | Default. Quick overview with basic content             |
| `full`     | Extract everything possible from the file              |
| `metadata` | File info only (fast, safe for large files)            |
| `text`     | Text content only, no tables or metadata               |
| `tables`   | Tables only (Excel, CSV, HTML tables)                  |
| `forensic` | Best-effort: strings scan, hex preview, file signature |

### Output Formats (`-o, --output`)

| Format  | Description                      | Use Case            |
| ------- | -------------------------------- | ------------------- |
| `text`  | Human-readable console output    | Interactive use     |
| `json`  | Full EvidencePack JSON           | Programmatic access |
| `md`    | Markdown report                  | Documentation       |
| `qa`    | Agent-optimized Q&A context      | LLM prompts         |
| `rag`   | Chunked format for embeddings    | Vector databases    |
| `jsonl` | JSON Lines (one object per line) | Batch processing    |

---

## 📄 Supported File Types

XRay supports **70+ file formats** across **25 specialized extractors** including:

- **Documents:** Word, PowerPoint, PDF, RTF, Markdown, HTML
- **Data:** Excel, CSV, JSON, XML, YAML, SQLite
- **Media:** Images (with EXIF), Audio (ID3 tags), Video
- **Code:** 30+ programming languages
- **And more:** Email, Calendar, eBooks, Archives, Config files, Logs

📖 **See [SUPPORTED_FORMATS.md](SUPPORTED_FORMATS.md) for the complete list with details on what data is extracted from each format.**

---

## 📊 Evidence Pack Schema

Every file produces an `EvidencePack` with this structure:

```json
{
  "schemaVersion": "1.0",
  "toolVersion": "1.0.0",
  "file": {
    "path": "/path/to/file.xlsx",
    "fileName": "file.xlsx",
    "extension": ".xlsx",
    "sizeBytes": 12345,
    "sha256": "abc123def456...",
    "detectedType": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    "detectedTypeConfidence": 1.0,
    "created": "2024-01-15T10:30:00Z",
    "modified": "2024-01-15T10:30:00Z"
  },
  "metadata": {
    "author": "John Doe",
    "title": "Q4 Report",
    "sheetCount": 2,
    "sheetNames": ["Sheet1", "Summary"]
  },
  "content": {
    "textChunks": [
      { "text": "Sheet1 content...", "location": { "sheet": "Sheet1" } }
    ],
    "tables": [
      {
        "name": "Sheet1",
        "headers": ["Date", "Amount", "Category"],
        "rows": [
          ["2024-01-01", 100.00, "Sales"],
          ["2024-01-02", 250.00, "Services"]
        ],
        "rowCount": 2,
        "columnCount": 3
      }
    ],
    "images": [],
    "attachments": []
  },
  "analysis": {
    "stringsPreview": [],
    "fileSignature": "PK (ZIP/Office Open XML)",
    "hexPreview": "504B0304..."
  },
  "telemetry": {
    "extractorsUsed": ["ExcelExtractor"],
    "timingMs": 125,
    "truncated": false,
    "safetyTriggered": []
  },
  "errors": [],
  "warnings": [],
  "status": "success",
  "children": []
}
```

---

## ✅ Validation Rules

XRay includes a powerful validation engine with 18+ rule types.

### Built-in Rulesets

| Ruleset        | Description                                            |
| -------------- | ------------------------------------------------------ |
| `excel`        | Excel best practices (headers, empty rows, data types) |
| `csv`          | CSV validation (headers, consistent columns)           |
| `data-quality` | General data quality checks                            |

### Rule Types

| Rule                    | Description                       |
| ----------------------- | --------------------------------- |
| `required-columns`      | Specific columns must exist       |
| `no-empty-rows`         | No completely empty rows          |
| `no-empty-headers`      | All columns must have headers     |
| `column-type`           | Column values match expected type |
| `min-rows` / `max-rows` | Row count constraints             |
| `unique-column`         | Column values must be unique      |
| `regex-match`           | Column values match pattern       |
| `date-format`           | Dates in expected format          |
| `numeric-range`         | Numbers within min/max            |
| `no-duplicates`         | No duplicate rows                 |
| `file-size`             | File size constraints             |
| `required-sheets`       | Excel must have specific sheets   |
| `encoding`              | File encoding validation          |

### Custom Rules

Create a JSON file with your rules:

```json
{
  "name": "my-rules",
  "description": "Custom validation rules",
  "rules": [
    {
      "type": "required-columns",
      "columns": ["ID", "Name", "Email"],
      "severity": "error"
    },
    {
      "type": "regex-match",
      "column": "Email",
      "pattern": "^[\\w.-]+@[\\w.-]+\\.\\w+$",
      "severity": "warning"
    },
    {
      "type": "min-rows",
      "min": 1,
      "severity": "error"
    }
  ]
}
```

```bash
xray validate data.xlsx --ruleset ./my-rules.json
```

---

## 🔄 Exit Codes

| Code | Meaning           | Description                          |
| ---- | ----------------- | ------------------------------------ |
| `0`  | Success           | File processed successfully          |
| `1`  | User Error        | Bad arguments, file not found        |
| `2`  | Partial           | Unsupported type, partial extraction |
| `3`  | Failed            | Extraction completely failed         |
| `4`  | Validation Failed | File failed validation rules         |

Use in scripts:

```bash
xray data.xlsx || echo "Extraction failed with code $?"
```

---

### Extractor Pipeline

```
File → Magic Detection → Select Extractor → Extract → EvidencePack → Output
                              ↓
    ┌─────────────────────────────────────────────────────────────────┐
    │  Documents: Word | PowerPoint | PDF | RTF | Markdown | HTML     │
    │  Data: Excel | CSV | JSON | XML | YAML | Database               │
    │  Media: Image | Audio | Video | EBook                           │
    │  Code: SourceCode (30+ languages) | Config | Log                │
    │  Communication: Email | Calendar                                │
    │  Other: Archive | OCR | Forensic (fallback)                     │
    └─────────────────────────────────────────────────────────────────┘
```

---

## 🔧 Configuration

XRay supports configuration files for persistent settings. CLI arguments always override config file values.

### Config File Locations

XRay searches for config files in this order:

1. Current directory → parent directories (walks up)
2. Home directory (`~/`)
3. XDG config (`~/.config/xray/`)
4. Windows AppData (`%APPDATA%\XRay\`)

**Supported filenames:** `xray.config.json`, `.xrayrc`, `.xrayrc.json`

### Sample Configuration

```json
{
  "outputFormat": "text",
  "mode": "summary",
  "prettyPrint": false,
  "enableOcr": false,
  "tessdataPath": "/usr/share/tesseract-ocr/4.00/tessdata",
  "cache": {
    "enabled": true,
    "directory": null,
    "maxAgeDays": 7
  },
  "limits": {
    "maxBytes": 104857600,
    "timeoutMs": 30000,
    "maxTableRows": 1000,
    "maxTextChunks": 1000,
    "maxEmbedded": 100,
    "zipMaxFiles": 1000,
    "zipMaxTotalBytes": 524288000,
    "maxDepth": 5
  },
  "excludePatterns": [
    "**/node_modules/**",
    "**/.git/**",
    "**/bin/**",
    "**/obj/**"
  ],
  "extractors": {
    "excel": { "firstRowAsHeader": true },
    "csv": { "delimiter": "," }
  }
}
```

### Using a Custom Config

```bash
# Use specific config file
xray report.xlsx --config ./my-config.json

# Or place xray.config.json in your project root
```

### Environment Variables

| Variable             | Description                          |
| -------------------- | ------------------------------------ |
| `XRAY_TESSDATA`      | Path to Tesseract tessdata folder    |
| `XRAY_CACHE_DIR`     | SQLite cache directory               |
| `XRAY_MAX_FILE_SIZE` | Maximum file size to process (bytes) |

### Cache

XRay caches extraction results in SQLite for faster re-processing:

```bash
# Cache is stored in:
# Windows: %LOCALAPPDATA%\XRay\cache.db
# Linux/Mac: ~/.local/share/XRay/cache.db
```

---

## 🤖 Agent Integration

XRay is designed for AI/LLM workflows:

### RAG Pipeline

```bash
# Export chunked content for embeddings
xray documents/ -o rag --out chunks.json

# Each chunk includes source location for citations
```

### Q&A Context

```bash
# Generate context for LLM prompts
xray report.xlsx -o qa
```

Output:

```
=== FILE CONTEXT ===
File: report.xlsx (Excel Spreadsheet)
Size: 45.2 KB | Modified: 2024-01-15

=== CONTENT ===
[Sheet: Sales]
Date | Amount | Category
2024-01-01 | 100.00 | Revenue
...

=== END CONTEXT ===
```

### Batch Processing

```bash
# JSON Lines for streaming
xray documents/ -o jsonl --out evidence.jsonl

# Process line by line
cat evidence.jsonl | jq '.file.name'
```

---

## 📚 Examples

### Basic Inspection

```bash
# Quick look at a file
xray invoice.pdf

# Full extraction with JSON output
xray invoice.pdf -o json --pretty > invoice.json

# Metadata only (fast)
xray large-file.zip -m metadata
```

### Batch Processing

```bash
# Scan all Excel files
xray scan ./reports -i "*.xlsx" -o json --out results.json

# Watch inbox for new PDFs
xray watch ./inbox -i "*.pdf" --out ./processed
```

### Validation Pipeline

```bash
# Validate all CSV files
for f in data/*.csv; do
  xray validate "$f" --ruleset csv || echo "FAILED: $f"
done
```

### File Comparison

```bash
# Compare before/after
xray diff original.xlsx modified.xlsx -o md > changes.md
```

### Archive Inspection

```bash
# Inspect archive contents
xray backup.zip

# Recursively extract and inspect contents
xray backup.zip --recursive -o json
```

---

## 🛠️ Development

### Build

```bash
dotnet build
```

### Test

```bash
dotnet test
```

### Package

```bash
dotnet pack src/XRay.Cli -c Release -o ./nupkg
```

### Install Local Build

```bash
dotnet tool install --global --add-source ./nupkg XRay.Cli
```

---

## � MCP Server (AI Agent Integration)

XRay includes an MCP (Model Context Protocol) server that allows AI agents to directly access file inspection capabilities without shelling out to the CLI.

### Building the MCP Server

```bash
dotnet build src/XRay.Mcp
```

### Available Tools

| Tool | Description |
|------|-------------|
| `xray_inspect` | Inspect a file and extract contents, metadata, and structure |
| `xray_scan` | Scan a directory and inspect all matching files |
| `xray_diff` | Compare two files and show differences |
| `xray_validate` | Validate a file against a ruleset |
| `xray_metadata` | Get file metadata only (fast inspection) |

### Claude Desktop Configuration

Add to your `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "xray": {
      "command": "dotnet",
      "args": ["C:/path/to/XRay.Mcp.dll"]
    }
  }
}
```

📖 **See [src/XRay.Mcp/README.md](src/XRay.Mcp/README.md) for full documentation.**

---

## �📝 License

MIT License - see [LICENSE](LICENSE) for details.

---

## 🙏 Acknowledgments

Built with:

- [Spectre.Console](https://spectreconsole.net/) - Beautiful console output
- [ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader) - Excel parsing
- [PdfPig](https://github.com/UglyToad/PdfPig) - PDF extraction
- [MetadataExtractor](https://github.com/drewnoakes/metadata-extractor-dotnet) - Image EXIF
- [SharpCompress](https://github.com/adamhathcock/sharpcompress) - Archive handling
- [DiffPlex](https://github.com/mmanela/diffplex) - Text diffing
- [Tesseract](https://github.com/tesseract-ocr/tesseract) - OCR engine
- [Mime-Detective](https://github.com/MediatedCommunications/Mime-Detective) - Magic-byte file detection
- [ModelContextProtocol](https://github.com/modelcontextprotocol/csharp-sdk) - MCP server SDK

---

<p align="center">
  Made with ❤️ for the developer community
</p>
