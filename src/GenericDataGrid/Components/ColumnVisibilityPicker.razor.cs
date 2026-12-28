using GenericDataGrid.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace GenericDataGrid.Components;

public partial class ColumnVisibilityPicker<TItem> : IAsyncDisposable
{
    private const string JavaScriptModulePath = "./_content/GenericDataGrid/genericDataGrid.js";
    [Inject] private IJSRuntime JS { get; set; } = default!;
    private ElementReference _pickerRoot;
    private IJSObjectReference? _jsModule;
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter] public HashSet<string> VisibleColumns { get; set; } = [];
    [Parameter] public EventCallback<HashSet<string>> VisibleColumnsChanged { get; set; }
    [Parameter] public EventCallback<List<string>> ColumnOrderChanged { get; set; }

    private bool _isOpen;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;

        try
        {
            _jsModule = await JS.InvokeAsync<IJSObjectReference>("import", JavaScriptModulePath);
            await _jsModule.InvokeVoidAsync("enableColumnDragDrop", _pickerRoot);
        }
        catch (InvalidOperationException)
        {
            // JS interop is unavailable during prerendering.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_jsModule is null) return;

        try
        {
            await _jsModule.InvokeVoidAsync("disableColumnDragDrop", _pickerRoot);
            await _jsModule.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The Blazor circuit is already disconnected.
        }
    }

    private string _columnSearch = string.Empty;
    private string? _draggedColumnName;
    private string? _dragOverColumnName;

    private IEnumerable<GridColumn<TItem>> HideableColumns => Columns.Where(c => c.Hideable);

    private IEnumerable<GridColumn<TItem>> FilteredColumns =>
        string.IsNullOrWhiteSpace(_columnSearch)
            ? Columns
            : Columns.Where(c => c.Title.Contains(_columnSearch.Trim(), StringComparison.CurrentCultureIgnoreCase)
                                 || c.ColumnName.Contains(_columnSearch.Trim(), StringComparison.OrdinalIgnoreCase));

    private void ColumnSearchChanged(string? value) => _columnSearch = value ?? string.Empty;

    private string GetColumnItemClass(GridColumn<TItem> column)
    {
        var classes = new List<string> { "column-picker-item" };
        if (_draggedColumnName == column.ColumnName) classes.Add("column-picker-item-dragging");
        if (_dragOverColumnName == column.ColumnName) classes.Add("column-picker-item-drag-over");
        return string.Join(" ", classes);
    }

    private void StartColumnDrag(GridColumn<TItem> column)
    {
        if (column.Reorderable) _draggedColumnName = column.ColumnName;
    }

    private void SetDragOver(GridColumn<TItem> column)
    {
        if (_draggedColumnName is not null && column.Reorderable)
            _dragOverColumnName = column.ColumnName;
    }

    private void ClearDragOver(GridColumn<TItem> column)
    {
        if (_dragOverColumnName == column.ColumnName) _dragOverColumnName = null;
    }

    private async Task DropColumn(GridColumn<TItem> targetColumn)
    {
        var sourceName = _draggedColumnName;
        EndColumnDrag();

        if (sourceName is null || !targetColumn.Reorderable || sourceName == targetColumn.ColumnName)
            return;

        var movable = Columns.Where(x => x.Reorderable).Select(x => x.ColumnName).ToList();
        var sourceIndex = movable.FindIndex(x => x == sourceName);
        var targetIndex = movable.FindIndex(x => x == targetColumn.ColumnName);
        if (sourceIndex < 0 || targetIndex < 0) return;

        var moved = movable[sourceIndex];
        movable.RemoveAt(sourceIndex);
        movable.Insert(targetIndex, moved);

        var position = 0;
        var order = Columns.Select(x => x.Reorderable ? movable[position++] : x.ColumnName).ToList();
        await ColumnOrderChanged.InvokeAsync(order);
    }

    private void EndColumnDrag()
    {
        _draggedColumnName = null;
        _dragOverColumnName = null;
    }

    private int GetColumnIndex(GridColumn<TItem> column)
    {
        for (var i = 0; i < Columns.Count; i++)
        {
            if (ReferenceEquals(Columns[i], column))
                return i;
        }

        return -1;
    }

    private void TogglePicker() => _isOpen = !_isOpen;

    private void ClosePicker() => _isOpen = false;

    private void HandlePickerKeyDown(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
            ClosePicker();
    }
    private int SelectedCount => Columns.Count(IsVisible);
    private bool AllSelected => !HideableColumns.Any() || HideableColumns.All(c => VisibleColumns.Contains(c.ColumnName));

    private bool IsVisible(GridColumn<TItem> column) =>
        !column.Hideable || VisibleColumns.Contains(column.ColumnName);

    private bool CanMoveUp(int index) =>
        Columns.Take(index).Any(c => c.Reorderable);

    private bool CanMoveDown(int index) =>
        Columns.Skip(index + 1).Any(c => c.Reorderable);

    private async Task MoveColumn(int index, int direction)
    {
        var movableIndexes = Enumerable.Range(0, Columns.Count)
            .Where(i => Columns[i].Reorderable)
            .ToList();
        var position = movableIndexes.IndexOf(index);
        var targetPosition = position + direction;

        if (position < 0 || targetPosition < 0 || targetPosition >= movableIndexes.Count)
            return;

        var order = Columns.Select(c => c.ColumnName).ToList();
        var targetIndex = movableIndexes[targetPosition];
        (order[index], order[targetIndex]) = (order[targetIndex], order[index]);

        await ColumnOrderChanged.InvokeAsync(order);
    }

    private async Task OnSelectAllChanged(bool isSelected)
    {
        var updated = new HashSet<string>(
            Columns.Where(c => !c.Hideable || isSelected)
                .Select(c => c.ColumnName),
            StringComparer.OrdinalIgnoreCase);

        await VisibleColumnsChanged.InvokeAsync(updated);
    }

    private async Task OnColumnCheckedChanged(string columnName, bool value)
    {
        var updated = new HashSet<string>(VisibleColumns, StringComparer.OrdinalIgnoreCase);
        var column = Columns.FirstOrDefault(c =>
            string.Equals(c.ColumnName, columnName, StringComparison.OrdinalIgnoreCase));

        if (column is null || !column.Hideable)
            return;

        if (value) updated.Add(columnName);
        else updated.Remove(columnName);

        foreach (var fixedColumn in Columns.Where(c => !c.Hideable))
            updated.Add(fixedColumn.ColumnName);

        await VisibleColumnsChanged.InvokeAsync(updated);
    }
}
