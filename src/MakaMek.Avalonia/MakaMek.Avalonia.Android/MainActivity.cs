using System;
using Android;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;

namespace Sanet.MakaMek.Avalonia.Android;

[Activity(
    Label = "MakaMek",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class MainActivity : AvaloniaMainActivity
{
    public static MainActivity? Current { get; private set; }
    public static event Action<bool>? NotificationPermissionResult;
    private bool _wasNotificationPermissionGranted;

    public bool IsForeground { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Current = this;
    }

    protected override void OnResume()
    {
        base.OnResume();
        IsForeground = true;

        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu) return;

        var granted = CheckSelfPermission(Manifest.Permission.PostNotifications) == Permission.Granted;
        if (granted && !_wasNotificationPermissionGranted)
        {
            NotificationPermissionResult?.Invoke(true);
        }

        _wasNotificationPermissionGranted = granted;
    }

    protected override void OnPause()
    {
        IsForeground = false;
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }

        base.OnDestroy();
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != AndroidOnlineSessionLifetime.NotificationPermissionRequestCode) return;

        var granted = grantResults.Length > 0 && grantResults[0] == Permission.Granted;
        _wasNotificationPermissionGranted = granted;
        NotificationPermissionResult?.Invoke(granted);
    }
}
