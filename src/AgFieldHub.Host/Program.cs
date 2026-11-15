var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// The web interface is built into static files in wwwroot (ADR-0013).
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();
