using System.Net;
using System.Text.Json;
using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.AcademicIndicators.Processing;
using Amazon.S3;
using Amazon.S3.Model;

namespace AcademicTrack.Infrastructure.Services.AcademicIndicators;

/// <summary>
/// Modo AWS: lee las métricas que la Lambda escribió en S3 (processed/{programa}/{sección}.json).
/// Todas las réplicas de la API ven los mismos datos y sobreviven a cada despliegue.
/// </summary>
public class S3IndicatorMetricsStore : IIndicatorMetricsStore
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucket;

    public S3IndicatorMetricsStore(IAmazonS3 s3, IndicatorStorageOptions options)
    {
        _s3 = s3;
        _bucket = options.BucketName;
    }

    public async Task<T?> GetAsync<T>(string program, string section, CancellationToken cancellationToken = default) where T : class
    {
        try
        {
            using var response = await _s3.GetObjectAsync(_bucket, IndicatorSections.ProcessedKey(program, section), cancellationToken);
            return await JsonSerializer.DeserializeAsync<T>(response.ResponseStream, IndicatorSections.JsonOptions, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Todavía no se ha cargado ningún Excel para esta sección
            return null;
        }
    }

    public async Task SaveAsync(string program, string section, object metrics, CancellationToken cancellationToken = default)
    {
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = IndicatorSections.ProcessedKey(program, section),
            ContentType = "application/json",
            ContentBody = JsonSerializer.Serialize(metrics, metrics.GetType(), IndicatorSections.JsonOptions),
        }, cancellationToken);
    }
}
