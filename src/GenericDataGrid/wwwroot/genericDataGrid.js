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

function applyColumnWidth(root, columnName, width) {
    for (const element of getColumnCells(root, columnName)) {
        element.style.width = width + "px";
        element.style.minWidth = width + "px";
        element.style.maxWidth = width + "px";
    }
}

export function enableColumnResizing(root, dotNetReference) {
    if (!root || resizeHandlers.has(root)) return;

    let activeResize = null;

    const onPointerDown = event => {
        const handle = event.target.closest(".gdg-resize-handle");
        if (!handle || !root.contains(handle) || event.button !== 0) return;

        event.preventDefault();
        event.stopPropagation();

        const header = handle.closest("th");
        const columnName = handle.dataset.columnName;
        if (!header || !columnName) return;

        activeResize = {
            columnName,
            startX: event.clientX,
            startWidth: header.getBoundingClientRect().width,
            min: Math.max(40, Number(handle.dataset.minWidth || 60)),
            max: Math.max(Math.max(40, Number(handle.dataset.minWidth || 60)), Number(handle.dataset.maxWidth || 2147483647)),
            width: header.getBoundingClientRect().width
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
        applyColumnWidth(root, activeResize.columnName, activeResize.width);
        refreshGridLayout(root);
    };

    const onPointerUp = async () => {
        if (!activeResize) return;
        const completed = activeResize;
        activeResize = null;
        document.body.classList.remove("gdg-column-resizing");
        try {
            await dotNetReference.invokeMethodAsync("SetColumnWidth", completed.columnName, completed.width);
        } catch { /* The component may have been disposed during the drag. */ }
    };

    root.addEventListener("pointerdown", onPointerDown);
    document.addEventListener("pointermove", onPointerMove);
    document.addEventListener("pointerup", onPointerUp);
    resizeHandlers.set(root, { onPointerDown, onPointerMove, onPointerUp });
}

export function disableColumnResizing(root) {
    const observer = root && layoutObservers.get(root);
    if (observer) {
        observer.disconnect();
        layoutObservers.delete(root);
    }
    const handlers = root && resizeHandlers.get(root);
    if (!handlers) return;
    root.removeEventListener("pointerdown", handlers.onPointerDown);
    document.removeEventListener("pointermove", handlers.onPointerMove);
    document.removeEventListener("pointerup", handlers.onPointerUp);
    document.body.classList.remove("gdg-column-resizing");
    resizeHandlers.delete(root);
}

export async function autoFitColumns(root, dotNetReference) {
    if (!root || !dotNetReference) return;
    const headers = [...root.querySelectorAll("thead th[data-column-name]")].filter(header => header.querySelector(".gdg-resize-handle"));
    const widths = {};

    for (const header of headers) {
        const name = header.dataset.columnName;
        if (!name) continue;

        const handle = header.querySelector(".gdg-resize-handle");
        const min = Math.max(40, Number(handle?.dataset.minWidth || 60));
        const max = Math.max(min, Number(handle?.dataset.maxWidth || 2147483647));
        const cells = getColumnCells(root, name);
        const contentWidth = Math.max(
            header.scrollWidth,
            ...cells.filter(cell => cell !== header).map(cell => cell.scrollWidth),
            0
        );
        widths[name] = Math.round(Math.min(max, Math.max(min, contentWidth + 28)));
    }

    for (const [name, width] of Object.entries(widths))
        applyColumnWidth(root, name, width);

    try {
        await dotNetReference.invokeMethodAsync("SetColumnWidths", widths);
    } catch { /* The component may have been disposed during auto fit. */ }
    refreshGridLayout(root);
}

const layoutObservers = new WeakMap();

export function refreshGridLayout(root) {
    if (!root) return;

    if (!layoutObservers.has(root) && typeof ResizeObserver !== "undefined") {
        const observer = new ResizeObserver(() => refreshGridLayout(root));
        const container = root.querySelector(".mud-table-container");
        if (container) observer.observe(container);
        const table = root.querySelector(".mud-table-container table");
        if (table) observer.observe(table);
        layoutObservers.set(root, observer);
    }

    requestAnimationFrame(() => {
        const headers = [...root.querySelectorAll("thead th")];
        const startColumns = headers.filter(header => header.classList.contains("gdg-sticky-start"));
        const endColumns = headers.filter(header => header.classList.contains("gdg-sticky-end"));
        root.querySelectorAll(".gdg-index-sticky").forEach(element => {
            element.classList.remove("gdg-index-sticky");
            element.style.removeProperty("--gdg-sticky-offset");
        });
        const indexHeaderIndex = headers.findIndex(header => header.classList.contains("gdg-index-header"));
        let indexWidth = 0;
        if (startColumns.length > 0 && indexHeaderIndex >= 0) {
            headers.slice(0, indexHeaderIndex + 1).forEach((header, index) => {
                header.classList.add("gdg-index-sticky");
                header.style.setProperty("--gdg-sticky-offset", indexWidth + "px");
                const width = header.getBoundingClientRect().width;
                root.querySelectorAll("tbody tr").forEach(row => {
                    const cell = row.children[index];
                    if (cell) {
                        cell.classList.add("gdg-index-sticky");
                        cell.style.setProperty("--gdg-sticky-offset", indexWidth + "px");
                    }
                });
                indexWidth += width;
            });
        }
        const actionWidth = headers.at(-1)?.classList.contains("gdg-row-actions-header")
            ? headers.at(-1).getBoundingClientRect().width : 0;

        let startOffset = indexWidth;
        for (const header of startColumns) {
            setStickyOffset(root, header.dataset.columnName, "start", startOffset);
            startOffset += header.getBoundingClientRect().width;
        }

        let endOffset = actionWidth;
        for (const header of [...endColumns].reverse()) {
            setStickyOffset(root, header.dataset.columnName, "end", endOffset);
            endOffset += header.getBoundingClientRect().width;
        }
    });
}

function setStickyOffset(root, columnName, edge, offset) {
    if (!columnName) return;
    for (const element of getColumnCells(root, columnName))
        element.style.setProperty("--gdg-sticky-offset", offset + "px");
}
