using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.AcademicIndicators.Processing;

namespace AcademicTrack.Infrastructure.Services.AcademicIndicators;

/// <summary>Modo local: la propia API parsea el Excel al recibirlo y guarda el resultado.</summary>
public class InlineIndicatorFileIngestor : IIndicatorFileIngestor
{
    private readonly IIndicatorMetricsStore _store;

    public InlineIndicatorFileIngestor(IIndicatorMetricsStore store)
    {
        _store = store;
    }

    public async Task<string> IngestAsync(string indicatorType, string program, string period, Stream file, string fileName, CancellationToken cancellationToken = default)
    {
        var targetProgram = IndicatorSections.NormalizeProgramName(program);
        var section = IndicatorSections.ResolveSection(indicatorType);
        var metrics = IndicatorSections.Parse(section, file);
        await _store.SaveAsync(targetProgram, section, metrics, cancellationToken);

        return $"El archivo Excel '{fileName}' fue leído y procesado exitosamente por el analizador dinámico para {targetProgram}.";
    }
}
