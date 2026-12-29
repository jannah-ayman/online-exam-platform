// Runs in <head> before first paint: applies the saved theme, or the system one
(function () {
    let saved = null;
    try { saved = localStorage.getItem('iti_theme'); } catch { }
    const dark = saved ? saved === 'dark' : window.matchMedia('(prefers-color-scheme: dark)').matches;
    document.documentElement.setAttribute('data-theme', dark ? 'dark' : 'light');
})();
