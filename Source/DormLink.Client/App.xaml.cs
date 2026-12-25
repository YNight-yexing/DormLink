using System.Windows;
using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace DormLink.Client;

public partial class App : Application
{
    private ServiceProvider? _provider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ClientSettings settings;
        try { settings = ClientSettings.Load(System.IO.Path.Combine(AppContext.BaseDirectory, "clientsettings.json")); }
        catch (Exception ex) { MessageBox.Show($"客户端配置错误：{ex.Message}", "DormLink"); Shutdown(); return; }
        var services = new ServiceCollection()
            .AddDormLinkDataServices(settings)
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>();
        _provider = services.BuildServiceProvider();
        _provider.GetRequiredService<MainWindow>().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _provider?.Dispose();
        base.OnExit(e);
    }
}
