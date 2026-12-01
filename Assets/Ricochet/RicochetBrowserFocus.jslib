mergeInto(LibraryManager.library, {
    $RicochetPage: { installed: false, interrupted: false },

    RicochetWatchPage__deps: ['$RicochetPage'],
    RicochetWatchPage: function () {
        if (RicochetPage.installed) return;
        RicochetPage.installed = true;
        window.addEventListener('blur', function () { RicochetPage.interrupted = true; });
        document.addEventListener('visibilitychange', function () {
            if (document.hidden) RicochetPage.interrupted = true;
        });
        if (Module.canvas) Module.canvas.style.touchAction = 'none';
    },

    RicochetPageStatus__deps: ['$RicochetPage'],
    RicochetPageStatus: function () {
        var interrupted = RicochetPage.interrupted;
        RicochetPage.interrupted = false;
        return interrupted || document.hidden || !document.hasFocus() ? 1 : 0;
    }
});
