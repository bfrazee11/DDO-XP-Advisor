# DDO XP Advisor v0.2.0

## Changes
- Expanded recommendation level range to 40 levels on either side, plus an all-levels toggle.
- Mode drop-down, separate Settings window, themed main window, compact view, integrated session XP footer.
- Character-specific guide editor and progress, step conditions, optional wilderness stops, repeat counts, shareable guide JSON, manual navigation, and journal/report-driven quest stages.
- Route recheck invalidates live and full object-scan caches; entrance stage uses the latest journal acceptance state. Fixed canonical Housekeeping door label mismatch.
- Favor-prioritized list, patron filter and known milestone totals; favorites, blacklists and difficulty ratings.
- Approximate wilderness map marker catalog, King's Forest user-map estimates, selected known exterior-to-interior transitions; Barovia explorer destinations excluded.
- Arrow overlays: adjustment of arrival distance, three styles, optional arrow-only details, refresh frequency, and inactivity hint.
- Local backup/restore, session analytical summaries, personal best times, observed life duration.

## Important limitations
- DH5 journal update events determine how quickly automatic quest stage transitions and inferred turn-in counts can occur. Reopening the game quest journal may be necessary. No automatic input or in-game bug reporting.
- Approximate markers are straight-line directional targets, not a verified walking path. Unknown room/door pairings (including several Lamordia and Darklake interiors) remain unverified; named exterior waypoints are listed separately. Composite interiors are not projected across disconnected rooms. Wilderness objective completion is manual.
- Level XP thresholds are manually configurable because verified automatic thresholds were unavailable. Some analytics and advanced optimization are not yet implemented. No live DH5 playtest was performed.
