var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Find wwwroot and appsettings.json next to the program, whatever the working directory is.
    ContentRootPath = AppContext.BaseDirectory,
});

var app = builder.Build();

// The web interface is built into static files in wwwroot (ADR-0013).
app.UseDefaultFiles();
app.UseStaticFiles();

// Unknown paths of the AgShare-compatible API and the web API return 404, not the web interface (ADR-0017).
app.Map("/api/{**path}", () => Results.NotFound());
app.Map("/app/api/{**path}", () => Results.NotFound());

// All other paths belong to the web interface, which handles its own routes.
app.MapFallbackToFile("index.html");

app.Run();
