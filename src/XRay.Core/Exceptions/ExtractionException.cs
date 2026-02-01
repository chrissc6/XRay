namespace XRay.Core.Exceptions;

/// <summary>
/// Exception thrown during file extraction operations
/// </summary>
public class ExtractionException : Exception
{
    /// <summary>
    /// The name of the extractor that threw the exception
    /// </summary>
    public string ExtractorName { get; }

    /// <summary>
    /// The type of extraction error
    /// </summary>
    public ExtractionErrorType ErrorType { get; }

    /// <summary>
    /// The file path being processed when the error occurred
    /// </summary>
    public string? FilePath { get; }

    public ExtractionException(
        string extractorName,
        ExtractionErrorType errorType,
        string message,
        string? filePath = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ExtractorName = extractorName;
        ErrorType = errorType;
        FilePath = filePath;
    }

    /// <summary>
    /// Creates a user-friendly error message
    /// </summary>
    public string GetUserMessage()
    {
        var prefix = ErrorType switch
        {
            ExtractionErrorType.FileCorrupt => "File appears corrupt",
            ExtractionErrorType.UnsupportedFormat => "Unsupported format",
            ExtractionErrorType.PasswordProtected => "Password protected",
            ExtractionErrorType.Timeout => "Operation timed out",
            ExtractionErrorType.ResourceLimit => "Resource limit exceeded",
            ExtractionErrorType.IoError => "I/O error",
            ExtractionErrorType.AccessDenied => "Access denied",
            ExtractionErrorType.OutOfMemory => "Out of memory",
            _ => "Error"
        };

        return $"{ExtractorName}: {prefix} - {Message}";
    }
}

/// <summary>
/// Types of extraction errors
/// </summary>
public enum ExtractionErrorType
{
    /// <summary>
    /// File appears to be corrupt or malformed
    /// </summary>
    FileCorrupt,

    /// <summary>
    /// File format is not supported by this extractor
    /// </summary>
    UnsupportedFormat,

    /// <summary>
    /// File is password protected or encrypted
    /// </summary>
    PasswordProtected,

    /// <summary>
    /// Extraction operation timed out
    /// </summary>
    Timeout,

    /// <summary>
    /// A resource limit was exceeded (max rows, max bytes, etc.)
    /// </summary>
    ResourceLimit,

    /// <summary>
    /// I/O error reading the file
    /// </summary>
    IoError,

    /// <summary>
    /// Access to the file was denied
    /// </summary>
    AccessDenied,

    /// <summary>
    /// Not enough memory to process the file
    /// </summary>
    OutOfMemory,

    /// <summary>
    /// Unknown or unclassified error
    /// </summary>
    Unknown
}
