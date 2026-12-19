# Olympus browser client

The client pages in a web browser (architecture.md D341, D363): Dashboard, Units, one unit with its tests, and Messages.
An Avalonia 12 WebAssembly app with the desktop app's look, from the shared library `Olympus.Look`. The sync service serves it at `/app/`.

It reads only the `/client/…` endpoints, so an account sees here what it could pull, and nothing more.

## Where things are

| Path | Holds |
|---|---|
| `Services/` | `ClientSession` (the tokens, in memory only), `ClientApi` (the calls), `IdleSignOut`, the sentences for failures |
| `ViewModels/` | `ShellViewModel` (navigation, Back, sign-out) and one view model per page on `PageViewModel` (loading, empty and problem states) |
| `Views/`, `Styles/Browser.axaml` | One view per page; every width rule is at the end of `Browser.axaml` (`Compact` under 1000 px, `Narrow` under 700 px, `Short` under 520 px of height) |
| `SharedLook.props` | The links to `Assets/Logos` and the icons |
| `BrowserIcons.cs`, `Assets/Icons.txt` | The icons: .NET has no Brotli in a browser, so Lucide.Avalonia cannot unpack its own |
| `BrowserSignIn.cs`, `wwwroot/signin.js` | The sign-in form, which is HTML over the canvas |
| `wwwroot/keyboard.js` | The page under a phone's keyboard |
| `BrowserHistory.cs`, `wwwroot/history.js` | The browser's Back button |
| `BrowserRoomSensors.cs`, `wwwroot/room.js` | The experimental Room View's compass and WebXR check (B3.35) |

## Rules

- Tokens never go to `localStorage`, `sessionStorage` or a cookie. A reload of the page signs out.
- `?api=<address>` names another service only when the page and that service are both on this computer (`ServiceAddress`).
- The publish is fully trimmed: JSON types go in `WireJson`, bindings stay compiled, no reflection.
- Colours, text roles, panels, pills and buttons come from `Olympus.Look`; change them there, for both apps. A new icon needs its line in
  `Assets/Icons.txt`: `BrowserIconTests` fails with the missing one.
- The browser may offer to save the password, as on any website; on a shared computer the answer should be no.
- A password is typed in an HTML field, never in an Avalonia box: phones close the keyboard or zoom there.
- A type selector is exact: write `:is(UserControl).Narrow`, not `UserControl.Narrow`, for the width classes.

## Tests

`Tests/Olympus.Browser.Tests` compiles these sources for `net10.0` and runs the pages on headless Avalonia, and the session against
the real service in-process. For pictures of every page at four widths, dark and light:

```powershell
$env:OLYMPUS_UI_SHOTS='C:\Dev\browser-shots'; dotnet test Tests\Olympus.Browser.Tests --filter "FullyQualifiedName~Every_page_fits"
```

## Run it on this computer

The publish needs the `wasm-tools` workload (`dotnet workload install wasm-tools`); a plain build does not.

1. Publish:

   ```powershell
   dotnet publish Olympus.Browser\Olympus.Browser.csproj -c Release -o C:\Dev\olympus-browser
   ```

2. Start a local service with an empty data folder, never a real one:

   ```powershell
   $env:Sync__DataFolder='C:\Dev\sync-demo-data'; $env:Sync__SetupSecret='local-setup-secret-0123456789-abcdef'; $env:Sync__BrowserAppFolder='C:\Dev\olympus-browser\wwwroot'; dotnet run --project Olympus.SyncService --urls http://127.0.0.1:5090
   ```

3. In a second window, put demonstration data in it:

   ```powershell
   dotnet run --file tools/SeedDemo/SeedDemo.cs -- http://127.0.0.1:5090 local-setup-secret-0123456789-abcdef
   ```

4. Open `http://127.0.0.1:5090/app/`. Sign in as `client` / `democlientpass`, or as `newclient` / `temporarypass` for the new-password step.

## Size

Release publish of 2026-12-15: 17.4 MB raw, 4.8 MB brotli (what a first visit downloads). The largest file is `dotnet.native.wasm`, 2.0 MB.

## Known limits

- After sign-in the page is one canvas: screen readers do not see its boxes, and text put in as a whole (dictation) does not arrive.
  Keyboards that compose text, as Android's do, work.
- A reply can be sent; a new conversation cannot be started yet.
