using System.ComponentModel;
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
app.MapGet("/api/status", () => Results.Ok(new { status = "connected", hostName = Environment.MachineName, version = "0.3.0" }));
app.MapGet("/api/system", () => Results.Ok(new
{
    hostName = Environment.MachineName,
    machineName = Environment.MachineName,
    os = RuntimeInformation.OSDescription,
    processorCount = Environment.ProcessorCount,
    memoryTotalGb = Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024d / 1024d / 1024d, 1)
}));
app.MapPost("/api/actions/execute", (ExecuteActionRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Target) || request.Target.Length > 1024 ||
        request.Target.IndexOfAny(new[] { '\0', '\r', '\n', '"' }) >= 0)
        return Results.BadRequest(new { error = "Invalid target path." });

    var target = Environment.ExpandEnvironmentVariables(request.Target.Trim());
    if (!Path.IsPathFullyQualified(target) || target.StartsWith(@"\\", StringComparison.Ordinal))
        return Results.BadRequest(new { error = "Use a local absolute Windows path." });

    try
    {
        var type = request.Type?.ToLowerInvariant();
        if (type == "app")
        {
            if (!string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
                return Results.BadRequest(new { error = "Application must be an existing .exe file." });
        }
        else if (type == "folder")
        {
            if (!Directory.Exists(target)) return Results.NotFound(new { error = "Folder does not exist on the PC." });
        }
        else if (type == "file")
        {
            if (!File.Exists(target)) return Results.NotFound(new { error = "File does not exist on the PC." });
        }
        else return Results.BadRequest(new { error = "Action type must be app, folder or file." });

        var pid = StartInInteractiveSession(target, type == "app");
        return Results.Ok(new { status = "started", processId = pid, target });
    }
    catch (Win32Exception ex)
    {
        return Results.Problem(ex.Message, statusCode: 503);
    }
    catch (Exception ex) when (ex is not OutOfMemoryException)
    {
        return Results.Problem("Windows could not run this action: " + ex.Message, statusCode: 500);
    }
});
app.Run();

static int StartInInteractiveSession(string target, bool isApplication)
{
    const uint InvalidSession = 0xFFFFFFFF;
    const uint MaximumAllowed = 0x02000000;
    const uint CreateUnicodeEnvironment = 0x00000400;
    var session = NativeMethods.WTSGetActiveConsoleSessionId();
    if (session == InvalidSession) throw new Win32Exception("No interactive Windows session is currently logged in.");

    IntPtr userToken = IntPtr.Zero, primaryToken = IntPtr.Zero, environment = IntPtr.Zero;
    NativeMethods.PROCESS_INFORMATION process = default;
    try
    {
        if (!NativeMethods.WTSQueryUserToken(session, out userToken))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not access the signed-in Windows user session.");
        if (!NativeMethods.DuplicateTokenEx(userToken, MaximumAllowed, IntPtr.Zero, 2, 1, out primaryToken))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not prepare the interactive user token.");
        if (!NativeMethods.CreateEnvironmentBlock(out environment, primaryToken, false))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not prepare the user's Windows environment.");

        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var application = isApplication ? target : explorer;
        var arguments = isApplication ? Quote(target) : Quote(explorer) + " " + Quote(target);
        var startup = new NativeMethods.STARTUPINFO { cb = Marshal.SizeOf<NativeMethods.STARTUPINFO>(), lpDesktop = @"winsta0\default" };
        if (!NativeMethods.CreateProcessAsUser(primaryToken, application, new StringBuilder(arguments), IntPtr.Zero, IntPtr.Zero,
                false, CreateUnicodeEnvironment, environment,
                isApplication ? Path.GetDirectoryName(target) : Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                ref startup, out process))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not start the action in the signed-in desktop session.");

        return unchecked((int)process.dwProcessId);
    }
    finally
    {
        if (process.hThread != IntPtr.Zero) NativeMethods.CloseHandle(process.hThread);
        if (process.hProcess != IntPtr.Zero) NativeMethods.CloseHandle(process.hProcess);
        if (environment != IntPtr.Zero) NativeMethods.DestroyEnvironmentBlock(environment);
        if (primaryToken != IntPtr.Zero) NativeMethods.CloseHandle(primaryToken);
        if (userToken != IntPtr.Zero) NativeMethods.CloseHandle(userToken);
    }
}

static string Quote(string value) => "\"" + value + "\"";

static bool FixedEquals(string left, string right)
{
    var a = Encoding.UTF8.GetBytes(left);
    var b = Encoding.UTF8.GetBytes(right);
    return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
}

record ExecuteActionRequest(string? Type, string? Target);
record OrbitConfig
{
    public string Token { get; init; } = "";
    public string ListenUrl { get; init; } = "http://127.0.0.1:8765";
    public string RelayUrl { get; init; } = "";
    public string RegistrationSecret { get; init; } = "";
    public string CloudflaredPath { get; init; } = "";
}

static class NativeMethods
{
[DllImport("kernel32.dll", SetLastError = true)]
public static extern uint WTSGetActiveConsoleSessionId();
[DllImport("wtsapi32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool WTSQueryUserToken(uint sessionId, out IntPtr token);
[DllImport("advapi32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool DuplicateTokenEx(IntPtr existingToken, uint desiredAccess, IntPtr tokenAttributes,
    int impersonationLevel, int tokenType, out IntPtr newToken);
[DllImport("userenv.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool inherit);
[DllImport("userenv.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool DestroyEnvironmentBlock(IntPtr environment);
[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool CreateProcessAsUser(IntPtr token, string applicationName, StringBuilder commandLine,
    IntPtr processAttributes, IntPtr threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
    uint creationFlags, IntPtr environment, string? currentDirectory, ref NativeMethods.STARTUPINFO startupInfo,
    out NativeMethods.PROCESS_INFORMATION processInformation);
[DllImport("kernel32.dll", SetLastError = true)]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool CloseHandle(IntPtr handle);

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct STARTUPINFO
{
    public int cb; public string? lpReserved; public string? lpDesktop; public string? lpTitle;
    public int dwX; public int dwY; public int dwXSize; public int dwYSize; public int dwXCountChars;
    public int dwYCountChars; public int dwFillAttribute; public int dwFlags; public short wShowWindow;
    public short cbReserved2; public IntPtr lpReserved2; public IntPtr hStdInput; public IntPtr hStdOutput; public IntPtr hStdError;
}
[StructLayout(LayoutKind.Sequential)]
public struct PROCESS_INFORMATION
{
    public IntPtr hProcess; public IntPtr hThread; public uint dwProcessId; public uint dwThreadId;
}

}

sealed class QuickTunnelService(OrbitConfig config, ILogger<QuickTunnelService> logger) : BackgroundService
{
    private static readonly Regex TunnelUrl = new(@"https://[a-zA-Z0-9-]+\.trycloudflare\.com", RegexOptions.Compiled);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(config.RelayUrl) || string.IsNullOrWhiteSpace(config.RegistrationSecret) || !File.Exists(config.CloudflaredPath))
        {
            logger.LogWarning("Quick Tunnel is not configured. Run the ORBIT Cloudflare setup and installer.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            using var process = new Process { StartInfo = new ProcessStartInfo
            {
                FileName = config.CloudflaredPath, Arguments = "tunnel --no-autoupdate --url " + config.ListenUrl,
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            }};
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
