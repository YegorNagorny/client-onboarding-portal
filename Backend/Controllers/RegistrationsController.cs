using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Backend.Data;
using Backend.Models;

namespace Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RegistrationsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IWebHostEnvironment _env;

    public RegistrationsController(AppDbContext context, IWebHostEnvironment env)
    {
        _context = context;
        _env = env;
    }

    [HttpPost]
    public async Task<IActionResult> CreateRegistration([FromBody] CreateRegistrationDto dto)
    {
        var customer = new Customer
        {
            CompanyName = dto.CompanyName,
            CommercialRegister = dto.CommercialRegister,
            VatId = dto.VatId,
            ContactPerson = dto.ContactPerson,
            Email = dto.Email,
            Phone = dto.Phone,
            Iban = dto.Iban,
            Country = dto.Country,
            TaxNumber = dto.TaxNumber,
            ContractualNotes = dto.ContractualNotes,
            Status = RegistrationStatus.Pending,
            SupplyLocations = dto.SupplyLocations.Select(l => new SupplyLocation
            {
                LocationName = l.LocationName,
                Street = l.Street,
                HouseNumber = l.HouseNumber,
                ZipCode = l.ZipCode,
                City = l.City,
                Latitude = l.Latitude,
                Longitude = l.Longitude,
                Notes = l.Notes,
                MaloId = l.MaloId,
                ConsumptionType = l.ConsumptionType,
                AnnualConsumptionKwh = l.AnnualConsumptionKwh,
                MeterNumber = l.MeterNumber
            }).ToList()
        };

        _context.Customers.Add(customer);
        await _context.SaveChangesAsync();

        return Ok(new { id = customer.Id });
    }

    [HttpPost("{id}/upload-contract")]
    public async Task<IActionResult> UploadContract(Guid id, IFormFile file)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer == null) return NotFound();

        if (file == null || file.Length == 0) return BadRequest("No file provided");
        if (file.Length > 10 * 1024 * 1024) return BadRequest("File too large (max 10MB)");

        var uploadsDir = Path.Combine(_env.ContentRootPath, "uploads");
        if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);

        var fileId = Guid.NewGuid().ToString();
        var fileName = $"{fileId}_{file.FileName}";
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

        customer.Status = dto.Status;
        if (dto.Status == RegistrationStatus.Rejected && !string.IsNullOrEmpty(dto.RejectionReason))
        {
            customer.RejectionReason = dto.RejectionReason;
        }

        await _context.SaveChangesAsync();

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
        var export = new {
            registrationId = customer.Id,
            status = "Approved",
            customer = new {
                name = customer.CompanyName,
                street = customer.SupplyLocations.FirstOrDefault()?.Street ?? "", // simple fallback
                city = customer.SupplyLocations.FirstOrDefault()?.City ?? "",
                postalCode = customer.SupplyLocations.FirstOrDefault()?.ZipCode ?? "",
                country = customer.Country,
                iban = customer.Iban,
                taxNumber = customer.TaxNumber,
                contractDetails = customer.ContractualNotes
            },
            locations = customer.SupplyLocations.Select(l => new {
                name = l.LocationName,
                street = l.Street,
                city = l.City,
                postalCode = l.ZipCode,
                latitude = l.Latitude,
                longitude = l.Longitude,
                notes = l.Notes
            }),
            documents = string.IsNullOrEmpty(customer.ContractPdfPath) ? new object[]{} : new [] {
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
    public string CompanyName { get; set; } = string.Empty;
    public string CommercialRegister { get; set; } = string.Empty;
    public string VatId { get; set; } = string.Empty;
    public string ContactPerson { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Iban { get; set; } = string.Empty;
    public string Country { get; set; } = "Deutschland";
    public string TaxNumber { get; set; } = string.Empty;
    public string? ContractualNotes { get; set; }
    public List<CreateSupplyLocationDto> SupplyLocations { get; set; } = new();
}

public class CreateSupplyLocationDto
{
    public string LocationName { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string HouseNumber { get; set; } = string.Empty;
    public string ZipCode { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Notes { get; set; }
    public string MaloId { get; set; } = string.Empty;
    public ConsumptionType ConsumptionType { get; set; }
    public int AnnualConsumptionKwh { get; set; }
    public string MeterNumber { get; set; } = string.Empty;
}

public class UpdateStatusDto
{
    public RegistrationStatus Status { get; set; }
    public string? RejectionReason { get; set; }
}
