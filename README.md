# MyLocalization_UnityAsset
![GitHub release (latest by date)](https://img.shields.io/github/v/release/okhotnikov/MyLocalization_UnityAsset) ![GitHub License](https://img.shields.io/github/license/okhotnikov/MyLocalization_UnityAsset)

A powerful and easy-to-use localization system for Unity projects. Designed to simplify the management of multilingual content in games and applications.

## Installation

1. Open Unity and navigate to **Window -> Package Manager**.
2. Click the `+` button in the top left corner and select **Add package from git URL...**.
3. Enter the following URL and click **Add**:

https://github.com/okhotnikov/MyLocalization_UnityAsset.git

To install a specific stable release, append its tag to the URL:

https://github.com/okhotnikov/MyLocalization_UnityAsset.git#v0.1.9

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

## Localization fonts

Open **Window > MyLocalization Font Tools** to export character sets and generate
static TextMeshPro font assets. Settings are saved in
`ProjectSettings/MyLocalizationFonts.asset`.

### Character groups

Each group selects language codes, an optional `keys` filter, required characters
and a unique `.txt` output path. The defaults cover Latin, Cyrillic, Japanese,
Korean, Simplified Chinese and Traditional Chinese. At most one group can include
languages not assigned to another full group; the default Latin group does this.
A language cannot belong to multiple full groups. Groups with a key filter
supplement full groups without claiming their languages, so they may reuse those
languages and do not exclude them from the default group. Paths are relative to
the Unity project root, or absolute.

`keys` is a comma-separated list of exact, case-sensitive localization keys, such
as `language.name,menu.play`. Whitespace around each key and empty entries are
ignored. An empty filter collects all keys; a non-empty filter reads only matching
entries and does not match prefixes.

The exporter reads the complete dictionary at `Settings.DictionaryAssetsFilePath`
and collects characters from the matching keys for the selected languages,
including `language.name` when selected. It skips metadata, key names, whole-value
English references, markup, nested placeholders and control characters. Text inside `<noparse>` keeps
literal tags. Space and required characters are included before optional
subtraction; output is unique and sorted by Unicode code point.

Use **Preview and check coverage** to review additions, removals and optional font
coverage, then **Export all charsets** to write UTF-8 files without a BOM.
**Check coverage in Font / TMP** reports missing characters in a source `Font` or
`TMP_FontAsset`.
**Subtract main TMP coverage** removes characters already in that TMP asset's
character table. These checks use the selected asset only, without its fallback
chain or dynamic glyph insertion. Source fonts must have readable font data.

### Static atlas generation

Choose a source `Font`, a charset file, a reference `TMP_FontAsset` and an output
`.asset` path inside `Assets`. The reference supplies the render mode, packing
mode, atlas dimensions, face point size and padding ratio. Point size `0` uses
the reference face size, `-1` searches for the largest size that fits the available
glyphs in one atlas, and a positive value selects an explicit size. Atlas width
and height `0` use the reference dimensions. Padding `0` scales the reference
padding with the selected point size, rounded to at least one pixel; a positive
value overrides it.

**Generate static font** writes a single static atlas, material and glyph data.
Regeneration preserves the existing font asset and its first atlas and material
sub-assets; an existing font with external atlas or material assets is rejected.
OpenType feature tables are cleared, and multi-atlas generation is disabled.
The report lists characters missing from the source and excluded from the atlas.
With an empty **Language**, the result is added as a static fallback to the
selected main fonts.

Batch generation uses the same implementation:

```bash
"<Unity executable>" -batchmode -quit -projectPath "<project path>" \
  -executeMethod MLoc.Editor.LocalizationFontGenerator.RunBatch \
  -localizationFontJobs "<json path>"
```

The JSON root requires a non-empty `jobs` array. For example:

```json
{
  "exportCharsets": true,
  "groups": [
    {
      "name": "Japanese",
      "languageCodes": "ja",
      "keys": "",
      "requiredCharacters": "0123456789.,:;!?+-*/%()[]_",
      "outputPath": "LocalizationCharsets/Japanese.txt",
      "includeUnassignedLanguages": false,
      "coverageFont": "Assets/Fonts/Japanese.ttf",
      "subtractFont": "Assets/Fonts/Main SDF.asset"
    }
  ],
  "jobs": [
    {
      "sourceFontPath": "Assets/Fonts/Japanese.ttf",
      "charsetPath": "LocalizationCharsets/Japanese.txt",
      "referenceFontPath": "Assets/Fonts/Main SDF.asset",
      "outputPath": "Assets/Resources/LocalizationFonts/ja/Regular.asset",
      "pointSize": 0,
      "atlasWidth": 0,
      "atlasHeight": 0,
      "padding": 0,
      "language": "ja",
      "fallbackFontPaths": ["Assets/Fonts/Main SDF.asset"]
    }
  ]
}
```

`groups` is optional; when present, it triggers charset export before generation.
With `exportCharsets: true` and no `groups`, saved editor groups are exported.
Each group's optional `keys` field uses the same exact comma-separated filter as
the editor; an omitted or empty value collects all keys.
`coverageFont` and `subtractFont` are optional asset paths. Omitted
`requiredCharacters` uses the default punctuation and digits. Job size overrides
default to `0`. `language` and `fallbackFontPaths` are optional for static jobs.
The batch throws after generation if any result has missing or excluded
characters; generated assets may already have been written.

After all batch jobs finish, each generated asset receives a mapped copy of its
reference's `fontWeightTable`. Each regular or italic typeface entry maps to an
asset generated in the same batch for the same resolved charset path, whose
reference is that typeface or whose `fallbackFontPaths` contains it. Multiple
matching assets cause an error. A missing match logs a warning and leaves the
entry empty; empty reference entries stay empty.

These tables let Bold/Italic text select the generated typefaces. Without them,
TMP can use a Regular fallback with synthetic styles. This transfer runs only in
batch generation, including **Run JSON batch...**; **Generate static font** does
not transfer weight tables.

### Language fallback fonts

Set **Language** to a supported language code and select at least one main TMP
font to register a language fallback. The output must be inside a `Resources`
folder. Generation creates or updates
`Assets/Resources/MyLocalization/LanguageFontFallbacks.asset`, recording the main
font, language and extensionless Resources path. It removes direct references to
that generated fallback from the selected main fonts' static fallback tables.

At runtime, the package loads the configuration from
`MyLocalization/LanguageFontFallbacks`. It loads configured fallback fonts only
for the active language and updates their priority when the dictionary or language
changes. Previously loaded language fonts stay loaded when switching languages.
Fallback order is static fonts, active-language fonts, then previously loaded
language fonts, without duplicates. Without the configuration asset, this runtime
service does not initialize localization.

`MyLocalization.InstanceCreated` notifies subscribers after publishing the
singleton and before its first `Sync()`. Subscriber exceptions are logged without
stopping other subscribers. `MyLocalization.TryGetInstance(out var localization)`
checks for an existing instance without creating or synchronizing one. The font
service uses these APIs to wait for localization instead of forcing its creation.

### Unity version compatibility

Static atlas generation and JSON batch jobs require **Unity 6000.3 or newer**.
They use internal `FontEngine` APIs based on `FontFaceHandle`, introduced in
6000.3. On older versions, generation controls are disabled and the generation
and batch APIs report that this Unity version is unsupported before writing any
files, including batch charset exports. The package minimum remains Unity 2023.2.

Internal `FontEngine` signatures and `TMP_FontAsset.SourceFont_EditorRef` are not
public contracts. Check the adapter against Unity's implementation after updating
Unity.

The tools have been validated only with **Unity 6000.3.28f1**. Character groups and
runtime language fallback fonts have not been tested on versions below 6000.3.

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
git push origin main v0.1.10
```

Pushing the tag runs the release workflow. The workflow verifies that the tag
matches the version stored in `package.json`, builds a Unity-compatible `.tgz`,
and publishes a GitHub Release with generated release notes.
