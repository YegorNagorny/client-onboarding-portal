using Backend.Data;
using Backend.Infrastructure;
using Backend.Services.Email;
using Backend.Services.Webhooks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Serilog;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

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

    // -- Webhooks (CRM <-> Portal <-> Operations per ADR-002) ----------------
    builder.Services.Configure<WebhookOptions>(
        builder.Configuration.GetSection(WebhookOptions.SectionName));
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddHttpClient(nameof(WebhookEmitter));
    builder.Services.AddSingleton<IWebhookEmitter, WebhookEmitter>();

    var webhookOptions = builder.Configuration.GetSection(WebhookOptions.SectionName).Get<WebhookOptions>()
                         ?? new WebhookOptions();
    Log.Information(
        "Webhooks state — Inbound configured={Inbound} OutboundToCrm configured={CrmOut} OutboundToOperations configured={OpsOut}",
        webhookOptions.Inbound.IsConfigured,
        webhookOptions.OutboundToCrm.IsConfigured,
        webhookOptions.OutboundToOperations.IsConfigured);

    // -- Email service -------------------------------------------------------
    builder.Services.Configure<SmtpOptions>(
        builder.Configuration.GetSection(SmtpOptions.SectionName));
    builder.Services.Configure<EmailNotificationOptions>(
        builder.Configuration.GetSection(EmailNotificationOptions.SectionName));

    var smtpOptions = builder.Configuration
        .GetSection(SmtpOptions.SectionName)
        .Get<SmtpOptions>() ?? new SmtpOptions();
    if (smtpOptions.IsConfigured)
    {
        Log.Information("SMTP is configured; using SmtpEmailService. Host={Host} Port={Port}",
            smtpOptions.Host, smtpOptions.Port);
        builder.Services.AddSingleton<IEmailService, SmtpEmailService>();
    }
    else
    {
        Log.Information(
            "SMTP is not configured (Smtp:Host missing); using NoOpEmailService — emails will be logged but not delivered.");
        builder.Services.AddSingleton<IEmailService, NoOpEmailService>();
    }

    // -- Rate limiter --------------------------------------------------------
    // 1 registration per IP per 5 minutes (per spec). The per-email 24h limit
    // is enforced in RegistrationsController against the DB.
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, cancellationToken) =>
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers["Retry-After"] =
                    ((int)retryAfter.TotalSeconds).ToString();
            }
            context.HttpContext.Response.ContentType = "application/problem+json";
            await context.HttpContext.Response.WriteAsJsonAsync(new
            {
                type = "https://datatracker.ietf.org/doc/html/rfc6585#section-4",
                title = "Too many registration attempts",
                status = StatusCodes.Status429TooManyRequests,
                detail = "Please wait a few minutes before submitting another registration from this network."
            }, cancellationToken);
        };

        options.AddPolicy("per-ip-registration", httpContext =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString()
                ?? httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()
                ?? "unknown";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: ip,
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 1,
                    Window = TimeSpan.FromMinutes(5),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                });
        });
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
    app.UseRateLimiter();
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
