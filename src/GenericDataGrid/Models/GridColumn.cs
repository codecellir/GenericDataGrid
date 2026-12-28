using GenericDataGrid.Core;
using Microsoft.AspNetCore.Components;

namespace GenericDataGrid.Models;

public sealed class GridColumn<TItem>
{
    public string ColumnName { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Visible { get; set; } = true;
    public bool Hideable { get; set; } = true;
    public bool Reorderable { get; set; } = true;
    public bool Sortable { get; set; } = true;
    public bool UseFilter { get; set; } = true;
    public bool Searchable { get; set; } = true;
    public FilterType FilterType { get; set; } = FilterType.String;
    public Type? EnumType { get; set; }
    /// <summary>Initial or configured column width (CSS length, e.g. 180px).</summary>
    public string? Width { get; set; }
    /// <summary>Allows the user to resize this column.</summary>
    public bool Resizable { get; set; } = true;
    /// <summary>Minimum width used while resizing.</summary>
    public int MinWidth { get; set; } = 60;
    /// <summary>Maximum width used while resizing; null means unlimited.</summary>
    public int? MaxWidth { get; set; }
    /// <summary>Pins the column to the logical start or end of the grid.</summary>
    public StickyPosition Sticky { get; set; } = StickyPosition.None;
    public Func<TItem, object?>? ValueSelector { get; set; }
    public RenderFragment<TItem>? Template { get; set; }
}
