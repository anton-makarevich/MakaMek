using System;
using System.Threading;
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
    private const int NotificationPermissionRequestCode = 2084;
    private readonly Context _context;
    private readonly ILogger<AndroidOnlineSessionLifetime> _logger;
    private readonly Func<Activity?> _getActivity;
    private readonly Lock _gate = new();
    private bool _isActive;

    public AndroidOnlineSessionLifetime(
        Context context,
        ILogger<AndroidOnlineSessionLifetime> logger,
        Func<Activity?> getActivity)
    {
        _context = context;
        _logger = logger;
        _getActivity = getActivity;
        OnlineSessionForegroundService.ForegroundStartFailed += OnForegroundStartFailed;
    }

    /// <inheritdoc />
    public void Dispose()
    {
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
                    return;
                }

                _isActive = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to start the online session foreground service.");
                Log.Warn(LogTag, $"Failed to start the online session foreground service: {ex}");
            }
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
            if (activity.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) == Permission.Granted) return;

            activity.RequestPermissions([global::Android.Manifest.Permission.PostNotifications], NotificationPermissionRequestCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to request the online game notification permission.");
        }
    }

    private void OnForegroundStartFailed()
    {
        lock (_gate)
        {
            _isActive = false;
        }
    }
}
