namespace AgFieldHub.Core.Domain;

/// <summary>
/// The parameters of a change request without a body, stored in its version instead of an original (ADR-0028).
/// </summary>
/// <param name="DeletedGuidanceLine">The name of the guidance line to delete.</param>
public sealed record RecordedChange(string DeletedGuidanceLine)
{
    /// <summary>Applies the change. All guidance lines of the name are deleted.</summary>
    public FieldState ApplyTo(FieldState state) =>
        state with { GuidanceLines = [.. state.GuidanceLines.Where(line => line.Name != DeletedGuidanceLine)] };
}
