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
3. Use `MyLocalization.Get(key)` when localized text is needed from code.
4. Call `MyLocalization.Instance.SetLanguage(...)` to switch the active language. Enabled localization targets update automatically.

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
