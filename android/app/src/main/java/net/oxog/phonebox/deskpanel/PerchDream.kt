package net.oxog.phonebox.deskpanel

import android.content.Intent
import android.service.dreams.DreamService

/**
 * The tablet's screen saver ("Perch" under Settings › Display › Screen saver). When the tablet sits idle while it
 * charges, Android starts this instead of turning the screen off; it brings the panel to the front and steps aside.
 * While another app is being used nothing is idle, and an app that keeps the screen on (a video) keeps this from
 * starting at all, so the panel only returns to a tablet nobody is using.
 */
class PerchDream : DreamService() {
    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        isInteractive = false
        isFullscreen = true
    }

    override fun onDreamingStarted() {
        super.onDreamingStarted()
        // the dream's own window is showing, so Android lets it start an activity. It then ends as a wake-up, not a
        // plain finish(): a dream that only finishes leaves the device past its timeout, and Android puts it to sleep
        // before the panel's keep-the-screen-on hold takes over (measured on the tablet)
        startActivity(Intent(this, MainActivity::class.java).putExtra("standby", true)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_REORDER_TO_FRONT))
        wakeUp()
    }
}
