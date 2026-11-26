using Amazon.S3;
using Amazon.S3.Model;

namespace AcademicTrack.Lambda.IndicatorProcessor;

/// <summary>Lo mínimo que la Lambda necesita de S3; permite probarla sin AWS.</summary>
public interface IObjectStorage
{
    /// <summary>Contenido del objeto y sus metadatos de usuario (sin el prefijo x-amz-meta-).</summary>
    Task<(Stream Content, IReadOnlyDictionary<string, string> Metadata)> GetAsync(string bucket, string key);

    Task PutJsonAsync(string bucket, string key, string json);
}

public class S3ObjectStorage : IObjectStorage
{
    private const string MetaPrefix = "x-amz-meta-";
    private readonly IAmazonS3 _s3;

    public S3ObjectStorage(IAmazonS3 s3)
    {
        _s3 = s3;
    }

    public async Task<(Stream Content, IReadOnlyDictionary<string, string> Metadata)> GetAsync(string bucket, string key)
    {
        var response = await _s3.GetObjectAsync(bucket, key);
        var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in response.Metadata.Keys)
        {
            var clean = name.StartsWith(MetaPrefix, StringComparison.OrdinalIgnoreCase) ? name[MetaPrefix.Length..] : name;
            metadata[clean] = response.Metadata[name];
        }
        return (response.ResponseStream, metadata);
    }

    public Task PutJsonAsync(string bucket, string key, string json)
        => _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = bucket,
            Key = key,
            ContentType = "application/json",
            ContentBody = json,
        });
}
