using System.Text.Json;
using AcademicTrack.Application.AcademicIndicators.Processing;
using Amazon.Lambda.Core;
using Amazon.Lambda.S3Events;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace AcademicTrack.Lambda.IndicatorProcessor;

/// <summary>
/// Lambda acadtrack-indicator-processor. Se dispara cuando la API deja un Excel en s3://{bucket}/uploads/:
/// lo descarga, lo parsea con el mismo ExcelParser de la API y escribe las métricas en
/// s3://{bucket}/processed/{programa}/{sección}.json, de donde las lee el panel.
/// </summary>
public class Function
{
    private readonly IObjectStorage _storage;

    // Constructor que usa el runtime de Lambda
    public Function() : this(new S3ObjectStorage(CreateS3Client()))
    {
    }

    /// <summary>En AWS usa el cliente por defecto; S3_SERVICE_URL solo se define para probar con LocalStack.</summary>
    private static Amazon.S3.IAmazonS3 CreateS3Client()
    {
        var serviceUrl = Environment.GetEnvironmentVariable("S3_SERVICE_URL");
        return string.IsNullOrWhiteSpace(serviceUrl)
            ? new Amazon.S3.AmazonS3Client()
            : new Amazon.S3.AmazonS3Client(new Amazon.S3.AmazonS3Config { ServiceURL = serviceUrl, ForcePathStyle = true });
    }

    // Constructor para pruebas
    public Function(IObjectStorage storage)
    {
        _storage = storage;
    }

    public async Task FunctionHandler(S3Event s3Event, ILambdaContext context)
    {
        foreach (var record in s3Event.Records ?? [])
        {
            var bucket = record.S3.Bucket.Name;
            // Las claves llegan URL-encoded en el evento (espacios como '+')
            var key = Uri.UnescapeDataString(record.S3.Object.Key.Replace('+', ' '));

            if (!key.StartsWith(IndicatorSections.UploadsPrefix, StringComparison.Ordinal))
            {
                context.Logger.LogWarning($"Se ignora {key}: no está bajo {IndicatorSections.UploadsPrefix}");
                continue;
            }

            var result = await ProcessAsync(bucket, key);
            context.Logger.LogInformation(JsonSerializer.Serialize(result));
        }
    }

    public async Task<ProcessingResult> ProcessAsync(string bucket, string key)
    {
        var (content, metadata) = await _storage.GetAsync(bucket, key);

        string Meta(string name, string fallback) =>
            metadata.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
                ? Uri.UnescapeDataString(value)
                : fallback;

        var indicatorType = Meta(IndicatorSections.MetaIndicatorType, IndicatorSections.Academic);
        var program = IndicatorSections.NormalizeProgramName(Meta(IndicatorSections.MetaProgram, IndicatorSections.DefaultProgram));
        var section = IndicatorSections.ResolveSection(indicatorType);

        object metrics;
        await using (content)
        {
            // ExcelParser necesita un stream con posición (lo abre como ZIP)
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer);
            buffer.Position = 0;
            metrics = IndicatorSections.Parse(section, buffer);
        }

        var processedKey = IndicatorSections.ProcessedKey(program, section);
        var json = JsonSerializer.Serialize(metrics, metrics.GetType(), IndicatorSections.JsonOptions);
        await _storage.PutJsonAsync(bucket, processedKey, json);

        return new ProcessingResult(key, processedKey, program, section, indicatorType);
    }
}

public record ProcessingResult(string SourceKey, string ProcessedKey, string Program, string Section, string IndicatorType);
