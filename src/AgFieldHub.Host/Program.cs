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
app.MapFallbackToFile("index.html");

app.Run();
