// Keeps the page still when a phone's keyboard opens. Avalonia types through one hidden text field over its canvas: browsers zoom or scroll to
// that field, and a word the keyboard is still composing is lost when another control is pressed.

const host = document.getElementById('out');
const view = globalThis.visualViewport;

/** The app and the sign-in form fill what the keyboard leaves free. Safari does not resize the page for its keyboard, so this does. */
function fit() {
    if (view.scale > 1.01) return;   // the person zoomed in
    document.documentElement.style.setProperty('--height', `${view.height}px`);
    if (scrollX || scrollY) scrollTo(0, 0);
}

if (view) {
    view.addEventListener('resize', fit);
    view.addEventListener('scroll', fit);
    fit();
}

let composing = false;
host.addEventListener('compositionstart', () => composing = true, true);
host.addEventListener('compositionend', () => composing = false, true);
host.addEventListener('pointerdown', () => {
    const field = document.activeElement;
    if (!composing || !host.contains(field)) return;
    field.blur();    // ends the composition, so the word is in the box before the press moves the focus
    field.focus({ preventScroll: true });
}, true);
