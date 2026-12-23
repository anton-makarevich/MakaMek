using System;
using System.Threading;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Util;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Services.Transport;

namespace Sanet.MakaMek.Avalonia.Android;

public class AndroidOnlineSessionLifetime : IOnlineSessionLifetime, IDisposable
{
    private const string LogTag = "MakaMekOnlineSession";
    private const string PreferencesName = "online_session";
    private const string NotificationPermissionRequestedKey = "notification_permission_requested";
    public const int NotificationPermissionRequestCode = 2084;
    private readonly Context _context;
    private readonly ILogger<AndroidOnlineSessionLifetime> _logger;
    private readonly Func<Activity?> _getActivity;
    private readonly Lock _gate = new();
    private bool _isActive;
    private OnlineSessionRole? _activeRole;

    public AndroidOnlineSessionLifetime(
        Context context,
        ILogger<AndroidOnlineSessionLifetime> logger,
        Func<Activity?> getActivity)
    {
        _context = context;
        _logger = logger;
        _getActivity = getActivity;
        OnlineSessionForegroundService.ForegroundStartFailed += OnForegroundStartFailed;
        OnlineSessionForegroundService.TaskRemoved += OnSessionServiceTaskRemoved;
        MainActivity.NotificationPermissionResult += OnNotificationPermissionResult;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        MainActivity.NotificationPermissionResult -= OnNotificationPermissionResult;
        OnlineSessionForegroundService.TaskRemoved -= OnSessionServiceTaskRemoved;
        OnlineSessionForegroundService.ForegroundStartFailed -= OnForegroundStartFailed;
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    public void Acquire(OnlineSessionRole role)
    {
        lock (_gate)
        {
            if (_isActive) return;

            RequestNotificationPermission();

            if (!StartOnlineSessionService(role)) return;

            _activeRole = role;
            _isActive = true;
        }
    }

    private bool StartOnlineSessionService(OnlineSessionRole role)
    {
        try
        {
            var intent = new Intent(_context, typeof(OnlineSessionForegroundService));
            intent.PutExtra(OnlineSessionForegroundService.ExtraSessionRole, (int)role);
            var componentName = Build.VERSION.SdkInt >= BuildVersionCodes.O
                ? _context.StartForegroundService(intent)
                : _context.StartService(intent);
            if (componentName is null)
            {
                const string message = "Failed to start the online session foreground service: service not resolved.";
                _logger.LogWarning(message);
                Log.Warn(LogTag, message);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to start the online session foreground service.");
            Log.Warn(LogTag, $"Failed to start the online session foreground service: {ex}");
            return false;
        }
    }

    /// <inheritdoc />
    public void Release()
    {
        lock (_gate)
        {
            if (!_isActive) return;

            try
            {
                _context.StopService(new Intent(_context, typeof(OnlineSessionForegroundService)));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to stop the online session foreground service.");
                Log.Warn(LogTag, $"Failed to stop the online session foreground service: {ex}");
            }
            finally
            {
                _isActive = false;
                _activeRole = null;
            }
        }
    }

    private void RequestNotificationPermission()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu) return;

        try
        {
            var activity = _getActivity();
            if (activity is null) return;

            activity.RunOnUiThread(() => RequestNotificationPermissionOnUiThread(activity));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to request the online game notification permission.");
        }
    }

    private void RequestNotificationPermissionOnUiThread(Activity activity)
    {
        try
        {
            if (activity.IsFinishing || activity.IsDestroyed) return;
            if (activity is not MainActivity { IsForeground: true }) return;
            if (activity.CheckSelfPermission(Manifest.Permission.PostNotifications) == Permission.Granted) return;
            if (HasRequestedNotificationPermission()) return;

            activity.RequestPermissions([Manifest.Permission.PostNotifications], NotificationPermissionRequestCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to request the online game notification permission.");
        }
    }

    private bool HasRequestedNotificationPermission()
    {
        var preferences = _context.GetSharedPreferences(PreferencesName, FileCreationMode.Private);
        return preferences?.GetBoolean(NotificationPermissionRequestedKey, false) == true;
    }

    private void MarkNotificationPermissionRequested()
    {
        var preferences = _context.GetSharedPreferences(PreferencesName, FileCreationMode.Private);
        preferences?.Edit()?.PutBoolean(NotificationPermissionRequestedKey, true)?.Apply();
    }

    private void OnNotificationPermissionResult(bool granted)
    {
        lock (_gate)
        {
            if (!granted)
            {
                MarkNotificationPermissionRequested();
                return;
            }

            if (!_isActive || _activeRole is not { } role) return;

            if (StartOnlineSessionService(role)) return;

            _isActive = false;
            _activeRole = null;
        }
    }

    private void OnSessionServiceTaskRemoved()
    {
        lock (_gate)
        {
            _isActive = false;
            _activeRole = null;
        }
    }

    private void OnForegroundStartFailed()
    {
        lock (_gate)
        {
            _isActive = false;
            _activeRole = null;
        }
    }
}
