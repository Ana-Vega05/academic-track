namespace AcademicTrack.Infrastructure.Services.AcademicIndicators;

/// <summary>
/// Sección "Indicators" de la configuración. Si BucketName está vacío (local), todo se procesa en memoria;
/// si tiene valor (AWS, variable Indicators__BucketName), se usan S3 y la Lambda.
/// </summary>
public class IndicatorStorageOptions
{
    public string BucketName { get; set; } = string.Empty;

    /// <summary>Solo para desarrollo con un S3 local (LocalStack, MinIO). En AWS se deja vacío.</summary>
    public string? ServiceUrl { get; set; }

    public bool UseS3 => !string.IsNullOrWhiteSpace(BucketName);
}
