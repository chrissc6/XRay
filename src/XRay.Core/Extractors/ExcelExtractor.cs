using System.Data;
using System.Text;
using ExcelDataReader;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from Excel files (.xlsx, .xls)
/// </summary>
public class ExcelExtractor : IExtractor
{
    public string Name => "ExcelExtractor";
    public int Priority => 20;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".xlsx", ".xls", ".xlsm", ".xlsb"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.ms-excel",
        "application/vnd.ms-excel.sheet.macroEnabled.12",
        "application/vnd.ms-excel.sheet.binary.macroEnabled.12"
    };

    static ExcelExtractor()
    {
        // Required for ExcelDataReader to work with .NET Core
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        // ExcelDataReader is synchronous by design, but we can still respect cancellation
        // and avoid blocking by using FileStream with async open then processing synchronously
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 
                bufferSize: 4096, useAsync: false);
            using var reader = ExcelReaderFactory.CreateReader(stream);

            var sheetIndex = 0;
            do
            {
                cancellationToken.ThrowIfCancellationRequested();

                var sheetName = reader.Name ?? $"Sheet{sheetIndex + 1}";
                var table = new TableData
                {
                    Name = sheetName
                };

                var rowIndex = 0;
                var headers = new List<string>();

                while (reader.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var row = new List<object?>();
                    for (int col = 0; col < reader.FieldCount; col++)
                    {
                        var value = reader.GetValue(col);
                        row.Add(value);
                    }

                    if (rowIndex == 0)
                    {
                        // First row as headers
                        headers = row.Select(v => v?.ToString() ?? $"Column{headers.Count + 1}").ToList();
                        table.Headers = headers;
                    }
                    else if (rowIndex <= options.MaxTableRows)
                    {
                        table.Rows.Add(row);
                    }

                    rowIndex++;
                }

                table.RowCount = rowIndex - 1; // Exclude header row
                table.ColumnCount = headers.Count;

                if (rowIndex > options.MaxTableRows + 1)
                {
                    pack.Telemetry.Truncated = true;
                    pack.Warnings.Add($"Sheet '{sheetName}' truncated at {options.MaxTableRows} rows (total: {table.RowCount}).");
                }

                pack.Content.Tables.Add(table);
                sheetIndex++;

            } while (reader.NextResult());

            // Add metadata
            pack.Metadata["sheetCount"] = sheetIndex;
            pack.Metadata["sheetNames"] = pack.Content.Tables.Select(t => t.Name).ToList();
        }
        catch (OperationCanceledException)
        {
            pack.Warnings.Add("ExcelExtractor was cancelled.");
            throw;
        }
        catch (InvalidDataException ex)
        {
            pack.Errors.Add($"ExcelExtractor: File appears corrupt or invalid - {ex.Message}");
        }
        catch (IOException ex)
        {
            pack.Errors.Add($"ExcelExtractor: I/O error reading file - {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            pack.Errors.Add($"ExcelExtractor: Access denied - {ex.Message}");
        }
        catch (NotSupportedException ex)
        {
            pack.Errors.Add($"ExcelExtractor: Unsupported Excel format - {ex.Message}");
        }
        catch (Exception ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                                   ex.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase))
        {
            pack.Errors.Add($"ExcelExtractor: File appears to be password protected");
        }
        catch (Exception ex)
        {
            pack.Errors.Add($"ExcelExtractor: Unexpected error - {ex.Message}");
        }

        return Task.CompletedTask;
    }
}
