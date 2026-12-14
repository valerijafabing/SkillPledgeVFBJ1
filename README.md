# SkillPledgeVFBJ1

## Optional seasonal theme

Configure the holiday window in `SkillPledgeVFBJ1/appsettings.json` under `SeasonalTheme`. The default inclusive window is December 1 through January 6; month/day ranges that cross the end of the year are supported. `Enabled` controls whether the option is available, and the server evaluates the configured dates using its local date.

The theme is opt-in and its preference is stored in the user's browser. A saved preference cannot activate it outside the configured window. The existing employee dashboard year summary is reused; no separate seasonal calculations are introduced. If browser storage is unavailable or JavaScript is disabled, the regular theme remains active.