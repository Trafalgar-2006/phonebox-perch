---
name: Perch
description: A tablet desk panel like a phone on its stand at night, black with dot-matrix numerals and one red ink.
colors:
  sleeve-black: "#000000"
  field: "#101010"
  field-raised: "#1c1c1c"
  paper-ink: "#f5f5f5"
  halftone: "#a3a3a3"
  halftone-dim: "#6b6b6b"
  red-ink: "#ee2b2b"
  grey-series: "#8c8c8c"
  light-series: "#c8c8c8"
  signal-green: "#5cc38a"
  amber-warning: "#f2a93b"
  night-red: "#c0241d"
  settings-paper: "#efede6"
  settings-cobalt: "#2f6fe4"
typography:
  display:
    fontFamily: "Archivo, Roboto, sans-serif"
    fontWeight: 800
    lineHeight: 0.9
    letterSpacing: "-0.02em"
    fontVariation: "'wdth' 70"
  title:
    fontFamily: "Archivo, Roboto, sans-serif"
    fontSize: "15px"
    fontWeight: 700
  body:
    fontFamily: "Archivo, Roboto, 'Segoe UI', system-ui, sans-serif"
    fontSize: "13px"
    fontWeight: 420
  label:
    fontFamily: "Archivo, Roboto, sans-serif"
    fontSize: "11px"
    fontWeight: 650
    letterSpacing: "0.15em"
  mono:
    fontFamily: "Consolas, 'Cascadia Mono', ui-monospace, monospace"
    fontSize: "12.5px"
rounded:
  print: "3px"
  field: "6px"
spacing:
  gap: "10px"
  inset: "12px"
components:
  card:
    backgroundColor: "{colors.field}"
    rounded: "{rounded.field}"
    padding: "12px"
  key:
    backgroundColor: "{colors.field-raised}"
    textColor: "{colors.paper-ink}"
    rounded: "{rounded.field}"
  button-play:
    backgroundColor: "{colors.red-ink}"
    textColor: "{colors.sleeve-black}"
  plan-pill:
    backgroundColor: "{colors.red-ink}"
    textColor: "{colors.sleeve-black}"
    rounded: "{rounded.print}"
    typography: "{typography.label}"
  session-waiting:
    backgroundColor: "{colors.red-ink}"
    textColor: "{colors.sleeve-black}"
    rounded: "{rounded.field}"
  settings-button-primary:
    backgroundColor: "{colors.red-ink}"
    textColor: "{colors.sleeve-black}"
    rounded: "{rounded.field}"
---

> **Panel world since 2026-11-30: "Standby Dot"** (a mix of Apple StandBy and Nothing OS widgets, chosen by the owner).
> It supersedes the panel parts of the Two-Ink Sleeve below; the settings page keeps its paper-and-cobalt look for now.
> - Ground pure black; tiles #101010, radius 22 (Settings > Appearance), gap 8; no borders, glass or glow.
> - Monochrome data: white, #c8c8c8 and #8c8c8c series. One red ink (#ee2b2b) for live state only: the page you are on,
>   play, the clock colon, a session or rule that needs you. Errors share the red; warnings stay amber.
> - Big numerals (clock, stat values, gauges, quota %) print as a dot matrix: a CSS mask (`--dotm` in perch.css),
>   pitch max(3px, .03em), Archivo 900 at 88% width. Meters are rows of dots.
> - Album art keeps its own colours: the only colour on the page.
> - Standby and the night screen: a red dot-matrix clock (#c0241d) on black, date and weather in #7d1a15.

# Design System: Perch

## Overview

**Creative North Star: "The Two-Ink Sleeve"**

Perch is a desk panel that sits beside a laptop all day, read at arm's length in a glance. It is printed like a jazz record sleeve in two inks: a blue-black ground, flat fields one tone up, off-white type, and a single cobalt spot ink that owns everything live. Rank comes from scale and weight, never from boxes, glass, borders or glow. The panel is quiet until something changes, and then the change is the only thing in colour.

The type does the composing. Numerals (time, temperatures, percentages, metrics) are Archivo set condensed and black, huge and tight like a sleeve's title. Every label is a small tracked-capital credits line. Album artwork is printed duotone in the record's own ink, so the music card changes colour with the music without adding a second accent.

The settings page on the PC is the same world in daylight: warm paper ground, the cobalt one step deeper, the same flat fields and small radii. It switches to the night palette with the system theme.

**Key Characteristics:**
- One spot ink (cobalt) for live state, selection, progress and data; amber and vermilion only for warnings.
- Flat fields with no borders, no shadows, no glass and no glow.
- Condensed black numerals for every value that matters; small tracked capitals for every label.
- Duotone album artwork in the record's ink; photos stay true colour.
- Motion only when state changes; pulses step on a shared beat, never an infinite animation.

## Colors

A near-black sleeve, off-white print, and one cobalt spot ink; every other hue is a warning.

### Primary
- **Cobalt Spot** (`cobalt-spot`): the play button, progress fills, the active page pill, the 5-hour usage ring, CPU and network series, selection, caret and focus outline, the plan pill, and the reversed plate behind a Claude session that is waiting for you. It is the panel's default accent; the owner's chosen accent (Settings › Display) takes its place everywhere through `--accent`.
- **Cobalt Tint** (`cobalt-tint`): the GPU series, the second line in any chart that already uses the spot ink.

### Neutral
- **Sleeve Black** (`sleeve-black`): the page ground and the ink printed on top of cobalt (text on the play button, the plan pill, a waiting session).
- **Field** (`field`): every card.
- **Raised Field** (`field-raised`): keys, the keyboard strip, the empty album sleeve, page-title chips: anything pressed or set on a card.
- **Paper Ink** (`paper-ink`): primary text and numerals.
- **Halftone** (`halftone`): labels, secondary lines, metadata.
- **Dim Halftone** (`halftone-dim`): tertiary text, idle states, scrollbars, the blank-sleeve note.
- **Warm Paper** (`warm-paper`): the RAM and upload series, so two series never fight in two blues.

### Status
- **Signal Green** (`signal-green`): the connected dot only.
- **Amber Warning** (`amber-warning`): a limit that is running out (the weekly ring past its threshold), a busy session.
- **Vermilion Error** (`vermilion-error`): disconnected, an over-pace forecast, errors.

### Settings page (day)
- **Settings Paper** (`settings-paper`) ground with **Settings Cobalt** (`settings-cobalt`) as the accent and white ink on it; at night the page uses the panel's palette with Cobalt Spot and dark ink.

### Named Rules
**The One Spot Rule.** Cobalt marks what is live or chosen, and nothing else. If two things on a page are cobalt, one of them is the state the owner should look at.

**The Hex Series Rule.** Chart series colours are hex values: the charts append an alpha to draw their fills, so `rgb()` or `var()` series break the fill.

## Typography

**Display Font:** Archivo variable (width 62–125%, weight 100–900), bundled with the app (with Roboto, sans-serif).
**Body Font:** Archivo at normal width (with Roboto, Segoe UI, system-ui).
**Mono Font:** Consolas (with Cascadia Mono): code, JSON and command fields in the PC settings page only.

**Character:** One family, two voices: a condensed black display for the numbers you read from across the desk, and a quiet tracked-capital credits line for what they mean.

### Hierarchy
- **Display** (800, condensed 70%, line-height 0.9, tracking -0.02em): the clock (up to 108% of the card height), temperatures, percentages in rings, metric values. Units and seconds drop to normal width, weight 600, halftone.
- **Title** (700, 15px): provider and track names; track titles also set in condensed caps.
- **Body** (420, 13px): secondary lines such as dates, weather summaries, session names.
- **Label** (650, 11px, tracking 0.15em, uppercase): every widget title, metric label and forecast day, in halftone.

### Named Rules
**The Credits Line Rule.** A label is never larger than 11px or set in sentence case: rank lives in the numerals.

**The Widget Font Rule.** A widget the owner gave its own font keeps it; the Perch faces apply only where no font is set.

## Layout

A 12×8 grid per page at the tablet's 1007×601 CSS viewport, with one spacing module: a 10px gap between cards and 12px inside them. Content fits its cell: the main pages never scroll inside a card. The page bar sits under the grid. The first page is Home: time and weather top left, now playing top right, the hourly forecast across the middle, four metric cards along the bottom.

Containers whose children are cards themselves (the Claude usage card, the shortcut keys) have no field and no inset, so their inner cards line up with every other card edge.

## Elevation & Depth

Perch is flat. There are no shadows and no glows anywhere on the panel; depth is one tonal step (Field on Sleeve Black, Raised Field on Field). Status lights are flat ink dots. A pulsing state (a waiting session, the on-air sign, the dictation mic) steps its opacity on the panel's shared 250 ms beat.

### Named Rules
**The No-Halo Rule.** No coloured shadow, zero-offset glow or blurred halo, on any background. Focus and selection rings are solid outlines in the spot ink.

## Shapes

Small, printed corners: 6px on cards and keys, 3px on pills, chips and the album sleeve. Cards have no border. Round shapes are reserved for what is round by nature: dials, the play button, status dots, slider thumbs.

## Components

### Cards
- **Corner Style:** 6px.
- **Background:** Field, flat.
- **Shadow Strategy:** none (see Elevation & Depth).
- **Border:** none.
- **Internal Padding:** 12px.

### Now Playing
The sleeve: artwork printed duotone, greyscale multiplied over the record's ambient ink, cross-fading when the track changes. With no artwork the sleeve is a blank Raised Field with a dim note, so the play button keeps the only spot ink. Transport controls are standard and round; play is filled cobalt with Sleeve Black glyph.

### Usage Rings (Claude)
Condensed black percentage in the centre, the ring in cobalt, turning amber when the limit is running out; a paper-ink tick marks the pace. The plan name sits in a reversed cobalt pill in credits capitals.

### Claude card (permissions and questions)
A full-panel flat sheet on Field at 6px, no glow ring. The tool or "Claude has a question" in the condensed display voice, in capitals; the command or question on Sleeve Black in the mono face. Allow is filled cobalt with Sleeve Black ink, Deny is vermilion text on Raised Field; a question's choices are Raised Field rows that fill cobalt when pressed. A high-risk request carries a small vermilion tag in credits capitals.

### Sessions
Rows on Raised Field. A session waiting for you is the page's one reversed spot plate: cobalt ground with Sleeve Black text. Busy sessions show an amber dot, idle ones dim.

### Keys (Shortcuts, keyboard strip)
Raised Field, 6px, no border; the icon keeps its own hue mixed 72% toward paper ink so the deck reads as one print. Press feedback is an inset 2px ring in green or vermilion.

### Keyboard strip
The text field, keys and one-tap chips sit on Raised Field at 6px. Shortcut chips (Copy, Paste, Undo, Snip, Alt+Tab) read in credits capitals; snippet chips in sentence case, halftone, so the two kinds stay apart. A held modifier key is filled cobalt.

### Trackpad
A deep field one step below the card. The lower-right right-click corner is marked by a thin line in the card's line colour and a dim credits label, nothing louder: it is found once and then remembered.

### Navigation (page bar)
Small square dots in Dim Halftone; the active page is a wider cobalt pill. Page titles flash as a Raised Field chip in credits capitals.

### Settings page
Same fields and radii in its day palette. The primary button is filled with the accent; its hover lightens at night and deepens by day, keeping the ink readable at 4.5:1 or better.

## Do's and Don'ts

### Do:
- **Do** use the spot ink only for what is live, chosen or in progress.
- **Do** set every value worth reading from a distance in the condensed black display voice, and every label in 11px tracked capitals.
- **Do** keep cards flat: Field on Sleeve Black, Raised Field for anything pressed or nested.
- **Do** give chart series hex colours.
- **Do** step pulses on the shared beat; keep infinite CSS animations off the panel.

### Don't:
- **Don't** add borders, shadows, glass, gradients or glows to cards or status lights.
- **Don't** introduce a second accent hue; warnings are the only exception (amber, vermilion).
- **Don't** print photos duotone: only album artwork gets the record's ink.
- **Don't** nest a card inside a card; a container of cards has no field of its own.
- **Don't** put more than one reversed spot plate on a page.
