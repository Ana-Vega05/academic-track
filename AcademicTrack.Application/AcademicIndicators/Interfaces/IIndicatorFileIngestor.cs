namespace AcademicTrack.Application.AcademicIndicators.Interfaces;

/// <summary>Recibe un Excel subido por el usuario y lo hace llegar al panel.</summary>
public interface IIndicatorFileIngestor
{
    /// <summary>Devuelve el mensaje que verá el usuario.</summary>
    Task<string> IngestAsync(string indicatorType, string program, string period, Stream file, string fileName, CancellationToken cancellationToken = default);
}
