using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Travelers;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/travelers")]
[Authorize(Policy = "VerifiedUser")]
[Produces("application/json")]
public sealed class SavedTravelersController : ControllerBase
{
    private const int MaxSavedTravelersPerUser = 20;

    private readonly ApplicationDbContext _db;
    private readonly IAuditService _audit;

    public SavedTravelersController(ApplicationDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<SavedTravelerDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var userId = GetCurrentUserId();

        var travelers = await _db.SavedTravelers
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.IsDefault)
            .ThenBy(t => t.FullName)
            .ToListAsync(ct);

        return Ok(travelers.Select(MapToDto).ToList());
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(SavedTravelerDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Traveler ID must be positive.");

        var userId = GetCurrentUserId();
        var traveler = await _db.SavedTravelers
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.SavedTravelerId == id, ct)
            ?? throw new NotFoundException("Saved traveler profile not found.");

        if (traveler.UserId != userId)
            throw new ForbiddenException("You do not have permission to view this traveler profile.");

        return Ok(MapToDto(traveler));
    }

    [HttpPost]
    [ProducesResponseType(typeof(SavedTravelerDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateSavedTravelerRequest request,
        [FromServices] IValidator<CreateSavedTravelerRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var userId = GetCurrentUserId();
        var normalizedPassport = request.PassportNumber.Trim().ToUpperInvariant();

        var existingCount = await _db.SavedTravelers.CountAsync(t => t.UserId == userId, ct);
        if (existingCount >= MaxSavedTravelersPerUser)
            throw new ConflictException($"Maximum limit of {MaxSavedTravelersPerUser} saved travelers reached.");

        var duplicatePassport = await _db.SavedTravelers
            .AnyAsync(t => t.UserId == userId && t.PassportNumber == normalizedPassport, ct);

        if (duplicatePassport)
            throw new ConflictException("A saved traveler with this passport number already exists.");

        if (request.IsDefault)
        {
            var currentDefaults = await _db.SavedTravelers
                .Where(t => t.UserId == userId && t.IsDefault)
                .ToListAsync(ct);

            foreach (var d in currentDefaults)
                d.IsDefault = false;
        }

        var traveler = new SavedTraveler
        {
            UserId = userId,
            FullName = request.FullName.Trim(),
            PassportNumber = normalizedPassport,
            DateOfBirth = request.DateOfBirth,
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            Nationality = string.IsNullOrWhiteSpace(request.Nationality) ? null : request.Nationality.Trim(),
            IsDefault = request.IsDefault
        };

        _db.SavedTravelers.Add(traveler);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            userId, User.FindFirstValue(ClaimTypes.Email), "TRAVELER_CREATED",
            nameof(SavedTraveler), traveler.SavedTravelerId.ToString(),
            new { isDefault = traveler.IsDefault },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return CreatedAtAction(nameof(GetById), new { id = traveler.SavedTravelerId }, MapToDto(traveler));
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(SavedTravelerDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateSavedTravelerRequest request,
        [FromServices] IValidator<UpdateSavedTravelerRequest> validator,
        CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Traveler ID must be positive.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var userId = GetCurrentUserId();
        var traveler = await _db.SavedTravelers
            .FirstOrDefaultAsync(t => t.SavedTravelerId == id, ct)
            ?? throw new NotFoundException("Saved traveler profile not found.");

        if (traveler.UserId != userId)
            throw new ForbiddenException("You do not have permission to update this traveler profile.");

        var normalizedPassport = request.PassportNumber.Trim().ToUpperInvariant();
        var duplicatePassport = await _db.SavedTravelers
            .AnyAsync(t => t.UserId == userId &&
                           t.SavedTravelerId != id &&
                           t.PassportNumber == normalizedPassport, ct);

        if (duplicatePassport)
            throw new ConflictException("Another saved traveler with this passport number already exists.");

        if (request.IsDefault && !traveler.IsDefault)
        {
            var currentDefaults = await _db.SavedTravelers
                .Where(t => t.UserId == userId && t.IsDefault && t.SavedTravelerId != id)
                .ToListAsync(ct);

            foreach (var d in currentDefaults)
                d.IsDefault = false;
        }

        traveler.FullName = request.FullName.Trim();
        traveler.PassportNumber = normalizedPassport;
        traveler.DateOfBirth = request.DateOfBirth;
        traveler.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        traveler.Nationality = string.IsNullOrWhiteSpace(request.Nationality) ? null : request.Nationality.Trim();
        traveler.IsDefault = request.IsDefault;

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            userId, User.FindFirstValue(ClaimTypes.Email), "TRAVELER_UPDATED",
            nameof(SavedTraveler), traveler.SavedTravelerId.ToString(),
            new { isDefault = traveler.IsDefault },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(MapToDto(traveler));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Traveler ID must be positive.");

        var userId = GetCurrentUserId();
        var traveler = await _db.SavedTravelers
            .FirstOrDefaultAsync(t => t.SavedTravelerId == id, ct)
            ?? throw new NotFoundException("Saved traveler profile not found.");

        if (traveler.UserId != userId)
            throw new ForbiddenException("You do not have permission to delete this traveler profile.");

        // Soft-deleted automatically via ApplicationDbContext.SaveChangesAsync
        _db.SavedTravelers.Remove(traveler);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            userId, User.FindFirstValue(ClaimTypes.Email), "TRAVELER_DELETED",
            nameof(SavedTraveler), traveler.SavedTravelerId.ToString(),
            null,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return NoContent();
    }

    private static SavedTravelerDto MapToDto(SavedTraveler t) => new(
        t.SavedTravelerId,
        t.FullName,
        PiiMasker.MaskPassport(t.PassportNumber),
        t.DateOfBirth,
        t.PhoneNumber != null ? PiiMasker.MaskPhone(t.PhoneNumber) : null,
        t.Nationality,
        t.IsDefault,
        t.CreatedAtUtc);

    private int GetCurrentUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(claim, out var userId) || userId <= 0)
            throw new ForbiddenException("Invalid authenticated user context.");
        return userId;
    }

    private ActionResult ValidationProblem(FluentValidation.Results.ValidationResult validation)
    {
        foreach (var error in validation.Errors)
        {
            ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }

        return ValidationProblem(new ValidationProblemDetails(ModelState)
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Title = "One or more validation errors occurred."
        });
    }
}
