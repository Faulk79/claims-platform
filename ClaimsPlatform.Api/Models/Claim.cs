namespace ClaimsPlatform.Api.Models;

public enum ClaimStatus
{
    Submitted,
    UnderReview,
    InformationRequested,
    Approved,
    Rejected,
    Settled
}

public sealed record ClaimNote(
    string Author,
    string Message,
    DateTimeOffset CreatedAt,
    bool VisibleToClaimant);

public sealed record Claim(
    Guid Id,
    string Reference,
    string Market,
    string ClaimType,
    string PolicyNumber,
    string ClaimantName,
    string Email,
    DateOnly IncidentDate,
    string Description,
    decimal EstimatedLoss,
    decimal Reserve,
    ClaimStatus Status,
    string? AssignedTo,
    string? DecisionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Documents,
    IReadOnlyList<ClaimNote> Notes);

public sealed record ClaimEvent(
    Guid Id,
    Guid ClaimId,
    string Reference,
    string Type,
    ClaimStatus Status,
    DateTimeOffset OccurredAt);

public sealed record Market(string Code, string Name, string Currency);

public sealed record CreateClaimRequest(
    string Market,
    string ClaimType,
    string PolicyNumber,
    string ClaimantName,
    string Email,
    DateOnly IncidentDate,
    string Description,
    decimal EstimatedLoss);

public sealed record ClaimantInformationRequest(string Message, IReadOnlyList<string>? Documents);
public sealed record AssignClaimRequest(string StaffName);
public sealed record RequestInformationRequest(string Message);
public sealed record DecisionRequest(string Decision, string Reason, decimal Reserve);
public sealed record ClaimantClaim(
    string Reference,
    Guid Id,
    string Market,
    string ClaimType,
    ClaimStatus Status,
    DateOnly IncidentDate,
    DateTimeOffset UpdatedAt,
    string? DecisionReason,
    IReadOnlyList<ClaimNote> Notes);
