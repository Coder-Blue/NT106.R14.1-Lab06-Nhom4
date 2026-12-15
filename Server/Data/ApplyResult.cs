using Lab06.Shared.Protocol;

namespace Lab06.Server.Data;

public enum ApplyOutcome
{
    Applied,
    Duplicate,
    Rejected,
    Conflict,
}

// HasChanged is false when nothing in Products moved (duplicate, conflict, rename to the same name).
public sealed record ApplyResult(
    ApplyOutcome Outcome,
    ProductDto? Product,
    bool HasChanged = false,
    string? Reason = null)
{
    public static ApplyResult Rejected(string reason) => new(ApplyOutcome.Rejected, null, Reason: reason);
}
