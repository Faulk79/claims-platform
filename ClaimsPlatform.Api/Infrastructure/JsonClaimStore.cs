using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsPlatform.Api.Models;

namespace ClaimsPlatform.Api.Infrastructure;

public sealed class JsonClaimStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<Claim> _claims = [];
    private List<ClaimEvent> _events = [];

    public JsonClaimStore(IWebHostEnvironment environment)
    {
        _filePath = Path.Combine(environment.ContentRootPath, "data", "claims.json");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(_filePath))
            {
                var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
                var snapshot = JsonSerializer.Deserialize<StoreSnapshot>(json, JsonOptions)
                    ?? throw new InvalidDataException("The claims data file is empty or invalid.");
                _claims = snapshot.Claims;
                _events = snapshot.Events;
                return;
            }

            _claims = CreateSeedClaims();
            _events = _claims.Select(claim => NewEvent(claim, "ClaimSubmitted")).ToList();
            await SaveAsync(_claims, _events, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<Claim>> GetClaimsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _claims.ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Claim?> GetClaimAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _claims.FirstOrDefault(claim => claim.Id == id);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<ClaimEvent>> GetEventsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _events.OrderByDescending(item => item.OccurredAt).ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<T> TransactAsync<T>(
        Func<List<Claim>, List<ClaimEvent>, T> update,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var claims = _claims.ToList();
            var events = _events.ToList();
            var result = update(claims, events);
            await SaveAsync(claims, events, cancellationToken);
            _claims = claims;
            _events = events;
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveAsync(
        List<Claim> claims,
        List<ClaimEvent> events,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("The claims data directory could not be resolved.");
        Directory.CreateDirectory(directory);

        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    new StoreSnapshot(claims, events),
                    JsonOptions,
                    cancellationToken);
            }

            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static ClaimEvent NewEvent(Claim claim, string type) =>
        new(Guid.NewGuid(), claim.Id, claim.Reference, type, claim.Status, DateTimeOffset.UtcNow);

    private static List<Claim> CreateSeedClaims()
    {
        var now = DateTimeOffset.UtcNow;
        return
        [
            new(
                Guid.Parse("da12df54-7f6d-4fed-9e03-b1fb2c6e4a01"),
                "CLM-260001",
                "AU",
                "Motor",
                "DEMO-AU-1042",
                "Alex Morgan",
                "alex@example.test",
                new DateOnly(2026, 10, 12),
                "Low-speed collision in a car park. No injuries reported.",
                4800m,
                3500m,
                ClaimStatus.UnderReview,
                "Jordan Lee",
                null,
                now.AddDays(-3),
                now.AddHours(-2),
                ["repair-estimate.pdf"],
                [new ClaimNote("Jordan Lee", "Initial documents received.", now.AddHours(-2), true)]),
            new(
                Guid.Parse("da12df54-7f6d-4fed-9e03-b1fb2c6e4a02"),
                "CLM-260002",
                "SG",
                "Property",
                "DEMO-SG-2077",
                "Sam Tan",
                "sam@example.test",
                new DateOnly(2026, 11, 3),
                "Water damage following a pipe leak in the kitchen.",
                12200m,
                9000m,
                ClaimStatus.InformationRequested,
                "Priya Nair",
                null,
                now.AddDays(-5),
                now.AddHours(-5),
                [],
                [new ClaimNote("Priya Nair", "Please provide photos of the affected area.", now.AddHours(-5), true)]),
            new(
                Guid.Parse("da12df54-7f6d-4fed-9e03-b1fb2c6e4a03"),
                "CLM-260003",
                "JP",
                "Motor",
                "DEMO-JP-3019",
                "Taylor Kim",
                "taylor@example.test",
                new DateOnly(2026, 11, 20),
                "Minor rear-end collision while stopped at a traffic signal.",
                760000m,
                0m,
                ClaimStatus.Submitted,
                null,
                null,
                now.AddHours(-18),
                now.AddHours(-18),
                [],
                []),
            new(
                Guid.Parse("da12df54-7f6d-4fed-9e03-b1fb2c6e4a04"),
                "CLM-260004",
                "NZ",
                "Property",
                "DEMO-NZ-1188",
                "Casey Wu",
                "casey@example.test",
                new DateOnly(2026, 9, 28),
                "Storm damage to roof shingles after high winds.",
                6800m,
                0m,
                ClaimStatus.Approved,
                "Jordan Lee",
                "Covered storm damage; repair estimate reviewed.",
                now.AddDays(-9),
                now.AddDays(-1),
                ["roof-estimate.pdf"],
                [new ClaimNote("Jordan Lee", "Claim approved.", now.AddDays(-1), true)])
        ];
    }

    private sealed record StoreSnapshot(List<Claim> Claims, List<ClaimEvent> Events);
}
