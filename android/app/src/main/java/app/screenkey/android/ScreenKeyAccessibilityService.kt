package app.screenkey.android

import android.accessibilityservice.AccessibilityService
import android.view.accessibility.AccessibilityEvent

/** Counts foreground package changes. Enforcement (block when over goal) is the next step after the account API is live. */
class ScreenKeyAccessibilityService : AccessibilityService() {
    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        if (event?.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val pkg = event.packageName?.toString() ?: return
        // Package name is the per-app key. Reporting to the account API is wired once a device token is stored.
        lastPackage = pkg
    }

    override fun onInterrupt() = Unit

    companion object {
        @Volatile var lastPackage: String? = null
    }
}
