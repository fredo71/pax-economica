using Microsoft.AspNetCore.StaticFiles;

NoticeLog.StartNew();
var builder = WebApplication.CreateBuilder(args);

var gameManager = new GameManager();
builder.Services.AddSingleton(gameManager);
var app = builder.Build();

// static files answer 404 for any extension missing from the built-in list, and .geojson is missing
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".geojson"] = "application/geo+json";

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

Api.AddApi(app);

app.Run();
