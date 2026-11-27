using CommunityToolkit.Mvvm.ComponentModel;

namespace MonoDesktop.Models;

public partial class AppState : ObservableObject
{
    [ObservableProperty]
    public partial bool IsInitialized { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; }

    public AppState()
    {
        IsInitialized = false;
        StatusMessage = "Initializing...";
    }

    public void Initialize()
    {
        IsInitialized = true;
        StatusMessage = "Mono Desktop is ready.";
    }
}
