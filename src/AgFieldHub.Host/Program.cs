using System.Net.Sockets;
using AgFieldHub.Host;
using Microsoft.AspNetCore.Connections;

if (ManagementCommands.IsCommand(args))
{
    return await ManagementCommands.RunAsync(args);
}

try
{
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
catch (CertificateException exception)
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
    // A settings file that is not valid JSON; the inner message says where.
    await Console.Error.WriteLineAsync($"AgFieldHub did not start. {exception.Message} {exception.InnerException?.Message}");
    return 1;
}
