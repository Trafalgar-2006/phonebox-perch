# Product

<!-- impeccable:product-schema 1 -->

Assumptions are marked *(inferred)*: the owner asked for this work to proceed unattended, so no interview round ran.

## Platform

web

The panel is HTML/CSS/JS rendered in the Android app's WebView (landscape tablet), and the desktop settings page is a
web page served by the agent at http://127.0.0.1:8765. The Android shell around it is thin.

## Users

One owner: a developer who keeps a Samsung Galaxy Tab A7 Lite (1340x800, about 1007x601 CSS px, landscape) standing
next to a Windows laptop all day, and glances at it between tasks. They use Claude Code for their AI coding work and
want its usage limits and sessions in view. *(inferred)* Lighting ranges from a lit room by day to a dark room at night,
when the panel dims to its night screen.

## Product Purpose

A desk panel for the PC: time, weather, what is playing, how the computer is doing and how much Claude usage is left,
at a glance; and a second input surface, a touchpad and keyboard, plus a deck of buttons that act on the computer.
Success is that the owner stops reaching for the laptop to check these things, and reaches for the tablet instead of
the laptop's trackpad when it is easier.

## Positioning

It is a live companion to one computer, fed by an agent on that computer over USB or the home Wi-Fi: real system
numbers, the real media session, real Claude limits, and input that lands on the PC. Not a widget wallpaper and not a
remote desktop.

## Operating Context

- Landscape tablet, fixed beside the laptop, usually plugged in; read from about an arm's length.
- Pages swiped horizontally: Home, Trackpad (keyboard strip over a touchpad), AI (Claude usage and sessions), System,
  Music, Shortcuts; Processes, Focus and World exist but are off.
- Night mode 00:30-07:30 dims the panel to a minimal night screen.
- The desktop settings page is used occasionally, on the laptop, to arrange pages and widgets.

## Capabilities and Constraints

- Widget grid 12 x 8 on this tablet; widgets are cards placed on that grid. About 100 widget types remain.
- The WebView is Chromium-based but may be older on other devices; the panel avoids the newest CSS and JS syntax
  (a test enforces the syntax level).
- English only. Windows only on the computer side.
- Appearance settings exist (style, corner radius, gap, accent) and must keep working.
- Built from source; this fork no longer takes upstream PhoneBox releases.

## Brand Commitments

- Name: **Perch** *(chosen for the owner; they asked for a new name)*. The internal technical names (PhoneBox in code,
  file paths and the Android package) stay, so the owner's settings and pairing carry over.

## Evidence on Hand

- Real data on the panel at runtime (clock, weather for Bengaluru, Windows media session, CPU/GPU/RAM/network, Claude
  usage). No marketing material, screenshots of customers or testimonials exist; none may be invented.

## Product Principles

1. Glanceable first: the important number reads from an arm's length in one look.
2. Quiet by default: it sits in peripheral vision all day; motion and colour report state, they do not decorate.
3. The computer's truth: show what the PC reports, never a guess dressed as a fact.
4. Touch is input: controls are large, forgiving, and give feedback, because they act on a real machine.

## Accessibility & Inclusion

*(inferred)* Readable text at arm's length (no body text under 13 CSS px), sufficient contrast in both the day panel and
the dimmed night screen, and touch targets of at least 44 CSS px.
