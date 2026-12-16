try {
    await import('./signin.js');   // without it there is no sign-in form: say so below
    const { dotnet } = await import('./_framework/dotnet.js');
    const runtime = await dotnet.withDiagnosticTracing(false).create();
    await runtime.runMain(runtime.getConfig().mainAssemblyName, [globalThis.location.href]);
} catch (error) {
    console.error(error);
    const text = document.getElementById('start-text');
    if (text) text.textContent = 'Olympus could not start. Check your internet connection, then reload this page. If it still does not start, use a newer browser or ask your physicist.';
}
