# Development guide

[ORVEX](../README.md) · [Installation](custom/INSTALL.md) · [Architecture](custom/ARCHITECTURE.md)

## Development

Use the .NET 10 SDK for the agent, JDK 17 and Android SDK Platform 35 for Android builds, and Python 3 plus
Node.js 22 for the browser tooling. The Gradle wrapper downloads Gradle automatically.

Run the commands from the repository root unless a working directory is shown.

### Local preview

```sh
python tools/demo-server.py
```

The server stays running in this terminal. Open <http://127.0.0.1:8790/panel/> or
<http://127.0.0.1:8790/settings/>. Use a second terminal for other commands.

### Checks

```sh
python tools/check-release.py
dotnet test agent/ORVEX.Agent.Tests
```

Browser tests need Node.js 22 and Chromium:

```sh
cd tools/ui-tests
npm ci
npx playwright install chromium
npx playwright test
```

On Linux CI, use `npx playwright install --with-deps chromium`. Playwright starts its own demo on port 8781.

### Build and run

To build the Windows package (see the [installation guide](custom/INSTALL.md)):

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-orvex-package.ps1 -OutDir $env:TEMP\orvex
```

To build only the Android app with API compatibility lint:

```powershell
cd android
.\gradlew.bat lintDebug assembleDebug
```

Run the Windows agent from the repository root:

```powershell
dotnet run --project agent/ORVEX.Agent -f net10.0-windows10.0.19041.0
```


### Demo data

The demo server needs only Python. It serves the panel and the settings page with made-up data
([`tools/pages/demo.js`](../tools/pages/demo.js)) straight from the sources, so a reload shows your changes.

### Source layout

The panel is plain ES modules: [`main.js`](../android/app/src/main/assets/www/main.js) (core, pages, navigation, data
from the agent) and the widgets in [`widgets/`](../android/app/src/main/assets/www/widgets). A widget is a
`{ needs, create(box, ctx) → { update(kind) } }` entry in the `W` registry, plus its styles in `style.css` and its catalogue entry
(name, size, options) in [`widgets.json`](../agent/ORVEX.Agent/widgets.json), which drives the settings editor.
Templates live in [`templates.json`](../agent/ORVEX.Agent/templates.json).

### Orientation layout compatibility

Pages keep one widget collection. Each widget's top-level `x/y/w/h` is its landscape position and `upright`
optionally stores its portrait position. A page's `upright: true` enables its custom portrait layout when at least one
widget has an upright position. `landscapeHidden: true` leaves a widget off landscape. Both layouts share widget
options and shortcut IDs.

There is no one-time rewrite. An existing page without the new visibility flag retains its previous landscape and automatic
portrait arrangements, including when the device is locked to portrait or follows its display. Older custom
portrait layouts keep their places. Both layouts travel through page and settings import/export and backups.
Missing or invalid values leave the existing layout rules in effect. Older apps ignore `landscapeHidden` and can
show an upright-only widget on both screens. The editor keeps a free landscape position at the widget's saved size
when possible, falling back to the top-left corner when no spot fits.

### Isolated agent runs

To check a development agent beside an installed one, run it with an isolated settings file and port, for example
`ORVEX.exe --config "D:\test folder\config.json" --port 18765`. Settings and browser checks use
`http://127.0.0.1:18765/`; restarts preserve these arguments. The ordinary port remains 8765. Set `deviceSerial`
explicitly in the test settings (an unmatched serial disables USB attachment) and turn off automatic updates.
USB clients still use phone port 8765; do not assign the same phone to two agents at once.

### Release signing

The owner creates the key once with `tools\new-android-release-key.ps1` and builds the signed APK with
`tools\build-android-release.ps1`. Without a key, a release build stays unsigned; it is never signed with the debug key.

### Names that must stay ORVEX

`python tools/check-identity.py` fails on any mention of the original project outside the places listed in
[custom/IDENTITY.md](custom/IDENTITY.md).

## Translations

The Android panel and desktop editor load the same `assets/www/i18n.js` and
`locale-*.js` dictionaries. Use `t()` for interface keys, `tc()` for widget,
template, and editor captions, and `tp()` for panel labels indexed by their
English text. Preserve placeholders, HTML tags, paths, and protocol identifiers.
Widget positions are measured from the left in both left-to-right and right-to-left interfaces.

Each locale also has Android pairing strings in `res/values-*/strings.xml`, a
Windows `TrayStrings.<culture>.resx`. After adding a
language to `i18n.js`, run `python tools/sync-locales.py` to update the two
platform lists. Add the locale's dictionary to the panel
and editor script lists. Run `python tools/check-release.py` and the Playwright
localization tests after changing a locale.
