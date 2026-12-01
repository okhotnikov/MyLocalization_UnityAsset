# Changelog

- feat(Editor): Add localization charset groups, UTF-8 export and static TMP atlas generation with JSON batch jobs (generation requires Unity 6000.3+)
- feat(Runtime): Load language-specific TMP fallbacks from Resources and expose singleton creation notifications
- feat(Runtime): Add deterministic metadata and a versioned localization JSON container for remote delivery
- fix(Editor): Preserve Assets-relative credential paths while keeping secrets out of Assets and Packages
- feat(Runtime): Atomically validate, replace and refresh downloaded localization dictionaries
- fix(Runtime): Use one localization asset and keep Google credentials in editor-only UserSettings
- feat(Editor): Separate editor preview language from the active runtime language
- fix(Runtime): Preserve ordered native language names, expose supported languages, and keep external dictionary language switching consistent
- feat(Editor): Add a stable severity-based Google Sheets import report with actionable issue details
- feat(Editor): Add the Lingua Teal design system and reusable plugin theme architecture
- fix(Editor): Refresh selected localization target Inspectors after dictionary imports
- feat(Editor): Align the TextMeshPro target Inspector and key selector with the localization workspace
- fix(Editor): Keep target Inspector state safe and current when dictionaries or languages change
- feat(Editor): Refresh the localization workspace with a cohesive, production-ready visual design
- fix(Editor): Make missing translations discoverable from the validation dashboard
- feat(Editor): Add import preview, validation dashboard, completeness and dictionary filters
- feat(Editor): Show progress and result feedback during Google Sheets imports
- docs(README): Document language switching (354f1cd)
