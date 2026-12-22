using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Util;

namespace Sanet.MakaMek.Avalonia.Android;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeSpecialUse)]
[Property("android.app.PROPERTY_SPECIAL_USE_FGS_SUBTYPE", Value = "online_multiplayer_game_hosting")]
public class HostingForegroundService : Service
{
    private const string LogTag = "MakaMekHosting";
    private const string NotificationChannelId = "hosting_session";
    private const int NotificationId = 2083;

    public static event Action? TaskRemoved;
    public static event Action? ForegroundStartFailed;

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();
        EnsureNotificationChannel();
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            var notification = BuildNotification();
            if (Build.VERSION.SdkInt >= BuildVersionCodes.UpsideDownCake)
            {
                StartForeground(NotificationId, notification, ForegroundService.TypeSpecialUse);
            }
            else
            {
                StartForeground(NotificationId, notification);
            }
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Failed to start hosting foreground notification: {ex.Message}");
            ForegroundStartFailed?.Invoke();
            StopSelf();
        }

        return StartCommandResult.NotSticky;
    }

    public override void OnTaskRemoved(Intent? rootIntent)
    {
        base.OnTaskRemoved(rootIntent);
        TaskRemoved?.Invoke();
    }

    public override void OnDestroy()
    {
        StopForeground(StopForegroundFlags.Remove);
        base.OnDestroy();
    }

    private void EnsureNotificationChannel()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;

        if (GetSystemService(NotificationService) is not NotificationManager manager) return;

        var channel = new NotificationChannel(
            NotificationChannelId,
            GetString(Resource.String.hosting_notification_channel_name) ?? string.Empty,
            NotificationImportance.Low)
        {
            Description = GetString(Resource.String.hosting_notification_channel_description)
        };
        channel.SetShowBadge(false);
        manager.CreateNotificationChannel(channel);
    }

    private Notification BuildNotification()
    {
        var openAppIntent = new Intent(this, typeof(MainActivity));
        openAppIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var contentIntent = PendingIntent.GetActivity(
            this,
            0,
            openAppIntent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O
            ? new Notification.Builder(this, NotificationChannelId)
            : new Notification.Builder(this);

        builder
            .SetSmallIcon(Resource.Drawable.ic_stat_hosting)
            .SetContentTitle(GetString(Resource.String.hosting_notification_title) ?? string.Empty)
            .SetContentText(GetString(Resource.String.hosting_notification_text) ?? string.Empty)
            .SetContentIntent(contentIntent)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetShowWhen(false)
            .SetCategory(Notification.CategoryService);

        return builder.Build();
    }
}
