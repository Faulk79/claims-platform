using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Models;
using ClaimsPlatform.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
        .AllowAnyHeader()
        .AllowAnyMethod()));
builder.Services.AddSingleton<JsonClaimStore>();
builder.Services.AddSingleton<ClaimService>();

var app = builder.Build();
app.UseCors();

var store = app.Services.GetRequiredService<JsonClaimStore>();
await store.InitializeAsync();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/markets", () => Results.Ok(ClaimService.Markets));
app.MapGet("/api/events", async (ClaimService service, CancellationToken cancellationToken) =>
    Results.Ok(await service.GetEventsAsync(cancellationToken)));

app.MapGet("/api/claims", async (
    string? status,
    string? market,
    string? assignee,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    ClaimStatus? filterStatus = null;
    if (!string.IsNullOrWhiteSpace(status))
    {
        if (!Enum.TryParse<ClaimStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["status"] = ["Status must be a supported claim status."]
            });
        }

        filterStatus = parsedStatus;
    }

    var claims = await service.GetClaimsAsync(cancellationToken);
    var filtered = claims
        .Where(claim => filterStatus is null || claim.Status == filterStatus)
        .Where(claim => string.IsNullOrWhiteSpace(market)
            || claim.Market.Equals(market, StringComparison.OrdinalIgnoreCase))
        .Where(claim => string.IsNullOrWhiteSpace(assignee)
            || (assignee.Equals("Unassigned", StringComparison.OrdinalIgnoreCase)
                ? string.IsNullOrWhiteSpace(claim.AssignedTo)
                : claim.AssignedTo?.Equals(assignee, StringComparison.OrdinalIgnoreCase) == true))
        .OrderByDescending(claim => claim.UpdatedAt)
        .ToArray();

    return Results.Ok(filtered);
});

app.MapGet("/api/claims/track/{reference}", async (
    string reference,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    var claim = (await service.GetClaimsAsync(cancellationToken))
        .FirstOrDefault(item => item.Reference.Equals(reference, StringComparison.OrdinalIgnoreCase));
    if (claim is null)
    {
        return Results.NotFound();
    }

    return Results.Ok(new ClaimantClaim(
        claim.Reference,
        claim.Id,
        claim.Market,
        claim.ClaimType,
        claim.Status,
        claim.IncidentDate,
        claim.UpdatedAt,
        claim.DecisionReason,
        claim.Notes.Where(note => note.VisibleToClaimant).ToArray()));
});

app.MapGet("/api/claims/{id:guid}", async (
    Guid id,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    var claim = await service.GetClaimAsync(id, cancellationToken);
    return claim is null ? Results.NotFound() : Results.Ok(claim);
});

app.MapPost("/api/claims", async (
    CreateClaimRequest request,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    var errors = ValidateNewClaim(request);
    if (errors.Count != 0)
    {
        return Results.ValidationProblem(errors);
    }

    var claim = await service.CreateAsync(request with
    {
        Market = request.Market.Trim().ToUpperInvariant(),
        ClaimType = request.ClaimType.Trim()
    }, cancellationToken);
    return Results.Created($"/api/claims/{claim.Id}", claim);
});

app.MapPost("/api/claims/{id:guid}/assign", async (
    Guid id,
    AssignClaimRequest request,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.StaffName) || request.StaffName.Length > 80)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["staffName"] = ["Staff name is required and must be at most 80 characters."]
        });
    }

    if (await service.GetClaimAsync(id, cancellationToken) is null)
    {
        return Results.NotFound();
    }

    var claim = await service.AssignAsync(id, request.StaffName, cancellationToken);
    return claim is null ? InvalidTransition() : Results.Ok(claim);
});

app.MapPost("/api/claims/{id:guid}/request-information", async (
    Guid id,
    RequestInformationRequest request,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 1000)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["message"] = ["A request message is required and must be at most 1000 characters."]
        });
    }

    if (await service.GetClaimAsync(id, cancellationToken) is null)
    {
        return Results.NotFound();
    }

    var claim = await service.RequestInformationAsync(id, request.Message, cancellationToken);
    return claim is null ? InvalidTransition() : Results.Ok(claim);
});

app.MapPost("/api/claims/{id:guid}/information", async (
    Guid id,
    ClaimantInformationRequest request,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    var documents = request.Documents ?? [];
    if (string.IsNullOrWhiteSpace(request.Message)
        || request.Message.Length > 2000
        || documents.Count > 5
        || documents.Any(document => string.IsNullOrWhiteSpace(document) || document.Length > 120))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["information"] = ["Provide a message (up to 2000 characters) and at most five document names (up to 120 characters each)."]
        });
    }

    if (await service.GetClaimAsync(id, cancellationToken) is null)
    {
        return Results.NotFound();
    }

    var claim = await service.ProvideInformationAsync(id, request.Message, documents, cancellationToken);
    return claim is null ? InvalidTransition() : Results.Ok(claim);
});

app.MapPost("/api/claims/{id:guid}/decision", async (
    Guid id,
    DecisionRequest request,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    var isDecisionValid = string.Equals(request.Decision, "Approved", StringComparison.OrdinalIgnoreCase)
        || string.Equals(request.Decision, "Rejected", StringComparison.OrdinalIgnoreCase);
    if (!isDecisionValid
        || string.IsNullOrWhiteSpace(request.Reason)
        || request.Reason.Length > 2000
        || request.Reserve < 0
        || (string.Equals(request.Decision, "Rejected", StringComparison.OrdinalIgnoreCase) && request.Reserve != 0))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["decision"] = ["Choose Approved or Rejected, provide a reason, and use a non-negative reserve (zero for rejection)."]
        });
    }

    var existing = await service.GetClaimAsync(id, cancellationToken);
    if (existing is null)
    {
        return Results.NotFound();
    }

    if (request.Reserve > existing.EstimatedLoss)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["reserve"] = ["Reserve cannot exceed the reported estimated loss."]
        });
    }

    var claim = await service.DecideAsync(id, request, cancellationToken);
    return claim is null ? InvalidTransition() : Results.Ok(claim);
});

app.MapPost("/api/claims/{id:guid}/settle", async (
    Guid id,
    ClaimService service,
    CancellationToken cancellationToken) =>
{
    if (await service.GetClaimAsync(id, cancellationToken) is null)
    {
        return Results.NotFound();
    }

    var claim = await service.SettleAsync(id, cancellationToken);
    return claim is null ? InvalidTransition() : Results.Ok(claim);
});

app.MapGet("/api/dashboard", async (ClaimService service, CancellationToken cancellationToken) =>
    Results.Ok(await service.GetDashboardAsync(cancellationToken)));

app.Run();

static IResult InvalidTransition() =>
    Results.Conflict(new { error = "This action is not valid for the claim's current status." });

static Dictionary<string, string[]> ValidateNewClaim(CreateClaimRequest request)
{
    var errors = new Dictionary<string, string[]>();
    var market = request.Market?.Trim().ToUpperInvariant() ?? string.Empty;
    if (!ClaimService.Markets.Any(item => item.Code == market))
    {
        errors["market"] = ["Select one of the six supported markets."];
    }

    if (request.ClaimType is not ("Motor" or "Property"))
    {
        errors["claimType"] = ["Claim type must be Motor or Property."];
    }

    if (string.IsNullOrWhiteSpace(request.PolicyNumber) || request.PolicyNumber.Length > 50)
    {
        errors["policyNumber"] = ["Policy number is required and must be at most 50 characters."];
    }

    if (string.IsNullOrWhiteSpace(request.ClaimantName) || request.ClaimantName.Length > 100)
    {
        errors["claimantName"] = ["Claimant name is required and must be at most 100 characters."];
    }

    if (string.IsNullOrWhiteSpace(request.Email)
        || request.Email.Length > 254
        || !request.Email.Contains('@'))
    {
        errors["email"] = ["Enter a valid email address (maximum 254 characters)."];
    }

    if (request.IncidentDate == default || request.IncidentDate > DateOnly.FromDateTime(DateTime.UtcNow))
    {
        errors["incidentDate"] = ["Incident date is required and cannot be in the future."];
    }

    if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Length > 2000)
    {
        errors["description"] = ["Description is required and must be at most 2000 characters."];
    }

    if (request.EstimatedLoss <= 0 || request.EstimatedLoss > 100_000_000)
    {
        errors["estimatedLoss"] = ["Estimated loss must be greater than zero and at most 100,000,000."];
    }

    return errors;
}

public partial class Program;
