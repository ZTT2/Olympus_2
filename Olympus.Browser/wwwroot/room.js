// The Room View's sensors (BrowserRoomSensors.cs, B3.35, experimental).

/** True when this browser offers WebXR immersive AR (Chrome on Android with ARCore, for example). */
export async function arSupported() {
    try {
        return !!(navigator.xr && await navigator.xr.isSessionSupported('immersive-ar'));
    } catch {
        return false;
    }
}

let listener = null;
let lastEmit = 0;

/** The screen's turn from its natural orientation, in degrees (landscape: 90 or 270). */
function screenAngle() {
    const angle = screen.orientation?.angle ?? window.orientation ?? 0;
    return ((angle % 360) + 360) % 360;
}

/** Tilt-compensated compass heading from the device's alpha, beta and gamma (W3C DeviceOrientation, "compass heading" example). */
function headingFrom(alpha, beta, gamma) {
    const d = Math.PI / 180;
    const x = beta * d, y = gamma * d, z = alpha * d;
    const cX = Math.cos(x), cY = Math.cos(y), cZ = Math.cos(z);
    const sX = Math.sin(x), sY = Math.sin(y), sZ = Math.sin(z);
    const vx = -cZ * sY - sZ * sX * cY;
    const vy = -sZ * sY + cZ * sX * cY;
    let h = Math.atan(vx / vy);
    if (vy < 0) h += Math.PI;
    else if (vx < 0) h += 2 * Math.PI;
    return h / d;
}

function listen(heading) {
    stopHeading();
    return new Promise(resolve => {
        let seen = false;
        listener = event => {
            let degrees = null;
            if (typeof event.webkitCompassHeading === 'number') degrees = event.webkitCompassHeading;   // iOS: already tilt-compensated
            else if (event.absolute && event.alpha !== null && event.beta !== null && event.gamma !== null)
                degrees = headingFrom(event.alpha, event.beta, event.gamma);
            if (degrees === null || Number.isNaN(degrees)) return;
            if (!seen) {
                seen = true;
                resolve('on');
            }
            const now = performance.now();
            if (now - lastEmit < 100) return;   // about 10 a second
            lastEmit = now;
            heading(((degrees + screenAngle()) % 360 + 360) % 360);
        };
        addEventListener('deviceorientationabsolute', listener);
        addEventListener('deviceorientation', listener);
        setTimeout(() => { if (!seen) resolve('none'); }, 2000);
    });
}

/**
 * Asks for the compass and starts it. Called straight from the tap on Use Compass: iOS asks for permission only inside a tap.
 * Resolves 'on', 'denied' or 'none' (no compass).
 */
export function requestHeading(heading) {
    if (typeof DeviceOrientationEvent === 'undefined') return Promise.resolve('none');
    let ask;
    try {
        ask = typeof DeviceOrientationEvent.requestPermission === 'function' ? DeviceOrientationEvent.requestPermission() : Promise.resolve('granted');
    } catch {
        return Promise.resolve('denied');
    }
    return ask.then(state => state === 'granted' ? listen(heading) : 'denied', () => 'denied');
}

/** Stops the compass (the Room View closed). */
export function stopHeading() {
    if (!listener) return;
    removeEventListener('deviceorientationabsolute', listener);
    removeEventListener('deviceorientation', listener);
    listener = null;
}
