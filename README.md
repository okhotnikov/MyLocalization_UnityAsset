# MyLocalization_UnityAsset
![GitHub release (latest by date)](https://img.shields.io/github/v/release/okhotnikov/MyLocalization_UnityAsset) ![GitHub License](https://img.shields.io/github/license/okhotnikov/MyLocalization_UnityAsset)

A powerful and easy-to-use localization system for Unity projects. Designed to simplify the management of multilingual content in games and applications.

## Installation

1. Open Unity and navigate to **Window -> Package Manager**.
2. Click the `+` button in the top left corner and select **Add package from git URL...**.
3. Enter the following URL and click **Add**:

https://github.com/okhotnikov/MyLocalization_UnityAsset.git

To install a specific stable release, append its tag to the URL:

https://github.com/okhotnikov/MyLocalization_UnityAsset.git#v0.1.24

Unity locks Git dependencies to a commit in `Packages/packages-lock.json`. To move
an existing installation to another tag, update the revision in `Packages/manifest.json`
or add the package from the new tagged Git URL again.

Alternatively, clone the repository directly and place it in your `Packages` folder.

Using .tgz archive
1. Download a `com.eokhotnikov.mylocalization-*.tgz` archive from the project releases page.
2. In Unity, open `Window > Package Manager`.
3. Click `+ > Add package from tarball...`.
4. Select the downloaded file.

## Usage

1. Put `MyLocalizationDictionary.json` in an `Assets/Resources` folder, or import it from Google Sheets in the localization window.
2. Add `TextMeshProMyLocalizationTarget` to a TextMesh Pro object and select a localization tag in its inspector.
3. Use `MyLocalization.Get(key)` when localized text is needed from code. To change the key of a localization target at runtime, call `SetLocalizationKey(key)`: it stores the key and immediately applies `MyLocalization.Get(key)` for the active language. `LocalizationKey` returns the current key.
4. Call `MyLocalization.Instance.SetLanguage(...)` to switch the active language. Enabled localization targets update automatically.

### Reviewing the dictionary

Open **Window > MyLocalization**. Search matches keys and translation text in the
selected tab. Switch tabs to apply the same search and **Missing only** filter to
another language. The counter shows matching keys in that tab. **Reset** clears
both filters. **Sort A–Z** changes only the order shown in that tab.

Expand **Coverage by language** for completion rates. The table displays source
cells, including keys with no translations. The target Inspector shows resolved
text for the preview language in Edit Mode and the active language in Play Mode.

Google Sheets imports require at least one supported column with a nonblank
native name in `language.name`. The import report lists missing targets and
cycles in English `$key` references. Review issues even if the values match the
local file. Approve a format upgrade before the editor rewrites a legacy file.

## Localization fonts

Open **Window > MyLocalization Font Tools** to export character sets for TMP
Font Asset Creator. Update existing atlases in Font Asset Creator or with the TMP
atlas updater described below. The package no longer includes a font generator.

### Character groups

Select a JSON config with **Browse...**, or enter its path and click **Load
config**. The window remembers the selected path in EditorPrefs separately for
each project. Edit groups, use **Preview and check coverage**, then **Build all
charsets**. Click **Save config** after edits so batch runs use the same settings.
New groups default to a `.txt` file beside the selected config.

The JSON root requires a non-empty `groups` array. For example:

```json
{
  "groups": [
    {
      "name": "Latin",
      "languageCodes": "en,es,de,fr,it,pt,tr",
      "keys": "",
      "requiredCharacters": "0123456789.,:;!?+-*/%()[]_",
      "outputPath": "Assets/LocalizationCharsets/Latin.txt",
      "includeUnassignedLanguages": true,
      "coverageFont": "Assets/Fonts/Main.ttf",
      "includeGroups": "",
      "subtractGroup": "",
      "addUpperCaseForms": true
    },
    {
      "name": "Japanese",
      "languageCodes": "ja",
      "keys": "",
      "requiredCharacters": "0123456789.,:;!?+-*/%()[]_",
      "outputPath": "Assets/LocalizationCharsets/Japanese.txt",
      "includeUnassignedLanguages": false,
      "coverageFont": "Assets/Fonts/Japanese.ttf",
      "includeGroups": "",
      "subtractGroup": "Latin",
      "addUpperCaseForms": false
    }
  ]
}
```

Each group needs a unique name and a unique `.txt` output path inside `Assets/`.
Paths are relative to the Unity project root, or absolute. At most one group can
include languages not assigned to another full group. A language cannot belong
to multiple full groups. Groups with a key filter supplement full groups without
claiming their languages, so they may reuse those languages and do not exclude
them from the default group.

`keys` is a comma-separated list of exact, case-sensitive localization keys, such
as `language.name,menu.play`. Whitespace around keys and empty entries are
ignored. An empty filter collects all keys; a non-empty filter reads only matching
entries and does not match prefixes.

The exporter reads the complete dictionary at `Settings.DictionaryAssetsFilePath`
and collects characters from the matching keys for the selected languages. It
skips metadata, key names, whole-value English references, markup, nested
placeholders and control characters. Text inside `<noparse>` keeps literal tags.
Space and required characters are included before optional subtraction; output
is unique and sorted by Unicode code point.

`includeGroups` optionally lists comma-separated group names to combine with the
group's own extracted characters. Whitespace and duplicate names are ignored.
Each source must exist, differ from the current group and have no inclusions of
its own; chains and cycles are rejected. Inclusion uses the source's full charset
before subtraction and does not claim its languages. A combined group can leave
`languageCodes` empty and set `includeGroups` to `Latin, Cyrillic`, for example.

`addUpperCaseForms` defaults to `false`. Enable it for groups used by TMP UpperCase
or SmallCaps styles: it retains the original characters and adds invariant
upper-case forms of lower-case BMP letters, plus `i -> I, U+0130` and
`U+0131 -> I` for Turkish. It does not depend on the build machine's culture.
Case forms are added to extracted and included characters before subtraction.

`subtractGroup` optionally names another group whose complete charset is
subtracted in memory. That group must exist, must differ from the current group
and must have no subtraction of its own. Results do not depend on group order,
exported files or atlas contents.

`coverageFont` is an optional asset path to a source `Font` or `TMP_FontAsset`.
Coverage checks use that asset only, without fallbacks or dynamic glyph insertion;
they report missing characters without changing the charset. Source fonts must
have readable font data. The window report also lists added and removed symbols.

Exported TextAssets contain literal UTF-8 characters without a BOM or trailing
newline. Literal escape sequences such as `\uXXXX` or `\UXXXXXXXX` (with hex
digits) are rejected because TMP Characters from File interprets them as escapes.

Batch export uses the same JSON config:

```bash
"<Unity executable>" -batchmode -quit -projectPath "<project path>" \
  -executeMethod MLoc.Editor.LocalizationCharsetExporter.RunBatch \
  -localizationCharsets "<json>"
```

### Update atlases manually

Select an existing TMP font asset and open **Font Asset Creator** through
**Update Atlas Texture**. Check the source font, select **Characters from File**
and the exported `.txt`, choose **Custom Size**, set padding in **px**, then
**Generate Font Atlas** and **Save**. If characters are missing or do not fit,
adjust the settings and generate again before saving. Verify text and outlines
in the project UI.

Saving updates the existing asset and its first atlas texture, preserving their
references and GUID. Related materials are updated; fallback and font weight
tables are preserved. Additional atlas textures are removed when saving an
existing multi-texture asset, so use a single atlas. Enabling **Get Font Features**
rebuilds the feature table.

### Update atlases programmatically

Export charsets first. Save each existing TMP asset's Creation Settings with
**Characters from File**, the appropriate TextAsset, **Custom Size**, padding in
**px**, a source font, render mode and atlas dimensions. The updater reads these
settings and the referenced TextAsset, rather than the saved `characterSequence`.
Close the project's Editor before running:

```bash
"<Unity executable>" -batchmode -quit -projectPath "<project path>" \
  -executeMethod MLoc.Editor.LocalizationTmpFontAtlasUpdater.RunBatch \
  -tmpFontAssetFolder "<Assets/...>"
```

The folder must exist inside `Assets/`; the search is recursive. Assets with a
Character Set other than Characters from File, or without a Character File GUID,
are skipped with a message. Selected assets require a dynamic source `Font` with
Include Font Data, a non-empty character TextAsset without Unicode escapes, a
material referencing the asset's only atlas texture, a positive Custom Size and
atlas dimensions, non-negative padding and face index, and a valid render mode.
Auto Sizing and percentage padding are rejected. Legacy `paddingMode=0` is treated
as px, matching Creator; the current px value is `2`.

Generation uses a temporary TMP asset with Dynamic population,
`ClearFontAssetData`, `TryAddCharacters`, then Static population. Missing
characters, incomplete coverage or atlas overflow leave the original asset
unchanged and unsaved. On the first error, the batch logs the exception and exits
with code `1`; earlier successful assets remain saved. A successful batch exits
with code `0`. Logs include requested characters, resulting characters and glyphs,
missing and uncovered characters, and packing rectangle area including padding.

Successful updates preserve the existing font GUID and texture/material fileIDs,
fallback tables and font weight tables. Related materials receive updated atlas
size, gradient scale and weight values. The atlas is saved as non-readable.
Font features are rebuilt when enabled in Creation Settings. The updater does
not create new font assets. It uses TMP APIs for generation, with reflection for
atlas readability, material lookup and nonzero face indices; these internal
services must remain available after Unity/TMP updates.

Creator and the updater can pack the same requested glyphs differently. If a
complete charset does not fit through batch, try Creator manually. Verify the
resulting text and outlines in the project UI in both cases.

### Language fallback fonts

Maintain a `LocalizationFontFallbackConfig` asset at
`Assets/Resources/MyLocalization/LanguageFontFallbacks.asset`. Each serialized
entry contains a main TMP font, language code and extensionless Resources path
for its fallback. Edit entries in the existing asset's Inspector, or use
`LocalizationFontFallbackConfig.Register(mainFont, language, resourcePath)` from
Editor code and save the configuration asset. Configure static fallback and font
weight tables directly on the TMP assets as needed; atlas updates preserve them.

At runtime, the package loads the configuration from
`MyLocalization/LanguageFontFallbacks`. It loads configured fallback fonts only
for the active language and updates their priority when the dictionary or language
changes. Previously loaded language fonts stay loaded when switching languages.
Fallback order is static fonts, active-language fonts, then previously loaded
language fonts, without duplicates. Without the configuration asset, this runtime
service does not initialize localization.

### Language font and material replacement

Use `config.RegisterReplacement(mainFont, language, resourcePath)` to render a
language with a different primary font. Register material presets with
`config.RegisterMaterialReplacement(mainFont, language, mainMaterial, resourcePath)`
after registering the font replacement. Save the same configuration asset; paths
are extensionless Resources paths. Registering the same pair is idempotent, and
registering a new path updates that pair in place.

During play, the font service replaces fonts and paired material presets when
the language changes, scenes load or TMP text rebuilds. It includes inactive scene
texts when switching languages, while automatic replacement skips preview scenes
and Prefab Stage. Returning to a language without a replacement restores the main
font and its paired preset. Unpaired presets use the destination font's default
material with a warning once per material. Missing resources warn once per path;
a missing font keeps the main font, and a missing paired preset keeps the main
font and original preset.

For native language names, use
`config.RegisterTextLanguageFallback(mainFont, textLanguage, resourcePath)` and
call `LanguageFontReplacement.ApplyTextLanguages(config, localization.SupportedLanguages, activeLanguage, texts)`
after assigning the text. Only an exact whole native name of another supported
language selects a text language; whitespace, markup and partial matches do not.
The helper uses cached font copies with dedicated fallbacks while sharing the
effective primary font's atlas and material. These fallbacks are separate from
the global language fallback table. `LanguageFontReplacement.Apply` and
`TryResolve` are also available for explicit font/material updates. Runtime
shutdown restores source fonts before destroying temporary copies.

### Subscriber errors

`MyLocalization.InstanceCreated` notifies subscribers after publishing the
singleton and before its first `Sync()`. Subscriber exceptions are logged without
stopping other subscribers. `MyLocalization.TryGetInstance(out var localization)`
checks for an existing instance without creating or synchronizing one. The font
service uses these APIs to wait for localization instead of forcing its creation.

`MyLocalization.SubscriberExceptionReporter` optionally receives exceptions from
dictionary, language, preview-language and refresh subscribers. The host reporter
must record a recoverable error. Without a reporter, the package uses
`Debug.LogError`; if the reporter throws, both the original and reporting failures
are logged as errors. Other subscribers still run. `InstanceCreated` failures
continue to use warnings independently of this reporter.

### Unity version compatibility

The package minimum remains **Unity 2023.2**. The TMP atlas updater requires
**Unity 6000.0 or newer**, based on uGUI source checks for 6000.0, 6000.2 and
6000.3; 6000.1 was not checked. The updater has only been run in the source project
with **Unity 6000.3.28f1**. On versions below 6000.0, its batch entry point logs
`TMP atlas update requires Unity 6000.0 or newer.` and exits with code `1`; outside
batchmode it throws `NotSupportedException` with the same message.

Other font tools and runtime language fallbacks have not been tested below
6000.3. Compatibility of the charset exporter and window APIs with 2023.2 remains
unverified.

## Features
- Easy-to-use localization system
- Support for multiple languages
- Runtime language switching
- JSON-based localization files

## Editor design

The localization window and TextMeshPro target Inspector share the restrained
**Lingua Teal** visual system. See [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md) for the
palette, typography, spacing, semantic color rules, and guidance for adapting
the same interface foundation to another Unity plugin.

## Example

```csharp
using MLoc;
using UnityEngine;

public class Example : MonoBehaviour
{
    void Start()
    {
        var localization = MyLocalization.Instance;
        if (!localization.IsLoaded || !localization.IsSynced)
        {
            Debug.LogError("Localization is not ready.");
            return;
        }

        localization.SetLanguage(LanguageCode.ru);
        Debug.Log(MyLocalization.Get("greeting"));
    }
}
```

`SetLanguage` returns `false` if the requested language is absent from the dictionary and keeps the previous language active. The package accepts the legacy sheet codes `br`, `zhs`, and `zht` as aliases for `pt`, `zh_Hans`, and `zh_Hant`.

Use `LanguageCode.@is` for Icelandic. The former identifier containing Cyrillic
`U+0441` has been removed; serialized numeric values remain unchanged, and
`Settings.TryParseLanguageCode` still normalizes legacy textual spellings.

`SupportedLanguages` exposes the dictionary languages in stable code order. Each item contains a `Code` and the native `NativeName` read from `language.name`. The legacy `DictionaryLangCodes` and `DictionaryNames` sequences follow the same order. Dictionaries supplied through `ApplyDictionary` remain the source for subsequent `SetLanguage` calls.

The Google service-account file defaults to `UserSettings/MyLocalization/credentials.json`. `UserSettings` is editor-only, ignored by the standard Unity `.gitignore`, and never included in a player build. Absolute paths and legacy paths relative to `Assets` (for example, `../Tools/download_config/credentials.json`) are also supported. MyLocalization rejects credentials under `Assets` or `Packages` and stops a build if a legacy credentials file is found under `Assets`. The full dictionary is loaded only during initial synchronization or a language switch; player lookups use the in-memory dictionary for the selected language.

## Runtime dictionary updates

Downloading, authorization, retries, version checks and server-specific logic belong to the client application. The JSON root must contain `Meta` and `localization` objects. Google Sheets imports generate a deterministic SHA-256 hash for the normalized localization content and a UTC timestamp in `Meta`. After downloading a complete localization JSON file, pass its bytes to MyLocalization on the Unity main thread:

```csharp
using MLoc;
using UnityEngine;

public static class RuntimeLocalizationUpdater
{
    public static bool ApplyDownloadedDictionary(byte[] jsonBytes, LanguageCode languageCode)
    {
        var localization = MyLocalization.Instance;
        if (localization.TryApplyDictionary(jsonBytes, languageCode, out var result))
        {
            Debug.Log($"Applied {result.EntryCount} localization entries for {result.AppliedLanguage}.");
            return true;
        }

        foreach (var error in result.Errors)
            Debug.LogError(error);

        return false;
    }
}
```

Application is atomic: invalid JSON, a missing `language.name`, an unsupported requested language, broken references and cyclic references leave the currently active dictionary unchanged. A successful application invokes `OnDictionaryChanged` once, so enabled localization targets refresh automatically. `RefreshLocalization()` can be used to notify subscribers again without replacing the dictionary.

`LoadDictionaryJson()` returns `null` for corrupted JSON and logs one recoverable
error containing the parse failure message. It does not emit an exception log;
callers decide how to handle the missing dictionary. Missing files retain their
existing warning behavior.

The downloaded payload does not have to contain every product language. A server may return one lightweight payload for the selected language. Keep that language and `en` in `language.name`, and include `en` values for entries that need an English fallback:

```json
{
  "Meta": {
    "hash": "9c6f...",
    "timestamp": "2026-09-22T10:55:24Z"
  },
  "localization": {
    "language.name": { "en": "English", "es": "Español" },
    "menu.play": { "en": "Play", "es": "Jugar" },
    "menu.quit": { "en": "Quit" }
  }
}
```

For a later language switch, download that language's payload and call `TryApplyDictionary` again with its code. `result.Warnings` reports missing translations that used a fallback or placeholder; warnings do not prevent an otherwise valid update.

The successfully applied source is retained in memory so language-specific lookups and subsequent language switches use the downloaded dictionary. Cache a validated payload in `Application.persistentDataPath` if it must survive an application restart:

```csharp
var bytes = System.IO.File.ReadAllBytes(cachedSpanishDictionaryPath);
MyLocalization.Instance.TryApplyDictionary(bytes, LanguageCode.es, out var result);
```

Recommended update sequence:

1. Download to a temporary location.
2. Verify the expected SHA-256 hash or a digital signature supplied by your backend.
3. Call `TryApplyDictionary` to validate and apply the data.
4. Only after validation succeeds, atomically replace the cached file in `Application.persistentDataPath`.

HTTPS protects transport. If localization content is security-sensitive, verify a digital signature as well. Keep the private signing key on the server and embed only the public verification key in the client.

## License
This project is licensed under the MIT License. See the [LICENSE](LICENSE) file for details.

For information about third-party libraries and their licenses, see [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md).

## Latest Release
[See all releases](https://github.com/okhotnikov/MyLocalization_UnityAsset/releases)

## Publishing a Release

Prepare the version commit and matching tag from a clean `main` branch:

```bash
./scripts~/prepare-release.sh patch
# or: ./scripts~/prepare-release.sh 0.2.0
```

Review the generated commit and tag, then push them together:

```bash
git push origin main v0.1.24
```

Pushing the tag runs the release workflow. The workflow verifies that the tag
matches the version stored in `package.json`, builds a Unity-compatible `.tgz`,
and publishes a GitHub Release with generated release notes.
