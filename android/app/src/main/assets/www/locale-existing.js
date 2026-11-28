// PhoneBox interface translations. See docs/DEVELOPMENT.md for the locale checks.
window.PhoneBoxLocaleData = Object.assign(window.PhoneBoxLocaleData || {}, {
  "en": {
    "strings": {
      "s.display.weekStart": "First day of the week",
      "s.display.weekStart.monday": "Monday",
      "s.display.weekStart.sunday": "Sunday",
      "s.display.weekStart.auto": "Follow the display language",
      "s.conn.ignoredDevices": "Ignored USB devices",
      "s.conn.connectedDevices": "Connected USB devices",
      "s.conn.addIgnoredDevice": "Ignore device",
      "s.conn.ignoredDevicesHint": "One serial per line. The agent skips these devices for USB connections and app installs. Save to apply.",
      "s.quotas.codexLiveProviderHint": "Runs codex in the background every few minutes when Codex is selected in the provider list (off by default). The Codex CLI manages its own sign-in and may refresh it.",
      "s.pair.title": "Pair a phone with {pc}",
      "s.pair.qr": "Pairing QR code",
      "s.pair.downloadQr": "QR code for the app download",
      "s.pair.hosts": "The phone will connect to {hosts} on port {port}. The code works once, for 5 minutes. The QR code does not contain the key.",
      "s.pair.noHosts": "No LAN or Tailscale address was found on this computer, so the phone has nothing to connect to.",
      "s.pair.copy": "Copy the pairing link",
      "s.pair.expired": "Expired. Close and start again.",
      "s.pair.expires": "Expires in {time}.",
      "s.cd.plexConn": "Plex music control",
      "s.cd.plexUrl": "Plex server address",
      "s.cd.plexToken": "Plex token (X-Plex-Token)",
      "s.cd.plexPlayer": "Plex player address",
      "s.cd.plexCheck": "Check Plex connection",
      "s.cd.plexHint": "Plex control needs a Plex Companion player such as Caldera Amp on this computer. Start Caldera Amp once and sign in; it keeps running in the background and has no window to keep open. Plexamp on this computer works with the regular media widgets instead. Paste your Plex server address and your X-Plex-Token.",
      "s.cd.plexPlaylistHint": "Target: a Plex playlist ID. Choose one with the list below.",
      "s.cd.plexLoadLists": "Load Plex playlists",
      "s.cd.plexFull": "Control Deck is full (512 controls). Remove a control before you add a playlist.",
      "s.cd.plexChoose": "Choose a Plex playlist…",
      "s.cd.plexNone": "No Plex playlists found. Save the server address and token first.",
      "s.cd.plexChecking": "Checking…",
      "s.cd.plexLoading": "Loading…"
    }
  },
});
