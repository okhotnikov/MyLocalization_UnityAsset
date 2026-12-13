# MyLocalization Editor Design System

MyLocalization uses the **Lingua Teal** theme: a restrained teal identity built around communication, language, and international content. The interface should feel native to the Unity Editor, remain quiet during development, and still be recognizable as a MyLocalization tool.

## Style architecture

- `Editor/uss/mylocalization-editor.uss` contains reusable layout, spacing, typography, component structure, and neutral surfaces.
- `Editor/uss/mylocalization-font-tools.uss` contains character group and report layout.
- `Editor/uss/custom-dropdown.uss` contains the reusable localization-key selector structure.
- `Editor/uss/mylocalization-import-report.uss` contains the fixed import-report structure and neutral surfaces.
- `Editor/uss/mylocalization-theme.uss` contains the plugin-specific identity and semantic colors.

When adapting this design to another plugin, keep the layout files and replace the theme stylesheet. Do not recolor success, warning, and destructive actions to match the plugin brand.

## Lingua Teal palette

| Role | Dark theme | Light theme | Usage |
| --- | --- | --- | --- |
| Brand action | `#47796F` | `#3F7D74` | Primary actions |
| Brand hover | `#4B7B73` | `#386F67` | Hovered primary actions |
| Brand pressed | `#3D6962` | `#356A63` | Pressed primary actions |
| Brand indicator | `#538E85` | `#3F7D74` | Progress and non-text accents |
| Brand text | `#8FBFB7` | `#2F6F67` | Eyebrows and informational metadata |
| Brand surface | `#273B38` | `#E4F0ED` | Informational chips |
| Hero surface | `#222F2D` | `#EFF6F4` | Window and Inspector headers |
| Success | `#5B9870` | `#4C8A61` | Completed and valid states only |
| Warning | `#BB8743` | `#B4772C` | Missing or invalid content |
| Danger | `#9D4F54` | `#AE585D` | Destructive actions and errors only |

Neutral slate surfaces come from the shared layout stylesheet and should remain consistent across the plugin family.

## Typography

Use Unity's editor font and the following size hierarchy:

| Level | Size | Usage |
| --- | --- | --- |
| Display | `17px` | Main window, font tools and first-run titles |
| Inspector title | `13px` | Component identity |
| Section title | `15px` | Major content sections |
| Card title | `12–14px` | Card and field-group headings |
| Body | `11px` | Translation content and primary descriptions |
| Supporting | `10px` | Help text, summaries, column labels |
| Metadata | `9px` | Chips, eyebrows, compact counts |

Do not use editor text below `9px`. Use bold weight for hierarchy and state labels, not for every row.

## Spacing and geometry

Keep the language and sync controls above the translation list. Show the issue summary while coverage is collapsed. Place coverage text above its bar so that the fill never changes the text contrast.

Use the shared spacing rhythm: `2`, `4`, `6`, `8`, `12`, `16`, and `20px`.

- `8px` is the default internal gap.
- `12–16px` is standard card padding.
- `6–8px` is the distance between related controls.
- Cards use `6–7px` corner radii.
- Controls use `4–5px` corner radii.
- Status chips use a pill radius and stay aligned to the right of their heading.
- Field labels remain left-aligned; values and actions follow in reading order.

## Semantic rules

- Primary/confirm actions use the plugin's teal accent.
- Secondary actions remain neutral slate.
- Success green describes a completed or valid state; it is not a generic button color.
- Warning amber describes missing translations, invalid keys, or setup attention.
- Danger red is reserved for destructive actions and errors.
- Filters, navigation, and selection should never use danger colors.
- Color is always paired with text such as `HEALTHY`, `KEY NOT FOUND`, or `CONNECTED`.
- Import reports keep every metric and validation row in a fixed position; only the status, count, sample, and semantic emphasis change.
- Warning and critical validation rows show a concrete affected entry immediately and expose the full list in the details panel.

## Porting to another plugin

1. Reuse the layout and component styles.
2. Create a new plugin-specific theme stylesheet.
3. Replace the brand accent, hover, pressed, text, surface, and hero colors.
4. Keep neutral surfaces and semantic success/warning/danger roles unchanged unless contrast requires adjustment.
5. Validate both Unity light and dark themes.

This keeps the plugin family visually related while giving each tool a distinct, purposeful identity.
