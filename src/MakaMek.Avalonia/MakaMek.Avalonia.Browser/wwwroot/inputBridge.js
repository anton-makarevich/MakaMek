// Chromium on Android commits soft-keyboard text as `beforeinput`/`insertText` without a
// `keydown` or composition event. Avalonia's browser backend only turns composition commits
// and single-character keydowns into text input, so those characters never reach the app.
// Re-deliver them through Avalonia's composition path until it moves to the EditContext API.
// See https://github.com/AvaloniaUI/Avalonia/issues/22654 and .../issues/11665.
// Remove this file once MakaMek has an Avalonia release with the EditContext backend
// (https://github.com/AvaloniaUI/Avalonia/pull/21347, tracked in
// https://github.com/anton-makarevich/MakaMek/issues/1951).

const INPUT_ELEMENT_CLASS = "avalonia-input-element";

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
            pendingKey = event.key;
        }
    }, true);

    document.addEventListener("keyup", (event) => {
        if (isAvaloniaInput(event.target)) {
            pendingKey = null;
        }
    }, true);

    document.addEventListener("beforeinput", (event) => {
        if (!isAvaloniaInput(event.target) || event.isComposing) return;
        if (event.inputType !== "insertText" || !event.data) return;

        if (pendingKey === event.data) {
            pendingKey = null;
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
