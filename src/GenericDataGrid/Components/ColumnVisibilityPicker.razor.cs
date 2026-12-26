using GenericDataGrid.Models;
using Microsoft.AspNetCore.Components;

namespace GenericDataGrid.Components;

public partial class ColumnVisibilityPicker<TItem>
{
    [Parameter, EditorRequired] public IReadOnlyList<GridColumn<TItem>> Columns { get; set; } = [];
    [Parameter] public HashSet<string> VisibleColumns { get; set; } = [];
    [Parameter] public EventCallback<HashSet<string>> VisibleColumnsChanged { get; set; }

    private async Task Toggle(string columnName, bool isVisible)
    {
        var updated = new HashSet<string>(VisibleColumns, StringComparer.OrdinalIgnoreCase);
        if (isVisible) updated.Add(columnName);
        else updated.Remove(columnName);
        await VisibleColumnsChanged.InvokeAsync(updated);
    }
    private Task OnColumnCheckedChanged(string columnName, bool value)
    {
        return Toggle(columnName, value);
    }
}
