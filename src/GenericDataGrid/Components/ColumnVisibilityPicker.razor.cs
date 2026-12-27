using GenericDataGrid.Models;
using Microsoft.AspNetCore.Components;

namespace GenericDataGrid.Components;

public partial class ColumnVisibilityPicker<TItem>
{
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter] public HashSet<string> VisibleColumns { get; set; } = [];
    [Parameter] public EventCallback<HashSet<string>> VisibleColumnsChanged { get; set; }

    private IEnumerable<GridColumn<TItem>> HideableColumns => Columns.Where(c => c.Hideable);
    private int SelectedCount => Columns.Count(IsVisible);
    private bool AllSelected => !HideableColumns.Any() || HideableColumns.All(c => VisibleColumns.Contains(c.ColumnName));

    private bool IsVisible(GridColumn<TItem> column) =>
        !column.Hideable || VisibleColumns.Contains(column.ColumnName);

    private async Task OnSelectAllChanged(bool isSelected)
    {
        var updated = new HashSet<string>(
            Columns.Where(c => !c.Hideable || isSelected || VisibleColumns.Contains(c.ColumnName))
                .Where(c => !c.Hideable || isSelected)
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
