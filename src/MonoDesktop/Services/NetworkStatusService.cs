using System;
using Windows.Networking.Connectivity;

namespace MonoDesktop.Services;

/// <summary>Снимок состояния сети.</summary>
public sealed record NetworkStatusInfo(
    bool Connected,
    bool HasInternet,
    string ProfileName,
    bool IsWlan);

/// <summary>
/// Состояние сети через WinRT NetworkInformation (как в системном трее):
/// профиль интернет-подключения, доступ в интернет, тип (Wi-Fi/Ethernet).
/// </summary>
public sealed class NetworkStatusService
{
    /// <summary>Текущее состояние сети. При отсутствии профиля — нет подключения.</summary>
    public NetworkStatusInfo GetStatus()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null)
            {
                return new NetworkStatusInfo(false, false, string.Empty, IsWlan: true);
            }

            var hasInternet =
                profile.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;

            return new NetworkStatusInfo(
                Connected: true,
                HasInternet: hasInternet,
                ProfileName: profile.ProfileName ?? string.Empty,
                IsWlan: profile.IsWlanConnectionProfile);
        }
        catch (Exception)
        {
            return new NetworkStatusInfo(false, false, string.Empty, IsWlan: true);
        }
    }
}
