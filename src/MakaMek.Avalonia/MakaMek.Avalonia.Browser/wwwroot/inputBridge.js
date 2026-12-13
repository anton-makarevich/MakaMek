// Chromium on Android commits soft-keyboard text as `beforeinput`/`insertText` without a
// `keydown` or composition event. Avalonia's browser backend only turns composition commits
// and single-character keydowns into text input, so those characters never reach the app.
// Re-deliver them through Avalonia's composition path until it moves to the EditContext API.
// See https://github.com/AvaloniaUI/Avalonia/issues/22654 and .../issues/11665.
// Remove this file once MakaMek has an Avalonia release with the EditContext backend
// (https://github.com/AvaloniaUI/Avalonia/pull/21347, tracked in
// https://github.com/anton-makarevich/MakaMek/issues/1951).

const INPUT_ELEMENT_CLASS = "avalonia-input-element";

// A physical keydown and the `insertText` it produces belong to the same interaction and
// arrive in the same task. A commit arriving later is an independent soft-keyboard edit.
const DEDUPE_WINDOW_MS = 1000;

const isAvaloniaInput = (element) =>
    element instanceof Element && element.classList.contains(INPUT_ELEMENT_CLASS);

const isCharacterKey = (event) =>
    event.key?.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey;

export function installInputBridge() {
    // Physical keyboards already type through Avalonia's keydown path; remember the last
    // character key so the matching `insertText` is not inserted a second time.
    let pendingKey = null;

    document.addEventListener("keydown", (event) => {
        if (isAvaloniaInput(event.target) && isCharacterKey(event)) {
            pendingKey = { key: event.key, timestamp: event.timeStamp };
        }
    }, true);

    const clearPendingKey = () => {
        pendingKey = null;
    };

    document.addEventListener("keyup", clearPendingKey, true);
    document.addEventListener("focusout", clearPendingKey, true);

    document.addEventListener("beforeinput", (event) => {
        if (!isAvaloniaInput(event.target) || event.isComposing) return;
        if (event.inputType !== "insertText" || !event.data) return;

        const isDuplicate = pendingKey !== null
            && pendingKey.key === event.data
            && event.timeStamp - pendingKey.timestamp <= DEDUPE_WINDOW_MS;
        pendingKey = null;

        if (isDuplicate) return;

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
