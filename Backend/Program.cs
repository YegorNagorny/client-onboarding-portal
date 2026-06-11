using Backend.Data;
using Backend.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Serilog;
using System.Text.Json.Serialization;

// -- Bootstrap logger ----------------------------------------------------------
// A minimal Serilog logger captures any failure that happens before the full
// host configuration is built (e.g. missing connection string). It is replaced
// by the host-configured Serilog logger inside the try block.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting onboarding portal");

    var builder = WebApplication.CreateBuilder(args);

    // -- Logging --------------------------------------------------------------
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .Enrich.WithEnvironmentName()
        .WriteTo.Console(outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
        .WriteTo.File(
            path: "logs/portal-.log",
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            outputTemplate:
                "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}"));

    // -- Configuration: connection string is required (no hardcoded fallback) -
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "ConnectionStrings:DefaultConnection is not configured. Set it via " +
            "appsettings.{Environment}.json or the ConnectionStrings__DefaultConnection " +
            "environment variable before starting the portal.");
    }

    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseNpgsql(connectionString));

    // -- CORS: explicit allow-list, no AllowAnyOrigin ------------------------
    var allowedOrigins = builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>() ?? Array.Empty<string>();

    if (allowedOrigins.Length == 0)
    {
        Log.Warning(
            "Cors:AllowedOrigins is empty. The portal will reject all cross-origin requests. " +
            "Configure Cors:AllowedOrigins in appsettings or via Cors__AllowedOrigins__0=... env vars.");
    }

    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        });
    });

    // -- Controllers / JSON --------------------------------------------------
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.JsonSerializerOptions.ReferenceHandler =
                System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        });
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    // -- Problem details + global exception handler --------------------------
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    // -- Health checks (Database connectivity) -------------------------------
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AppDbContext>("database");

    // -- HSTS (only emitted in Production via UseHsts below) -----------------
    builder.Services.AddHsts(options =>
    {
        options.Preload = true;
        options.IncludeSubDomains = true;
        options.MaxAge = TimeSpan.FromDays(180);
    });

    var app = builder.Build();

    // -- Schema bootstrap ----------------------------------------------------
    // ADR-001 lists the migration switch as Phase 6 work. Until then, EnsureCreated
    // keeps dev frictionless. The block is gated so we can flip to migrations
    // later without touching unrelated code.
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
    }

    // -- HTTP pipeline -------------------------------------------------------
    app.UseExceptionHandler();
    app.UseStatusCodePages();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }
    else
    {
        app.UseHsts();
        app.UseHttpsRedirection();
    }

    app.UseSerilogRequestLogging();
    app.UseSecurityHeaders();

    app.UseCors();
    app.UseAuthorization();

    app.MapHealthChecks("/health");
    app.MapControllers();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Portal terminated unexpectedly during startup");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
