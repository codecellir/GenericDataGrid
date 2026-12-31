export function getItem(key) {
    return window.localStorage.getItem(key);
}

export function setItem(key, value) {
    window.localStorage.setItem(key, value);
}

export function removeItem(key) {
    window.localStorage.removeItem(key);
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
        const isRtl = getComputedStyle(root).direction === "rtl";
        activeResize = {
            columnName,
            cells: getColumnCells(root, columnName),
            startX: event.clientX,
            startWidth,
            isRtl,
            min: Math.max(40, Number(handle.dataset.minWidth || 60)),
            max: Math.max(Math.max(40, Number(handle.dataset.minWidth || 60)), Number(handle.dataset.maxWidth || 2147483647)),
            width: startWidth
        };

        document.body.classList.add("gdg-column-resizing");
        handle.setPointerCapture?.(event.pointerId);
    };

    const onPointerMove = event => {
        if (!activeResize) return;
        const delta = activeResize.isRtl
            ? activeResize.startX - event.clientX
            : event.clientX - activeResize.startX;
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

function buildColumnCellMap(root) {
    const cellsByColumn = new Map();

    for (const element of root.querySelectorAll("[data-column-name]:not(.gdg-resize-handle)")) {
        const name = element.dataset.columnName;
        if (!name) continue;

        let cells = cellsByColumn.get(name);
        if (!cells) {
            cells = [];
            cellsByColumn.set(name, cells);
        }

        cells.push(element);
    }

    return cellsByColumn;
}

function createMeasurementClone(cell, host) {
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
    host.appendChild(clone);
    return clone;
}

export async function autoFitColumns(root, dotNetReference) {
    if (!root || !dotNetReference) return;

    // Read the table DOM once and reuse the grouped cells for every column.
    const headers = [...root.querySelectorAll("thead th[data-column-name]")];
    if (!headers.length) return;

    const cellsByColumn = buildColumnCellMap(root);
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

    const measurementEntries = [];
    const columnLimits = new Map();

    try {
        for (const header of headers) {
            const name = header.dataset.columnName;
            if (!name) continue;

            const isIndexColumn = name === "__gdg_index";
            const handle = header.querySelector(".gdg-resize-handle");
            const min = isIndexColumn ? 40 : handle ? Math.max(40, Number(handle.dataset.minWidth || 60)) : 40;
            const max = isIndexColumn ? 72 : handle ? Math.max(min, Number(handle.dataset.maxWidth || 2147483647)) : 2147483647;
            columnLimits.set(name, { min, max });

            const cells = cellsByColumn.get(name) || [];
            const sourceElements = [header, ...cells.filter(cell => cell !== header)];

            for (const element of sourceElements) {
                measurementEntries.push({
                    columnName: name,
                    clone: createMeasurementClone(element, measurementHost)
                });
            }
        }

        // All clones are inserted before any geometry reads, avoiding a layout
        // flush for every individual cell.
        const measuredWidths = new Map();
        for (const entry of measurementEntries) {
            const clone = entry.clone;
            const width = Math.max(clone.getBoundingClientRect().width, clone.scrollWidth);
            const current = measuredWidths.get(entry.columnName) || 0;
            if (width > current)
                measuredWidths.set(entry.columnName, width);
        }

        const widths = {};
        for (const [name, contentWidth] of measuredWidths) {
            const limits = columnLimits.get(name);
            if (!limits) continue;
            widths[name] = Math.round(Math.min(
                limits.max,
                Math.max(limits.min, contentWidth + 8)
            ));
        }

        for (const [name, width] of Object.entries(widths))
            applyColumnWidth(cellsByColumn.get(name) || [], width);

        await dotNetReference.invokeMethodAsync("SetColumnWidths", widths);
    } catch (error) {
        console.error("Unable to auto-fit grid columns.", error);
    } finally {
        measurementHost.remove();
    }
}
