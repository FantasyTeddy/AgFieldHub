namespace AgFieldHub.Host;

/// <summary>
/// The loggers of the key manager of ASP.NET Core data protection, without one message: that a new key is stored
/// unencrypted. That is intended, as the keys are part of backups and must work on another computer (architecture 6.1); the
/// data folder protects them. The logging settings can only silence the whole category, with real problems.
/// </summary>
internal sealed class KeyManagerLoggers(ILoggerFactory inner) : ILoggerFactory
{
    /// <summary>"No XML encryptor configured. Key ... may be persisted to storage in unencrypted form."</summary>
    public const int NoEncryptorEventId = 35;

    public ILogger CreateLogger(string categoryName) => new Filter(inner.CreateLogger(categoryName));

    public void AddProvider(ILoggerProvider provider) => inner.AddProvider(provider);

    /// <summary>The inner factory belongs to the server.</summary>
    public void Dispose()
    {
    }

    private sealed class Filter(ILogger inner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id != NoEncryptorEventId)
            {
                inner.Log(logLevel, eventId, state, exception, formatter);
            }
        }
    }
}
