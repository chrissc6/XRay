# XRay 🔬

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.0-blue.svg)]()

> **Universal File Reader CLI** — Extract, inspect, and normalize data from any file type into structured "Evidence Packs" for agent-assisted workflows, automation, and analysis.

XRay is a command-line tool that reads virtually any file format and outputs a normalized JSON structure. It's designed for developers, data engineers, and AI/ML pipelines that need consistent file introspection without format-specific handling.

---

## 🚀 Quick Start

```bash
# Clone and build
git clone https://github.com/chrissc6/XRay.git
cd XRay
dotnet build

# Run directly
dotnet run --project src/XRay.Cli -- report.xlsx
dotnet run --project src/XRay.Cli -- document.pdf -o json

# Or install as global tool (see Installation below)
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

| Type         | Extensions                                                   | Extractor         | Notes                              |
| ------------ | ------------------------------------------------------------ | ----------------- | ---------------------------------- |
| **Text**     | .txt, .json, .xml, .csv, .md, .log, .html, .yaml, .ini, .cfg | TextExtractor     | Auto-detects encoding              |
| **Excel**    | .xlsx, .xls, .xlsm, .xlsb                                    | ExcelExtractor    | Full sheet/cell extraction         |
| **PDF**      | .pdf                                                         | PdfExtractor      | Text, metadata, page count         |
| **Images**   | .jpg, .png, .gif, .bmp, .tiff, .webp                         | ImageExtractor    | EXIF, dimensions, GPS              |
| **Archives** | .zip, .rar, .7z, .tar, .gz, .bz2                             | ArchiveExtractor  | Recursive with zip-bomb protection |
| **Unknown**  | Any                                                          | ForensicExtractor | Hex dump, strings, file signature  |

### OCR Support

Enable OCR for image text extraction:

```bash
xray image.png --ocr
xray scanned-doc.pdf --ocr -o json
```

> **Note:** Requires Tesseract installed and `tessdata` folder accessible.

---

## 📊 Evidence Pack Schema

Every file produces an `EvidencePack` with this structure:

```json
{
  "file": {
    "path": "/path/to/file.xlsx",
    "name": "file.xlsx",
    "extension": ".xlsx",
    "size": 12345,
    "created": "2024-01-15T10:30:00Z",
    "modified": "2024-01-15T10:30:00Z",
    "hash": "sha256:abc123..."
  },
  "type": {
    "detected": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    "category": "spreadsheet",
    "confidence": 1.0
  },
  "metadata": {
    "author": "John Doe",
    "title": "Q4 Report",
    "created": "2024-01-10T08:00:00Z"
  },
  "text": [
    { "content": "Sheet1 content...", "location": { "sheet": "Sheet1" } }
  ],
  "tables": [
    {
      "name": "Sheet1",
      "headers": ["Date", "Amount", "Category"],
      "rows": [
        ["2024-01-01", "100.00", "Sales"],
        ["2024-01-02", "250.00", "Services"]
      ],
      "rowCount": 2
    }
  ],
  "forensic": {
    "magicBytes": "504B0304",
    "signature": "PK (ZIP archive)",
    "entropy": 7.2
  },
  "extraction": {
    "extractor": "ExcelExtractor",
    "duration": "00:00:00.125",
    "warnings": []
  }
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

## 🏗️ Architecture

```
XRay/
├── src/
│   ├── XRay.Core/                    # Core library (reusable)
│   │   ├── Models/
│   │   │   ├── EvidencePack.cs       # Main output model
│   │   │   └── ExtractionOptions.cs  # Configuration
│   │   ├── Extractors/
│   │   │   ├── IExtractor.cs         # Plugin interface
│   │   │   ├── TextExtractor.cs
│   │   │   ├── ExcelExtractor.cs
│   │   │   ├── PdfExtractor.cs
│   │   │   ├── ImageExtractor.cs
│   │   │   ├── ArchiveExtractor.cs
│   │   │   ├── ForensicExtractor.cs
│   │   │   └── OcrExtractor.cs
│   │   ├── Validation/
│   │   │   └── FileValidator.cs      # Validation engine
│   │   ├── Comparison/
│   │   │   └── FileDiffer.cs         # Diff engine
│   │   ├── Export/
│   │   │   └── AgentExporter.cs      # RAG/QA exports
│   │   └── FileInspector.cs          # Main orchestrator
│   └── XRay.Cli/                     # CLI application
│       └── Program.cs                # Command handling
├── tests/
│   ├── XRay.Core.Tests/              # Core library tests
│   └── XRay.Cli.Tests/               # CLI tests
├── .github/workflows/                # CI/CD
├── PLAN.md                           # Development roadmap
├── QUICKSTART.md                     # Getting started guide
└── README.md                         # This file
```

### Extractor Pipeline

```
File → Magic Detection → Select Extractor → Extract → EvidencePack → Output
                              ↓
         [Text|Excel|PDF|Image|Archive|Forensic|OCR]
```

---

## 🔧 Configuration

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

## 📝 License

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

---

<p align="center">
  Made with ❤️ for the developer community
</p>
