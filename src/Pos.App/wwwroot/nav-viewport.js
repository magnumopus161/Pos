// Tells the /functions launcher when the window becomes wide enough (>= 768px) that the desktop
// sidebar is the navigation model. One listener per page instance; dispose() removes it.
export function watchWide(dotnet) {
    const query = window.matchMedia('(min-width: 768px)');
    // A late event after the component was disposed rejects; that is expected and must stay silent.
    const notify = () => { if (query.matches) dotnet.invokeMethodAsync('OnWide').catch(() => { }); };
    query.addEventListener('change', notify);
    notify(); // opened directly on a wide window
    return {
        dispose() { query.removeEventListener('change', notify); }
    };
}
