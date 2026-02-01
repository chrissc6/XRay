using Microsoft.Extensions.DependencyInjection;
using XRay.Core.Comparison;
using XRay.Core.Configuration;
using XRay.Core.Detection;
using XRay.Core.Extractors;
using XRay.Core.Validation;

namespace XRay.Core;

/// <summary>
/// Extension methods for registering XRay services with dependency injection
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds all XRay services to the service collection
    /// </summary>
    /// <param name="services">The service collection</param>
    /// <param name="config">Optional configuration (uses defaults if not provided)</param>
    /// <returns>The service collection for chaining</returns>
    public static IServiceCollection AddXRay(this IServiceCollection services, XRayConfig? config = null)
    {
        config ??= XRayConfig.CreateDefault();

        // Register configuration as singleton
        services.AddSingleton(config);

        // Register MIME detector as singleton (thread-safe, reusable)
        services.AddSingleton<IMimeDetector, MimeDetector>();

        // Register all extractors
        services.AddExtractors(config);

        // Register core services with explicit constructor selection
        services.AddTransient<FileInspector>(sp =>
        {
            var extractors = sp.GetServices<IExtractor>();
            var mimeDetector = sp.GetRequiredService<IMimeDetector>();
            return new FileInspector(extractors, mimeDetector);
        });
        services.AddTransient<FileValidator>();
        services.AddTransient<FileDiffer>();

        return services;
    }

    /// <summary>
    /// Registers all extractors with the service collection
    /// </summary>
    private static IServiceCollection AddExtractors(this IServiceCollection services, XRayConfig config)
    {
        // Register extractors in priority order
        // Text-based extractors (highest priority)
        services.AddTransient<IExtractor, TextExtractor>();
        services.AddTransient<IExtractor, XmlExtractor>();
        services.AddTransient<IExtractor, JsonExtractor>();
        services.AddTransient<IExtractor, YamlExtractor>();
        services.AddTransient<IExtractor, ConfigExtractor>();
        services.AddTransient<IExtractor, LogExtractor>();
        services.AddTransient<IExtractor, CsvExtractor>();
        services.AddTransient<IExtractor, HtmlExtractor>();
        services.AddTransient<IExtractor, SourceCodeExtractor>();

        // Document extractors
        services.AddTransient<IExtractor, WordExtractor>();
        services.AddTransient<IExtractor, PowerPointExtractor>();
        services.AddTransient<IExtractor, ExcelExtractor>();
        services.AddTransient<IExtractor, RtfExtractor>();
        services.AddTransient<IExtractor, MarkdownExtractor>();
        services.AddTransient<IExtractor, EBookExtractor>();
        services.AddTransient<IExtractor, CalendarExtractor>();

        // Communication extractors
        services.AddTransient<IExtractor, EmailExtractor>();

        // Database extractors
        services.AddTransient<IExtractor, DatabaseExtractor>();

        // Container extractors
        services.AddTransient<IExtractor, ArchiveExtractor>();

        // PDF extractor
        services.AddTransient<IExtractor, PdfExtractor>();

        // Media extractors
        services.AddTransient<IExtractor, AudioExtractor>();
        services.AddTransient<IExtractor, VideoExtractor>();
        services.AddTransient<IExtractor, ImageExtractor>();

        // OCR extractor (conditional based on config)
        if (config.EnableOcr == true)
        {
            services.AddTransient<IExtractor>(sp =>
                new OcrExtractor(config.TessdataPath));
        }

        // Forensic extractor (always last - lowest priority)
        services.AddTransient<IExtractor, ForensicExtractor>();

        return services;
    }

    /// <summary>
    /// Adds XRay services with OCR support enabled
    /// </summary>
    public static IServiceCollection AddXRayWithOcr(
        this IServiceCollection services,
        string? tessdataPath = null,
        XRayConfig? config = null)
    {
        config ??= XRayConfig.CreateDefault();
        config.EnableOcr = true;
        config.TessdataPath = tessdataPath ?? config.TessdataPath;

        return services.AddXRay(config);
    }
}
