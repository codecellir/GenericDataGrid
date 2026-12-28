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
