using AcademicTrack.Application.AcademicIndicators.DTOs;
using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.AcademicIndicators.Processing;
using AcademicTrack.Infrastructure.Persistence;

namespace AcademicTrack.Infrastructure.Repositories.AcademicIndicators;

public class AcademicIndicatorsRepository : IAcademicIndicatorsRepository
{
    private readonly AcademicTrackDbContext _dbContext;
    // Métricas procesadas desde los Excel: en memoria (local) o en S3, escritas por la Lambda (AWS)
    private readonly IIndicatorMetricsStore _metricsStore;
    private readonly IIndicatorFileIngestor _fileIngestor;

    public AcademicIndicatorsRepository(
        AcademicTrackDbContext dbContext,
        IIndicatorMetricsStore metricsStore,
        IIndicatorFileIngestor fileIngestor)
    {
        _dbContext = dbContext;
        _metricsStore = metricsStore;
        _fileIngestor = fileIngestor;
    }

    public async Task<AcademicIndicatorsDashboardDto> GetDashboardDataAsync(string? program, string? period, CancellationToken cancellationToken = default)
    {
        var targetProgram = IndicatorSections.NormalizeProgramName(program);
        bool isSystems = targetProgram.Equals("Ingeniería de Sistemas", StringComparison.OrdinalIgnoreCase);

        string sniesCode = isSystems ? "12345" : "67890";
        int durationSemesters = 10;

        var academicTask = _metricsStore.GetAsync<StudentMetricsDto>(targetProgram, IndicatorSections.Academic, cancellationToken);
        var facultyTask = _metricsStore.GetAsync<FacultyMetricsDto>(targetProgram, IndicatorSections.Faculty, cancellationToken);
        var researchTask = _metricsStore.GetAsync<ResearchMetricsDto>(targetProgram, IndicatorSections.Research, cancellationToken);
        var externalTask = _metricsStore.GetAsync<ExternalRelationsMetricsDto>(targetProgram, IndicatorSections.ExternalRelations, cancellationToken);
        var graduatesTask = _metricsStore.GetAsync<GraduateMetricsDto>(targetProgram, IndicatorSections.Graduates, cancellationToken);
        await Task.WhenAll(academicTask, facultyTask, researchTask, externalTask, graduatesTask);

        // Retrieve metrics dynamically parsed from uploaded Excel files
        StudentMetricsDto studentsMetrics;
        if (academicTask.Result is StudentMetricsDto parsedStudents)
        {
            var selectedPeriod = string.IsNullOrWhiteSpace(period)
                ? (parsedStudents.HistoricEnrolment.LastOrDefault()?.Period ?? "2025-1")
                : period;

            var matchingEnrolment = parsedStudents.HistoricEnrolment.FirstOrDefault(e => e.Period.Equals(selectedPeriod, StringComparison.OrdinalIgnoreCase))
                ?? parsedStudents.HistoricEnrolment.LastOrDefault();

            int totalEnrolled = matchingEnrolment?.Matriculados ?? parsedStudents.TotalEnrolled;
            int newStudents = matchingEnrolment?.Nuevos ?? parsedStudents.NewStudents;
            string dropoutRate = matchingEnrolment != null ? $"{matchingEnrolment.TasaDesercion}%" : parsedStudents.DropoutRate;

            studentsMetrics = new StudentMetricsDto
            {
                TotalEnrolled = totalEnrolled,
                NewStudents = newStudents,
                ApprovalRate = parsedStudents.ApprovalRate,
                ReprobationRate = parsedStudents.ReprobationRate,
                DropoutRate = dropoutRate,
                AverageGraduationSemesters = parsedStudents.AverageGraduationSemesters,
                TargetGraduationSemesters = parsedStudents.TargetGraduationSemesters,
                HistoricEnrolment = parsedStudents.HistoricEnrolment,
                SemesterBreakdown = new List<SemesterBreakdownDto>()
            };
        }
        else
        {
            studentsMetrics = new StudentMetricsDto
            {
                TotalEnrolled = 0,
                NewStudents = 0,
                ApprovalRate = "0%",
                ReprobationRate = "0%",
                DropoutRate = "0%",
                AverageGraduationSemesters = 0,
                TargetGraduationSemesters = 10,
                HistoricEnrolment = new List<HistoricEnrolmentDto>(),
                SemesterBreakdown = new List<SemesterBreakdownDto>()
            };
        }

        FacultyMetricsDto facultyMetrics;
        if (facultyTask.Result is FacultyMetricsDto parsedFaculty)
        {
            facultyMetrics = parsedFaculty;
        }
        else
        {
            facultyMetrics = new FacultyMetricsDto
            {
                Total = 0,
                FullTime = 0,
                EducationLevel = new List<EducationLevelDto>(),
                HiringDistribution = new List<HiringDistributionDto>(),
                FeaturedFaculty = new List<FeaturedFacultyDto>()
            };
        }

        ResearchMetricsDto researchMetrics;
        if (researchTask.Result is ResearchMetricsDto parsedResearch)
        {
            researchMetrics = parsedResearch;
        }
        else
        {
            researchMetrics = new ResearchMetricsDto
            {
                ScopusIndexed = 0,
                RecentPublications = 0,
                Innovations = 0,
                Patents = 0,
                Groups = new List<ResearchGroupDto>(),
                HistoricPublications = new List<HistoricPublicationDto>(),
                FeaturedPublications = new List<FeaturedPublicationDto>()
            };
        }

        ExternalRelationsMetricsDto externalMetrics;
        if (externalTask.Result is ExternalRelationsMetricsDto parsedExternal)
        {
            externalMetrics = parsedExternal;
        }
        else
        {
            externalMetrics = new ExternalRelationsMetricsDto
            {
                NationalAgreements = 0,
                InternationalAgreements = 0,
                ExtensionActivities = new List<ExtensionActivityDto>(),
                AgreementsList = new List<AgreementDto>()
            };
        }

        GraduateMetricsDto graduateMetrics;
        if (graduatesTask.Result is GraduateMetricsDto parsedGraduates)
        {
            graduateMetrics = parsedGraduates;
        }
        else
        {
            graduateMetrics = new GraduateMetricsDto
            {
                EmploymentRate = "0%",
                TimeToEmploymentMonths = 0,
                AverageIncomeSMLV = 0,
                EmployerSatisfaction = "0%",
                PerformanceSectors = new List<PerformanceSectorDto>(),
                LocationDistribution = new List<LocationDistributionDto>()
            };
        }

        var dashboard = new AcademicIndicatorsDashboardDto
        {
            ProgramInfo = new ProgramInfoDto
            {
                Name = targetProgram,
                SniesCode = sniesCode,
                Accreditation = "Alta Calidad (Res. MinEducación 01425)",
                Director = isSystems ? "Ing. Alvaro Oñate" : "Ing. María Fernanda Gómez",
                Modality = "Presencial",
                DurationSemesters = durationSemesters
            },
            Students = studentsMetrics,
            Faculty = facultyMetrics,
            Research = researchMetrics,
            ExternalRelations = externalMetrics,
            Graduates = graduateMetrics
        };

        return dashboard;
    }

    public async Task<UploadIndicatorResultDto> ProcessIndicatorUploadAsync(string indicatorType, string programName, string period, Stream fileStream, string fileName, long length, CancellationToken cancellationToken = default)
    {
        var message = await _fileIngestor.IngestAsync(indicatorType, programName, period, fileStream, fileName, cancellationToken);

        int estimatedRecords = (int)(length / 120);
        if (estimatedRecords < 1) estimatedRecords = 1;

        return new UploadIndicatorResultDto
        {
            Success = true,
            Message = message,
            IndicatorType = indicatorType,
            FileName = fileName,
            FileSizeBytes = length,
            ProcessedAt = DateTime.UtcNow,
            ProcessedRecords = estimatedRecords
        };
    }
}
