// Popups (lists, menus) placed in the right spot under CSS zoom (owner run of 22 Nov 2026, points 2.4 and 4).
//
// The Mac app zooms each page with CSS zoom on <html> (BlazorZoom.cs). Floating UI measures the trigger
// with getBoundingClientRect, which already includes that zoom, and TrBlazeUI then writes the result as
// left/top/width inside the zoomed page, where the browser applies the zoom a second time. At 1.5 a list
// opened at 1.5 times its place: the Provider list on Add model began at the window's bottom edge and
// "Venice", its last entry, was never on screen; the user menu opened half outside the window.
//
// TrBlazeUI uses window.FloatingUIDOM when a page provides it. This sets it to the bundled Floating UI
// (js/vendor, loaded just before this file) with every position and size divided by the page's zoom.
// At zoom 1 nothing changes.
(function () {
    var objFloating = window.FloatingUIDOM;
    if (!objFloating || objFloating.trZoomAware) {
        return;
    }

    function pageZoom() {
        var dblZoom = parseFloat(window.getComputedStyle(document.documentElement).zoom);
        return dblZoom > 0 && isFinite(dblZoom) ? dblZoom : 1;
    }

    function scaled(aRect, aZoom) {
        return { x: aRect.x / aZoom, y: aRect.y / aZoom, width: aRect.width / aZoom, height: aRect.height / aZoom };
    }

    var objAware = Object.assign({}, objFloating);

    objAware.computePosition = function (aReference, aFloating, aOptions) {
        return objFloating.computePosition(aReference, aFloating, aOptions).then(function (aResult) {
            var dblZoom = pageZoom();
            if (dblZoom === 1) {
                return aResult;
            }

            // Floating UI's flip compares the zoomed sizes with the unzoomed window, so a list that does
            // not fit below its trigger is not moved above it. Decide here, in window pixels: below when it
            // fits, else above when that fits, else below with a height that ends inside the window.
            var dblY = aResult.y;
            var objRef = aReference.getBoundingClientRect ? aReference.getBoundingClientRect() : null;
            var objBox = aFloating.getBoundingClientRect();
            var dblWindow = window.innerHeight;
            var dblGap = 8 * dblZoom;
            var strPlacement = aResult.placement;
            if (objRef && objBox.height > 0 && /^bottom/.test(strPlacement) && objRef.bottom + dblGap + objBox.height > dblWindow) {
                if (objRef.top - dblGap - objBox.height >= 0) {
                    // Move by the distance between "just below" and "just above" the trigger.
                    dblY = aResult.y - (objRef.height + dblGap * 2 + objBox.height);
                    strPlacement = strPlacement.replace(/^bottom/, 'top');
                } else {
                    aFloating.style.maxHeight = ((dblWindow - objRef.bottom - dblGap * 2) / dblZoom) + 'px';
                    aFloating.style.overflowY = 'auto';
                }
            }

            // The same mismatch stops Floating UI's shift from keeping a popup inside the window sideways
            // (the user menu at the top right ended 31 px past the edge at 1.5): keep it in, in window pixels.
            var dblX = aResult.x;
            var dblScrollX = aResult.strategy === 'fixed' ? 0 : window.scrollX;
            // The window's own width in window pixels (the Mac web view reports clientWidth already zoomed).
            var dblWidth = window.innerWidth;
            if (objBox.width > 0) {
                if (dblX - dblScrollX + objBox.width > dblWidth - dblGap) {
                    dblX = dblWidth - dblGap - objBox.width + dblScrollX;
                }

                if (dblX - dblScrollX < dblGap) {
                    dblX = dblGap + dblScrollX;
                }
            }

            return Object.assign({}, aResult, { x: dblX / dblZoom, y: dblY / dblZoom, placement: strPlacement });
        });
    };

    objAware.size = function (aOptions) {
        var objOptions = aOptions || {};
        var fnApply = objOptions.apply;
        if (!fnApply) {
            return objFloating.size(objOptions);
        }

        return objFloating.size(Object.assign({}, objOptions, {
            apply: function (aArgs) {
                var dblZoom = pageZoom();
                if (dblZoom === 1) {
                    return fnApply(aArgs);
                }

                return fnApply(Object.assign({}, aArgs, {
                    availableWidth: aArgs.availableWidth / dblZoom,
                    availableHeight: aArgs.availableHeight / dblZoom,
                    rects: { reference: scaled(aArgs.rects.reference, dblZoom), floating: scaled(aArgs.rects.floating, dblZoom) }
                }));
            }
        }));
    };

    objAware.trZoomAware = true;
    window.FloatingUIDOM = objAware;

    // TrBlazeUI's match-trigger-width.js sets a list's width from the trigger's zoomed width with
    // !important; bring any such width back to the trigger's own width.
    var objWidthWatch = new MutationObserver(function (aChanges) {
        var dblZoom = pageZoom();
        if (dblZoom === 1) {
            return;
        }

        aChanges.forEach(function (aChange) {
            var objElement = aChange.target;
            if (!(objElement instanceof HTMLElement) || objElement.dataset.trWidthFixed === objElement.style.width) {
                return;
            }

            var objTriggerId = objElement.getAttribute('aria-labelledby');
            var objTrigger = objTriggerId ? document.getElementById(objTriggerId) : null;
            if (!objTrigger || objElement.style.getPropertyPriority('width') !== 'important') {
                return;
            }

            var strWidth = (objTrigger.getBoundingClientRect().width / dblZoom) + 'px';
            if (objElement.style.width !== strWidth) {
                objElement.style.setProperty('width', strWidth, 'important');
            }

            objElement.dataset.trWidthFixed = objElement.style.width;
        });
    });

    function watch() {
        objWidthWatch.observe(document.body, { subtree: true, attributes: true, attributeFilter: ['style'] });
    }

    if (document.body) {
        watch();
    } else {
        document.addEventListener('DOMContentLoaded', watch);
    }
})();
