using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.MonoFiles.Services;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>ViewModel лаунчера приложений: сетка + поиск + запуск.</summary>
public partial class AppLibraryViewModel : ObservableObject
{
    private readonly AppLibraryService _library;

    /// <summary>Приложение запущено — UI закрывает лаунчер.</summary>
    public event EventHandler<AppEntry>? AppLaunched;

    public AppLibraryViewModel(AppLibraryService library)
    {
        _library = library;
        Apps = new ObservableCollection<AppTileItem>();
    }

    /// <summary>Плитки приложений (отфильтрованные поиском).</summary>
    [ObservableProperty]
    public partial ObservableCollection<AppTileItem> Apps { get; set; }

    /// <summary>Поисковый запрос.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Идёт загрузка каталога.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Состояние/ошибки.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Загрузка каталога (кэш → обнаружение). Идемпотентно.</summary>
    public async System.Threading.Tasks.Task LoadAsync()
    {
        try
        {
            IsLoading = true;
            StatusText = string.Empty;

            var catalog = await _library.GetCatalogAsync();
            ApplySearch(catalog, SearchText);
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка загрузки приложений: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Принудительное переобнаружение приложений.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            IsLoading = true;
            StatusText = "Обновление списка приложений…";

            var catalog = await _library.GetCatalogAsync(forceRefresh: true);
            ApplySearch(catalog, SearchText);
            StatusText = string.Empty;
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка обновления: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSearchTextChanged(string value)
        => ApplySearch(_library.Catalog, value);

    private void ApplySearch(IReadOnlyList<AppEntry> catalog, string query)
    {
        var tiles = AppLibraryService.Search(catalog, query)
            .Select(entry => new AppTileItem(entry))
            .ToList();

        Apps = new ObservableCollection<AppTileItem>(tiles);
        StatusText = query.Length > 0
            ? $"Совпадений: {tiles.Count} из {catalog.Count}"
            : $"{tiles.Count} приложений";
    }

    /// <summary>Запуск приложения из плитки.</summary>
    [RelayCommand]
    private async Task LaunchAsync(AppTileItem? tile)
    {
        if (tile is null)
        {
            return;
        }

        try
        {
            var ok = await _library.LaunchAsync(tile.Entry);
            if (ok)
            {
                AppLaunched?.Invoke(this, tile.Entry);
            }
            else
            {
                StatusText = $"Не удалось запустить «{tile.Name}».";
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка запуска: {ex.Message}";
        }
    }
}
