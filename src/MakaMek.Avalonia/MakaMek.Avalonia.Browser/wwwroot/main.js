import { installInputBridge } from "./inputBridge.js";
import { setProgress, setStatus, showError } from "./splash.js";
import { wasmBaseUrl } from "./wasm-assets.js";

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

installInputBridge();

try {
    const { dotnet } = await import('./_framework/dotnet.js');

    const dotnetRuntime = await dotnet
        .withDiagnosticTracing(false)
        .withApplicationArgumentsFromQuery()
        .withResourceLoader((type, name, defaultUrl) =>
            type === "dotnetwasm" &&
            wasmBaseUrl &&
            name.startsWith("dotnet.native.") &&
            name.endsWith(".wasm")
                ? new URL(`_framework/${name}`, wasmBaseUrl).href
                : defaultUrl)
        .withModuleConfig({
            onDownloadResourceProgress: (loaded, total) => {
                setProgress(loaded, total);
                if (total > 0) {
                    setStatus(`Downloading application (${loaded} of ${total} files)…`);
                }
            }
        })
        .create();

    const config = dotnetRuntime.getConfig();
    setProgress(100, 100);
    setStatus("Starting MakaMek…");
    try {
        // runMain replaces the arguments configured by withApplicationArgumentsFromQuery,
        // so pass those through after the app URL and the viewport width.
        const queryArguments = config.applicationArguments ?? [];
        await dotnetRuntime.runMain(config.mainAssemblyName, [
            globalThis.location.href,
            `--viewport-width=${window.innerWidth}`,
            ...queryArguments
        ]);
    } catch (error) {
        console.error(error);
        showError("Failed to Start MakaMek. Try reloading the page.", "Reload", "./");
    }
} catch (error) {
    console.error(error);
    showError("Failed to load MakaMek. Check your connection and reload the page.", "Reload", "./");
}
