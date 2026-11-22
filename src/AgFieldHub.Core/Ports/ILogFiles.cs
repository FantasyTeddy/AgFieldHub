namespace AgFieldHub.Core.Ports;

/// <summary>The log files in the data folder (NFR-12).</summary>
public interface ILogFiles
{
    /// <summary>Deletes the log files of days before the last <paramref name="days"/> days, today included. Returns how many.</summary>
    int DeleteOlderThan(int days);
}
