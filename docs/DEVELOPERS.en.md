<!-- © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS -->
# Developer guide: translations

[Русская версия](DEVELOPERS.md) · [Build and releases (Russian)](BUILD.md)

## Layout
| What | Where |
|---|---|
| One dictionary per language | `app/lang/ru-RU.json`, `en-US.json`, `pl-PL.json`, `uk-UA.json` |
| Loading and language choice | `app/Loc.cs` |
| Window labels | `MainWindow.ApplyTexts()` |
| “More → Language” menu | `MainWindow.BuildLanguageMenu()`, filled automatically |
| Dictionary check | `tools/check_lang.py` |

Dictionaries are embedded at build time, so rebuild after editing JSON.

Language order: menu choice → Windows display language → same language, other region (`en-GB` → `en-US`) → `en-US`.
The choice is stored as `lang=` in `%LOCALAPPDATA%\LoopDNS\settings.txt`; empty means “same as Windows”.

A missing key falls back to `en-US`, then to the key itself.

## Add a string
1. Pick a `Section.Name` key, for example `Status.Offline`.
2. Add it to **every** file in `app/lang/`.
3. Use it in code (`using static LoopDNS.Loc;`):

       Status.Text = T("Status.Offline");
       Status.Text = T("Status.Saved", path);   // dictionary: "Saved: {0}"

4. For a fixed window label, give the element an `x:Name` in XAML and set it in `ApplyTexts()`. Do not put literal text in XAML.
5. Run `python tools/check_lang.py`.

Named elements are not reachable inside a `DataTemplate`. Use a `Server` property with `x:Bind` and `Mode=OneWay` (see `StarTip`), otherwise the text will not change with the language.

## Add a language
1. Copy `app/lang/en-US.json` to a language-region code, for example `de-DE.json`.
2. Set `_name` to the language's own name: `Deutsch`.
3. Translate the values, not the keys.
4. Run `python tools/check_lang.py` and build.

No C# changes are needed. The one exception is `launcher/Program.cs`, which has two messages of its own (English is used if you skip it).

## Translation rules
- Keep placeholders such as `{0}`, `{1:0}`, `{0:HH:mm}` with their formats; you may reorder them.
- Use braces only for placeholders.
- `Csv.Header` has eight `;`-separated columns.
- Keep buttons and column headers short: numeric columns are 72–80 wide, the rating column 112.
- Do not translate `DNS`, `DoH`, `IPv4`, product or server names.
- Do not build sentences from fragments; add one key with placeholders.
- Avoid plural-dependent wording: `Servers: {0}`, not `{0} servers`.

## Also keep in mind
- **Country names** come from Windows (ICU); don't add them to the dictionaries.
- **Saved settings** must not depend on language: store codes (`country=DE`), not labels.
- **Numbers and dates** follow the Windows region settings, not the interface language.
- **System texts** (text box context menus, Windows and PowerShell errors) stay in the Windows language.
- **PowerShell scripts:** never insert translated text; an apostrophe would break the command.

## Manual check
Build the app ([BUILD.md](BUILD.md)) and, for each language, look at: the main window wide and narrow, the “More” menu, the row menu, the Info window, the blocking, traffic optimization and system optimization windows, Custom server, the Apply confirmation and My provider.
