# MyLocalization_UnityAsset
![GitHub release (latest by date)](https://img.shields.io/github/v/release/okhotnikov/MyLocalization_UnityAsset) ![GitHub License](https://img.shields.io/github/license/okhotnikov/MyLocalization_UnityAsset)

A powerful and easy-to-use localization system for Unity projects. Designed to simplify the management of multilingual content in games and applications.

## Installation

1. Open Unity and navigate to **Window -> Package Manager**.
2. Click the `+` button in the top left corner and select **Add package from git URL...**.
3. Enter the following URL and click **Add**:

https://github.com/okhotnikov/MyLocalization_UnityAsset.git

Alternatively, clone the repository directly and place it in your `Packages` folder.

Using .tgz archive
1. Download a `com.eokhotnikov.mylocalization-*.tgz` archive from the project releases page.
2. In Unity, open `Window > Package Manager`.
3. Click `+ > Add package from tarball...`.
4. Select the downloaded file.

## Usage

1. Put `MyLocalizationData.json` and `MyLocalizationDictionary.json` in an `Assets/Resources` folder.
2. Add `TextMeshProMyLocalizationTarget` to a TextMesh Pro object and select a localization tag in its inspector.
3. Use `MyLocalization.Get(key)` when localized text is needed from code.
4. Call `MyLocalization.Instance.SetLanguage(...)` to switch the active language. Enabled localization targets update automatically.

## Features
- Easy-to-use localization system
- Support for multiple languages
- Runtime language switching
- JSON-based localization files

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

## License
This project is licensed under the MIT License. See the [LICENSE](LICENSE) file for details.

For information about third-party libraries and their licenses, see [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md).

## Latest Release
[See all releases](https://github.com/okhotnikov/MyLocalization_UnityAsset/releases)
