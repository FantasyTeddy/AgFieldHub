using System.Net.Sockets;
using AgFieldHub.Host;
using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.Hosting.WindowsServices;

try
{
    if (ManagementCommands.IsCommand(args))
    {
        return await ManagementCommands.RunAsync(args);
    }

    await AgFieldHubApplication.Build(args).RunAsync();
    return 0;
}
catch (AgFieldHub.Storage.StorageStartException exception)
{
    // The data folder cannot be used, for example after a failed update (OPS-05). The message says what to do; the log
    // has the details.
    await Console.Error.WriteLineAsync();
    await Console.Error.WriteLineAsync($"AgFieldHub did not start. {exception.Message}");
    return 1;
}
catch (Exception exception) when (exception is CertificateException or SettingsException)
{
    await Console.Error.WriteLineAsync($"AgFieldHub did not start. {exception.Message}");
    return 1;
}
catch (Exception exception) when (exception is IOException { InnerException: AddressInUseException } or SocketException)
{
    // The port is used by another program, or the address does not belong to this computer.
    await Console.Error.WriteLineAsync($"AgFieldHub did not start. {exception.Message}");
    return 1;
}
catch (InvalidDataException exception)
{
    // A settings file that is not valid JSON; the innermost message says where.
    var message = $"AgFieldHub did not start. {exception.Message} {exception.GetBaseException().Message}";
    await Console.Error.WriteLineAsync(message);
    if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
    {
        // Without settings, there is no log yet, and a service has no console.
        System.Diagnostics.EventLog.WriteEntry(StartSettings.EventSource, message, System.Diagnostics.EventLogEntryType.Error);
    }

    return 1;
}
