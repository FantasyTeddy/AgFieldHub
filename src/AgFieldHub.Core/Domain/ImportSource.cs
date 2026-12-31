namespace AgFieldHub.Core.Domain;

/// <summary>
/// Which part of an imported file became a field, and the name the user gave it (ADR-0039). Together with the original, it
/// rebuilds the first version of the field.
/// </summary>
/// <param name="FileName">The name of the file the user chose, for display.</param>
/// <param name="Row">The row in the file, from 1.</param>
/// <param name="Part">Which of the separate parts of the row's shape, from 1.</param>
/// <param name="Name">The name of the field.</param>
public sealed record ImportSource(string FileName, int Row, int Part, string Name);
