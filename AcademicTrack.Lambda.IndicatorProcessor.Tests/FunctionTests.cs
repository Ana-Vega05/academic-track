using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AcademicTrack.Application.AcademicIndicators.DTOs;
using AcademicTrack.Application.AcademicIndicators.Processing;
using Amazon.Lambda.S3Events;
using Amazon.Lambda.TestUtilities;
using Xunit;

namespace AcademicTrack.Lambda.IndicatorProcessor.Tests;

public class FunctionTests
{
    private const string Bucket = "acadtrack-indicators-test";

    [Fact]
    public async Task Procesa_un_Excel_SACES_y_escribe_las_metricas_del_programa()
    {
        var storage = new FakeStorage();
        storage.Add("uploads/2026/11/25/abc-SACES.xlsx", SacesWorkbook(), new()
        {
            [IndicatorSections.MetaIndicatorType] = Uri.EscapeDataString("2. Cuadro SACES"),
            [IndicatorSections.MetaProgram] = Uri.EscapeDataString("Ingeniería de Sistemas"),
        });

        var result = await new Function(storage).ProcessAsync(Bucket, "uploads/2026/11/25/abc-SACES.xlsx");

        Assert.Equal("processed/ingenieria-de-sistemas/academic.json", result.ProcessedKey);
        var metrics = JsonSerializer.Deserialize<StudentMetricsDto>(storage.Written[result.ProcessedKey], IndicatorSections.JsonOptions)!;
        Assert.Equal(3, metrics.HistoricEnrolment.Count);
        Assert.Equal(1465, metrics.TotalEnrolled);   // último periodo (2025-2)
        Assert.Equal(181, metrics.NewStudents);
        Assert.Equal("8.2%", metrics.DropoutRate);
        Assert.Equal("2024-2", metrics.HistoricEnrolment[0].Period);
    }

    [Fact]
    public async Task Usa_el_programa_y_el_tipo_de_los_metadatos()
    {
        var storage = new FakeStorage();
        storage.Add("uploads/x.xlsx", SacesWorkbook(), new()
        {
            [IndicatorSections.MetaIndicatorType] = Uri.EscapeDataString("Egresados"),
            [IndicatorSections.MetaProgram] = Uri.EscapeDataString("Ingeniería Electrónica"),
        });

        var result = await new Function(storage).ProcessAsync(Bucket, "uploads/x.xlsx");

        Assert.Equal("processed/ingenieria-electronica/graduates.json", result.ProcessedKey);
        Assert.Equal(IndicatorSections.Graduates, result.Section);
    }

    [Fact]
    public async Task El_handler_decodifica_la_clave_del_evento_e_ignora_lo_que_no_esta_en_uploads()
    {
        var storage = new FakeStorage();
        storage.Add("uploads/reporte final.xlsx", SacesWorkbook(), new());

        var evento = new S3Event
        {
            Records =
            [
                Record("uploads/reporte+final.xlsx"),   // así llegan los espacios en los eventos de S3
                Record("processed/ingenieria-de-sistemas/academic.json"),
            ],
        };
        await new Function(storage).FunctionHandler(evento, new TestLambdaContext());

        Assert.Equal(["processed/ingenieria-de-sistemas/academic.json"], storage.Written.Keys);
        Assert.Equal(["uploads/reporte final.xlsx"], storage.Read);
    }

    [Theory]
    [InlineData("2. Cuadro SACES", IndicatorSections.Academic)]
    [InlineData("Formación Docente", IndicatorSections.Faculty)]
    [InlineData("Investigación e Innovación", IndicatorSections.Research)]
    [InlineData("Convenios y Proyección Social", IndicatorSections.ExternalRelations)]
    [InlineData("graduates", IndicatorSections.Graduates)]
    public void Resuelve_la_seccion_del_panel(string indicatorType, string expected)
        => Assert.Equal(expected, IndicatorSections.ResolveSection(indicatorType));

    [Theory]
    [InlineData(null, "processed/ingenieria-de-sistemas/academic.json")]
    [InlineData("Todos los programas", "processed/ingenieria-de-sistemas/academic.json")]
    [InlineData("  Ingeniería Industrial ", "processed/ingenieria-industrial/academic.json")]
    [InlineData("INGENIERÍA ELECTRÓNICA y Telecomunicaciones", "processed/ingenieria-electronica-y-telecomunicaciones/academic.json")]
    public void Normaliza_el_programa_en_la_clave(string? program, string expected)
        => Assert.Equal(expected, IndicatorSections.ProcessedKey(program!, IndicatorSections.Academic));

    private static S3Event.S3EventNotificationRecord Record(string key) => new()
    {
        S3 = new S3Event.S3Entity
        {
            Bucket = new S3Event.S3BucketEntity { Name = Bucket },
            Object = new S3Event.S3ObjectEntity { Key = key },
        },
    };

    /// <summary>Excel mínimo con el formato del "Cuadro SACES": A periodo, B inscritos, C matriculados, D nuevos, F graduados, G admitidos, H retirados, O deserción.</summary>
    private static byte[] SacesWorkbook()
    {
        string Row(int n, string period, int ins, int mat, int nue, int gra, int adm, int ret, string des) =>
            $"""<row r="{n}"><c r="A{n}" t="inlineStr"><is><t>{period}</t></is></c><c r="B{n}"><v>{ins}</v></c><c r="C{n}"><v>{mat}</v></c><c r="D{n}"><v>{nue}</v></c><c r="F{n}"><v>{gra}</v></c><c r="G{n}"><v>{adm}</v></c><c r="H{n}"><v>{ret}</v></c><c r="O{n}" t="inlineStr"><is><t>{des}</t></is></c></row>""";

        var sheet = """<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>"""
            + """<row r="1"><c r="A1" t="inlineStr"><is><t>Periodo</t></is></c></row>"""
            + Row(2, "2025-2", 476, 1465, 181, 92, 194, 38, "8.2%")
            + Row(3, "2024-2", 452, 1398, 172, 83, 185, 43, "8.8%")
            + Row(4, "2025-1", 520, 1432, 198, 88, 210, 41, "8.5%")
            + "</sheetData></worksheet>";

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("xl/worksheets/sheet1.xml");
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(sheet);
        }
        return buffer.ToArray();
    }

    private sealed class FakeStorage : IObjectStorage
    {
        private readonly Dictionary<string, (byte[] Content, Dictionary<string, string> Metadata)> _objects = new();
        public Dictionary<string, string> Written { get; } = new();
        public List<string> Read { get; } = new();

        public void Add(string key, byte[] content, Dictionary<string, string> metadata) => _objects[key] = (content, metadata);

        public Task<(Stream Content, IReadOnlyDictionary<string, string> Metadata)> GetAsync(string bucket, string key)
        {
            Read.Add(key);
            var (content, metadata) = _objects[key];
            return Task.FromResult<(Stream, IReadOnlyDictionary<string, string>)>((new MemoryStream(content), metadata));
        }

        public Task PutJsonAsync(string bucket, string key, string json)
        {
            Written[key] = json;
            return Task.CompletedTask;
        }
    }
}
