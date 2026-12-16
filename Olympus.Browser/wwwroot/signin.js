// The sign-in form (BrowserSignIn.cs has the other side): real text and password fields, so a phone's keyboard stays open, the page does not
// zoom, and the browser can fill in a saved password.

const form = document.getElementById('sign-in');
const field = name => form.elements.namedItem(name);
const show = (id, text) => {
    const element = document.getElementById(id);
    element.textContent = text;
    element.hidden = !text;
};

/** Calls submit(username, password, new password + line end + its repeat), back() and input() (any key or touch on the form). */
export function listen(submit, back, input) {
    form.addEventListener('submit', event => {
        event.preventDefault();
        input();   // first: when the idle time is over it empties the boxes
        submit(field('username').value, field('password').value, field('new-password').value + '\n' + field('repeat-password').value);
    });
    document.getElementById('sign-in-back').addEventListener('click', () => {
        setPassword('');
        back();
    });
    for (const type of ['input', 'keydown', 'pointerdown']) form.addEventListener(type, () => input());
}

export function render(title, description, notice, problem, button, busy, needsNewPassword) {
    const opens = form.hidden, changes = field('password').closest('div').hidden !== needsNewPassword;
    form.hidden = false;
    show('sign-in-title', title);
    show('sign-in-description', description);
    show('sign-in-notice', notice);
    show('sign-in-problem', problem);
    const go = document.getElementById('sign-in-go');
    go.textContent = button;
    go.disabled = busy;
    document.getElementById('sign-in-back').hidden = !needsNewPassword;
    document.getElementById('sign-in-back').disabled = busy;
    for (const name of ['username', 'password']) field(name).closest('div').hidden = needsNewPassword;
    for (const name of ['new-password', 'repeat-password']) field(name).closest('div').hidden = !needsNewPassword;
    for (const input of form.querySelectorAll('input')) input.readOnly = busy;   // not disabled: that would close a phone's keyboard
    // A computer can type at once; on a phone a focus here would open the keyboard over the form.
    if ((opens || changes) && matchMedia('(pointer: fine)').matches) field(needsNewPassword ? 'new-password' : 'username').focus();
}

export function hide() {
    if (form.hidden) return;
    form.hidden = true;
    document.getElementById('out').focus({ preventScroll: true });   // keys go to the app from here on
}

export function clear() {
    form.reset();
}

/** Empties the boxes for a new password, and puts password (or nothing) into the first step's box. */
export function setPassword(password) {
    for (const input of form.querySelectorAll('input[type=password]')) input.value = '';
    field('password').value = password;
}
