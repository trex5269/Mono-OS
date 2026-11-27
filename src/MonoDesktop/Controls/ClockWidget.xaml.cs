using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Controls;

public sealed partial class ClockWidget : UserControl
{
    public ClockWidgetViewModel ViewModel { get; }

    public ClockWidget()
    {
        ViewModel = App.Services.GetRequiredService<ClockWidgetViewModel>();

        InitializeComponent();
    }
}
