namespace AgFieldHub.Core.Ports;

/// <summary>
/// The one-time code that creating the admin account needs from another computer (ACC-01). It is kept in a file in the data
/// folder until AgFieldHub is set up, so that it stays the same across restarts.
/// </summary>
public interface ISetupCodeStore
{
    /// <summary>The code, created if there is none yet.</summary>
    string GetOrCreate();

    /// <summary>Whether the code was entered correctly. Spaces, dashes and the case of letters do not matter.</summary>
    bool Matches(string? code);

    /// <summary>Removes the code, once AgFieldHub is set up.</summary>
    void Delete();

    /// <summary>Where the code is kept, to tell the operator.</summary>
    string Location { get; }
}
