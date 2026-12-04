using ClaimsPlatform.Api.Infrastructure;
using ClaimsPlatform.Api.Models;

namespace ClaimsPlatform.Api.Services;

public sealed class ClaimService(JsonClaimStore store)
{
    public const string SystemAuthor = "Claims team";

    public static readonly IReadOnlyList<Market> Markets =
    [
        new("AU", "Australia", "AUD"),
        new("SG", "Singapore", "SGD"),
        new("HK", "Hong Kong", "HKD"),
        new("NZ", "New Zealand", "NZD"),
        new("MY", "Malaysia", "MYR"),
        new("JP", "Japan", "JPY")
    ];

    public Task<IReadOnlyList<Claim>> GetClaimsAsync(CancellationToken cancellationToken) =>
        store.GetClaimsAsync(cancellationToken);

    public Task<Claim?> GetClaimAsync(Guid id, CancellationToken cancellationToken) =>
        store.GetClaimAsync(id, cancellationToken);

    public Task<IReadOnlyList<ClaimEvent>> GetEventsAsync(CancellationToken cancellationToken) =>
        store.GetEventsAsync(cancellationToken);

    public async Task<Claim> CreateAsync(CreateClaimRequest request, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var claim = new Claim(
            Guid.NewGuid(),
            $"CLM-{now:yyMMdd}-{Guid.NewGuid():N}"[..19],
            request.Market,
            request.ClaimType,
            request.PolicyNumber.Trim(),
            request.ClaimantName.Trim(),
            request.Email.Trim(),
            request.IncidentDate,
            request.Description.Trim(),
            request.EstimatedLoss,
            0m,
            ClaimStatus.Submitted,
            null,
            null,
            now,
            now,
            [],
            []);

        return await store.TransactAsync((claims, events) =>
        {
            claims.Add(claim);
            events.Add(NewEvent(claim, "ClaimSubmitted"));
            return claim;
        }, cancellationToken);
    }

    public Task<Claim?> AssignAsync(Guid id, string staffName, CancellationToken cancellationToken) =>
        ChangeAsync(id, (claim, notes, now) =>
        {
            if (claim.Status is not (ClaimStatus.Submitted or ClaimStatus.UnderReview))
            {
                return null;
            }

            var updated = claim with
            {
                AssignedTo = staffName.Trim(),
                Status = ClaimStatus.UnderReview,
                UpdatedAt = now,
                Notes = [.. claim.Notes, new ClaimNote(staffName.Trim(), "Claim picked up for review.", now, false)]
            };
            notes.Add("ClaimAssigned");
            return updated;
        }, cancellationToken);

    public Task<Claim?> RequestInformationAsync(
        Guid id,
        string message,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, (claim, notes, now) =>
        {
            if (claim.Status != ClaimStatus.UnderReview)
            {
                return null;
            }

            var updated = claim with
            {
                Status = ClaimStatus.InformationRequested,
                UpdatedAt = now,
                Notes = [.. claim.Notes, new ClaimNote(claim.AssignedTo ?? SystemAuthor, message.Trim(), now, true)]
            };
            notes.Add("ClaimInformationRequested");
            return updated;
        }, cancellationToken);

    public Task<Claim?> ProvideInformationAsync(
        Guid id,
        string message,
        IReadOnlyList<string> documents,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, (claim, eventTypes, now) =>
        {
            if (claim.Status != ClaimStatus.InformationRequested)
            {
                return null;
            }

            var safeDocuments = documents
                .Select(name => Path.GetFileName(name.Trim()))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var updated = claim with
            {
                Status = ClaimStatus.UnderReview,
                UpdatedAt = now,
                Documents = [.. claim.Documents, .. safeDocuments],
                Notes = [.. claim.Notes, new ClaimNote(claim.ClaimantName, message.Trim(), now, true)]
            };
            eventTypes.Add("ClaimInformationReceived");
            return updated;
        }, cancellationToken);

    public Task<Claim?> DecideAsync(
        Guid id,
        DecisionRequest request,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, (claim, eventTypes, now) =>
        {
            if (claim.Status != ClaimStatus.UnderReview)
            {
                return null;
            }

            var approved = request.Decision.Equals("Approved", StringComparison.OrdinalIgnoreCase);
            var status = approved ? ClaimStatus.Approved : ClaimStatus.Rejected;
            var updated = claim with
            {
                Status = status,
                Reserve = approved ? request.Reserve : 0m,
                DecisionReason = request.Reason.Trim(),
                UpdatedAt = now,
                Notes = [.. claim.Notes, new ClaimNote(claim.AssignedTo ?? SystemAuthor, request.Reason.Trim(), now, true)]
            };
            eventTypes.Add(approved ? "ClaimApproved" : "ClaimRejected");
            return updated;
        }, cancellationToken);

    public Task<Claim?> SettleAsync(Guid id, CancellationToken cancellationToken) =>
        ChangeAsync(id, (claim, eventTypes, now) =>
        {
            if (claim.Status != ClaimStatus.Approved)
            {
                return null;
            }

            var updated = claim with
            {
                Status = ClaimStatus.Settled,
                UpdatedAt = now,
                Notes = [.. claim.Notes, new ClaimNote(claim.AssignedTo ?? SystemAuthor, "Settlement recorded.", now, true)]
            };
            eventTypes.Add("ClaimSettled");
            return updated;
        }, cancellationToken);

    public async Task<DashboardSummary> GetDashboardAsync(CancellationToken cancellationToken)
    {
        var claims = await store.GetClaimsAsync(cancellationToken);
        var open = claims.Where(claim => claim.Status is not (ClaimStatus.Settled or ClaimStatus.Rejected)).ToArray();
        var workload = open
            .GroupBy(claim => string.IsNullOrWhiteSpace(claim.AssignedTo) ? "Unassigned" : claim.AssignedTo)
            .Select(group => new WorkloadItem(group.Key!, group.Count()))
            .OrderByDescending(item => item.OpenClaims)
            .ThenBy(item => item.StaffName)
            .ToArray();
        var exposureByMarket = open
            .GroupBy(claim => claim.Market)
            .Select(group => new MarketExposure(
                group.Key,
                Markets.Single(market => market.Code == group.Key).Currency,
                group.Sum(Exposure)))
            .OrderBy(item => item.Market)
            .ToArray();

        return new DashboardSummary(
            claims.Count,
            open.Length,
            exposureByMarket,
            claims.Count(claim => claim.Status == ClaimStatus.InformationRequested),
            workload);
    }

    public static decimal Exposure(Claim claim) =>
        claim.Status == ClaimStatus.Approved
            ? claim.Reserve
            : claim.Reserve > 0 ? claim.Reserve : claim.EstimatedLoss;

    private async Task<Claim?> ChangeAsync(
        Guid id,
        Func<Claim, List<string>, DateTimeOffset, Claim?> change,
        CancellationToken cancellationToken)
    {
        return await store.TransactAsync((claims, events) =>
        {
            var index = claims.FindIndex(claim => claim.Id == id);
            if (index < 0)
            {
                return null;
            }

            var eventTypes = new List<string>();
            var updated = change(claims[index], eventTypes, DateTimeOffset.UtcNow);
            if (updated is null)
            {
                return null;
            }

            claims[index] = updated;
            events.AddRange(eventTypes.Select(type => NewEvent(updated, type)));
            return updated;
        }, cancellationToken);
    }

    private static ClaimEvent NewEvent(Claim claim, string type) =>
        new(Guid.NewGuid(), claim.Id, claim.Reference, type, claim.Status, DateTimeOffset.UtcNow);
}

public sealed record MarketExposure(string Market, string Currency, decimal Amount);
public sealed record WorkloadItem(string StaffName, int OpenClaims);
public sealed record DashboardSummary(
    int TotalClaims,
    int OpenClaims,
    IReadOnlyList<MarketExposure> ExposureByMarket,
    int AwaitingClaimant,
    IReadOnlyList<WorkloadItem> Workload);
