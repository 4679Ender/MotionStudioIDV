using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using neo_bpsys_wpf.Core.Abstractions;
using neo_bpsys_wpf.Core.Extensions.Registry;
using neo_bpsys_wpf.MotionStudio.Services;
using neo_bpsys_wpf.MotionStudio.ViewModels;
using neo_bpsys_wpf.MotionStudio.Views;

namespace neo_bpsys_wpf.MotionStudio;

/// <summary>动效工坊插件入口。</summary>
public sealed class MotionStudioPlugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        services.AddSingleton<MotionGraphBuilder>();
        services.AddSingleton(_ => new BehaviorBackupService(Path.Combine(PluginConfigFolder, "Backups")));
        services.AddSingleton(_ => new BehaviorParamsStore(PluginConfigFolder));
        services.AddBackendPage<MotionStudioPage, MotionStudioPageViewModel>();
    }
}