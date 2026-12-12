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
| ShadUI in the browser | Card, CardTitle, CardDescription, Badge, Button, TextBox all render; no trim or load errors |
| Edge, WebGL on | Renders |
| Edge, `--disable-webgl --disable-3d-apis` | WebGL1 and WebGL2 are unavailable (probed); page still renders through Software2D |

Rendering order in `Program.cs`: WebGL2, WebGL1, Software2D.
