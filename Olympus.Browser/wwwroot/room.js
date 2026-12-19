// The Room View's sensors (BrowserRoomSensors.cs, B3.35, experimental).

/** True when this browser offers WebXR immersive AR (Chrome on Android with ARCore, for example). */
export async function arSupported() {
    try {
        return !!(navigator.xr && await navigator.xr.isSessionSupported('immersive-ar'));
    } catch {
        return false;
    }
}

/**
 * Calls heading(degrees from north, clockwise) as the phone turns. iOS asks the person first (it needs a tap, which opened the page).
 * False when there is no compass.
 */
export async function startHeading(heading) {
    if (typeof DeviceOrientationEvent === 'undefined') return false;
    try {
        if (typeof DeviceOrientationEvent.requestPermission === 'function' && await DeviceOrientationEvent.requestPermission() !== 'granted') return false;
    } catch {
        return false;
    }
    let seen = false;
    const onTurn = event => {
        let degrees = null;
        if (typeof event.webkitCompassHeading === 'number') degrees = event.webkitCompassHeading;          // iOS: true heading
        else if (event.absolute && typeof event.alpha === 'number') degrees = (360 - event.alpha) % 360;   // Android: alpha counts anticlockwise
        if (degrees === null) return;
        seen = true;
        heading(degrees);
    };
    addEventListener('deviceorientationabsolute', onTurn);
    addEventListener('deviceorientation', onTurn);
    await new Promise(resolve => setTimeout(resolve, 1500));
    return seen;
}
