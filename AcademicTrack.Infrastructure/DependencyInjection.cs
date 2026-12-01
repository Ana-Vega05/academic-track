using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.Metas.Interfaces;
using AcademicTrack.Application.Metas.Services;
using AcademicTrack.Application.Services;
using AcademicTrack.Application.StudentAlumni.Cohortes.Interfaces;
using AcademicTrack.Domain.Repositories;
using AcademicTrack.Infrastructure.Persistence.Repositories;
using AcademicTrack.Infrastructure.Repositories.Activities;
using AcademicTrack.Application.StudentAlumni.Egresados.Interfaces;
using AcademicTrack.Application.StudentAlumni.PerdidaAsignaturas.Interfaces;
using AcademicTrack.Infrastructure.Repositories.AcademicIndicators;
using AcademicTrack.Infrastructure.Repositories.Metas;
using AcademicTrack.Infrastructure.Repositories.StudentAlumni;
using AcademicTrack.Infrastructure.Services.AcademicIndicators;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AcademicTrack.Infrastructure.Persistence;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(
            "DefaultConnection")
            ?? throw new InvalidOperationException(
                "No se encontró la cadena de conexión 'DefaultConnection'.");

        // Reintentos ante fallas transitorias: cubren la conmutación de RDS Multi-AZ (~15-40 s)
        services.AddDbContext<AcademicTrackDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorCodesToAdd: null)));

        services.AddScoped<IDatabaseUtilities, DatabaseUtilities>();

        services.AddScoped<
            ISeguimientoCohorteRepository,
            SeguimientoCohorteRepository>();

        services.AddScoped<
            ISeguimientoEgresadoRepository,
            SeguimientoEgresadoRepository>();

        services.AddScoped<
            IPerdidaAsignaturaRepository,
            PerdidaAsignaturaRepository>();

        services.AddScoped<
            IIndicadorRepository,
            IndicadorRepository>();

        services.AddScoped<
            IMetaRepository,
            MetaRepository>();

        services.AddScoped<
            IMetaEvidenciaRepository,
            MetaEvidenciaRepository>();

        services.AddScoped<
            IAcademicIndicatorsRepository,
            AcademicIndicatorsRepository>();

        // Excel de indicadores: con Indicators:BucketName (AWS) se suben a S3 y los procesa la Lambda;
        // sin él (local) la API los procesa en memoria.
        var indicatorStorage = configuration.GetSection("Indicators").Get<IndicatorStorageOptions>()
            ?? new IndicatorStorageOptions();
        services.AddSingleton(indicatorStorage);
        if (indicatorStorage.UseS3)
        {
            services.AddSingleton<IAmazonS3>(_ => string.IsNullOrWhiteSpace(indicatorStorage.ServiceUrl)
                ? new AmazonS3Client()
                : new AmazonS3Client(new AmazonS3Config { ServiceURL = indicatorStorage.ServiceUrl, ForcePathStyle = true }));
            services.AddSingleton<IIndicatorMetricsStore, S3IndicatorMetricsStore>();
            services.AddSingleton<IIndicatorFileIngestor, S3IndicatorFileIngestor>();
        }
        else
        {
            services.AddSingleton<IIndicatorMetricsStore, InMemoryIndicatorMetricsStore>();
            services.AddSingleton<IIndicatorFileIngestor, InlineIndicatorFileIngestor>();
        }

        services.AddScoped<IActivityRepository, ActivityRepository>();
        services.AddScoped<IActivityEvidenceRepository, ActivityEvidenceRepository>();
        services.AddScoped<ActivityService>();

        services.AddScoped<IUserRepository, AcademicTrack.Infrastructure.Repositories.UserRepository>();
        services.AddScoped<Application.Auth.Interfaces.IJwtService, AcademicTrack.Infrastructure.Services.JwtService>();

        return services;
    }
}