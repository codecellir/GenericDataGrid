namespace GenericDataGrid.Models;

/// <summary>
/// Optional features for the generic data grid.
/// </summary>
public sealed class GridOptions
{
    /// <summary>
    /// Shows the Excel export action in the grid toolbar.
    /// Disabled by default.
    /// </summary>
    public bool EnableExcelExport { get; set; }
}
