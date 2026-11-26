using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AcademicTrack.Application.AcademicIndicators.DTOs;

namespace AcademicTrack.Application.AcademicIndicators.Processing;

/// <summary>
/// Reglas compartidas entre la API y la Lambda que procesa los Excel:
/// a qué sección del panel va cada tipo de indicador, cómo se parsea y dónde se guarda en S3.
/// </summary>
public static class IndicatorSections
{
    public const string Academic = "academic";
    public const string Faculty = "faculty";
    public const string Research = "research";
    public const string ExternalRelations = "externalRelations";
    public const string Graduates = "graduates";

    public const string DefaultProgram = "Ingeniería de Sistemas";

    /// <summary>Prefijo de S3 donde la API deja los Excel originales; su creación dispara la Lambda.</summary>
    public const string UploadsPrefix = "uploads/";

    /// <summary>Prefijo de S3 donde la Lambda escribe las métricas ya procesadas, en JSON.</summary>
    public const string ProcessedPrefix = "processed/";

    // Metadatos de S3 que viajan con el Excel (S3 solo admite ASCII: los valores van URL-encoded)
    public const string MetaIndicatorType = "indicator-type";
    public const string MetaProgram = "program";
    public const string MetaPeriod = "period";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string NormalizeProgramName(string? program)
    {
        if (string.IsNullOrWhiteSpace(program) || program.Contains("Todos", StringComparison.OrdinalIgnoreCase))
        {
            return DefaultProgram;
        }
        return program.Trim();
    }

    public static string ResolveSection(string indicatorType)
    {
        if (indicatorType.Contains("Docente", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Contains("Formación", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Equals("faculty", StringComparison.OrdinalIgnoreCase))
        {
            return Faculty;
        }
        if (indicatorType.Contains("Investigación", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Contains("Innovación", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Equals("research", StringComparison.OrdinalIgnoreCase))
        {
            return Research;
        }
        if (indicatorType.Contains("Relaciones", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Contains("Convenios", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Contains("Proyección", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Equals("externalRelations", StringComparison.OrdinalIgnoreCase))
        {
            return ExternalRelations;
        }
        if (indicatorType.Contains("Egresados", StringComparison.OrdinalIgnoreCase)
            || indicatorType.Equals("graduates", StringComparison.OrdinalIgnoreCase))
        {
            return Graduates;
        }
        // Académico / Estudiantes (p. ej. "2. Cuadro SACES")
        return Academic;
    }

    /// <summary>Parsea el Excel con el analizador de la sección y devuelve el DTO de métricas.</summary>
    public static object Parse(string section, Stream excel) => section switch
    {
        Faculty => ExcelParser.ParseFacultyMetrics(excel),
        Research => ExcelParser.ParseResearchMetrics(excel),
        ExternalRelations => ExcelParser.ParseExternalRelationsMetrics(excel),
        Graduates => ExcelParser.ParseGraduateMetrics(excel),
        _ => ExcelParser.ParseStudentMetrics(excel),
    };

    public static Type MetricsType(string section) => section switch
    {
        Faculty => typeof(FacultyMetricsDto),
        Research => typeof(ResearchMetricsDto),
        ExternalRelations => typeof(ExternalRelationsMetricsDto),
        Graduates => typeof(GraduateMetricsDto),
        _ => typeof(StudentMetricsDto),
    };

    /// <summary>processed/ingenieria-de-sistemas/academic.json</summary>
    public static string ProcessedKey(string program, string section)
        => $"{ProcessedPrefix}{Slug(NormalizeProgramName(program))}/{section}.json";

    // Tabla explícita en lugar de string.Normalize: la API corre con InvariantGlobalization (sin ICU),
    // donde Normalize no separa las tildes, y la clave debe salir idéntica en la API y en la Lambda.
    private const string Accented = "áàäâãéèëêíìïîóòöôõúùüûñçÁÀÄÂÃÉÈËÊÍÌÏÎÓÒÖÔÕÚÙÜÛÑÇ";
    private const string Plain    = "aaaaaeeeeiiiiooooouuuuncaaaaaeeeeiiiiooooouuuunc";

    /// <summary>"Ingeniería de Sistemas" -> "ingenieria-de-sistemas"</summary>
    public static string Slug(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            var i = Accented.IndexOf(c);
            var plain = i >= 0 ? Plain[i] : c;
            builder.Append(plain is >= 'A' and <= 'Z' ? (char)(plain + 32) : plain);
        }
        var slug = Regex.Replace(builder.ToString(), "[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? "programa" : slug;
    }
}
