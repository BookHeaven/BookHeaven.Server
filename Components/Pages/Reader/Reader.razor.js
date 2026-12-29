import {
    HasTextSelection,
    ConsumeSelectionCancellation,
    GetSelectedText
} from '../../../_content/BookHeaven.Core/Components/Reader/Selection/ReaderSelection.razor.js';

let Reference = { DotNet: null };
let resizeObserver = null;
let resizeTimeout = null;
let hadSelectionOnMouseDown = false;
let pendingCopy = null;

const copySelectionHandler = event => {
    if (!event.target.closest?.('.reader-copy-action')) return;
    const text = GetSelectedText();
    if (!text) return;

    try {
        const operation = navigator.clipboard?.writeText
            ? navigator.clipboard.writeText(text)
            : copyTextWithDocument(text);
        pendingCopy = {
            text,
            result: Promise.resolve(operation).then(() => null, error => String(error))
        };
    } catch (error) {
        pendingCopy = { text, result: Promise.resolve(String(error)) };
    }
};

function copyTextWithDocument(text) {
    const input = document.createElement('textarea');
    input.value = text;
    input.style.position = 'fixed';
    input.style.opacity = '0';
    document.body.append(input);
    try {
        input.select();
        if (!document.execCommand('copy')) throw new Error('Clipboard copy was rejected.');
    } finally {
        input.remove();
    }
}

const readerMouseDownHandler = event => {
    hadSelectionOnMouseDown = !!event.target.closest?.('#viewer') && HasTextSelection();
};

const readerClickHandler = event => {
    const viewer = event.target.closest?.('#viewer');
    if (!viewer) return;
    const shouldSuppressNavigation = event.detail > 0 && hadSelectionOnMouseDown;
    hadSelectionOnMouseDown = false;
    if (shouldSuppressNavigation || ConsumeSelectionCancellation() || HasTextSelection()) return;
    const bounds = viewer.getBoundingClientRect();
    Reference.DotNet?.invokeMethodAsync('OnNavigationTap', event.clientX >= bounds.left + bounds.width / 2);
};

const fullscreenChangeHandler = () => {
    if (!Reference.DotNet) return;
    const isFullscreen = document.fullscreenElement !== null;
    Reference.DotNet.invokeMethodAsync('OnFullscreenChanged', isFullscreen);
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
    document.addEventListener('mousedown', readerMouseDownHandler, true);
    document.addEventListener('click', copySelectionHandler, true);
    document.addEventListener('click', readerClickHandler);

    const viewer = document.querySelector("#viewer");
    if (viewer && typeof ResizeObserver !== 'undefined') {
        resizeObserver = new ResizeObserver(() => notifyDebounced());
        resizeObserver.observe(viewer);
    }
}

export async function CopyText(text) {
    if (pendingCopy?.text === text) {
        const copy = pendingCopy;
        pendingCopy = null;
        const error = await copy.result;
        if (error) throw new Error(error);
        return;
    }

    if (navigator.clipboard?.writeText) await navigator.clipboard.writeText(text);
    else copyTextWithDocument(text);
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

export function Dispose() {
    if (document.fullscreenElement) {
        document.exitFullscreen().catch(() => {});
    }
    window.removeEventListener('keydown', keyDownHandler);
    window.removeEventListener('resize', notifyDebounced);
    window.removeEventListener('orientationchange', notifyDebounced);
    document.removeEventListener('fullscreenchange', fullscreenChangeHandler);
    document.removeEventListener('mousedown', readerMouseDownHandler, true);
    document.removeEventListener('click', copySelectionHandler, true);
    document.removeEventListener('click', readerClickHandler);
    pendingCopy = null;
    if (resizeObserver) {
        resizeObserver.disconnect();
        resizeObserver = null;
    }
    if (resizeTimeout) {
        clearTimeout(resizeTimeout);
        resizeTimeout = null;
    }
}