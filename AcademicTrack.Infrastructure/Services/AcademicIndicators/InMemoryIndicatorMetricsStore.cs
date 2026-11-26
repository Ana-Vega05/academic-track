using System.Collections.Concurrent;
using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.AcademicIndicators.Processing;

namespace AcademicTrack.Infrastructure.Services.AcademicIndicators;

/// <summary>
/// Almacén en memoria del proceso. Es el modo local (docker compose): no necesita AWS,
/// pero los datos se pierden al reiniciar y no se comparten entre varias réplicas de la API.
/// </summary>
public class InMemoryIndicatorMetricsStore : IIndicatorMetricsStore
{
    private readonly ConcurrentDictionary<string, object> _metrics = new(StringComparer.OrdinalIgnoreCase);

    public Task<T?> GetAsync<T>(string program, string section, CancellationToken cancellationToken = default) where T : class
        => Task.FromResult(_metrics.TryGetValue(IndicatorSections.ProcessedKey(program, section), out var value) ? value as T : null);

    public Task SaveAsync(string program, string section, object metrics, CancellationToken cancellationToken = default)
    {
        _metrics[IndicatorSections.ProcessedKey(program, section)] = metrics;
        return Task.CompletedTask;
    }
}
