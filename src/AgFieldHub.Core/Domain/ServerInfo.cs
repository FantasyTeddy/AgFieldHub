namespace AgFieldHub.Core.Domain;

/// <summary>The version of the program and where its data is, for the Server tab of the admin area.</summary>
public sealed record ServerInfo(string Version, string DataFolder);
