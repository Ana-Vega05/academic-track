using System.Text.RegularExpressions;
using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.AcademicIndicators.Processing;
using Amazon.S3;
using Amazon.S3.Model;

namespace AcademicTrack.Infrastructure.Services.AcademicIndicators;

/// <summary>
/// Modo AWS: la API solo guarda el Excel en S3 (uploads/). La creación del objeto dispara
/// la Lambda acadtrack-indicator-processor, que lo parsea y escribe el resultado en processed/.
/// </summary>
public class S3IndicatorFileIngestor : IIndicatorFileIngestor
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucket;

    public S3IndicatorFileIngestor(IAmazonS3 s3, IndicatorStorageOptions options)
    {
        _s3 = s3;
        _bucket = options.BucketName;
    }

    public async Task<string> IngestAsync(string indicatorType, string program, string period, Stream file, string fileName, CancellationToken cancellationToken = default)
    {
        var targetProgram = IndicatorSections.NormalizeProgramName(program);
        var safeName = Regex.Replace(Path.GetFileName(fileName), "[^A-Za-z0-9._-]", "_");
        var key = $"{IndicatorSections.UploadsPrefix}{DateTime.UtcNow:yyyy/MM/dd}/{Guid.NewGuid():N}-{safeName}";

        var request = new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = file,
            ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        };
        request.Metadata.Add(IndicatorSections.MetaIndicatorType, Uri.EscapeDataString(indicatorType));
        request.Metadata.Add(IndicatorSections.MetaProgram, Uri.EscapeDataString(targetProgram));
        request.Metadata.Add(IndicatorSections.MetaPeriod, Uri.EscapeDataString(period));

        await _s3.PutObjectAsync(request, cancellationToken);

        return $"El archivo Excel '{fileName}' se recibió y AWS Lambda lo está procesando para {targetProgram}. El panel se actualizará en unos segundos.";
    }
}
