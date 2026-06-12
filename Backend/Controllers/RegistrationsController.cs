using System.ComponentModel.DataAnnotations;
using Backend.Data;
using Backend.Models;
using Backend.Services.Email;
using Backend.Services.Webhooks;
using Backend.Validation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RegistrationsController : ControllerBase
{
    /// <summary>
    /// Minimum time between two registrations for the same email address.
    /// Enforces the spec's "1 registration per email per 24h" anti-resubmit rule.
    /// </summary>
    private static readonly TimeSpan PerEmailCoolDown = TimeSpan.FromHours(24);

    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _env;
    private readonly IEmailService _emailService;
    private readonly IWebhookEmitter _webhookEmitter;
    private readonly ILogger<RegistrationsController> _logger;

    public RegistrationsController(
        AppDbContext context,
        IWebHostEnvironment env,
        IEmailService emailService,
        IWebhookEmitter webhookEmitter,
        ILogger<RegistrationsController> logger)
    {
        _context = context;
        _env = env;
        _emailService = emailService;
        _webhookEmitter = webhookEmitter;
        _logger = logger;
    }

    [HttpPost]
    [EnableRateLimiting("per-ip-registration")]
    public async Task<IActionResult> CreateRegistration([FromBody] CreateRegistrationDto dto)
    {
        // ApiController auto-rejects on ModelState failures; this is defence in depth
        // in case [ApiController] is ever removed.
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        // Per-email anti-resubmit (DB-backed, complements the IP rate limiter).
        var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
        var cutoff = DateTime.UtcNow - PerEmailCoolDown;
        var recent = await _context.Customers
            .Where(c => c.Email.ToLower() == normalizedEmail && c.CreatedAt >= cutoff)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync();

        if (recent is not null)
        {
            var retryAfter = recent.CreatedAt.Add(PerEmailCoolDown) - DateTime.UtcNow;
            Response.Headers["Retry-After"] = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Registration already submitted",
                detail: $"A registration for this email address was submitted within the last {PerEmailCoolDown.TotalHours:0} hours. " +
                        "Please wait before submitting again, or contact OK Energy Group if this is unexpected.");
        }

        var customer = new Customer
        {
            CompanyName = dto.CompanyName.Trim(),
            CommercialRegister = dto.CommercialRegister.Trim(),
            VatId = dto.VatId.Trim().ToUpperInvariant(),
            ContactPerson = dto.ContactPerson.Trim(),
            Email = normalizedEmail,
            Phone = dto.Phone.Trim(),
            Iban = dto.Iban.Replace(" ", string.Empty).ToUpperInvariant(),
            Country = dto.Country.Trim(),
            TaxNumber = dto.TaxNumber.Trim(),
            ContractualNotes = dto.ContractualNotes?.Trim(),
            Status = RegistrationStatus.Pending,
            SupplyLocations = dto.SupplyLocations.Select(l => new SupplyLocation
            {
                LocationName = l.LocationName.Trim(),
                Street = l.Street.Trim(),
                HouseNumber = l.HouseNumber.Trim(),
                ZipCode = l.ZipCode.Trim(),
                City = l.City.Trim(),
                Latitude = l.Latitude,
                Longitude = l.Longitude,
                Notes = l.Notes?.Trim(),
                MaloId = l.MaloId.Trim(),
                ConsumptionType = l.ConsumptionType,
                AnnualConsumptionKwh = l.AnnualConsumptionKwh,
                MeterNumber = l.MeterNumber.Trim()
            }).ToList()
        };

        _context.Customers.Add(customer);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Registration created. Id={CustomerId} Company={CompanyName} Email={Email}",
            customer.Id, customer.CompanyName, customer.Email);

        // Fire-and-await emails. If SMTP is unavailable the NoOp service logs and returns;
        // any transport failure is caught and logged but does not fail the registration.
        await SafeSendAsync(() => _emailService.SendCustomerConfirmationAsync(customer), nameof(_emailService.SendCustomerConfirmationAsync));
        await SafeSendAsync(() => _emailService.SendAdminNotificationAsync(customer), nameof(_emailService.SendAdminNotificationAsync));

        return Ok(new { id = customer.Id });
    }

    [HttpPost("{id}/upload-contract")]
    public async Task<IActionResult> UploadContract(Guid id, IFormFile file)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer == null) return NotFound();

        if (file == null || file.Length == 0) return BadRequest("No file provided");
        if (file.Length > 10 * 1024 * 1024) return BadRequest("File too large (max 10MB)");

        // Content-type guard: only accept PDFs by both extension and MIME type.
        var contentType = file.ContentType?.ToLowerInvariant() ?? string.Empty;
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (contentType != "application/pdf" || extension != ".pdf")
        {
            return BadRequest("Only PDF files are accepted.");
        }

        var uploadsDir = Path.Combine(_env.ContentRootPath, "uploads");
        if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);

        var fileId = Guid.NewGuid().ToString();
        var fileName = $"{fileId}_{Path.GetFileName(file.FileName)}";
        var filePath = Path.Combine(uploadsDir, fileName);

        using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        // Just saving one document for the prototype
        customer.ContractPdfPath = fileName;
        await _context.SaveChangesAsync();

        return Ok(new { message = "File uploaded successfully" });
    }

    [HttpGet]
    public async Task<IActionResult> GetPendingRegistrations()
    {
        var regs = await _context.Customers
            .Include(c => c.SupplyLocations)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync();

        return Ok(regs);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetRegistrationDetails(Guid id)
    {
        var customer = await _context.Customers
            .Include(c => c.SupplyLocations)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (customer == null) return NotFound();

        // Update status to UnderReview when admin opens it
        if (customer.Status == RegistrationStatus.Pending)
        {
            customer.Status = RegistrationStatus.UnderReview;
            await _context.SaveChangesAsync();
        }

        return Ok(customer);
    }

    [HttpPut("{id}/status")]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateStatusDto dto)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer == null) return NotFound();

        var previousStatus = customer.Status;
        customer.Status = dto.Status;
        if (dto.Status == RegistrationStatus.Rejected && !string.IsNullOrEmpty(dto.RejectionReason))
        {
            customer.RejectionReason = dto.RejectionReason.Trim();
        }

        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Registration status changed. Id={CustomerId} From={Previous} To={Current}",
            customer.Id, previousStatus, customer.Status);

        // Fire status-change emails (only on the transitions that have a customer-facing notification).
        if (previousStatus != RegistrationStatus.Approved && customer.Status == RegistrationStatus.Approved)
        {
            await SafeSendAsync(() => _emailService.SendApprovalAsync(customer), nameof(_emailService.SendApprovalAsync));
            await SafeSendAsync(() => _webhookEmitter.SendCrmStatusEchoAsync(customer), nameof(_webhookEmitter.SendCrmStatusEchoAsync));
            await SafeSendAsync(() => _webhookEmitter.SendOperationsOnboardedAsync(customer), nameof(_webhookEmitter.SendOperationsOnboardedAsync));
        }
        else if (previousStatus != RegistrationStatus.Rejected && customer.Status == RegistrationStatus.Rejected)
        {
            await SafeSendAsync(() => _emailService.SendRejectionAsync(customer), nameof(_emailService.SendRejectionAsync));
            await SafeSendAsync(() => _webhookEmitter.SendCrmStatusEchoAsync(customer), nameof(_webhookEmitter.SendCrmStatusEchoAsync));
        }

        return Ok();
    }

    [HttpGet("{id}/download-contract")]
    public async Task<IActionResult> DownloadContract(Guid id)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer == null || string.IsNullOrEmpty(customer.ContractPdfPath))
            return NotFound("No contract found");

        var filePath = Path.Combine(_env.ContentRootPath, "uploads", customer.ContractPdfPath);
        if (!System.IO.File.Exists(filePath)) return NotFound("Document file missing on disk");

        var memory = new MemoryStream();
        using (var stream = new FileStream(filePath, FileMode.Open))
        {
            await stream.CopyToAsync(memory);
        }
        memory.Position = 0;

        return File(memory, "application/pdf", customer.ContractPdfPath);
    }

    private async Task SafeSendAsync(Func<Task> action, string emailKind)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            // SMTP outages must not break the registration flow — we just log and move on.
            _logger.LogError(ex, "Email send failed. EmailKind={EmailKind}", emailKind);
        }
    }
}

[ApiController]
[Route("api/onboarding")]
public class ExportController : ControllerBase
{
    private readonly AppDbContext _context;

    public ExportController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet("export/{id}")]
    public async Task<IActionResult> ExportRegistration(Guid id)
    {
        var customer = await _context.Customers
            .Include(c => c.SupplyLocations)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (customer == null) return NotFound();
        if (customer.Status != RegistrationStatus.Approved) return BadRequest("Registration not approved yet.");

        // Format exactly as required in the Process Description docs (Phase 4 Data Export)
        var export = new
        {
            registrationId = customer.Id,
            status = "Approved",
            customer = new
            {
                name = customer.CompanyName,
                street = customer.SupplyLocations.FirstOrDefault()?.Street ?? "", // simple fallback
                city = customer.SupplyLocations.FirstOrDefault()?.City ?? "",
                postalCode = customer.SupplyLocations.FirstOrDefault()?.ZipCode ?? "",
                country = customer.Country,
                iban = customer.Iban,
                taxNumber = customer.TaxNumber,
                contractDetails = customer.ContractualNotes
            },
            locations = customer.SupplyLocations.Select(l => new
            {
                name = l.LocationName,
                street = l.Street,
                city = l.City,
                postalCode = l.ZipCode,
                latitude = l.Latitude,
                longitude = l.Longitude,
                notes = l.Notes
            }),
            documents = string.IsNullOrEmpty(customer.ContractPdfPath) ? new object[] { } : new[] {
                new {
                    fileId = customer.Id,
                    fileName = customer.ContractPdfPath
                }
            }
        };

        return Ok(export);
    }
}

public class CreateRegistrationDto
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Company name is required.")]
    [StringLength(200, MinimumLength = 1, ErrorMessage = "Company name must be 1–200 characters.")]
    [RegularExpression(@"^[\p{L}\p{N}\s\-&.,()/+]+$", ErrorMessage = "Company name contains invalid characters.")]
    public string CompanyName { get; set; } = string.Empty;

    [StringLength(100, ErrorMessage = "Commercial register entry must be 100 characters or fewer.")]
    public string CommercialRegister { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "VAT ID is required.")]
    [VatId]
    public string VatId { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Contact person is required.")]
    [StringLength(120, MinimumLength = 1)]
    public string ContactPerson { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Email address is not in a valid format.")]
    [StringLength(254)]
    public string Email { get; set; } = string.Empty;

    [StringLength(40)]
    [RegularExpression(@"^[\d\s+\-()]*$", ErrorMessage = "Phone number contains invalid characters.")]
    public string Phone { get; set; } = string.Empty;

    [Iban]
    public string Iban { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Country is required.")]
    [StringLength(60)]
    public string Country { get; set; } = "Deutschland";

    [RegularExpression(@"^(\d{11}|\d{13})?$", ErrorMessage = "Tax number must be exactly 11 or 13 digits if provided.")]
    public string TaxNumber { get; set; } = string.Empty;

    [StringLength(1000, ErrorMessage = "Contractual notes must be 1000 characters or fewer.")]
    public string? ContractualNotes { get; set; }

    [Required(ErrorMessage = "At least one supply location is required.")]
    [MinLength(1, ErrorMessage = "At least one supply location is required.")]
    [MaxLength(10, ErrorMessage = "A maximum of 10 supply locations is allowed per registration.")]
    public List<CreateSupplyLocationDto> SupplyLocations { get; set; } = new();
}

public class CreateSupplyLocationDto
{
    [StringLength(120)]
    public string LocationName { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Street is required.")]
    [StringLength(120)]
    public string Street { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "House number is required.")]
    [StringLength(20)]
    public string HouseNumber { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Zip code is required.")]
    [RegularExpression(@"^\d{5}$", ErrorMessage = "Zip code must be exactly 5 digits.")]
    public string ZipCode { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "City is required.")]
    [StringLength(120)]
    public string City { get; set; } = string.Empty;

    [Range(-90.0, 90.0, ErrorMessage = "Latitude must be between -90 and 90.")]
    public double? Latitude { get; set; }

    [Range(-180.0, 180.0, ErrorMessage = "Longitude must be between -180 and 180.")]
    public double? Longitude { get; set; }

    [StringLength(500, ErrorMessage = "Notes must be 500 characters or fewer.")]
    public string? Notes { get; set; }

    [RegularExpression(@"^(\d{11})?$", ErrorMessage = "MaLo-ID must be exactly 11 digits if provided.")]
    public string MaloId { get; set; } = string.Empty;

    [EnumDataType(typeof(ConsumptionType), ErrorMessage = "Invalid consumption type.")]
    public ConsumptionType ConsumptionType { get; set; }

    [Range(0, int.MaxValue, ErrorMessage = "Annual consumption must be a non-negative integer.")]
    public int AnnualConsumptionKwh { get; set; }

    [StringLength(50)]
    public string MeterNumber { get; set; } = string.Empty;
}

public class UpdateStatusDto
{
    [EnumDataType(typeof(RegistrationStatus), ErrorMessage = "Invalid status.")]
    public RegistrationStatus Status { get; set; }

    [StringLength(2000, ErrorMessage = "Rejection reason must be 2000 characters or fewer.")]
    public string? RejectionReason { get; set; }
}
