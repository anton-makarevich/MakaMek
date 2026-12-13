// Chromium on Android commits soft-keyboard text as `beforeinput`/`insertText` without a
// `keydown` or composition event. Avalonia's browser backend only turns composition commits
// and single-character keydowns into text input, so those characters never reach the app.
// Re-deliver them through Avalonia's composition path until it moves to the EditContext API.
// Android only: desktop and iOS keyboards deliver characters through the keydown or
// composition paths, so they must keep their existing input behaviour.
// See https://github.com/AvaloniaUI/Avalonia/issues/22654 and
// https://github.com/AvaloniaUI/Avalonia/issues/11665.
// Remove this file once MakaMek has an Avalonia release with the EditContext backend
// (https://github.com/AvaloniaUI/Avalonia/pull/21347, tracked in
// https://github.com/anton-makarevich/MakaMek/issues/1951).

const INPUT_ELEMENT_CLASS = "avalonia-input-element";

// `beforeinput` is the keydown's default action, so its commit arrives before keyup. The
// window only bounds a marker whose release was lost.
const DEDUPE_WINDOW_MS = 1000;

const isAndroid = () =>
    globalThis.navigator?.userAgentData?.platform === "Android"
    || /Android/i.test(globalThis.navigator?.userAgent ?? "");

const isAvaloniaInput = (element) =>
    element instanceof Element && element.classList.contains(INPUT_ELEMENT_CLASS);

const isCharacterKey = (event) =>
    event.key?.length === 1 && !event.isComposing
    && !event.ctrlKey && !event.metaKey && !event.altKey;

export function installInputBridge() {
    if (!isAndroid()) return;

    // Physical keyboards already type through Avalonia's keydown path; remember the last
    // character key so the matching `insertText` is not inserted a second time.
    let pendingKey = null;

    const clearPendingKey = () => {
        pendingKey = null;
    };

    document.addEventListener("keydown", (event) => {
        if (isAvaloniaInput(event.target) && isCharacterKey(event)) {
            pendingKey = { key: event.key, timestamp: event.timeStamp };
        }
    }, true);

    document.addEventListener("keyup", clearPendingKey, true);
    document.addEventListener("focusout", clearPendingKey, true);
    document.addEventListener("compositionstart", clearPendingKey, true);
    document.addEventListener("compositionend", clearPendingKey, true);
    document.addEventListener("visibilitychange", clearPendingKey, true);
    window.addEventListener("blur", clearPendingKey);

    document.addEventListener("beforeinput", (event) => {
        if (!isAvaloniaInput(event.target)) return;

        const pending = pendingKey;
        pendingKey = null;

        if (event.isComposing) return;
        if (event.inputType !== "insertText" || !event.data) return;

        if (pending !== null
            && pending.key === event.data
            && event.timeStamp - pending.timestamp <= DEDUPE_WINDOW_MS) {
            return;
        }

        if (event.cancelable) {
            event.preventDefault();
        }

        event.target.dispatchEvent(new CompositionEvent("compositionend", {
            data: event.data,
            bubbles: true,
            cancelable: true
        }));
    }, true);
}
