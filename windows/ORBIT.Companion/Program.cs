using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService(options => options.ServiceName = "ORBIT Companion");
var configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ORBIT", "config.json");
if (!File.Exists(configPath)) throw new InvalidOperationException("Missing ORBIT config: " + configPath);
var config = JsonSerializer.Deserialize<OrbitConfig>(File.ReadAllText(configPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
    ?? throw new InvalidOperationException("Invalid ORBIT config.");
if (string.IsNullOrWhiteSpace(config.Token)) throw new InvalidOperationException("ORBIT pairing token is missing.");
builder.WebHost.UseUrls(config.ListenUrl);
builder.Services.AddSingleton(config);
builder.Services.AddHostedService<QuickTunnelService>();
builder.Services.AddCors(options => options.AddPolicy("Pwa", policy =>
    policy.WithOrigins("https://ejones35.github.io", "http://localhost:8000").AllowAnyHeader().AllowAnyMethod()));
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
app.MapGet("/api/status", () => Results.Ok(new { status = "connected", hostName = Environment.MachineName, version = "0.2.0" }));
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
    public string RelayUrl { get; init; } = "";
    public string RegistrationSecret { get; init; } = "";
    public string CloudflaredPath { get; init; } = "";
}

sealed class QuickTunnelService(OrbitConfig config, ILogger<QuickTunnelService> logger) : BackgroundService
{
    private static readonly Regex TunnelUrl = new(@"https://[a-zA-Z0-9-]+\.trycloudflare\.com", RegexOptions.Compiled);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(config.RelayUrl) ||
            string.IsNullOrWhiteSpace(config.RegistrationSecret) ||
            !File.Exists(config.CloudflaredPath))
        {
            logger.LogWarning("Quick Tunnel is not configured. Run the ORBIT Cloudflare setup and installer.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = config.CloudflaredPath,
                    Arguments = "tunnel --no-autoupdate --url " + config.ListenUrl,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };

            try
            {
                process.Start();
                logger.LogInformation("Started Cloudflare Quick Tunnel.");
                var urlSource = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                var stdout = PumpAsync(process.StandardOutput, urlSource, stoppingToken);
                var stderr = PumpAsync(process.StandardError, urlSource, stoppingToken);
                var exited = process.WaitForExitAsync(stoppingToken);
                if (await Task.WhenAny(urlSource.Task, exited) == exited)
                {
                    await exited;
                    logger.LogWarning("cloudflared exited before providing a tunnel URL (code {Code}).", process.ExitCode);
                }
                else
                {
                    var tunnelUrl = await urlSource.Task;
                    logger.LogInformation("Quick Tunnel established.");
                    while (!stoppingToken.IsCancellationRequested && !process.HasExited)
                    {
                        await RegisterAsync(tunnelUrl, stoppingToken);
                        await Task.WhenAny(Task.Delay(TimeSpan.FromMinutes(3), stoppingToken), process.WaitForExitAsync(stoppingToken));
                    }
                }
                await Task.WhenAll(stdout, stderr);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Quick Tunnel failed; retrying."); }
            finally { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { } }

            try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task PumpAsync(StreamReader reader, TaskCompletionSource<string> urlSource, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(token);
            if (line is null) break;
            var match = TunnelUrl.Match(line);
            if (match.Success) urlSource.TrySetResult(match.Value);
        }
    }

    private async Task RegisterAsync(string tunnelUrl, CancellationToken token)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, config.RelayUrl.TrimEnd('/') + "/internal/register");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.RegistrationSecret);
            request.Content = JsonContent.Create(new { url = tunnelUrl });
            using var response = await Http.SendAsync(request, token);
            if (response.IsSuccessStatusCode) logger.LogInformation("Tunnel endpoint refreshed with ORBIT relay.");
            else logger.LogWarning("ORBIT relay registration returned HTTP {Status}.", (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Could not refresh ORBIT relay registration."); }
    }
}
