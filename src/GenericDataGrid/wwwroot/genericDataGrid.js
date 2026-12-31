export function getItem(key) {
    return window.localStorage.getItem(key);
}

export function setItem(key, value) {
    window.localStorage.setItem(key, value);
}

export function downloadFile(fileName, contentType, base64Data) {
    const binary = atob(base64Data);
    const bytes = new Uint8Array(binary.length);

    for (let index = 0; index < binary.length; index++) {
        bytes[index] = binary.charCodeAt(index);
    }

    const blob = new Blob([bytes], { type: contentType });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");

    anchor.href = url;
    anchor.download = fileName;
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();

    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export async function downloadStream(fileName, contentType, streamReference) {
    const bytes = await streamReference.arrayBuffer();
    const blob = new Blob([bytes], { type: contentType });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");

    anchor.href = url;
    anchor.download = fileName;
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();

    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}


const fullscreenHandlers = new WeakMap();

export async function toggleFullscreen(root, dotNetReference) {
    if (!root) return;
    try {
        if (document.fullscreenElement === root)
            await document.exitFullscreen();
        else if (!document.fullscreenElement)
            await root.requestFullscreen();
        else {
            await document.exitFullscreen();
            await root.requestFullscreen();
        }
    } catch (error) {
        console.error("Unable to toggle grid fullscreen mode.", error);
    }
}

export function enableFullscreenListener(root, dotNetReference) {
    if (!root || fullscreenHandlers.has(root)) return;
    const handler = () => {
        if (!root.isConnected) return;
        dotNetReference?.invokeMethodAsync("OnFullscreenChanged", document.fullscreenElement === root)
            .catch(() => { /* The component may have been disposed. */ });
    };
    document.addEventListener("fullscreenchange", handler);
    fullscreenHandlers.set(root, handler);
}

export function disableFullscreenListener(root) {
    const handler = root && fullscreenHandlers.get(root);
    if (!handler) return;
    document.removeEventListener("fullscreenchange", handler);
    fullscreenHandlers.delete(root);
}

const columnDragHandlers = new WeakMap();

export function enableColumnDragDrop(root) {
    if (!root || columnDragHandlers.has(root)) return;

    const onDragStart = event => {
        const row = event.target.closest('[data-column-name][draggable="true"]');
        if (!row || !root.contains(row) || !event.dataTransfer) return;

        event.dataTransfer.effectAllowed = "move";
        event.dataTransfer.setData("text/plain", row.dataset.columnName || "column");
    };

    root.addEventListener("dragstart", onDragStart);
    columnDragHandlers.set(root, onDragStart);
}

export function disableColumnDragDrop(root) {
    const handler = root && columnDragHandlers.get(root);
    if (!handler) return;

    root.removeEventListener("dragstart", handler);
    columnDragHandlers.delete(root);
}


const resizeHandlers = new WeakMap();

function getColumnCells(root, columnName) {
    return [...root.querySelectorAll("[data-column-name]:not(.gdg-resize-handle)")]
        .filter(element => element.dataset.columnName === columnName);
}

function applyColumnWidth(elements, width) {
    for (const element of elements) {
        element.style.width = width + "px";
        element.style.minWidth = width + "px";
        element.style.maxWidth = width + "px";
    }
}

export function enableColumnResizing(root, dotNetReference) {
    if (!root || resizeHandlers.has(root)) return;

    let activeResize = null;
    let resizeFrame = 0;

    const applyPendingResize = () => {
        resizeFrame = 0;
        if (activeResize)
            applyColumnWidth(activeResize.cells, activeResize.width);
    };

    const onPointerDown = event => {
        const handle = event.target.closest(".gdg-resize-handle");
        if (!handle || !root.contains(handle) || event.button !== 0) return;

        event.preventDefault();
        event.stopPropagation();

        const header = handle.closest("th");
        const columnName = handle.dataset.columnName;
        if (!header || !columnName) return;

        const startWidth = header.getBoundingClientRect().width;
        activeResize = {
            columnName,
            cells: getColumnCells(root, columnName),
            startX: event.clientX,
            startWidth,
            min: Math.max(40, Number(handle.dataset.minWidth || 60)),
            max: Math.max(Math.max(40, Number(handle.dataset.minWidth || 60)), Number(handle.dataset.maxWidth || 2147483647)),
            width: startWidth
        };

        document.body.classList.add("gdg-column-resizing");
        handle.setPointerCapture?.(event.pointerId);
    };

    const onPointerMove = event => {
        if (!activeResize) return;
        const isRtl = getComputedStyle(root).direction === "rtl";
        const delta = isRtl ? activeResize.startX - event.clientX : event.clientX - activeResize.startX;
        activeResize.width = Math.round(Math.min(activeResize.max,
            Math.max(activeResize.min, activeResize.startWidth + delta)));

        if (!resizeFrame)
            resizeFrame = requestAnimationFrame(applyPendingResize);
    };

    const onPointerUp = async () => {
        if (!activeResize) return;
        const completed = activeResize;
        activeResize = null;

        if (resizeFrame) {
            cancelAnimationFrame(resizeFrame);
            resizeFrame = 0;
        }

        // Apply the final pointer position even when the last animation frame was pending.
        applyColumnWidth(completed.cells, completed.width);
        document.body.classList.remove("gdg-column-resizing");
        try {
            await dotNetReference.invokeMethodAsync("SetColumnWidth", completed.columnName, completed.width);
        } catch { /* The component may have been disposed during the drag. */ }
    };

    root.addEventListener("pointerdown", onPointerDown);
    document.addEventListener("pointermove", onPointerMove);
    document.addEventListener("pointerup", onPointerUp);
    resizeHandlers.set(root, {
        onPointerDown,
        onPointerMove,
        onPointerUp,
        cancelPendingFrame: () => {
            if (resizeFrame) cancelAnimationFrame(resizeFrame);
            resizeFrame = 0;
        }
    });
}

export function disableColumnResizing(root) {
    const handlers = root && resizeHandlers.get(root);
    if (!handlers) return;
    root.removeEventListener("pointerdown", handlers.onPointerDown);
    document.removeEventListener("pointermove", handlers.onPointerMove);
    document.removeEventListener("pointerup", handlers.onPointerUp);
    document.body.classList.remove("gdg-column-resizing");
    handlers.cancelPendingFrame();
    resizeHandlers.delete(root);
}

export async function autoFitColumns(root, dotNetReference) {
    if (!root || !dotNetReference) return;

    // Auto-fit every data column; Resizable only controls manual drag resizing.
    const headers = [...root.querySelectorAll("thead th[data-column-name]")];
    if (!headers.length) return;

    const measurementHost = document.createElement("div");
    measurementHost.style.cssText = [
        "position:fixed",
        "left:-100000px",
        "top:0",
        "visibility:hidden",
        "pointer-events:none",
        "width:max-content",
        "height:auto",
        "overflow:visible"
    ].join(";");
    document.body.appendChild(measurementHost);

    const measureIntrinsicWidth = cell => {
        const clone = cell.cloneNode(true);
        clone.querySelectorAll(".gdg-resize-handle").forEach(handle => handle.remove());
        clone.style.setProperty("display", "inline-block", "important");
        clone.style.setProperty("position", "static", "important");
        clone.style.setProperty("box-sizing", "border-box", "important");
        clone.style.setProperty("width", "max-content", "important");
        clone.style.setProperty("min-width", "0", "important");
        clone.style.setProperty("max-width", "none", "important");
        clone.style.setProperty("white-space", "nowrap", "important");
        clone.style.setProperty("overflow", "visible", "important");
        measurementHost.appendChild(clone);
        const width = Math.max(clone.getBoundingClientRect().width, clone.scrollWidth);
        clone.remove();
        return width;
    };

    const widths = {};
    try {
        for (const header of headers) {
            const name = header.dataset.columnName;
            if (!name) continue;

            const isIndexColumn = name === "__gdg_index";
            const handle = header.querySelector(".gdg-resize-handle");
            const min = isIndexColumn ? 40 : handle ? Math.max(40, Number(handle.dataset.minWidth || 60)) : 40;
            const max = isIndexColumn ? 72 : handle ? Math.max(min, Number(handle.dataset.maxWidth || 2147483647)) : 2147483647;
            const cells = getColumnCells(root, name);
            const contentWidth = Math.max(
                0,
                measureIntrinsicWidth(header),
                ...cells.filter(cell => cell !== header).map(measureIntrinsicWidth)
            );

            // Keep only a small allowance for the resize grip; cell padding
            // is already included in the measured border-box width.
            widths[name] = Math.round(Math.min(max, Math.max(min, contentWidth + 8)));
        }
    } finally {
        measurementHost.remove();
    }

    for (const [name, width] of Object.entries(widths))
        applyColumnWidth(getColumnCells(root, name), width);

    try {
        await dotNetReference.invokeMethodAsync("SetColumnWidths", widths);
    } catch { /* The component may have been disposed during auto fit. */ }
}

