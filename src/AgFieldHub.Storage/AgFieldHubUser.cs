using Microsoft.AspNetCore.Identity;

namespace AgFieldHub.Storage;

/// <summary>A user account, managed by ASP.NET Core Identity (ADR-0018).</summary>
public sealed class AgFieldHubUser : IdentityUser<Guid>;
