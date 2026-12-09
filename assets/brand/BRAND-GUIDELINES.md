# ORVEX brand guidelines

*Your desktop. Under control.*

ORVEX is an independent, local-first personal desktop control center for Windows and Android. It lets someone monitor and control relevant desktop functions from a secondary tablet. The identity communicates precision and control with one continuous, open O + X monogram and a restrained typographic system.

## Logo construction

- The symbol is drawn on a 120 × 100 grid. The O uses a circle of radius 32 centred at (44, 50). Its 92° opening faces right, with endpoints at −46° and +46° from the horizontal. Each left arm of the X follows the tangent at one of these endpoints and overlaps the O by 1.45 grid units. This keeps the two joins closed in screen and monochrome applications.
- The O and X both use a 9-unit band measured perpendicular to the contour. The compact drawing uses 12 units and preserves the same centreline, opening and tangent geometry. The master has a slight rightward visual extent to offset the weight of the O.
- Use the horizontal lockup for headers, the stacked lockup for narrow placements, and the tagline lockup for an introduction or an About screen. The standalone wordmark is available for typography-led layouts.
- Keep one standard band width (9 grid units, scaled with the artwork) of clear space beyond the visible artwork on every side. Allow the same spacing from text, edges and adjacent marks. Platform icons use dedicated built-in padding and masking geometry.

| Asset | Minimum recommended display size |
| --- | ---: |
| Compact symbol | 16 × 16 px canvas |
| Standard symbol | 32 × 32 px canvas |
| Wordmark | 100 px wide |
| Horizontal lockup | 132 px wide |
| Compact dashboard header | 92 × 24 px |
| Stacked lockup | 110 px wide |
| Tagline lockup | 320 px wide |

## Colour and typography

| Token | Value |
| --- | --- |
| Background | `#09090B` |
| Surface | `#141417` |
| Elevated surface | `#18181B` |
| Border | `#27272A` |
| Primary text | `#FAFAFA` |
| Secondary text | `#A1A1AA` |
| Muted text | `#71717A` |
| Brand accent | `#3B82F6` |

On dark backgrounds, the O and wordmark are near-white and the X is electric blue. On light backgrounds, the O and wordmark are near-black. The X retains the approved blue `#3B82F6` and the tagline uses muted ink `#71717A` on `#FAFAFA`. The neutral dimmed dashboard lockup uses the appropriate tagline ink when paired with a separate disconnected-state message.

Use JetBrains Mono Bold for the wordmark, Medium for functional labels and Regular for supporting text. The SVG masters retain live text. Install the bundled fonts locally for editing those masters. Distribution lockups contain outlined glyphs and can be placed without fonts. The tagline uses sentence case with both periods.

Use the white or black monochrome exports for constrained printing, alpha masks and monochrome interfaces. Place artwork on solid fields with sufficient contrast. Keep the approved colours, geometry and type. Avoid stretching, rotating, reshaping, substituting the font, redrawing the X, outlining or adding glows, gradients or shadows.

## Platform assets

- **Android**. Merge the packaged `res/` directories into the app only after approval. Use `@mipmap/ic_orvex` and `@mipmap/ic_orvex_round` as the application and round icon references. The 108 dp adaptive vectors remain within the centred 66 dp safe zone. API 26 resources use colour layers and API 33 adds the themed monochrome layer. Each needs its matching background and foreground resources. The `preview-density` PNGs are review or handoff renders, outside the resource directories. The regular and round legacy launchers and notification fallback PNGs cover all five densities. Use `@drawable/ic_orvex_notification` as the small status-bar icon. Its solid white foreground on alpha supports OS tinting. Use `@drawable/ic_orvex_splash` with the Android splash theme in icon-without-background mode, on a dark window. It fits within the centred 192 dp circle on its 288 dp canvas. The 512 px store artwork is flat, opaque and square for platform masking.
- **Windows**. Application, executable, shortcut and installer ICOs contain the same nine size-specific frames. The smallest app and tray frames use the reinforced drawing. Choose the light tray set for light shell surfaces and the dark set for dark surfaces. The generic monochrome icon is white. State badges use solid green for connected, a hollow neutral ring for disconnected and an amber triangle for attention. Pair each badge with a corresponding accessible tooltip or text label in a future integration. The mark is moved slightly upward in the status variants to leave room for the badge.
- **Web**. Use the SVG favicon with the ICO fallback. Apple touch and web app icons are fully opaque. Set `purpose: "maskable"` for the separate 192 and 512 px maskable exports. Treat the dashboard assets as drop-in artwork only. Use the dedicated 92 × 24 px header lockup in the 44 px prototype top bar. The compact navigation mark is available where the header wordmark cannot fit. Use the supplied dimmed stacked mark with the existing disconnected-screen message.

Platform references: [Android adaptive icons](https://developer.android.com/develop/ui/compose/system/icon_design_adaptive), [Android splash screens](https://developer.android.com/develop/ui/views/launch/splash-screen/), [PWA maskable icons](https://web.dev/articles/maskable-icon).

## Files and regeneration

Names use lowercase and hyphens, with role, theme, state and pixel size where relevant. Android filenames use lowercase underscores for resource names. `ASSET-MANIFEST.json` indexes every package file except the manifest itself, with SHA-256, byte count and platform details where relevant.

From the `assets/brand` directory, with Python 3.12:

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r tools/requirements.txt
.\.venv\Scripts\python.exe tools/generate.py
.\.venv\Scripts\python.exe tools/verify.py
```

Dependency installation may fetch packages. For an offline setup, supply previously downloaded wheels to pip with `--no-index --find-links`. Generation and verification use the bundled fonts and run offline. Resvg renders each target at its output dimensions and the ICO builder packs pre-rendered size-specific images. Keep the pinned dependency versions for byte-for-byte regeneration in the same environment. To export or compare in a separate location, pass `--output <brand-directory>`. The output is a complete brand directory. For editing, change the relevant SVG master before regenerating distribution assets. To revise the mark across the family, propagate the updated geometry to the lockup masters and the compact variant before building.

Open [the offline gallery](previews/index.html) for the full inventory and a native-pixel comparison. See [LICENSES.md](LICENSES.md) for font notices and artwork provenance.

