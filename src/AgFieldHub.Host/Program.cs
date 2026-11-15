using AgFieldHub.Host;

if (ManagementCommands.IsCommand(args))
{
    return await ManagementCommands.RunAsync(args);
}

await AgFieldHubApplication.Build(args).RunAsync();
return 0;
