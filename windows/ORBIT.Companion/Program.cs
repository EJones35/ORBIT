using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService(options => options.ServiceName = "ORBIT Companion");
var configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ORBIT", "config.json");
if (!File.Exists(configPath)) throw new InvalidOperationException("Missing ORBIT config: " + configPath);
var config = JsonSerializer.Deserialize<OrbitConfig>(File.ReadAllText(configPath)) ?? throw new InvalidOperationException("Invalid ORBIT config.");
if (string.IsNullOrWhiteSpace(config.Token)) throw new InvalidOperationException("ORBIT pairing token is missing.");
builder.WebHost.UseUrls(config.ListenUrl);
builder.Services.AddCors(options => options.AddPolicy("Pwa", policy =>
    policy.WithOrigins("https://ejones35.github.io", "http://localhost:8000")
          .AllowAnyHeader().AllowAnyMethod()));
builder.Services.Configure<JsonOptions>(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
var app = builder.Build();
app.UseCors("Pwa");
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/health" || context.Request.Method == "OPTIONS") { await next(); return; }
    var header = context.Request.Headers.Authorization.ToString();
    if (!header.StartsWith("Bearer ", StringComparison.Ordinal) || !FixedEquals(header[7..], config.Token))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "Unauthorised" });
        return;
    }
    await next();
});
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ORBIT Companion" }));
app.MapGet("/api/status", () => Results.Ok(new { status = "connected", hostName = Environment.MachineName, version = "0.1.0" }));
app.MapGet("/api/system", () => Results.Ok(new
{
    hostName = Environment.MachineName,
    machineName = Environment.MachineName,
    os = RuntimeInformation.OSDescription,
    processorCount = Environment.ProcessorCount,
    memoryTotalGb = Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024d / 1024d / 1024d, 1)
}));
app.Run();

static bool FixedEquals(string left, string right)
{
    var a = Encoding.UTF8.GetBytes(left);
    var b = Encoding.UTF8.GetBytes(right);
    return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
}
record OrbitConfig
{
    public string Token { get; init; } = "";
    public string ListenUrl { get; init; } = "http://127.0.0.1:8765";
}
