using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace Marstek.Desktop;

public partial class App : Application
{
    private EventWaitHandle? _showRequest;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var dataArg = Array.IndexOf(e.Args, "--data");
        var folder = dataArg >= 0 && dataArg + 1 < e.Args.Length
            ? Path.GetFullPath(e.Args[dataArg + 1])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MarstekDesktop");

        // One instance per data folder: a second start just brings the first window up.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToLowerInvariant())))[..16];
        _showRequest = new(false, EventResetMode.AutoReset, $"Local\\MarstekDesktop-{key}", out var first);
        if (!first)
        {
            _showRequest.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.BeginInvoke(() => _window?.ShowFromTray()), null, Timeout.Infinite, false);

        _window = new MainWindow(folder);
        if (!e.Args.Contains("--tray")) _window.Show();
        _window.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _window?.DisposeTray();
        base.OnExit(e);
    }
}
