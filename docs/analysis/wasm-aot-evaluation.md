# WASM AOT compilation evaluation

**Date:** 2026-12-21
**Issues:** #2088 (WASM weapon-attack performance, follow-up to #2080/#2085)

## Verdict

Enabling .NET 11 Mono WebAssembly AOT (`RunAOTCompilation=true`) with no project or source
changes removes nearly all of the perceived weapon-attack lag in a local browser test, but it
roughly doubles the managed app payload and more than quadruples the native WebAssembly
module (compressed). Whether the tradeoff is acceptable depends on the production host: only
Brotli-capable hosting gets the 17.24 MB total; the GitHub Pages deployment currently serving
the "Play in Browser" link only delivers gzip, which would make the AOT build ~25.33 MB.

No project file change was made for this experiment; the property was passed on the command
line. The publish output was compared against the existing Release interpreter publish of
the same checkout.

## Experiment command

```bash
dotnet publish src/MakaMek.Avalonia/MakaMek.Avalonia.Browser/MakaMek.Avalonia.Browser.csproj \
  -c Release --self-contained true -p:RunAOTCompilation=true -o artifacts/wasm-aot
```

Environment: Windows 11, AMD Ryzen 7 7800X3D, .NET SDK 11.0.101, .NET runtime 11.0.1,
`wasm-tools` 11.0.100 (AOT cross compiler 11.0.0). The publish AOT-compiled all 110 bundled
assemblies and completed in **6m16s** (vs. the existing interpreter publish). No AOT errors
occurred; SkiaSharp 4.151.2, HarfBuzzSharp 14.2.1.200 and Avalonia 12.2.2 compiled cleanly.

With .NET 11 defaults this uses `AOTMode=LLVMOnlyInterp` (hybrid AOT with interpreter
fallback), `WasmStripILAfterAOT=true` (IL bodies of AOT-compiled methods are zero-filled in
place) and `WasmDedup=true`.

## Payload size results

Both outputs contain 131 assets (389 files including precompressed `.br`/`.gz` siblings).
Transfer sizes apply Brotli/gzip to assets that have the corresponding sibling, otherwise
serve the raw file.

| Metric | Baseline (interpreter) | AOT | Change |
|---|---:|---:|---:|
| Uncompressed raw assets | 31.43 MB | **79.76 MB** | 2.54× (+48.33 MB) |
| Brotli transfer | 9.52 MB | **17.24 MB** | 1.81× (+7.72 MB) |
| Gzip transfer | 12.34 MB | **25.33 MB** | 2.05× (+12.99 MB) |

Breakdown of the two main contributors:

| Payload | Baseline | AOT | Note |
|---|---:|---:|---|
| `dotnet.native.*.wasm` raw | 9.35 MB | 57.65 MB | all AOT code is linked here |
| `dotnet.native.*.wasm` Brotli | 2.60 MB | 11.21 MB | +8.61 MB |
| Managed `.wasm` assemblies raw (109 files) | 17.84 MB | 17.84 MB | WebCIL envelopes keep their size; stripped IL is zero-filled |
| Managed `.wasm` assemblies Brotli | 5.56 MB | 4.67 MB | −0.89 MB; zero runs compress well |

A real browser fetches only the active ICU dataset (`icudt_EFIGS.dat` for English) rather
than all three ICU files. Excluding the two unused ICU datasets, the first-visit Brotli
transfer is approximately **9.05 MB baseline → 16.76 MB AOT** (+7.71 MB, ~1.85×).

The `appsettings`/runtime files and root assets are bytes-identical in size; the whole delta is
AOT code moving from managed IL into `dotnet.native.wasm`.

### Practical download-time impact

Extra first-visit download for the AOT build:

| Connection | Brotli (+7.72 MB, Cloudflare Pages) | Gzip (+12.99 MB, GitHub Pages) |
|---|---:|---:|
| 50 Mbps (fast Wi-Fi / 5G) | ~1.2 s | ~2.1 s |
| 20 Mbps (good 4G) | ~3.1 s | ~5.2 s |
| 10 Mbps (weak 4G) | ~6.2 s | ~10.4 s |
| 5 Mbps | ~12.4 s | ~20.8 s |
| 2 Mbps | ~30.9 s | ~52.0 s |

On top of transfer, the browser must compile and instantiate a 57.65 MB wasm module on cold
load and keep it in memory. That startup/memory cost was not measured on mobile hardware and
remains the main unknown before enabling this by default.

## Production host encoding check

The publish output contains `.br` and `.gz` siblings, but a host only serves them if it
negotiates the matching encoding. Checked against the live deployments of the current build
(which established each host's behavior; the AOT totals above assume the same handling of the
AOT output):

- **GitHub Pages** (`https://play-early.makamek.nl/`, the current "Play in Browser" target via
  `anton-makarevich.github.io` redirect): `Server: GitHub.com`, `Cache-Control: max-age=600`.
  - `Accept-Encoding: br` alone returns the full ~9.8 MB raw wasm with **no**
    `Content-Encoding`.
  - `Accept-Encoding: gzip` returns `Content-Encoding: gzip`.
  - The `.br` sibling exists at the URL but is served as `application/octet-stream` and is not
    content-negotiated.
  - A real browser sending `Accept-Encoding: gzip, deflate, br, zstd` receives **gzip**, so
    this host would deliver the **25.33 MB** AOT build.
- **Cloudflare Pages** (`https://makamek.pages.dev/`, tag release deployment):
  - Negotiates `Content-Encoding: br` for Brotli-capable clients (falls back to gzip).
  - Sends `Cache-Control: public, max-age=0, must-revalidate`.
  - This is the only current deployment path that realizes the **17.24 MB** Brotli AOT size.
  - Rejects files over 25 MiB on upload, so the raw AOT native module cannot be
    published through Wrangler; the release workflow serves it from R2 instead
    (see Outcome).

## Runtime observation

In a local browser test of the AOT build against the baseline build, the user reported the
weapon-attack lag as "almost no lagging at all" (qualitative observation; no frame trace was
captured for this experiment). Localhost serving is uncompressed, so this observation reflects
runtime CPU improvement only.

AOT speeds up interpreted C# work on the single WASM thread (LOS, highlight region building,
string/FormattedText label work, LINQ). It does **not** reduce managed allocation volume or GC
pressure, nor native Skia draw calls, so the #2088 render/alloc optimizations remain valuable
and complementary.

## Relevant .NET 11 findings

- **Hybrid Mono AOT** (`RunAOTCompilation=true`) is the applicable lever and works out of the
  box with the `wasm-tools` workload in the repository SDK. It requires `Release` and
  `PublishTrimmed=true` (both already true).
- **`WasmEnableExceptionHandling` / `WasmEnableSIMD`** default to `true` in the .NET 11
  BrowserWasm SDK; SIMD is already enabled in the baseline, so no extra gain there.
- **`WasmStripILAfterAOT` and `WasmDedup`** default to `true` on .NET 11; no extra properties
  are needed to get the measured result.
- **Profile-guided AOT** (`WasmAotProfilePath`) compiles only hot methods from a recorded
  profile and is the most promising size-reduction lever if the full AOT delta is too large.
  It requires a profile recording currently, and there are open .NET 11 generic-sharing
  runtime issues around profile-guided AOT (e.g. dotnet/runtime#138806) to validate against.
- **CoreCLR on WASM** (`UseMonoRuntime=false`) is experimental, interpreter-only in .NET 11,
  and has no AOT compiler; not an option yet.
- **NativeAOT** improvements in .NET 11 (faster interface dispatch) do not apply to Mono WASM
  AOT; browser apps use the Mono runtime.
- **`WasmEnableThreads`** is a runtime option requiring COOP/COEP headers and is orthogonal
  to compile-time AOT; GitHub Pages cannot set custom headers, Cloudflare Pages could via
  `_headers`.
- **`InvariantGlobalization`** would remove ICU data (~2.7 MB raw) but breaks localization;
  `WasmSingleFileBundle` reduces requests with no meaningful byte savings.

## Trimming context

The Browser project uses `TrimMode=partial` with a whole-assembly root for
`Sanet.MakaMek.Core` and `TrimmerRoots.xml` preserving `System.Text.Json` and
`System.Reactive`. Because preserved IL cannot be trimmed away, AOT compiles those assemblies
in full and the inflated native module includes code that trimming might otherwise remove.
Tightening trimming is a larger task (reflection-based JSON/config/DI paths produce trim
warnings), so it was deliberately left unchanged for this no-code experiment.

## Outcome

AOT is now enabled by default for `Release` publishes of the Browser project (opt out with
`-p:RunAOTCompilation=false`) after the caching follow-up did not yield a comparable runtime
improvement and AOT proved to be the effective lever for the weapon-attack lag.

Remaining follow-ups before or after rollout:

1. **Choose the delivery host / encoding.** 17.24 MB only works on Brotli-capable hosting
   (Cloudflare Pages release already does this). On GitHub Pages the AOT build becomes
   25.33 MB; either move the primary Play link to Cloudflare Pages or accept/fix that.
   **Implemented:** Cloudflare Pages hosts the shell and assets under its 25 MiB per-file
   limit, while the raw `dotnet.native.*.wasm` is uploaded to the `makamek-wasm` R2 bucket
   at `wasm.makamek.nl` (custom domain, `application/wasm` compressed by Cloudflare,
   immutable caching). The release deploy generates `wasm-assets.js` so `main.js` resolves
   the `dotnetwasm` boot resource through `withResourceLoader` to
   `https://wasm.makamek.nl/v<version>/_framework/<name>`. GitHub Pages still serves the
   build same-origin (gzip-only, 25.33 MB) unless it also adopts the R2 config.
2. **Test cold start on real mobile hardware/network.** Measure first-frame time, wasm
   compile/instantiate time and memory for the 57.65 MB native module, not just localhost.
3. **Reduce the native payload if needed.** Evaluate profile-guided AOT
   (`WasmAotProfilePath`), selective interpret-only exclusions for non-render-loop assemblies
   (SignalR/Relay/HTTP/Bots), and long-lived cache headers for content-hashed `_framework`
   assets (Cloudflare `_headers`; GitHub Pages does not support custom headers).
4. **Keep #2088's render/label optimizations in scope.** AOT is complementary; allocations
   and native draw counts are unchanged.
