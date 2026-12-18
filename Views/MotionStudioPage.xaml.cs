using System.Windows;
using System.Windows.Controls;
using neo_bpsys_wpf.Core.Attributes;
using neo_bpsys_wpf.MotionStudio.ViewModels;
using Wpf.Ui.Controls;

namespace neo_bpsys_wpf.MotionStudio.Views;

/// <summary>动效工坊页面。</summary>
[BackendPageInfo("MotionStudio", "动效工坊", SymbolRegular.PaintBrush24)]
public partial class MotionStudioPage : Page
{
    private readonly MotionStudioPageViewModel _viewModel;

    public MotionStudioPage(MotionStudioPageViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "动效工坊初始化失败");
        }
    }
}