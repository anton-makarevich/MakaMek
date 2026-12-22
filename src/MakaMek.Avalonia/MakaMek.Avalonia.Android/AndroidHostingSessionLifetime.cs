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

public class AndroidHostingSessionLifetime : IHostingSessionLifetime, IDisposable
{
    private const string LogTag = "MakaMekHosting";
    private const int NotificationPermissionRequestCode = 2084;
    private readonly Context _context;
    private readonly ILogger<AndroidHostingSessionLifetime> _logger;
    private readonly Func<Activity?> _getActivity;
    private readonly Lock _gate = new();
    private bool _isActive;

    public AndroidHostingSessionLifetime(
        Context context,
        ILogger<AndroidHostingSessionLifetime> logger,
        Func<Activity?> getActivity)
    {
        _context = context;
        _logger = logger;
        _getActivity = getActivity;
        HostingForegroundService.ForegroundStartFailed += OnForegroundStartFailed;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        HostingForegroundService.ForegroundStartFailed -= OnForegroundStartFailed;
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    public void Acquire()
    {
        lock (_gate)
        {
            if (_isActive) return;

            RequestNotificationPermission();

            try
            {
                var intent = new Intent(_context, typeof(HostingForegroundService));
                var componentName = Build.VERSION.SdkInt >= BuildVersionCodes.O
                    ? _context.StartForegroundService(intent)
                    : _context.StartService(intent);
                if (componentName is null)
                {
                    const string message = "Failed to start the hosting foreground service: service not resolved.";
                    _logger.LogWarning(message);
                    Log.Warn(LogTag, message);
                    return;
                }

                _isActive = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to start the hosting foreground service.");
                Log.Warn(LogTag, $"Failed to start the hosting foreground service: {ex}");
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
                _context.StopService(new Intent(_context, typeof(HostingForegroundService)));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to stop the hosting foreground service.");
                Log.Warn(LogTag, $"Failed to stop the hosting foreground service: {ex}");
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
            _logger.LogWarning(ex, "Failed to request the hosting notification permission.");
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
            _logger.LogWarning(ex, "Failed to request the hosting notification permission.");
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
