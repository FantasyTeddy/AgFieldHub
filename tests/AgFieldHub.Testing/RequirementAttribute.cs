using Xunit.v3;

namespace AgFieldHub.Testing;

/// <summary>
/// Marks a test as verifying a requirement from docs/requirements.md, for example <c>[Requirement("API-01")]</c>.
/// </summary>
/// <remarks>
/// Only integration, API and end-to-end tests carry requirement ids. Unit tests do not (ADR-0020).
/// The id is reported as the test trait "Requirement".
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirementAttribute(string id) : Attribute, ITraitAttribute
{
    public const string TraitName = "Requirement";

    public string Id { get; } = id;

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() => [new(TraitName, Id)];
}
