# XRay Quick Start Guide 🚀

Get up and running with XRay in 5 minutes.

---

## 📦 Installation

### Option A: Build and Run from Source

```bash
# Clone the repository
git clone https://github.com/chrissc6/XRay.git
cd XRay

# Build
dotnet build

# Run directly (use -- to pass arguments)
dotnet run --project src/XRay.Cli -- myfile.xlsx
dotnet run --project src/XRay.Cli -- --version
```

### Option B: Install as Global Tool (Local Package)

```bash
# Clone and build
git clone https://github.com/chrissc6/XRay.git
cd XRay

# Create NuGet package
dotnet pack src/XRay.Cli -c Release -o ./nupkg

# Install globally from local package
dotnet tool install --global --add-source ./nupkg XRay.Cli

# Verify installation
xray --version
# Output: XRay v1.0.0

# Now run from anywhere
xray myfile.xlsx
```

To uninstall: `dotnet tool uninstall --global XRay.Cli`

---

## 🎯 Your First Inspection

### Inspect Any File

```bash
xray myfile.xlsx
# Or if running from source:
dotnet run --project src/XRay.Cli -- myfile.xlsx
```

**Example output:**

```
╭─────────────────────────────────────────────────────────────╮
│                     📄 File Evidence                        │
╰─────────────────────────────────────────────────────────────╯

FILE: myfile.xlsx
Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet
Size: 15.2 KB
Modified: 2024-01-15 10:30:00

METADATA:
  Author: John Doe
  Created: 2024-01-10

TABLES:
  Sheet1 (3 columns × 100 rows)
  ├── ID | Name | Email
  └── ...

✓ Extracted successfully in 125ms
```

### Get JSON Output

```bash
xray myfile.xlsx -o json --pretty
```

### Save to File

```bash
xray myfile.xlsx -o json --out evidence.json
```

---

## 📂 Common Tasks

### Task 1: Inspect a PDF

```bash
xray report.pdf
```

Shows: page count, text content, metadata (author, title, creation date).

### Task 2: Scan a Folder

```bash
xray ./documents
```

Scans all files in the folder and shows a summary.

### Task 3: Filter by Type

```bash
xray scan ./data -i "*.xlsx"
```

Only process Excel files.

### Task 4: Watch for New Files

```bash
xray watch ./inbox --out ./processed
```

Monitors `./inbox` and writes evidence packs to `./processed` when files arrive.

### Task 5: Compare Two Files

```bash
xray diff old-version.xlsx new-version.xlsx
```

Shows what changed between two versions.

### Task 6: Validate Data

```bash
xray validate data.xlsx --ruleset excel
```

Checks the file against quality rules.

---

## 🔧 Output Formats

| Format         | Command                   | Use Case                  |
| -------------- | ------------------------- | ------------------------- |
| Text (default) | `xray file.xlsx`          | Quick human-readable view |
| JSON           | `xray file.xlsx -o json`  | Programmatic access       |
| Markdown       | `xray file.xlsx -o md`    | Documentation             |
| Q&A Context    | `xray file.xlsx -o qa`    | LLM prompts               |
| RAG Chunks     | `xray file.xlsx -o rag`   | Vector embeddings         |
| JSON Lines     | `xray file.xlsx -o jsonl` | Batch processing          |

---

## 🎚️ Extraction Modes

Control how much data to extract:

```bash
# Quick overview (default)
xray file.xlsx -m summary

# Everything possible
xray file.xlsx -m full

# Just file info (fast!)
xray file.xlsx -m metadata

# Text content only
xray file.xlsx -m text

# Tables only
xray file.xlsx -m tables

# Forensic analysis (unknown files)
xray mystery.bin -m forensic
```

---

## 📊 Real-World Examples

### Example 1: Process Invoice PDFs

```bash
# Scan all invoices
xray scan ./invoices -i "*.pdf" -o json --out all-invoices.json

# View one invoice
xray ./invoices/invoice-001.pdf
```

### Example 2: Data Quality Check

```bash
# Check if Excel file meets standards
xray validate sales-report.xlsx --ruleset excel

# Output:
# ✓ has-headers: PASS
# ✓ no-empty-rows: PASS
# ✗ required-columns: FAIL - Missing column: 'Date'
```

### Example 3: Before/After Comparison

```bash
# Compare original vs edited
xray diff report-v1.xlsx report-v2.xlsx -o md > changes.md
```

### Example 4: Archive Inspection

```bash
# See what's in a ZIP
xray backup.zip

# Extract and inspect all contents
xray backup.zip --recursive -o json
```

### Example 5: Image Metadata

```bash
# Get EXIF data from photos
xray vacation.jpg

# Output includes:
# - Camera make/model
# - Date taken
# - GPS coordinates (if available)
# - Image dimensions
```

### Example 6: Enable OCR

```bash
# Extract text from images
xray scanned-document.png --ocr
```

> **Note:** Requires Tesseract installed on your system.

---

## 🔄 Automation & Scripting

### Bash Script

```bash
#!/bin/bash
# Process all Excel files in a folder

for file in data/*.xlsx; do
  echo "Processing: $file"
  xray "$file" -o json --out "output/$(basename "$file" .xlsx).json"
done
```

### PowerShell Script

```powershell
# Process all PDFs
Get-ChildItem -Path .\documents -Filter *.pdf | ForEach-Object {
    Write-Host "Processing: $($_.Name)"
    xray $_.FullName -o json --out ".\output\$($_.BaseName).json"
}
```

### Check Exit Codes

```bash
xray data.xlsx
if [ $? -eq 0 ]; then
  echo "Success!"
elif [ $? -eq 2 ]; then
  echo "Partial extraction (check warnings)"
else
  echo "Failed!"
fi
```

---

## 🤖 AI/LLM Integration

### Generate Context for ChatGPT/Claude

```bash
# Create Q&A-ready context
xray report.xlsx -o qa > context.txt

# Use in your prompt:
# "Based on the following file context, answer: ..."
```

### Prepare for RAG Pipeline

```bash
# Export chunks for embeddings
xray documents/ -o rag --out chunks.json

# Each chunk has source info for citations
```

### Batch for Fine-tuning

```bash
# JSON Lines format
xray training-docs/ -o jsonl --out dataset.jsonl
```

---

## ✅ Validation Cheat Sheet

### Built-in Rulesets

| Ruleset        | Command                  | Best For         |
| -------------- | ------------------------ | ---------------- |
| `excel`        | `--ruleset excel`        | Excel/XLSX files |
| `csv`          | `--ruleset csv`          | CSV files        |
| `data-quality` | `--ruleset data-quality` | General checks   |

### Common Validations

```bash
# Excel must have headers
xray validate file.xlsx --ruleset excel

# CSV must have consistent columns
xray validate data.csv --ruleset csv

# Custom rules
xray validate data.xlsx --ruleset ./my-rules.json
```

### Custom Rule Example

Create `my-rules.json`:

```json
{
  "name": "my-rules",
  "rules": [
    {
      "type": "required-columns",
      "columns": ["ID", "Name", "Email"],
      "severity": "error"
    },
    {
      "type": "min-rows",
      "min": 1,
      "severity": "error"
    }
  ]
}
```

---

## 🆘 Troubleshooting

### "Command not found: xray"

The tool isn't in your PATH. Try:

```bash
# Find where it's installed
dotnet tool list -g

# Add to PATH (usually automatic)
# Windows: %USERPROFILE%\.dotnet\tools
# Linux/Mac: ~/.dotnet/tools
```

### "File not supported"

XRay will use forensic extraction for unknown files:

```bash
xray unknown.dat -m forensic
```

### "OCR not working"

Install Tesseract:

```bash
# Windows (with Chocolatey)
choco install tesseract

# Mac
brew install tesseract

# Ubuntu/Debian
sudo apt install tesseract-ocr
```

### Large Files Taking Too Long

Use metadata-only mode:

```bash
xray huge-file.zip -m metadata
```

---

## 📚 Next Steps

1. **Read the full [README.md](README.md)** for complete documentation
2. **Explore validation rules** in [PLAN.md](PLAN.md)
3. **Check out the source code** in `src/` folder

---

## 💡 Pro Tips

1. **Use `--pretty` for readable JSON**

   ```bash
   xray file.xlsx -o json --pretty
   ```

2. **Pipe to jq for filtering**

   ```bash
   xray file.xlsx -o json | jq '.tables[0].headers'
   ```

3. **Combine with watch for automation**

   ```bash
   xray watch ./uploads | tee -a extraction.log
   ```

4. **Use forensic mode for unknown files**

   ```bash
   xray mystery-file -m forensic
   ```

5. **Validate before processing**
   ```bash
   xray validate input.xlsx --ruleset excel && xray input.xlsx -o json
   ```

---

<p align="center">
  🔬 Happy inspecting!
</p>
