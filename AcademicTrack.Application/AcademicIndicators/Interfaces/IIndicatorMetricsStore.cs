namespace AcademicTrack.Application.AcademicIndicators.Interfaces;

/// <summary>Dónde viven las métricas ya procesadas de cada programa y sección del panel.</summary>
public interface IIndicatorMetricsStore
{
    Task<T?> GetAsync<T>(string program, string section, CancellationToken cancellationToken = default) where T : class;

    Task SaveAsync(string program, string section, object metrics, CancellationToken cancellationToken = default);
}
