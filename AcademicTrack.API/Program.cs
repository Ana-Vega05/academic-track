using AcademicTrack.Application.AcademicIndicators.Interfaces;
using AcademicTrack.Application.AcademicIndicators.Services;
using AcademicTrack.Application.Auth.Interfaces;
using AcademicTrack.Application.Auth.Services;
using AcademicTrack.Application.Metas.Services;
using AcademicTrack.Application.Programs.Interfaces;
using AcademicTrack.Application.Programs.Services;
using AcademicTrack.Application.Services;
using AcademicTrack.Application.StudentAlumni.Cohortes.Interfaces;
using AcademicTrack.Application.StudentAlumni.Cohortes.Services;
using AcademicTrack.Application.StudentAlumni.Egresados.Services;
using AcademicTrack.Application.StudentAlumni.PerdidaAsignaturas.Services;
using AcademicTrack.Infrastructure.Persistence;
using AcademicTrack.Infrastructure.Repositories.Programs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// Configuración de Swagger con soporte para Bearer Token
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "AcademicTrack API", Version = "v1" });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Autenticación JWT usando el esquema Bearer. Ejemplo: \"Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// Configuración de Autenticación JWT
// La clave JWT nunca va en el código ni en appsettings: llega por la variable Jwt__Key
// (en AWS, desde Secrets Manager; en local, desde docker-compose / .env).
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
{
    throw new InvalidOperationException("Falta Jwt:Key o tiene menos de 32 caracteres (variable de entorno Jwt__Key).");
}
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "AcademicTrackAPI";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "AcademicTrackClient";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization();

// Política CORS universal para permitir peticiones desde localhost y la IP del servidor 169.58.185.218
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<AcademicTrack.Application.Roles.Interfaces.IRoleService, AcademicTrack.Infrastructure.Services.RoleService>();

builder.Services.AddScoped<ISeguimientoCohorteService, SeguimientoCohorteService>();
builder.Services.AddScoped<SeguimientoEgresadoService>();
builder.Services.AddScoped<PerdidaAsignaturaService>();

builder.Services.AddScoped<IProgramaRepository, ProgramaRepository>();
builder.Services.AddScoped<IProgramaService, ProgramaService>();

builder.Services.AddScoped<MetaService>();
builder.Services.AddScoped<IAcademicIndicatorsService, AcademicIndicatorsService>();

// /health: proceso + base de datos (alarmas y demostración). /health/live: solo el proceso,
// para el health check del ALB: así una tarea sana pero saturada no se retira por timeouts de la base.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AcademicTrackDbContext>("postgres");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AcademicTrackDbContext>();

        // Con varias réplicas (ECS) todas arrancan a la vez: un bloqueo consultivo de PostgreSQL
        // hace que solo una aplique migraciones y sembrado; las demás esperan y luego no hacen nada.
        db.Database.OpenConnection();
        db.Database.ExecuteSqlRaw("SELECT pg_advisory_lock(727274)");
        db.Database.Migrate();
        logger.LogInformation("Migraciones de PostgreSQL aplicadas exitosamente.");

        DbInitializer.Seed(db, builder.Configuration["Seed:AdminPassword"], builder.Configuration["Seed:DemoUsersPassword"]);
        db.Database.ExecuteSqlRaw("SELECT pg_advisory_unlock(727274)");
        db.Database.CloseConnection();
        logger.LogInformation("Sembrado de datos iniciales ejecutado exitosamente.");
    }
    catch (Exception ex)
    {
        logger.LogWarning(
            "PostgreSQL no está disponible ({Message}). La aplicación continuará funcionando.",
            ex.Message);
    }
}

app.UseMiddleware<AcademicTrack.API.Middlewares.ExceptionHandlingMiddleware>();

// Habilitar CORS globalmente
app.UseCors("AllowAll");

if (app.Environment.IsDevelopment() || app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

app.Run();
