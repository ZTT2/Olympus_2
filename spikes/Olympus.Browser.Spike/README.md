# Olympus browser spike (Avalonia WebAssembly)

A throwaway spike. It checks that an Avalonia 12.1.1 + ShadUI 0.2.4 client page runs in the browser.
It is not part of `Olympus_2.sln`, and `Olympus_2.csproj` excludes `spikes/**`.

## Build

```powershell
dotnet publish spikes\Olympus.Browser.Spike\Olympus.Browser.Spike.csproj -c Release -o C:\Dev\spike-publish
```

Needs the `wasm-tools` workload. Serve `C:\Dev\spike-publish\wwwroot` with any static server that sends the `.br` files with `Content-Encoding: br`.

## Results (2026-12-12)

| Check | Result |
|---|---|
| Release publish (trimmed, full trim mode, compression) | Builds, 0 warnings |
| `wwwroot` raw files | 16.5 MB (50 files) |
| `wwwroot` brotli files | 4.4 MB; one page load sent about 4.3 MB |
| Largest brotli files | `dotnet.native.wasm` 2.0 MB, Inter font 0.46 MB, CoreLib 0.45 MB, Avalonia.Base 0.44 MB |
| ShadUI in the browser | Card, CardTitle, CardDescription, Badge, Button, TextBox, ListBox all render; no trim or load errors |
| Edge, WebGL on | Renders |
| Edge, `--disable-webgl --disable-3d-apis` | WebGL1 and WebGL2 are unavailable (probed); page still renders through Software2D |

Rendering order in `Program.cs`: WebGL2, WebGL1, Software2D.

## Live data: the client read endpoints

The page signs in to a local sync service and shows the client's sites (`GET /client/dashboard`), its units
(`GET /client/units`) and the picked unit with its tests (`GET /client/units/{uid}`). It sends the browser's local date as
`?today=yyyy-MM-dd`, so due states follow the client's day. The wire types are in `Olympus.Sync.Contracts`. To run it:

1. Start an empty local service (a spike data folder, never a real one):

   ```powershell
   $env:Sync__DataFolder='C:\Dev\sync-demo-data'; $env:Sync__SetupSecret='spike-setup-secret-0123456789-abcdef'; $env:Sync__BrowserOrigins__0='http://127.0.0.1:5080'; dotnet run --project Olympus.SyncService --urls http://127.0.0.1:5090
   ```

2. Seed it: `dotnet run --file spikes/SeedDemo/SeedDemo.cs -- http://127.0.0.1:5090 spike-setup-secret-0123456789-abcdef`.
3. Serve the publish folder on `http://127.0.0.1:5080`, sign in as `client` / `democlientpass`.

A browser has no local database to encrypt. Since the browser sign-in decision, `Sync:RequireEncryptedInstallations` is off
by default, so the browser can sign in with no extra setting.
