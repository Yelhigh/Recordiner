using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Recordiner.Core.Abstractions;
using Recordiner.Infrastructure.Audio;
using Recordiner.Infrastructure.Devices;
using Recordiner.Infrastructure.Recording;
using Recordiner.Infrastructure.Screen;
using Recordiner.Infrastructure.Settings;
using Recordiner.Infrastructure.UI;
using Recordiner.Presentation.ViewModels;
using Recordiner.Presentation.Views;
using Wpf.Ui.Appearance;

namespace Recordiner;

public partial class App : Application
{
    /// <summary>Brand accent color sampled directly from the Yelhigh logo (#FEF200).</summary>
    public static readonly Color BrandAccent = Color.FromRgb(0xFE, 0xF2, 0x00);

    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ApplicationAccentColorManager.Apply(BrandAccent, ApplicationTheme.Dark);

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddDebug();
                logging.SetMinimumLevel(LogLevel.Information);
            })
            .ConfigureServices((_, services) =>
            {
                services.AddSingleton<IUiDispatcher>(_ => new WpfDispatcher(Dispatcher));

                services.AddSingleton<ISettingsService, JsonSettingsService>();
                services.AddSingleton<IDeviceEnumerator, DeviceEnumerator>();
                services.AddSingleton<IAudioMeterMonitor, AudioMeterMonitor>();
                services.AddSingleton<IAudioRecorderFactory, NAudioRecorderFactory>();
                services.AddSingleton<IScreenRecorder, ScreenRecorderService>();
                services.AddSingleton<IRecordingOrchestrator, RecordingOrchestrator>();

                services.AddSingleton<SettingsViewModel>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

        _host.Start();

        var window = _host.Services.GetRequiredService<MainWindow>();
        window.DataContext = _host.Services.GetRequiredService<MainViewModel>();
        MainWindow = window;
        window.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_host is not null)
            {
                var vm = _host.Services.GetService<MainViewModel>();
                if (vm is not null) await vm.DisposeAsync().ConfigureAwait(true);

                using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _host.StopAsync(cts.Token).ConfigureAwait(true);
                _host.Dispose();
            }
        }
        finally
        {
            base.OnExit(e);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            e.Exception.Message,
            "Recordiner - unexpected error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
