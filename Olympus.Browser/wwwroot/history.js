// The browser's Back button steps back in the app (BrowserHistory.cs). Avalonia 12.2 has a Back event but never connects it in a browser.
// Each step in the app has one history entry on top of the page's own, numbered from 1, so Back on the first page leaves as it should.

let at = history.state?.olympusDepth ?? 0;   // a reloaded page starts at the entry it was on, with an app that has no steps
let wanted = 0;
let moving = false;

function settle() {
    if (moving) return;
    while (at < wanted) history.pushState({ olympusDepth: ++at }, '');
    if (at > wanted) {
        moving = true;
        history.go(wanted - at);   // ends in a popstate
    }
}

/** The app is now this many steps from its first page. */
export function setDepth(depth) {
    wanted = depth;
    settle();
}

/** Calls back() for each step the person goes back. */
export function listen(back) {
    addEventListener('popstate', event => {
        const from = at;
        at = event.state?.olympusDepth ?? 0;
        if (!moving) {
            moving = true;   // each back() sets a new depth; only the last one counts
            for (let step = at; step < from; step++) back();
        }
        moving = false;
        settle();   // also undoes the browser's Forward: the app has no page to go forward to
    });
    settle();
}
