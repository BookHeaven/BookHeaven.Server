let Reference = { DotNet: null };
let resizeObserver = null;
let resizeTimeout = null;

const fullscreenChangeHandler = () => {
    if (!Reference.DotNet) return;
    const isFullscreen = document.fullscreenElement !== null;
    Reference.DotNet.invokeMethodAsync('OnFullscreenChanged', isFullscreen);
};

// Checks whether an image is far outside the visible viewport (taking into account
// any transform applied to the chapter, like the horizontal spread translation).
const isImageOffscreen = (image) => {
    const rect = image.getBoundingClientRect();
    const viewportWidth = window.innerWidth || document.documentElement.clientWidth;
    const viewportHeight = window.innerHeight || document.documentElement.clientHeight;
    // Preload roughly one viewport around the visible area so the next spreads are ready.
    const margin = Math.max(viewportWidth, viewportHeight);
    return rect.right < -margin || rect.left > viewportWidth + margin
        || rect.bottom < -margin || rect.top > viewportHeight + margin;
};

const waitForImagesToLoad = async (element = document.querySelector(".viewer")) => {
    const images = Array.from(element.querySelectorAll('img, svg image'));
    if (!images.length) {
        await new Promise((resolve) => requestAnimationFrame(() => resolve()));
        return;
    }

    await Promise.all(images.map(async (image) => {
        if (image.tagName.toLowerCase() === 'image') {
            // <image> dentro de SVG no dispara eventos load/error, se espera a través de una Image temporal
            const src = image.getAttribute('href') || image.getAttributeNS('http://www.w3.org/1999/xlink', 'href');
            if (!src) return;

            const temp = new Image();
            await new Promise((resolve) => {
                temp.onload = temp.onerror = () => resolve();
                temp.src = src;
            });
            return;
        }

        const isLazy = 'loading' in image && image.loading === 'lazy';
        // Comic chapters contain every page at once: never block waiting for lazy
        // images that are far offscreen, they load when the reader reaches them.
        if (isLazy && !image.complete && isImageOffscreen(image)) return;
        if (isLazy) {
            image.loading = 'eager';
        }

        const src = image.currentSrc || image.src;
        if (!src) return;

        if (image.complete) {
            if (image.naturalWidth > 0 || typeof image.decode !== 'function') return;
            await image.decode().catch(() => {});
            return;
        }

        if (typeof image.decode === 'function') {
            await image.decode().catch(() => {});
            return;
        }

        await new Promise((resolve) => {
            const onDone = () => {
                image.removeEventListener('load', onDone);
                image.removeEventListener('error', onDone);
                resolve();
            };

            image.addEventListener('load', onDone, { once: true });
            image.addEventListener('error', onDone, { once: true });
        });
    }));

    await new Promise((resolve) => requestAnimationFrame(() => resolve()));
};

const keyDownHandler = (e) => {
    if (e.repeat) return;
    Reference.DotNet.invokeMethodAsync('OnKeyDown', e.key);
}

const notifyDebounced = (delay = 200) => {
    if (!Reference.DotNet) return;
    if (resizeTimeout) clearTimeout(resizeTimeout);
    resizeTimeout = setTimeout(() => {
        try {
            Reference.DotNet.invokeMethodAsync('OnViewportChanged');
        } catch (err) {
            // ignore invocation errors
        }
        resizeTimeout = null;
    }, delay);
}

export function Initialize(dotnet) {
    Reference.DotNet = dotnet;

    window.addEventListener('keydown', keyDownHandler);
    window.addEventListener('resize', notifyDebounced);
    window.addEventListener('orientationchange', notifyDebounced);
    document.addEventListener('fullscreenchange', fullscreenChangeHandler);

    const viewer = document.querySelector("#viewer");
    if (viewer && typeof ResizeObserver !== 'undefined') {
        resizeObserver = new ResizeObserver(() => notifyDebounced());
        resizeObserver.observe(viewer);
    }
}

export async function EnterFullscreen() {
    if (document.fullscreenElement) return;
    try {
        await document.documentElement.requestFullscreen();
    } catch (err) {
        // Fullscreen may be rejected (e.g. no user gesture); ignore
    }
}

export async function ExitFullscreen() {
    if (!document.fullscreenElement) return;
    try {
        await document.exitFullscreen();
    } catch (err) {
        // ignore
    }
}

export function GetReaderContext() {
    let viewportWidth = document.documentElement.clientWidth;
    let viewportHeight = document.documentElement.clientHeight;
    let mainChapter = document.querySelector('.chapter.current');
    let pageHeight = mainChapter.offsetHeight;
    let computedChapter = getComputedStyle(mainChapter);
    let pageWidth = parseFloat(computedChapter.getPropertyValue("column-width"));

    let engine;
    if (navigator.userAgentData) engine = "blink"; // Chromium-only API (Chrome 85+)
    else if (navigator.vendor === "Apple Computer, Inc.") engine = "blink"; // WebKit ≈ Blink
    else engine = "gecko"; // Firefox, Zen, Waterfox, LibreWolf, Tor, ...

    let columnCount = parseInt(computedChapter.getPropertyValue("--column-count"), 10) || 1;

    return {
        viewportWidth,
        viewportHeight,
        pageWidth,
        pageHeight,
        engine,
        columnCount,
    };
}

export async function WaitForAssetsToLoad() {
    if (document.fonts && document.fonts.ready) {
        await document.fonts.ready;
    }
    let mainChapter = document.querySelector('.chapter.current');
    if (!mainChapter) {
        throw new Error('The current chapter element was not found.');
    }

    await waitForImagesToLoad(mainChapter);
}

export function Dispose() {
    if (document.fullscreenElement) {
        document.exitFullscreen().catch(() => {});
    }
    window.removeEventListener('keydown', keyDownHandler);
    window.removeEventListener('resize', notifyDebounced);
    window.removeEventListener('orientationchange', notifyDebounced);
    document.removeEventListener('fullscreenchange', fullscreenChangeHandler);
    if (resizeObserver) {
        resizeObserver.disconnect();
        resizeObserver = null;
    }
    if (resizeTimeout) {
        clearTimeout(resizeTimeout);
        resizeTimeout = null;
    }
}