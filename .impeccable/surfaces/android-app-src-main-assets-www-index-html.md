---
version: 1
slug: "android-app-src-main-assets-www-index-html"
primary_target: "android/app/src/main/assets/www/index.html"
related_targets: ["android/app/src/main/assets/www/style.css","agent/PhoneBox.Agent/settings.html"]
---

# Perch panel (tablet desk panel)

Scope: the panel shown on the tablet (android/app/src/main/assets/www) and its pages of widget cards; the desktop
settings page follows the same world. Visitor mode: Operate. Task: glance at time, weather, media, PC health and Claude
usage from an arm's length; use the touchpad, keyboard and button deck as input to the PC.

## Direction contract

THESIS: A record sleeve printed in two inks. The panel is near-black with one spot ink and off-white type; rank comes from
scale and weight, never from boxes, glass or glow. Refuses the category default of glassy dark cards with a neon edge.

OWN-WORLD: Sleeve black ground (#090c13), card fields one tone up with no borders or shadows, off-white ink (#f1efe8),
halftone grey for secondary text, one spot ink (the accent, Blue Note cobalt by default) that owns every live state,
selection and data series; amber and red only for warnings. Archivo: condensed black for numerals and titles, set tight;
small tracked capitals for labels, like a sleeve's credits line.

STORY: One look tells the time, the weather, what is playing, how hard the PC works and how much Claude is left; a swipe
reaches the touchpad, the AI page and the deck. Nothing moves unless its state changed.

FIRST VIEWPORT: Home, 12x8 grid. Top left 6x4: the time in huge condensed numerals, date and weather as a credits line
under it, status line above. Top right 6x4: now playing with the artwork printed duotone (black + spot), title in
condensed caps, standard round controls, play filled with the spot ink. Row 5-6: hourly forecast strip in condensed
numerals. Row 7-8: four metric fields (CPU, RAM, GPU, network), value huge, label in credits caps, sparkline in spot ink.
Page bar under the grid, the active page a spot pill.

FORM: Blue Note record sleeves (Reid Miles), candidate 5 of 7, assigned by the roll; signature move: album artwork
printed as two-ink duotone in the record's own ink (photos stay true colour), changing with a short cross-fade when the track changes. Raises: chrome
deleted and one accent owns live states (Metro tiles); rank by scale and weight only (type specimen); one spacing module
from the grid gap (Crouwel grid); content fits its cell, no internal scroll on the main pages (cassette j-card); at most
one reversed spot plate per page, only for a state that needs the owner (timetable slide rack). seed:5adfb28e0bc1a08d

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.
Status (2026-11-28): shipped to the tablet; verified on the device (all six pages); DESIGN.md and .impeccable/design.json written. Rasters: the app icon (vector drawable) and phonebox.ico are rendered from the Perch mark SVG; no other rasters ship.
