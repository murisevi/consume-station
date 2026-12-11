using ConsumeStation.Providers;
using ConsumeStation.Services;
using ConsumeStation.UI;
using Microsoft.Extensions.Hosting;

namespace ConsumeStation;

internal static class Program
{
    private const string MutexName = "Local\\ConsumeStation_SingleInstance_v1";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(a => a.Equals("--install-claude-hook", StringComparison.OrdinalIgnoreCase)))
        {
            var hookStore = new StateStore();
            var hm = new ClaudeHookManager(hookStore);
            var (ok, msg) = hm.Install();
            Console.WriteLine(msg);
            Environment.ExitCode = ok ? 0 : 1;
            return;
        }

        var devMode = args.Any(a => a.Equals("--dev", StringComparison.OrdinalIgnoreCase));
        var openOnStart = !args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Consume Station ya está en ejecución en la bandeja del sistema.\nPulsa Alt+Q para abrirlo.",
                "Consume Station",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        var store = new StateStore();
        var logPath = Path.Combine(store.BaseDir, "app.log");

        void LogError(string source, Exception? ex)
        {
            try
            {
                File.AppendAllText(logPath, $"[{DateTimeOffset.Now:O}] {source}: {ex}\n\n");
            }
            catch { }
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => LogError("UIThread", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogError("AppDomain", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogError("Task", e.Exception);
            e.SetObserved();
        };

        var hookManager = new ClaudeHookManager(store);
        var providers = new IQuotaProvider[]
        {
            new CodexProvider(store),
            new ClaudeProvider(store, hookManager),
            new AntigravityProvider(store)
        };

        var extensionPath = ResolveBrowserExtensionPath();
        var coordinator = new QuotaCoordinator(store, hookManager, providers, extensionPath);

        const string lanOption = "--mobile-lan=";
        var lanArgument = args.FirstOrDefault(arg => arg.StartsWith(lanOption, StringComparison.OrdinalIgnoreCase));
        var lanAddress = lanArgument?[lanOption.Length..];
        using var mobilePanel = StartMobilePanel(coordinator, lanAddress, LogError);
        try
        {
            Application.Run(new TrayAppContext(coordinator, store, devMode, openOnStart));
        }
        finally
        {
            mobilePanel?.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        }
    }

    private static IHost? StartMobilePanel(QuotaCoordinator coordinator, string? lanAddress, Action<string, Exception> logError)
    {
        IHost? panel = null;
        try
        {
            panel = MobileQuotaServer.Create(coordinator.GetProviderSnapshots, lanAddress);
            panel.Start();
            return panel;
        }
        catch (Exception ex)
        {
            logError("Panel móvil", ex);
            panel?.Dispose();
            return null;
        }
    }

    private static string ResolveBrowserExtensionPath()
    {
        // Search upwards from AppContext.BaseDirectory for extensions/browser-bridge
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 6 && dir is not null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "extensions", "browser-bridge");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "extensions", "browser-bridge");
    }
}
