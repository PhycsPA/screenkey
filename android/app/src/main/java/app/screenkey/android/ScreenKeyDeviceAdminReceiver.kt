package app.screenkey.android

import android.app.admin.DeviceAdminReceiver
import android.content.Context
import android.content.Intent

/** Active device admin makes Android ask for a separate deactivate step before uninstall. */
class ScreenKeyDeviceAdminReceiver : DeviceAdminReceiver() {
    override fun onEnabled(context: Context, intent: Intent) = Unit
    override fun onDisabled(context: Context, intent: Intent) = Unit
}
